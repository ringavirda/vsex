"""Sibling elements sharing one name: legal in the game, ambiguous to every tool that addresses an element by name."""
from __future__ import annotations

from ..shape import Shape
from . import Finding


def check(shape: Shape, ctx) -> list:
    findings = []
    first: dict[tuple, str] = {}
    for el in shape.walk():
        key = (id(el.parent), el.name)
        if key not in first:
            first[key] = el.path
            continue
        findings.append(Finding(
            "warn", "duplicates", "duplicate_path", el.path,
            f"{el.path} and {first[key]} share the name {el.name!r} under one parent",
        ))
    return findings
