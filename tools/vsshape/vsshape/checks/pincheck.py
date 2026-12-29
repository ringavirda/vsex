"""A link that stays on its two pins over the clip poses.

usage: vsshape check pincheck SHAPE LINK PIN_A PIN_B [--tol 0.1] [--step 0.5]
LINK is a box whose long axis runs between its two pin eyes; each eye centre lies half the box's thickness (its
smaller cross section) in from the end. PIN_A is the pin at the low end of the long axis in the link's own frame,
PIN_B the one at the high end. A pin is an element, or a group, whose leaves' boxes centre on the pin axis. Poses:
rest, and every `--step` frames of every clip to its last keyframe, each posed as the game draws it (a key's offset
applied inside the element's turn). In each, the eye centre's world (x, y) must lie within `--tol` voxels of its
pin's centre, measured across the leaves' corners in x and y. Prints one line per clip with its worst pose and gap,
then the fault count. Exits 1 on a fault, 2 on a shape that lacks LINK or a pin, or a clip that cannot be posed.
"""
from __future__ import annotations

import argparse

import numpy as np

from .. import geom, poses
from ..shape import Shape
from .chain import leaves


def eyes(link):
    """The link's two eye centres in its own frame, low end of the long axis first."""
    size = np.asarray(link.size, float)
    k = int(np.argmax(size))
    half = min(s for i, s in enumerate(size) if i != k) / 2
    out = []
    for at in (half, size[k] - half):
        p = size / 2
        p[k] = at
        out.append(p)
    return out


def gaps(sh, wm, link, pins):
    """The distance in world (x, y) from each eye centre to its pin's centre, in one pose."""
    result = []
    for eye, pin in zip(eyes(link), pins):
        at = (wm[link.path] @ np.r_[eye, 1.0])[:2]
        corners = np.vstack([geom.corners(wm[e.path], e.size) for e in leaves(sh, pin)])[:, :2]
        result.append(float(np.hypot(*(at - (corners.min(axis=0) + corners.max(axis=0)) / 2))))
    return result


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape check pincheck")
    ap.add_argument("shape")
    ap.add_argument("link")
    ap.add_argument("pin_a")
    ap.add_argument("pin_b")
    ap.add_argument("--tol", type=float, default=0.1)
    ap.add_argument("--step", type=float, default=0.5)
    a = ap.parse_args(argv)
    sh = Shape.load(a.shape)
    link, pins = sh.find(a.link), [sh.find(a.pin_a), sh.find(a.pin_b)]
    if link is None or not all(pins):
        print(f"the shape lacks {a.link}, {a.pin_a} or {a.pin_b}")
        return 2
    groups = [("rest", [("rest", None)])]
    try:
        groups += [(c, poses.run(sh, c, a.step, to_last=True)) for c in poses.all_clips(sh)]
    except (KeyError, ValueError) as e:
        print(f"cannot pose a clip: {e}")
        return 2
    faults = 0
    for name, runs in groups:
        worst = (-1.0, "", 0)
        bad = 0
        for label, p in runs:
            g = gaps(sh, geom.world_matrices(sh, p), link, pins)
            bad += max(g) > a.tol
            if max(g) > worst[0]:
                worst = (max(g), label, g.index(max(g)))
        faults += bad
        end = (a.pin_a, a.pin_b)[worst[2]]
        print(f"{name:12s} {len(runs):3d} poses, {bad} off a pin; worst {worst[1]:14s} {worst[0]:.3f} at {end}")
    print(f"{faults} fault(s)")
    return 1 if faults else 0
