"""Lint registry, shared types and the `vsshape lint` CLI.

Each lint module exposes `check(shape, ctx) -> list[Finding]`. `run` calls them in a fixed order and
`cli` prints the results. Lints never modify a shape file.
"""
from __future__ import annotations

import argparse
import json
from dataclasses import dataclass, field
from typing import Callable

import numpy as np

from ..shape import Shape


@dataclass
class Finding:
    level: str    # "error" | "warn" | "info"
    code: str     # lint name, e.g. "rings"
    kind: str     # short tag, e.g. "radial", "floating", "detached"
    path: str     # element path, or "" when the finding is not about one element
    message: str
    data: dict = field(default_factory=dict)


@dataclass
class Port:
    point: np.ndarray      # face-centre point in units
    direction: np.ndarray  # unit vector pointing INTO the body

    def __post_init__(self):
        self.point = np.asarray(self.point, float)
        self.direction = np.asarray(self.direction, float)


@dataclass
class Section:
    outer: float = 6.0
    bore: float = 4.0
    flange: float = 8.0


@dataclass
class Context:
    ports: list = field(default_factory=list)               # list[Port]
    footprint: list = field(default_factory=list)            # list[tuple[int, int, int]]
    movers: dict = field(default_factory=dict)                # mover name -> list of static-element names it may touch
    pipe_prefixes: tuple = ()
    clip: str | None = None
    section: Section = field(default_factory=Section)


def _lints() -> dict:
    from . import sizes, rings, contacts, zfight, grounding, pipes, animation, footprint, sweep, duplicates
    return {
        "sizes": sizes.check,
        "rings": rings.check,
        "contacts": contacts.check,
        "zfight": zfight.check,
        "grounding": grounding.check,
        "pipes": pipes.check,
        "animation": animation.check,
        "footprint": footprint.check,
        "sweep": sweep.check,
        "duplicates": duplicates.check,
    }


LINTS: dict[str, Callable] = _lints()


def run(shape: Shape, ctx: Context | None = None, only: set[str] | None = None) -> list:
    """Runs the requested lints (default: all, in registry order) and returns their findings."""
    ctx = ctx or Context()
    findings = []
    for name, check in LINTS.items():
        if only and name not in only:
            continue
        findings.extend(check(shape, ctx))
    return findings


def _parse_ports(spec: str) -> list:
    ports = []
    for part in spec.split(";"):
        part = part.strip()
        if not part:
            continue
        pt, dr = part.split(":")
        point = [float(v) for v in pt.split(",")]
        direction = [float(v) for v in dr.split(",")]
        ports.append(Port(point, direction))
    return ports


def _parse_cells(spec: str) -> list:
    cells = []
    for part in spec.split(";"):
        part = part.strip()
        if not part:
            continue
        cells.append(tuple(int(v) for v in part.split(",")))
    return cells


def _parse_movers(spec: str) -> dict:
    movers = {}
    for part in spec.split(";"):
        part = part.strip()
        if not part:
            continue
        name, rest = part.split(":", 1)
        movers[name] = [v for v in rest.split(",") if v]
    return movers


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape lint")
    ap.add_argument("file")
    ap.add_argument("--ports", help="x,y,z:dx,dy,dz;... face-centre points and inward directions")
    ap.add_argument("--footprint", help="x,y,z;x,y,z;... 16-unit footprint cells")
    ap.add_argument("--pipes", help="comma-separated element-name prefixes tagged as pipe")
    ap.add_argument("--clip", help="animation clip name for the sweep lint")
    ap.add_argument("--movers", help="Name:Static1,Static2;Name2:... elements that animate against static parts")
    ap.add_argument("--only", help="comma-separated lint names to run")
    ap.add_argument("--json", action="store_true")
    a = ap.parse_args(argv)

    shape = Shape.load(a.file)
    ctx = Context(
        ports=_parse_ports(a.ports) if a.ports else [],
        footprint=_parse_cells(a.footprint) if a.footprint else [],
        movers=_parse_movers(a.movers) if a.movers else {},
        pipe_prefixes=tuple(a.pipes.split(",")) if a.pipes else (),
        clip=a.clip,
    )
    only = set(a.only.split(",")) if a.only else None
    findings = run(shape, ctx, only)

    if a.json:
        print(json.dumps([
            {"level": f.level, "code": f.code, "kind": f.kind, "path": f.path, "message": f.message, "data": f.data}
            for f in findings
        ], indent=2))
    else:
        by_code: dict[str, list] = {}
        for f in findings:
            by_code.setdefault(f.code, []).append(f)
        for code, fs in by_code.items():
            for f in fs:
                print(f"[{f.level}] {code} {f.kind} {f.path}: {f.message}")
        errors = sum(1 for f in findings if f.level == "error")
        warnings = sum(1 for f in findings if f.level == "warn")
        print(f"{errors} errors, {warnings} warnings")

    return 1 if any(f.level == "error" for f in findings) else 0
