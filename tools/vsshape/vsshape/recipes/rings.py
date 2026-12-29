"""Octagonal drums, discs, crowns and collars built around an axis line.

`ring` is the drum used by every pipe body and bearing boss: 4 axis-aligned flats plus 4 chords
through `rotated_plate`, closing a regular octagon so the game never draws a radial ("X") plate.
"""
from __future__ import annotations

import math

import numpy as np

from .core import Group
from .plates import rotated_plate
from .pipes import AXES, _plane_axes, _side_names, _diag_name, axis_letter, axis_vector
from ..shape import Element
from . import pipes as _pipes


def _idx(axis: str) -> int:
    return AXES.index(axis_letter(axis))


def ring(g: Group, name, centre, axis: str, diameter, length, tex, wall: float = 1.0, flat=None,
         parent: Element | None = None, holes=()) -> list[Element]:
    """Octagonal hollow drum around the axis line through `centre` (the midpoint of its length),
    outer `diameter`: 4 axis-aligned flats plus 4 corner chords closing the octagon. `holes` lists
    (plane_axis_letter, sign, along, size): the flat facing `sign` on that plane axis is built as four
    strips around a `size` square opening centred `along` the drum's axis, for a pipe entering the drum.
    Raises ValueError when the opening is wider than the flat."""
    from .pipes import wall_with_hole
    centre = np.asarray(centre, float)
    d = _idx(axis)
    p, q = _plane_axes(axis)
    r = diameter / 2.0
    if flat is None:
        flat = diameter * math.tan(math.radians(22.5))
    lo_ax, hi_ax = centre[d] - length / 2.0, centre[d] + length / 2.0
    lo_p, hi_p = centre[p] - r, centre[p] + r
    lo_q, hi_q = centre[q] - r, centre[q] + r
    names = _side_names(axis)

    flat_defs = {
        names["q_neg"]: ((centre[p] - flat / 2.0, centre[p] + flat / 2.0), (lo_q, lo_q + wall)),
        names["q_pos"]: ((centre[p] - flat / 2.0, centre[p] + flat / 2.0), (hi_q - wall, hi_q)),
        names["p_neg"]: ((lo_p, lo_p + wall), (centre[q] - flat / 2.0, centre[q] + flat / 2.0)),
        names["p_pos"]: ((hi_p - wall, hi_p), (centre[q] - flat / 2.0, centre[q] + flat / 2.0)),
    }
    hole_by_side = {}
    for letter, sign, along, size in holes:
        key = ("p" if _idx(letter) == p else "q") + ("_pos" if sign > 0 else "_neg")
        if size > flat + 1e-9:
            raise ValueError(f"ring {name!r}: a {size} opening does not fit the {flat:.2f} flat")
        hole_by_side[names[key]] = (letter, float(along), float(size))
    out: list[Element] = []
    for side, (p_span, q_span) in flat_defs.items():
        frm = np.zeros(3)
        to = np.zeros(3)
        frm[d], to[d] = lo_ax, hi_ax
        frm[p], to[p] = p_span
        frm[q], to[q] = q_span
        if side in hole_by_side:
            letter, along, size = hole_by_side[side]
            hc = np.zeros(3)
            hc[d] = along
            hc[p] = (frm[p] + to[p]) / 2.0
            hc[q] = (frm[q] + to[q]) / 2.0
            out += wall_with_hole(g, f"{name}{side}", frm, to, hc, size, letter, tex, parent=parent)
            continue
        el = g.cube(f"{name}{side}", frm, to, tex) if parent is None else \
            g.cube_abs_child(parent, f"{name}{side}", frm, to, tex)
        out.append(el)

    chord_pairs = [
        (names["q_neg"], names["p_pos"]),
        (names["q_neg"], names["p_neg"]),
        (names["q_pos"], names["p_pos"]),
        (names["q_pos"], names["p_neg"]),
    ]
    for side_q, side_p in chord_pairs:
        is_pos_q = side_q == names["q_pos"]
        is_pos_p = side_p == names["p_pos"]
        qa = hi_q if is_pos_q else lo_q
        pa = centre[p] + flat / 2.0 if is_pos_p else centre[p] - flat / 2.0
        pb = hi_p if is_pos_p else lo_p
        qb = centre[q] + flat / 2.0 if is_pos_q else centre[q] - flat / 2.0
        A = np.zeros(3)
        A[p], A[q], A[d] = pa, qa, lo_ax
        B = np.zeros(3)
        B[p], B[q], B[d] = pb, qb, lo_ax
        seg = B - A
        seg_len = float(np.linalg.norm(seg))
        along = seg / seg_len
        mid = (A + B) / 2.0
        axis_pt = np.zeros(3)
        axis_pt[p], axis_pt[q], axis_pt[d] = centre[p], centre[q], lo_ax
        inward_dir = axis_pt - mid
        inward_dir[d] = 0.0
        inward = inward_dir / np.linalg.norm(inward_dir)
        diag = _diag_name(side_q, side_p)
        # chords sit 0.03 inside the flats' axial extent so no two end faces are flush
        el = rotated_plate(g, f"{name}{diag}", A, along, inward, seg_len, wall, lo_ax + 0.03, hi_ax - 0.03,
                            axis_letter(axis), tex, parent=parent)
        out.append(el)
    return out


def disc(g: Group, name, centre, axis: str, diameter, thickness, tex, parent: Element | None = None) -> list[Element]:
    """4 crossed slabs at 0/45/90/135 degrees about the axis through `centre`, each staggered
    0.005 units along the axis to keep the coplanar faces from z-fighting."""
    centre = np.asarray(centre, float)
    d = _idx(axis)
    p, q = _plane_axes(axis)
    narrow = diameter * math.tan(math.radians(22.5))
    out: list[Element] = []
    for k in range(4):
        frm = np.zeros(3)
        to = np.zeros(3)
        frm[d] = centre[d] - thickness / 2.0 + k * 0.005
        to[d] = frm[d] + thickness
        frm[p], to[p] = centre[p] - diameter / 2.0, centre[p] + diameter / 2.0
        frm[q], to[q] = centre[q] - narrow / 2.0, centre[q] + narrow / 2.0
        rot = [0.0, 0.0, 0.0]
        rot[d] = 45.0 * k
        el = g.cube(f"{name}{k}", frm, to, tex, rotation=tuple(rot), origin=centre) if parent is None else \
            g.cube_abs_child(parent, f"{name}{k}", frm, to, tex, rotation=tuple(rot), origin_abs=centre)
        out.append(el)
    return out


def cover(g: Group, name, centre, axis: str, diameter, thickness, tex, parent: Element | None = None) -> list[Element]:
    """An oct slab: one full-width slab, two end strips, and 4 deep corner chamfer plates through
    `rotated_plate` closing the corners, after the owner's crown/cover idiom."""
    centre = np.asarray(centre, float)
    d = _idx(axis)
    p, q = _plane_axes(axis)
    narrow = diameter * math.tan(math.radians(22.5))
    lo_ax, hi_ax = centre[d] - thickness / 2.0, centre[d] + thickness / 2.0
    out: list[Element] = []

    def box(p_span, q_span):
        frm = np.zeros(3)
        to = np.zeros(3)
        frm[d], to[d] = lo_ax, hi_ax
        frm[p], to[p] = p_span
        frm[q], to[q] = q_span
        return frm, to

    slab = box((centre[p] - diameter / 2.0, centre[p] + diameter / 2.0), (centre[q] - narrow / 2.0, centre[q] + narrow / 2.0))
    el = g.cube(f"{name}Main", *slab, tex) if parent is None else g.cube_abs_child(parent, f"{name}Main", *slab, tex)
    out.append(el)

    strips = {
        "Lo": box((centre[p] - narrow / 2.0, centre[p] + narrow / 2.0), (centre[q] - diameter / 2.0, centre[q] - narrow / 2.0)),
        "Hi": box((centre[p] - narrow / 2.0, centre[p] + narrow / 2.0), (centre[q] + narrow / 2.0, centre[q] + diameter / 2.0)),
    }
    for tag, (frm, to) in strips.items():
        el = g.cube(f"{name}{tag}", frm, to, tex) if parent is None else g.cube_abs_child(parent, f"{name}{tag}", frm, to, tex)
        out.append(el)

    half_n, half_d = narrow / 2.0, diameter / 2.0
    leg = half_d - half_n
    corners = {
        "PHiQLo": ((centre[p] + half_n, centre[q] - half_d), (centre[p] + half_d, centre[q] - half_n)),
        "PHiQHi": ((centre[p] + half_n, centre[q] + half_d), (centre[p] + half_d, centre[q] + half_n)),
        "PLoQLo": ((centre[p] - half_n, centre[q] - half_d), (centre[p] - half_d, centre[q] - half_n)),
        "PLoQHi": ((centre[p] - half_n, centre[q] + half_d), (centre[p] - half_d, centre[q] + half_n)),
    }
    # each chamfer runs from a strip's outer end corner to the slab's outer end corner, its depth
    # covering the corner triangle and biting 1 unit into the body; inset 0.01 on the axis so the
    # overlapped faces are not flush with the slab's
    for k, (tag, (a2, b2)) in enumerate(corners.items()):
        inset = 0.01 * (k + 1)   # staggered so the four plates never share a plane where they overlap
        A = np.zeros(3)
        A[p], A[q], A[d] = a2[0], a2[1], lo_ax + inset
        B = np.zeros(3)
        B[p], B[q], B[d] = b2[0], b2[1], lo_ax + inset
        seg = B - A
        seg_len = float(np.linalg.norm(seg))
        along = seg / seg_len
        axis_pt = np.zeros(3)
        axis_pt[p], axis_pt[q], axis_pt[d] = centre[p], centre[q], lo_ax + inset
        mid = (A + B) / 2.0
        inward_dir = axis_pt - mid
        inward_dir[d] = 0.0
        inward = inward_dir / np.linalg.norm(inward_dir)
        depth = leg / math.sqrt(2.0) + 1.0
        el = rotated_plate(g, f"{name}{tag}", A, along, inward, seg_len, depth, lo_ax + inset, hi_ax - inset,
                            axis_letter(axis), tex, parent=parent)
        out.append(el)
    return out


def collar(g: Group, name, centre, axis: str, outer, bore, length, tex, parent: Element | None = None) -> list[Element]:
    """A square ring of 4 bars around a pipe: `outer` size, `bore` opening, `length` along the axis."""
    centre = np.asarray(centre, float)
    start = centre - axis_vector(axis_letter(axis)) * (length / 2.0)
    wall = (outer - bore) / 2.0
    return _pipes.tube(g, name, start, axis_letter(axis), length, tex, outer=outer, wall=wall, parent=parent)
