"""Whether each named element spans the voxels the spec states along an axis.

usage: vsshape check sizes SHAPE --spec SPEC
SPEC's `sizes` section is a list of {"element": PATH, "axis": "x"|"y"|"z", "voxels": N}. At rest, the element's extent
on the axis is the span of the world boxes of the leaves at and under PATH, so a rod drawn as a parent and children
counts as its whole length. One line per fault:
  PATH: spans S voxels on AXIS, the spec says N   (|S - N| over 1e-6)
  PATH: no such element in the shape
  PATH: draws no faces                            (nothing at or under it is a leaf)
Prints `sizes: N rows ok` on a pass. Exits 1 on a fault, 2 on a usage error: no spec, no `sizes` section, an axis
other than x, y or z, a row lacking `element`, `axis` or `voxels`, a non-numeric `voxels`, a SHAPE that cannot be read.
"""
from __future__ import annotations

import argparse
import json

from .. import geom
from ..shape import Shape
from .common import load_spec


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape check sizes", description=__doc__.split("\n")[0])
    ap.add_argument("shape")
    ap.add_argument("--spec")
    a = ap.parse_args(argv)
    if not a.spec:
        print("sizes needs --spec")
        return 2
    try:
        rows = load_spec(a.spec, "sizes")
    except (OSError, ValueError) as ex:
        print(f"spec {a.spec}: {ex}")
        return 2
    if not isinstance(rows, list) or not rows:
        print(f"{a.spec} has no `sizes` section")
        return 2
    for row in rows:
        if not isinstance(row, dict) or not all(k in row for k in ("element", "axis", "voxels")):
            print(f"a sizes row needs element, axis and voxels: {json.dumps(row)}")
            return 2
        if row["axis"] not in ("x", "y", "z"):
            print(f"{row['element']}: the axis is x, y or z, not {row['axis']!r}")
            return 2
        if isinstance(row["voxels"], bool) or not isinstance(row["voxels"], (int, float)):
            print(f"{row['element']}: voxels is a number, not {row['voxels']!r}")
            return 2
    try:
        sh = Shape.load(a.shape)
    except (OSError, ValueError) as ex:
        print(f"shape {a.shape}: {ex}")
        return 2
    boxes = geom.element_boxes(sh)
    faults = []
    for row in rows:
        path, axis, want = row["element"], "xyz".index(row["axis"]), row["voxels"]
        part = sh.find(path)
        if part is None:
            faults.append(f"{path}: no such element in the shape")
            continue
        under = [boxes[p] for p in boxes if p == part.path or p.startswith(part.path + "/")]
        if not under:
            faults.append(f"{path}: draws no faces")
            continue
        span = max(hi[axis] for _, hi in under) - min(lo[axis] for lo, _ in under)
        if abs(span - want) > 1e-6:
            faults.append(f"{path}: spans {span:g} voxels on {row['axis']}, the spec says {want:g}")
    for f in faults:
        print(f)
    if faults:
        return 1
    print(f"sizes: {len(rows)} rows ok")
    return 0
