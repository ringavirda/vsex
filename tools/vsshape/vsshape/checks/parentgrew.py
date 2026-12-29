"""Whether a sub-machine stood in its parent's frame runs into the parent at rest.

usage: vsshape check parentgrew PARENT PART --at X,Y,Z --turn DEG --depth MAX [--allow PARENT_PATH:PART_PATH ...]
PART's elements stand under a group whose `from` and `to` are (X, Y, Z) voxels of PARENT's frame, rotationOrigin
(X+8, Y, Z+8) and rotationY DEG (0, 90, 180 or 270), as a sub-machine is placed in the engine's world. In a lane's
checks --at is the code's submachineOffset times 16 in the parent's unturned frame and --turn is the part's rotateY
less the parent's.
--allow (repeatable) names a joint drawn on purpose: a pair whose PARENT leaf is PARENT_PATH or under it and whose PART
leaf is PART_PATH or under it (paths of element names joined by `/`, PART's relative to its own root) is not counted.
Every PART leaf is paired with every PARENT leaf whose world box meets its own, and the pair's depth is
restoverlap.depth of their corners (voxels). A pair deeper than MAX is a fault. Prints the faults deepest first, at
most 10, as `PARTLEAF in PARENTLEAF: D voxels`, then `... and N more` and
`parentgrew: N overlaps deeper than MAX, deepest D (PARTLEAF in PARENTLEAF)`; a pass prints `parentgrew: clear,
deepest D`. Exits 1 on a fault, 2 on a usage error: a missing file, a turn that is not a quarter turn, a malformed
--at or --allow.
"""
from __future__ import annotations

import argparse
import copy
from pathlib import Path

import numpy as np

from .. import geom
from ..shape import Shape
from .restoverlap import depth

SHOWN = 10
PART_GROUP = "part"


def under(path: str, root: str) -> bool:
    return path == root or path.startswith(root + "/")


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape check parentgrew", description=__doc__.split("\n")[0])
    ap.add_argument("parent")
    ap.add_argument("part")
    ap.add_argument("--at", required=True, help="X,Y,Z voxels in the parent's frame")
    ap.add_argument("--turn", type=int, required=True, help="rotateY of the part's group, a quarter turn: 0, 90, 180, 270 or the negative of one")
    ap.add_argument("--depth", type=float, required=True, help="deepest overlap allowed, voxels")
    ap.add_argument("--allow", action="append", default=[], metavar="PARENT_PATH:PART_PATH",
                    help="a joint not counted: parent leaf at or under PARENT_PATH with part leaf at or under PART_PATH")
    a = ap.parse_args(argv)
    allowed = []
    for spec in a.allow:
        pair = spec.split(":")
        if len(pair) != 2 or not all(pair):
            print(f"--allow is not PARENT_PATH:PART_PATH: {spec}")
            return 2
        allowed.append(tuple(pair))
    try:
        at = [float(v) for v in a.at.split(",")]
        if len(at) != 3:
            raise ValueError
    except ValueError:
        print(f"--at is not X,Y,Z: {a.at}")
        return 2
    a.turn %= 360
    if a.turn not in (0, 90, 180, 270):
        print(f"--turn is not 0, 90, 180 or 270: {a.turn}")
        return 2
    for f in (a.parent, a.part):
        if not Path(f).is_file():
            print(f"{f}: no such file")
            return 2
    parent = Shape.load(a.parent)
    part = Shape.load(a.part)
    host = {"elements": [{"name": PART_GROUP, "from": at, "to": at, "rotationOrigin": [at[0] + 8, at[1], at[2] + 8],
                          "rotationY": a.turn, "children": copy.deepcopy(part.raw.get("elements") or [])}]}
    placed = Shape(host)
    pw, hw = geom.world_matrices(parent), geom.world_matrices(placed)
    pc = {e.path: geom.corners(pw[e.path], e.size) for e in parent.leaves()}
    hc = {e.path: geom.corners(hw[e.path], e.size) for e in placed.leaves()}
    found = []
    for hp, hcorn in hc.items():
        hlo, hhi = geom.aabb(hcorn)
        for pp, pcorn in pc.items():
            plo, phi = geom.aabb(pcorn)
            if np.any(np.minimum(hhi, phi) - np.maximum(hlo, plo) <= 0):
                continue
            d = depth(hcorn, pcorn)
            part_path = hp[len(PART_GROUP) + 1:]
            if d > 0 and not any(under(pp, parent_root) and under(part_path, part_root) for parent_root, part_root in allowed):
                found.append((d, part_path, pp))
    found.sort(key=lambda t: -t[0])
    faults = [t for t in found if t[0] > a.depth]
    deepest = found[0] if found else (0.0, "", "")
    if not faults:
        print(f"parentgrew: clear, deepest {deepest[0]:.2f}")
        return 0
    for d, hp, pp in faults[:SHOWN]:
        print(f"{hp} in {pp}: {d:.2f} voxels")
    if len(faults) > SHOWN:
        print(f"... and {len(faults) - SHOWN} more")
    print(f"parentgrew: {len(faults)} overlaps deeper than {a.depth:g}, deepest {deepest[0]:.2f} "
          f"({deepest[1]} in {deepest[2]})")
    return 1
