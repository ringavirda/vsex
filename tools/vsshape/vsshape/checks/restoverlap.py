"""A machine's static overlaps: at rest (no clip posed) every pair of leaves under the same moving group stands clear
of the other, or overlaps only as a drawn joint of the spec allows.

A part is a leaf with the leaves hung under it (an octagonal bar's chamfers and caps), and its own leaves are not
paired. A moving group is the nearest element of a leaf's own ancestry (itself included) that any clip keys; a leaf stands in
one group, so parts of a carriage, a shaft or the trip are paired among themselves and a shaft's own group is not
paired with the carriage it rides. A pair's depth is the least translation that parts two leaves' oriented boxes (the
separating-axis test over the 15 axes, in voxels); a pair deeper than 0.01 is an overlap. `probe` sweeps moving
parts against fixed ones and `flushcheck` sees only coplanar faces, so this is the gate for two parts of one moving
group that run into each other.

Spec (the checks JSON's "restoverlap" list): {"a": PATH-PREFIX, "b": PATH-PREFIX, "depth": MAX, "why": TEXT}. A pair
overlapping is a drawn joint when one leaf's path starts with a and the other's with b (either way round) and its
depth is at most MAX, the joint with the longest prefixes taking it first; a prefix ends in "/" to name what is under a group, or is a whole path. Each joint must be used
by at least one pair, so a joint left in the spec after the drawing moved off it is a fault.

With --fixed the leaves no clip keys (nor stand under a keyed element) form a group of their own, the fixed frame, paired
the same way; its path prefix for the joints is the leaf's whole path.

A spec key "units" lists path prefixes ending in "/": the leaves under one are a single part (a ring's plates) and are
not paired among themselves. A key "scope" lists path prefixes: only pairs with a leaf under one are read, so a drawing
that keeps another's parts overlapping reads its own against them.

Prints each overlapping pair with its depth, the joint that allows it or FAULT; --list prints every overlap including
the allowed. Exits 1 on a fault, 2 on a usage error.
"""
from __future__ import annotations

import argparse
import json
from collections import defaultdict
from itertools import combinations

import numpy as np

from .. import anim, geom
from ..shape import Shape

TOL = 0.01


def depth(ca: np.ndarray, cb: np.ndarray) -> float:
    """Penetration depth of two oriented boxes given as 8 world corners each (0 when they are apart or touch)."""
    def frame(c):
        # corners(...) orders x outermost, then y, then z: index 4 is +x, 2 is +y, 1 is +z from the origin corner 0
        return [c[4] - c[0], c[2] - c[0], c[1] - c[0]]
    ea, eb = frame(ca), frame(cb)
    axes = []
    for v in ea + eb:
        n = np.linalg.norm(v)
        if n > 1e-9:
            axes.append(v / n)
    for u in ea:
        for v in eb:
            w = np.cross(u, v)
            n = np.linalg.norm(w)
            if n > 1e-6:
                axes.append(w / n)
    least = np.inf
    for ax in axes:
        pa, pb = ca @ ax, cb @ ax
        o = min(pa.max(), pb.max()) - max(pa.min(), pb.min())
        if o <= 0:
            return 0.0
        least = min(least, o)
    return float(least)


def groups(shape: Shape, fixed: bool = False) -> dict:
    keyed = set()
    for a in shape.animations:
        keyed |= anim.keyframed_names(shape, a.get("code") or a.get("name"))
    out = defaultdict(list)
    for e in shape.leaves():
        x = e
        while x is not None and x.name not in keyed:
            x = x.parent
        if x is not None:
            out[x.path].append(e)
        elif fixed:
            out[""].append(e)
    return out


def unit(e, leaf_paths: set, g: str, units: tuple = ()) -> str:
    """The topmost leaf at or above e that stands inside group g: a drawn bar's chamfers and caps hang under it."""
    for u in units:
        if e.path.startswith(u):
            return u
    top = e.path
    x = e.parent
    while x is not None and x.path.startswith(g) and len(x.path) >= len(g):
        if x.path in leaf_paths:
            top = x.path
        x = x.parent
    return top


def allowed(joints: list, used: set, pa: str, pb: str, d: float):
    for i in sorted(range(len(joints)), key=lambda i: -len(joints[i]["a"]) - len(joints[i]["b"])):
        j = joints[i]
        for x, y in ((pa, pb), (pb, pa)):
            if x.startswith(j["a"]) and y.startswith(j["b"]) and d <= j["depth"] + 1e-9:
                used.add(i)
                return j
    return None


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape check restoverlap", description=__doc__.split("\n")[0])
    ap.add_argument("shape")
    ap.add_argument("spec", help="checks JSON holding \"restoverlap\" and optionally \"units\" and \"scope\"")
    ap.add_argument("--list", action="store_true", help="print every overlap, the allowed ones too")
    ap.add_argument("--fixed", action="store_true", help="pair the unkeyed leaves among themselves as a group")
    a = ap.parse_args(argv)
    shape = Shape.load(a.shape)
    spec = json.load(open(a.spec, encoding="utf-8"))
    joints = spec.get("restoverlap", [])
    unit_prefixes = tuple(spec.get("units", []))
    scope = tuple(spec.get("scope", []))
    wm = geom.world_matrices(shape)
    corners = {e.path: geom.corners(wm[e.path], e.size) for e in shape.leaves()}
    box = {p: geom.aabb(c) for p, c in corners.items()}
    used: set = set()
    bad = pairs = 0
    leaf_paths = {e.path for e in shape.leaves()}
    for g, leaves in sorted(groups(shape, a.fixed).items()):
        units = {e.path: unit(e, leaf_paths, g, unit_prefixes) for e in leaves}
        for p, q in combinations(leaves, 2):
            if units[p.path] == units[q.path]:
                continue
            if scope and not (p.path.startswith(scope) or q.path.startswith(scope)):
                continue
            (alo, ahi), (blo, bhi) = box[p.path], box[q.path]
            if np.any(np.minimum(ahi, bhi) - np.maximum(alo, blo) <= TOL):
                continue
            d = depth(corners[p.path], corners[q.path])
            if d <= TOL:
                continue
            pairs += 1
            j = allowed(joints, used, p.path, q.path, d)
            if j is None:
                bad += 1
            if j is None or a.list:
                print("overlap %s, %s depth %.3f in %s%s" % (p.path, q.path, d, g, "  FAULT" if j is None else "  " + j["a"] + " " + j["b"]))
    for i, j in enumerate(joints):
        if i not in used:
            bad += 1
            print("joint unused %s, %s  FAULT" % (j["a"], j["b"]))
    print("restoverlap %d overlapping pairs, %d joints, %d faults" % (pairs, len(joints), bad))
    return 1 if bad else 0
