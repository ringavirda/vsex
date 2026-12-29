"""Whether each meshing gear pair's axes are parallel (spur) or intersect (bevel, mitre), at rest.

Pairs come from the "meshes" list of a per-machine checks file (mesh.py reads the same list): every pair with a
"pitch", the pairs mesh --engage reads the working depth of, or the pairs --pair names. A gear's axis is read from its
leaves (mesh.py's `gear_leaves`, so a side's "word" applies): of the turned sets (common.turned_sets, 3 or more
distinct turns) whose solid leaves all belong to the gear, the one with the most turns (its teeth or its rim) gives
the axis, its turn axis through its rotation origin in world voxels.

Axes within PARALLEL degrees of each other are parallel and pass, with their distance apart printed. Otherwise they
must meet: their closest approach no more than MEET apart; a pair whose axes pass farther apart is skew, a fault,
printed with that distance and the angle between them. The poses --phase and --shift give (mesh.py's terms) are read
instead of rest.

Exits 1 on a skew pair, 2 on a gear with no turned set, a pair with no leaves or a shape that cannot be read.
"""
from __future__ import annotations

import argparse

import numpy as np

from .. import geom
from ..shape import Shape
from .common import load_spec, turned_sets
from .mesh import MEET, Constants, closest, gear_axis, gear_leaves

PARALLEL = 0.5


def fmt(p) -> str:
    p = np.round(p, 2) + 0.0
    return f"({p[0]:.2f}, {p[1]:.2f}, {p[2]:.2f})"


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape check axischeck", description=__doc__.split("\n")[0])
    ap.add_argument("shape")
    ap.add_argument("--spec", required=True, help="checks JSON with a \"meshes\" list")
    ap.add_argument("--pair", action="append", default=[], help="these pairs, by name, instead of those with a pitch")
    ap.add_argument("--phase", action="append", default=[], help="NAME:DEG[:AXIS] added to the pose")
    ap.add_argument("--shift", action="append", default=[], help="NAME:DX,DY,DZ added to the pose")
    a = ap.parse_args(argv)
    try:
        sh = Shape.load(a.shape)
        pairs = load_spec(a.spec, "meshes") or []
    except (OSError, ValueError) as e:
        print(e)
        return 2
    pairs = [p for p in pairs if p["name"] in a.pair] if a.pair else [p for p in pairs if "pitch" in p]
    wm = geom.world_matrices(sh, Constants(a.phase, a.shift).apply(None))
    sets = turned_sets(sh, wm, 3)
    width = max((len(p["name"]) for p in pairs), default=0)
    skew = 0
    for p in pairs:
        axes = []
        for side in ("a", "b"):
            leaves = gear_leaves(sh, p[side])
            ax = gear_axis(sets, leaves)
            if ax is None:
                print(f"{p['name']}: gear {side} has " + ("no turned set to read an axis from" if leaves else "no leaves"))
                return 2
            axes.append(ax)
        ang, dist, mid = closest(*axes[0], *axes[1])
        if ang <= PARALLEL:
            print(f"{p['name']:{width}s}  parallel ({ang:.2f} deg), {dist:.2f} apart")
        elif dist <= MEET:
            print(f"{p['name']:{width}s}  meet at {fmt(mid)}, {ang:.2f} deg, {dist:.2f} apart")
        else:
            skew += 1
            print(f"{p['name']:{width}s}  FAULT: skew, {dist:.2f} apart at their closest, {ang:.2f} deg")
    print(f"{len(pairs)} pairs; {skew} skew")
    return 1 if skew else 0
