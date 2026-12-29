"""Pedestals and columns whose footprint hangs past one edge of the top of what carries them.

Carriers are the static leaves whose bounding box tops out at the column's foot (within TOL) under its footprint. A strip of
the footprint past their edge still stands on a leaf turned off the world axes (a tilted elbow piece under a rise) when
every point of a GRID grid over it, TOL in from its edges and TOL below the foot, lies inside such a leaf; that side
is not an overhang. A leaf any clip keyframes, with what hangs under it, carries nothing; a column whose only
candidates are such leaves is reported as resting on a moving part.
"""
from __future__ import annotations

import numpy as np

from .. import geom
from ..shape import Shape
from . import Finding

TOL = 0.05
GRID = 0.1


def _is_support(box) -> bool:
    """A column, leg or pedestal: taller than it is wide, and compact in plan. A tall thin panel is not one -
    the side wall of a square tube is 8 high, 4 along the run and 1 thick, and judging it a pedestal reports
    every horizontal duct as hanging off its neighbour."""
    lo, hi = box
    ext = hi - lo
    if not (ext[1] >= 2.0 and ext[1] > ext[0] and ext[1] > ext[2]):
        return False
    wide, narrow = max(ext[0], ext[2]), min(ext[0], ext[2])
    return narrow > 1e-9 and wide / narrow <= 3.0


def _xz_overlap(a, b) -> bool:
    for axis in (0, 2):
        if min(a[1][axis], b[1][axis]) - max(a[0][axis], b[0][axis]) < -TOL:
            return False
    return True


def _carried_by_parent(el) -> bool:
    """A part under a rotated or keyframed ancestor rides on that ancestor; the ground is not its carrier."""
    cur = el.parent
    while cur is not None:
        if cur.is_rotated():
            return True
        cur = cur.parent
    return False


def _tilted(m: np.ndarray) -> bool:
    """Whether a world matrix turns its element off the world axes (not by quarter turns alone)."""
    return not np.allclose(np.sort(np.abs(m[:3, :3]), axis=0)[:2], 0.0, atol=1e-6)


def _stands_on(lo, hi, y, tilted, mats) -> bool:
    """Whether every point of the GRID grid over the plan strip lo..hi (x, z), TOL in from its edges, at height y lies
    inside one of the `tilted` leaves."""
    xs = np.linspace(lo[0] + TOL, hi[0] - TOL, max(2, int(np.ceil((hi[0] - lo[0]) / GRID)) + 1))
    zs = np.linspace(lo[1] + TOL, hi[1] - TOL, max(2, int(np.ceil((hi[1] - lo[1]) / GRID)) + 1))
    X, Z = np.meshgrid(xs, zs)
    pts = np.c_[X.ravel(), np.full(X.size, y), Z.ravel(), np.ones(X.size)]
    held = np.zeros(len(pts), bool)
    for el in tilted:
        loc = (np.linalg.inv(mats[el.path]) @ pts.T).T[:, :3]
        held |= np.all((loc > -1e-6) & (loc < el.size + 1e-6), axis=1)
        if held.all():
            return True
    return False


def check(shape: Shape, ctx) -> list:
    findings = []
    boxes = geom.element_boxes(shape)

    try:
        from .. import anim
        if getattr(ctx, "clip", None):
            names = anim.keyframed_names(shape, ctx.clip)
        else:
            names = set()
            for a in shape.animations:
                names |= anim.keyframed_names(shape, a.get("code") or a.get("name"))
    except Exception:
        names = set()
    moving: set[str] = set()
    for name in names:
        root = shape.find(name)
        stack = [root] if root is not None else []
        while stack:
            cur = stack.pop()
            moving.add(cur.path)
            stack.extend(cur.children)
    moving |= {el.path for el in shape.leaves() if _carried_by_parent(el)}
    skip = {el.path for el in shape.leaves() if el.is_rotated() or el.path in moving}
    mats = geom.world_matrices(shape)
    tilted = [el for el in shape.leaves() if _tilted(mats[el.path])]
    for path, box in boxes.items():
        if path in skip or not _is_support(box):
            continue
        lo, hi = box
        under = [
            op for op, other in boxes.items()
            if op != path and abs(other[1][1] - lo[1]) <= TOL and _xz_overlap(box, other)
        ]
        carriers = [boxes[op] for op in under if op not in moving]
        if not carriers:
            movers = [op for op in under if op in moving]
            if movers:
                findings.append(Finding(
                    "warn", "grounding", "on_mover", path,
                    f"{path} rests on a moving part ({', '.join(movers)})",
                    {"movers": movers},
                ))
            continue
        clo = np.min([c[0] for c in carriers], axis=0)
        chi = np.max([c[1] for c in carriers], axis=0)
        overhang = {}
        for axis, axname in ((0, "x"), (2, "z")):
            minus = clo[axis] - lo[axis]
            plus = hi[axis] - chi[axis]
            for side, past, a, b in (("-", minus, lo[axis], clo[axis]), ("+", plus, chi[axis], hi[axis])):
                if past > TOL:
                    overhang[f"{side}{axname}"] = (float(past), a, b)
        # a carrier that is smaller than its load on two or more sides is a neighbour, not a carrier
        # (a hub resting on a rim, teeth on a rim); one overhanging side is the pedestal past its bed
        if len(overhang) == 1:
            (key, (past, a, b)), = overhang.items()
            s_lo, s_hi = lo[[0, 2]].copy(), hi[[0, 2]].copy()
            k = "xz".index(key[1])
            s_lo[k], s_hi[k] = a, b
            if _stands_on(s_lo, s_hi, lo[1] - TOL, tilted, mats):
                continue
            overhang = {key: past}
            findings.append(Finding(
                "warn", "grounding", "overhang", path,
                f"{path} overhangs its carrier by " + ", ".join(f"{v:.2f} on {k}" for k, v in overhang.items()),
                overhang,
            ))
    return findings
