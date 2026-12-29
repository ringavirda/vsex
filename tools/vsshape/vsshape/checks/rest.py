"""Checks that each named part rests on a drawn solid: its foot bears on the facing side of a drawn box outside the
part, or on the floor.

usage: vsshape check rest SHAPE NAME[:SIDE]... [--floor 0] [--tol 0.05] [--area 1.0]
At rest. A part is the element NAME and everything under it; SIDE is the way it bears, -y (down, the default), -x,
+x, -z or +z: a bracket bolted on a face in front of it bears -z. Its foot is the set of its drawn boxes whose
side toward SIDE lies at the part's farthest point that way (within 0.001). A carrier is any other drawn box whose
opposite side lies within `--tol` of the foot, either way; its bearing is the area it shares with the foot across
the other two axes. The part rests when the bearings sum to `--area` square voxels or more, or, bearing down, when
the foot lies within `--tol` of `--floor`. Boxes turned in the world by other than quarter turns about the axes are
neither feet nor carriers, and a box drawn with no faces is no carrier. Prints each part's foot height, its carriers
and the bearing; exits 1 on a part that rests on nothing, 2 on a name the shape lacks.
"""
from __future__ import annotations

import argparse

import numpy as np

from .. import geom
from ..shape import Shape


def square(m):
    """Whether world matrix m turns nothing but by quarter turns, so a box stays a box along the axes."""
    r = m[:3, :3]
    return np.allclose(np.abs(r).sum(axis=0), 1.0, atol=1e-6) and np.allclose(np.abs(np.round(r)), np.abs(r), atol=1e-6)


def boxes(sh, wm, els):
    """(element, lo, hi) world boxes of the drawn, unturned elements of els."""
    out = []
    for e in els:
        if e.is_leaf() and square(wm[e.path]):
            c = geom.corners(wm[e.path], e.size)
            out.append((e, c.min(axis=0), c.max(axis=0)))
    return out


def overlap(a_lo, a_hi, b_lo, b_hi, axis):
    """Area two boxes share across the two axes other than `axis`."""
    area = 1.0
    for i in range(3):
        if i != axis:
            area *= max(min(a_hi[i], b_hi[i]) - max(a_lo[i], b_lo[i]), 0.0)
    return area


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape check rest", description=__doc__.split("\n")[0])
    ap.add_argument("shape")
    ap.add_argument("names", nargs="+")
    ap.add_argument("--floor", type=float, default=0.0)
    ap.add_argument("--tol", type=float, default=0.05)
    ap.add_argument("--area", type=float, default=1.0)
    a = ap.parse_args(argv)
    sh = Shape.load(a.shape)
    wm = geom.world_matrices(sh)
    every = list(sh.walk())
    faults = 0
    for spec in a.names:
        name, _, side = spec.partition(":")
        side = side or "-y"
        if side not in ("-x", "+x", "-y", "-z", "+z"):
            print(f"{spec}: the side is -x, +x, -y, -z or +z")
            return 2
        axis = "xyz".index(side[1])
        sign = -1 if side[0] == "-" else 1
        part = sh.find(name)
        if part is None:
            print(f"the shape lacks {name}")
            return 2
        inside = {e.path for e in every if e.path == part.path or e.path.startswith(part.path + "/")}
        own = boxes(sh, wm, [e for e in every if e.path in inside])
        if not own:
            print(f"{name}: draws no unturned box")
            return 2
        # The foot's plane along `axis`: the part's farthest face toward `side`.
        near = (lambda lo, hi: lo[axis]) if sign < 0 else (lambda lo, hi: hi[axis])
        far = (lambda lo, hi: hi[axis]) if sign < 0 else (lambda lo, hi: lo[axis])
        low = sign * max(sign * near(lo, hi) for _, lo, hi in own)
        foot = [(lo, hi) for _, lo, hi in own if abs(near(lo, hi) - low) < 1e-3]
        carried = []
        for e, lo, hi in boxes(sh, wm, [e for e in every if e.path not in inside]):
            if abs(far(lo, hi) - low) <= a.tol:
                area = sum(overlap(flo, fhi, lo, hi, axis) for flo, fhi in foot)
                if area > 0:
                    carried.append((e.path, far(lo, hi) - low, area))
        bearing = sum(c[2] for c in carried)
        on_floor = side == "-y" and abs(low - a.floor) <= a.tol
        ok = on_floor or bearing >= a.area
        faults += not ok
        what = "the floor" if on_floor else (", ".join(f"{p} ({g:+.2f}, {s:.2f})" for p, g, s in carried) or "nothing")
        print(f"{spec:14s} {'ok   ' if ok else 'FAULT'} foot {side} at {low:.2f}, {len(foot)} box(es); on {what}; "
              f"bearing {bearing:.2f} of {a.area:g}")
    print(f"{faults} fault(s)")
    return 1 if faults else 0
