"""Twin-disc crank webs with the pin between them, after the megablock engine's CrankShaft group."""
from __future__ import annotations

import numpy as np

from .core import Group
from .rings import disc
from .pipes import AXES, _plane_axes, axis_letter
from ..shape import Element


def _idx(axis: str) -> int:
    return AXES.index(axis_letter(axis))


def crank(g: Group, name, axis_point, axis: str, radius, web_thickness, web_gap, pin_dia, tex,
          parent: Element | None = None) -> dict:
    """Two disc webs (diameter `2*radius + pin_dia + 1`) at `axis_point`'s axis position and again
    `web_thickness + web_gap` further on, with a pin spanning the gap between them at `radius` in
    the +perpendicular direction. Shaft stubs beyond the webs are the caller's business."""
    axis_point = np.asarray(axis_point, float)
    d = _idx(axis)
    p, q = _plane_axes(axis)
    a = axis_point[d]
    disc_dia = 2.0 * radius + pin_dia + 1.0

    web1_lo, web1_hi = a, a + web_thickness
    web2_lo, web2_hi = a + web_thickness + web_gap, a + web_thickness + web_gap + web_thickness

    def centre_at(mid):
        c = axis_point.copy()
        c[d] = mid
        return c

    elements: list[Element] = []
    elements += disc(g, f"{name}Web1", centre_at((web1_lo + web1_hi) / 2.0), axis, disc_dia, web_thickness, tex, parent=parent)
    elements += disc(g, f"{name}Web2", centre_at((web2_lo + web2_hi) / 2.0), axis, disc_dia, web_thickness, tex, parent=parent)

    pin = axis_point.copy()
    pin[q] = axis_point[q] + radius
    pin_lo, pin_hi = web1_hi, web2_lo
    frm = pin.copy()
    to = pin.copy()
    frm[d], to[d] = pin_lo, pin_hi
    frm[p], to[p] = pin[p] - pin_dia / 2.0, pin[p] + pin_dia / 2.0
    frm[q], to[q] = pin[q] - pin_dia / 2.0, pin[q] + pin_dia / 2.0
    pin_el = g.cube(f"{name}Pin", frm, to, tex) if parent is None else g.cube_abs_child(parent, f"{name}Pin", frm, to, tex)
    elements.append(pin_el)

    return {
        "pin": pin,
        "rod_range": (pin_lo, pin_hi),
        "elements": elements,
    }
