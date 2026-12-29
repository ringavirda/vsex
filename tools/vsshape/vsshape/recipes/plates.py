"""The single rotated-plate solver every 45-degree chord, chamfer and strap goes through.

Never guess a rotation sign by analogy: build the axis-aligned candidate, rotate it, and check
the resulting world corners against the geometry the caller asked for.
"""
from __future__ import annotations

import math

import numpy as np

from .. import geom
from ..shape import Element
from .core import Group

AXES = ("x", "y", "z")


def _idx(axis: str) -> int:
    return AXES.index(axis)


def _world_point(frm: np.ndarray, origin: np.ndarray, rot, local_q: np.ndarray) -> np.ndarray:
    m = geom.translate(origin) @ geom.rotate_by_xyz(*rot) @ geom.translate(frm - origin)
    return (m @ np.array([*local_q, 1.0]))[:3]


def rotated_plate(g: Group, name, pivot, along, inward, length, thickness, depth_lo, depth_hi,
                   depth_axis: str, tex, parent: Element | None = None) -> Element:
    """A plate whose long edge starts at `pivot` and runs `length` along the unit vector `along`,
    with `thickness` added on the `inward` side, spanning `depth_lo`..`depth_hi` along `depth_axis`.

    `along` and `inward` must be perpendicular unit vectors lying in the plane perpendicular to
    `depth_axis`. Solves the rotation channel and its sign numerically: the candidate unrotated
    plate lies along the axis-aligned unit vector closest to `along`; for each of the four
    (thickness-side, rotation-sign) candidates the far end of the long edge and the direction of
    the thickness offset are checked against `along`/`inward` with `geom`. Raises ValueError if no
    candidate matches within 0.01 units.
    """
    pivot = np.asarray(pivot, float)
    along = np.asarray(along, float)
    along_n = along / np.linalg.norm(along)
    inward = np.asarray(inward, float)
    d = _idx(depth_axis)
    plane_axes = [i for i in range(3) if i != d]

    best_e = None
    for i in plane_axes:
        for s in (1.0, -1.0):
            v = np.zeros(3)
            v[i] = s
            dot = float(np.dot(v, along_n))
            if best_e is None or dot > best_e[0]:
                best_e = (dot, i, s)
    _, e_axis, e_sign = best_e
    t_axis = [i for i in plane_axes if i != e_axis][0]
    angle = math.degrees(math.acos(np.clip(np.dot((np.eye(3)[e_axis]) * e_sign, along_n), -1.0, 1.0)))

    depth_mid = (depth_lo + depth_hi) / 2.0
    accepted = None
    for t_sign in (1.0, -1.0):
        outer_q_t = 0.0 if t_sign > 0 else thickness
        for rot_sign in (1.0, -1.0):
            theta = rot_sign * angle
            frm = pivot.copy()
            to = pivot.copy()
            if e_sign > 0:
                to[e_axis] = pivot[e_axis] + length
            else:
                frm[e_axis] = pivot[e_axis] - length
            if t_sign > 0:
                to[t_axis] = pivot[t_axis] + thickness
            else:
                frm[t_axis] = pivot[t_axis] - thickness
            frm[d] = depth_lo
            to[d] = depth_hi
            rot = [0.0, 0.0, 0.0]
            rot[d] = theta

            far_q_e = length if e_sign > 0 else 0.0
            q_far = np.zeros(3)
            q_far[e_axis] = far_q_e
            q_far[t_axis] = outer_q_t
            q_far[d] = depth_mid - frm[d]
            world_far = _world_point(frm, pivot, rot, q_far)
            target = pivot + along_n * length
            # the depth-axis coordinate of the far edge's midpoint is unconstrained by `along`
            err = np.linalg.norm([(world_far - target)[i] for i in plane_axes])
            if err > 0.01:
                continue

            q_inner = q_far.copy()
            q_inner[t_axis] = thickness - outer_q_t
            world_inner = _world_point(frm, pivot, rot, q_inner)
            if np.dot(world_inner - world_far, inward) <= 0:
                continue

            accepted = (frm, to, tuple(rot))
            break
        if accepted:
            break

    if accepted is None:
        raise ValueError(f"rotated_plate {name!r}: no candidate matched pivot/along/inward within tolerance")

    frm, to, rot = accepted
    if parent is None:
        return g.cube(name, frm, to, tex, rotation=rot, origin=pivot)
    return g.cube_abs_child(parent, name, frm, to, tex, rotation=rot, origin_abs=pivot)
