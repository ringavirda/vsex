"""The mp-block-shaft profile and the bearing housing it passes through."""
from __future__ import annotations

import numpy as np

from .core import Group
from .plates import rotated_plate
from .pipes import AXES, _plane_axes, axis_letter, wall_with_hole
from .frames import pedestal, plate, bolts
from ..shape import Element

_CORE_A = (4.0, 2.0)   # (p, q) extent of the wide core
_CORE_B = (2.0, 4.0)   # crossed core, narrow in p, wide in q
_CORE_OFFSET = 0.03    # axial stagger between the two cores, avoids z-fighting on the shared faces
_CHAMFER = 1.0         # thickness of each of the 4 corner chamfer plates


def _idx(axis: str) -> int:
    return AXES.index(axis_letter(axis))


def shaft(g: Group, name, start, axis: str, length, tex, parent: Element | None = None) -> list[Element]:
    """The mp-block-shaft profile centred on the axis line through `start`, running `length` along the
    axis (negative runs the other way): a 4x2 core crossed with a 2x4 core (offset 0.03 along the axis)
    and 4 chamfer plates connecting their corners. Longer than 16 is built as consecutive segments so
    no cube exceeds the texture limit; segment names carry a `_s<k>` suffix."""
    start = np.asarray(start, float)
    d = _idx(axis)
    if length < 0:
        start = start.copy()
        start[d] += length
        length = -length
    if length <= 16.0 + 1e-9:
        return _shaft_segment(g, name, start, axis, length, tex, parent)
    out: list[Element] = []
    k = 0
    pos = 0.0
    while pos < length - 1e-9:
        seg = min(16.0, length - pos)
        seg_start = start.copy()
        seg_start[d] += pos
        out.extend(_shaft_segment(g, f"{name}_s{k}", seg_start, axis, seg, tex, parent))
        pos += seg
        k += 1
    return out


def _shaft_segment(g: Group, name, start, axis: str, length, tex, parent: Element | None = None) -> list[Element]:
    start = np.asarray(start, float)
    d = _idx(axis)
    p, q = _plane_axes(axis)
    lo_ax, hi_ax = start[d], start[d] + length

    def core_box(w, ax_lo, ax_hi):
        frm = np.zeros(3)
        to = np.zeros(3)
        frm[d], to[d] = ax_lo, ax_hi
        frm[p], to[p] = start[p] - w[0] / 2.0, start[p] + w[0] / 2.0
        frm[q], to[q] = start[q] - w[1] / 2.0, start[q] + w[1] / 2.0
        return frm, to

    out: list[Element] = []
    frm_a, to_a = core_box(_CORE_A, lo_ax, hi_ax)
    out.append(pedestal(g, f"{name}CoreA", frm_a, to_a, tex, parent=parent))
    frm_b, to_b = core_box(_CORE_B, lo_ax + _CORE_OFFSET, hi_ax + _CORE_OFFSET)
    out.append(pedestal(g, f"{name}CoreB", frm_b, to_b, tex, parent=parent))

    for sp in (1.0, -1.0):
        for sq in (1.0, -1.0):
            A = np.zeros(3)
            A[p], A[q], A[d] = start[p] + sp * _CORE_A[0] / 2.0, start[q] + sq * _CORE_A[1] / 2.0, lo_ax
            B = np.zeros(3)
            B[p], B[q], B[d] = start[p] + sp * _CORE_B[0] / 2.0, start[q] + sq * _CORE_B[1] / 2.0, lo_ax
            seg = B - A
            seg_len = float(np.linalg.norm(seg))
            along = seg / seg_len
            axis_pt = np.zeros(3)
            axis_pt[p], axis_pt[q], axis_pt[d] = start[p], start[q], lo_ax
            mid = (A + B) / 2.0
            inward_dir = axis_pt - mid
            inward_dir[d] = 0.0
            inward = inward_dir / np.linalg.norm(inward_dir)
            tag = ("P" if sp > 0 else "M") + ("P" if sq > 0 else "M")
            el = rotated_plate(g, f"{name}Ch{tag}", A, along, inward, seg_len, _CHAMFER, lo_ax + 0.06, hi_ax - 0.06,
                                axis_letter(axis), tex, parent=parent)
            out.append(el)
    return out


def socket(g: Group, name, shaft_centre, axis: str, tex_cast, tex_wrought, scale: float = 1.0,
           parent: Element | None = None) -> list[Element]:
    """The owner's mp-block-shaftsupport placed around a shaft: two pedestal blocks on a bolted base
    plate, a bottom plate, a 6x6 front plate the shaft passes through, two sloping straps and a cap,
    5 units deep along the axis at scale 1 with the base 8 units below the shaft centre. Axis x or z
    (the housing stays upright); the caller adds a plinth for any other height."""
    from .templates import UPRIGHT, import_template
    letter = axis_letter(axis)
    if letter not in UPRIGHT:
        raise ValueError("socket: axis must be x or z")
    el = import_template(g, name, "shaftsupport", (8.0, 8.0, 8.0), shaft_centre, UPRIGHT[letter],
                         scale=scale, tex_map={"cast-iron1": tex_cast, "iron5": tex_wrought}, parent=parent)
    out: list[Element] = []
    stack = [el]
    while stack:
        cur = stack.pop()
        if cur.is_leaf():
            out.append(cur)
        stack.extend(cur.children)
    return out
