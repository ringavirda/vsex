"""Swept penetration between the moving bodies of a shape, per pose run.

For each run (default every clip) it poses the shape every --step frames, treats each element a layer of the
run keys, with its subtree, as one rigid body (the rest of the shape is the static body), samples every solid
element of every moving body on a 0.25 surface grid and records the deepest penetration of that element into any
solid element of another body, as the depth at the run's first pose and the worst over the run. Depths of 0.05
and under are not recorded, except between boxes whose half least side is 0.05 or under: a depth saturates at
half the thinner box's least side, so there a point reaching that depth is a strike through the box, recorded,
and judged against that depth in place of 0.1. Prints per run a "== RUN" line and, per leaf pair, SWEEP when its
worst passes its first-pose depth by 0.1, rest when it sits 0.1 or more deep at the first pose.
`vsshape check joints` reads this output.

--hide leaves subtrees out (a scale figure, the work of another job); --only keeps only the named subtrees (the
groups a block entity draws for one fitting). With --spec, a "pieces" object {"root": PATH, "clips": {CLIP:
CHILD}} hides every child of ROOT but the run's own clip's, as a block draws only the job's own work.
"""
from __future__ import annotations

import argparse

import numpy as np

from .. import geom, poses
from ..shape import Shape
from .common import add_run_args, depth_inside, load_spec, matches, solid, surface_points, to_world

RECORD = 0.05
SWEEP = 0.1
EPS = 1e-6


def body_of(el, moving: set) -> str:
    e = el
    while e is not None:
        if e.name in moving:
            return e.name
        e = e.parent
    return "static"


def drawn(sh: Shape, hide=(), only=()) -> list:
    return [e for e in sh.walk() if solid(e) and not any(matches(e.path, h) for h in hide)
            and (not only or any(matches(e.path, o) for o in only))]


def run_probe(sh: Shape, spec: str, els: list, step: float = 1.0, to_last: bool = False) -> dict:
    """(leaf a, leaf b) -> (depth at the first pose, worst depth, label of the worst pose, depth that counts as
    deep: SWEEP, or the thinner box's half least side when that is RECORD or under)."""
    moving = poses.moving(sh, spec)
    body = {el.path: body_of(el, moving) for el in els}
    pts = {el.path: surface_points(el.size) for el in els}
    half = {el.path: min(el.size) / 2 for el in els}
    worst: dict = {}
    for i, (label, p) in enumerate(poses.run(sh, spec, step, to_last)):
        wm = geom.world_matrices(sh, p)
        boxes = {el.path: geom.aabb(geom.corners(wm[el.path], el.size)) for el in els}
        for a in els:
            if body[a.path] == "static":
                continue
            pa = to_world(wm[a.path], pts[a.path])
            for b in els:
                if body[b.path] == body[a.path] or not geom.touching(boxes[a.path], boxes[b.path], tol=0.0):
                    continue
                d = depth_inside(pa, wm[b.path], b.size)
                sat = min(half[a.path], half[b.path])
                thin = sat <= RECORD
                if d <= RECORD and not (thin and d >= sat - EPS):
                    continue
                key = (a.path, b.path)
                rest, mx, at, _ = worst.get(key, (0.0, 0.0, None, SWEEP))
                if i == 0:
                    rest = d
                if d > mx:
                    mx, at = d, label.rsplit(" ", 1)[-1]
                worst[key] = (rest, mx, at, min(SWEEP, sat) if thin else SWEEP)
    return worst


def piece_hides(sh: Shape, pieces: dict | None, spec: str) -> list[str]:
    if not pieces:
        return []
    root = next((e for e in sh.walk() if matches(e.path, pieces["root"] + "=")), None)
    if root is None:
        return []
    own = pieces.get("clips", {}).get(poses.parse(spec)[0][0].clip) if spec != "rest" else None
    return [c.path for c in root.children if c.name != own]


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape check probe", description=__doc__.split("\n")[0])
    ap.add_argument("shape")
    add_run_args(ap, 1.0)
    ap.add_argument("--hide", action="append", default=[], help="a subtree left out (repeatable)")
    ap.add_argument("--only", action="append", default=[], help="keep only these subtrees (repeatable)")
    ap.add_argument("--spec", help="checks JSON; its \"pieces\" object hides other jobs' work per run")
    a = ap.parse_args(argv)
    sh = Shape.load(a.shape)
    pieces = load_spec(a.spec, "pieces") if a.spec else None
    for spec in a.run or poses.all_clips(sh):
        print(f"== {spec}")
        els = drawn(sh, a.hide + piece_hides(sh, pieces, spec), a.only)
        res = run_probe(sh, spec, els, a.step, a.to_last)
        for (pa, pb), (rest, mx, at, deep) in sorted(res.items(), key=lambda kv: -kv[1][1]):
            if mx - rest < deep - EPS and rest < deep - EPS:
                continue
            tag = "SWEEP" if mx - rest >= deep - EPS else "rest "
            print(f"  {tag} {pa:55s} into {pb:55s} rest {rest:5.2f} worst {mx:5.2f} @{at}")
    return 0
