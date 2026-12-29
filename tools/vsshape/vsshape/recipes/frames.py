"""Plain boxes with names that carry their structural role: pedestals, plates, bolt heads.

These are thin wrappers over `Group.cube`/`cube_abs_child`; they exist so a recipe reads as a
list of named parts rather than raw coordinates.
"""
from __future__ import annotations

import numpy as np

from .core import Group
from .pipes import AXES, axis_letter
from ..shape import Element


def pedestal(g: Group, name, frm, to, tex, parent: Element | None = None) -> Element:
    return g.cube(name, frm, to, tex) if parent is None else g.cube_abs_child(parent, name, frm, to, tex)


def plate(g: Group, name, frm, to, tex, parent: Element | None = None) -> Element:
    return g.cube(name, frm, to, tex) if parent is None else g.cube_abs_child(parent, name, frm, to, tex)


def bolts(g: Group, name, points: list, size, tex, axis: str, parent: Element | None = None) -> list[Element]:
    """Bolt heads (`size` x `size` x 0.6) standing outward from the face normal to `axis` at each point."""
    d = AXES.index(axis_letter(axis))
    sign = -1.0 if axis.startswith("-") else 1.0
    out: list[Element] = []
    for i, pt in enumerate(points):
        pt = np.asarray(pt, float)
        frm = pt.copy()
        to = pt.copy()
        for a in range(3):
            if a == d:
                continue
            frm[a] = pt[a] - size / 2.0
            to[a] = pt[a] + size / 2.0
        if sign > 0:
            to[d] = pt[d] + 0.6
        else:
            frm[d] = pt[d] - 0.6
        ename = f"{name}{i}"
        el = g.cube(ename, frm, to, tex) if parent is None else g.cube_abs_child(parent, ename, frm, to, tex)
        out.append(el)
    return out


def saddle(g: Group, name, pipe_centre, axis: str, length: float, base_y: float, tex, width: float = 6.0,
           parent: Element | None = None) -> Element:
    """A cast block under a pipe near the base, from `base_y` up to the pipe's underside, `length` along
    the pipe's axis and `width` across (the owner's support under the pump's suction pipe)."""
    c = np.asarray(pipe_centre, float)
    d = "xyz".index(axis.lstrip("-"))
    across = [i for i in range(3) if i not in (d, 1)][0]
    frm = np.zeros(3)
    to = np.zeros(3)
    frm[d], to[d] = c[d] - length / 2.0, c[d] + length / 2.0
    frm[1], to[1] = base_y, c[1] - 3.0
    frm[across], to[across] = c[across] - width / 2.0, c[across] + width / 2.0
    return plate(g, name, frm, to, tex, parent=parent)
