"""A rack for a spur_wheel pinion: teeth on a cast bar, at the pinion's pitch and tooth.

The teeth are boxes standing on the bar along one axis, at a circular pitch in voxels of bar a tooth; their width,
addendum and dedendum are spur_wheel's at that pitch, so a rack and a pinion drawn at one pitch mesh when the pinion's
pitch circle touches the rack's pitch line (`pitch_line`) and the rack moves `rack_travel` for the pinion's turn.
"""
from __future__ import annotations

import math

from .gears import PITCH, SPUR_TOOTH, TOOTH_EMBED, _boxer, _child
from .pipes import AXES, axis_letter


def pitch_line(pinion_coord: float, teeth: int, pitch: float | None = None, side: int = -1) -> float:
    """The coordinate, in voxels along the rack's tooth axis, of the pitch line of a rack that meshes with a
    `spur_wheel` pinion of `teeth` teeth at `pitch`: the pinion's pitch radius, teeth * pitch / (2 pi), from the
    pinion's axis at `pinion_coord` on that axis. `side` is -1 for a rack on the pinion's minus side and 1 for its plus
    side; pitch None is PITCH. Raises ValueError on teeth under 1, a pitch of 0 or less, or a side other than -1, 1."""
    pitch = PITCH if pitch is None else float(pitch)
    if teeth < 1 or pitch <= 0.0:
        raise ValueError("pitch_line: teeth must be 1 or more and pitch over 0")
    if side not in (-1, 1):
        raise ValueError("pitch_line: side must be -1 or 1, got %r" % (side,))
    return float(pinion_coord) + side * teeth * pitch / (2.0 * math.pi)


def rack_travel(teeth: int, degrees: float, pitch: float | None = None) -> float:
    """Voxels the bar of a meshing rack moves along its length for a pinion of `teeth` teeth at `pitch` turned
    `degrees`: the pinion's pitch radius times the angle in radians. The sign is the pinion's turn, positive degrees
    moving the rack's contact point the way the pinion's surface there moves; the caller orients it. pitch None
    is PITCH."""
    pitch = PITCH if pitch is None else float(pitch)
    return teeth * pitch / (2.0 * math.pi) * math.radians(degrees)


def rack(into: list, *, teeth: int, pitch: float | None = None, phase: float = 0.0, tooth_w: float | None = None,
         addendum: float | None = None, dedendum: float | None = None, axis: str = "x", toward: str = "+y",
         origin=(0.0, 0.0, 0.0), length: float | None = None, bar_thick: float = 1.0, tooth_z=(0.6, 3.4),
         bar_z=(0.5, 3.5), name: str = "", tex: str = "cast-iron1", place=None) -> list[dict]:
    """Appends a rack to `into`: a bar of cast iron with `teeth` teeth standing on it, one group `Rack` whose
    children are the bar and the teeth.

    The rack's frame is the frame `into` belongs to (a shape's elements list, or an element's children, relative to
    that element's from). The group stands at `origin`; the bar runs along `axis` from there, its teeth stand toward
    `toward`, and the third axis carries the bar's width. The pitch line is the plane through `origin` normal to the
    tooth axis; tooth k's centre stands phase + (k + 0.5) pitch along the bar. Each tooth is one box from TOOTH_EMBED
    inside the bar's face, dedendum behind the pitch line, to addendum beyond it, so a rack at spur_wheel's pitch
    meshes with a spur_wheel of any tooth count whose pitch circle touches the pitch line (see `pitch_line`). Every
    length is in voxels.

    into: the list the rack's group (`Rack`, prefixed by `name`) is appended to.
    teeth: the tooth count, 1 or more.
    pitch: the distance between tooth centres along the bar, over 0; None is gears.PITCH.
    phase: the teeth's slide along the bar, any value that keeps every tooth over the bar.
    tooth_w, addendum, dedendum: a tooth's width along the bar, its tip's stand beyond the pitch line and the bar
        face's stand behind it, each over 0; None is gears.SPUR_TOOTH's, scaled by pitch / PITCH. tooth_w under pitch.
    axis: 'x', 'y' or 'z', the bar's length axis.
    toward: the way the teeth stand: an axis letter other than `axis`, signed '+' (default) or '-', such as '-x'.
    origin: (x, y, z) of the bar's start on the pitch line, along each axis of `into`'s frame.
    length: the bar's length along `axis`; None is teeth * pitch. Every tooth must stand over the bar.
    bar_thick: the bar's thickness behind its face, over TOOTH_EMBED.
    tooth_z, bar_z: the teeth's and the bar's (back, front) along the third axis, from `origin`; the teeth inside
        the bar, each back < front.
    name: prefixed to every element name, so two racks can share a shape.
    tex: every face's texture key.
    place: called as place(face_dict, u, v) for every face created, u x v its rect (a `UvMap.place`); None leaves the
        faces without uv.

    Returns the one appended element, the `Rack` group.
    Raises ValueError on a tooth count under 1, a pitch, tooth size or bar thickness outside the ranges above, a tooth
    as wide as the pitch, spans not inside one another, a bar the teeth overhang, `toward` along `axis`, or an unknown
    axis letter.
    """
    long_i = AXES.index(axis_letter(axis))
    tooth_i = AXES.index(axis_letter(toward))
    if long_i == tooth_i:
        raise ValueError("rack: toward %r stands along the bar's axis %r" % (toward, axis))
    sign = -1.0 if toward.startswith("-") else 1.0
    wide_i = 3 - long_i - tooth_i
    if teeth < 1:
        raise ValueError("rack: teeth must be 1 or more, got %d" % teeth)
    pitch = PITCH if pitch is None else float(pitch)
    if pitch <= 0.0:
        raise ValueError("rack: pitch must be over 0, got %g" % pitch)
    scale = pitch / PITCH
    tooth_w, addendum, dedendum = (SPUR_TOOTH[k] * scale if v is None else float(v) for k, v in
                                   (("tooth_w", tooth_w), ("addendum", addendum), ("dedendum", dedendum)))
    if min(tooth_w, addendum, dedendum) <= 0.0:
        raise ValueError("rack: tooth_w, addendum and dedendum must be over 0")
    if tooth_w >= pitch:
        raise ValueError("rack: teeth %.3f wide touch at their feet, pitch %.3f" % (tooth_w, pitch))
    if bar_thick <= TOOTH_EMBED:
        raise ValueError("rack: bar_thick must be over %g" % TOOTH_EMBED)
    if tooth_z[1] <= tooth_z[0] or bar_z[1] <= bar_z[0]:
        raise ValueError("rack: tooth_z and bar_z need back < front")
    if tooth_z[0] < bar_z[0] or tooth_z[1] > bar_z[1]:
        raise ValueError("rack: tooth_z %s stands outside bar_z %s" % (tuple(tooth_z), tuple(bar_z)))
    length = teeth * pitch if length is None else float(length)
    if phase + 0.5 * pitch - 0.5 * tooth_w < 0.0 or phase + (teeth - 0.5) * pitch + 0.5 * tooth_w > length:
        raise ValueError("rack: the teeth overhang the bar's length %g" % length)

    def at(l, t, w):
        """Local (along the bar, toward the teeth, across the bar) to the frame's x, y, z."""
        v = [0.0] * 3
        v[long_i], v[tooth_i], v[wide_i] = l, sign * t, w
        return v

    def span(l0, l1, t0, t1, w0, w1):
        a, b = at(l0, t0, w0), at(l1, t1, w1)
        return [min(p, q) for p, q in zip(a, b)], [max(p, q) for p, q in zip(a, b)]

    box = _boxer(name, tex, place)
    grp = box("Rack", [float(c) for c in origin], [float(c) for c in origin])
    _child(grp, box("Bar", *span(0.0, length, -dedendum - bar_thick, -dedendum, bar_z[0], bar_z[1])))
    teeth_g = _child(grp, box("Teeth", [0.0] * 3, [0.0] * 3))
    for k in range(teeth):
        c = phase + (k + 0.5) * pitch
        _child(teeth_g, box("Tooth%02d" % (k + 1), *span(c - tooth_w / 2.0, c + tooth_w / 2.0,
                                                          -dedendum - TOOTH_EMBED, addendum, tooth_z[0], tooth_z[1])))
    into.append(grp)
    return [grp]
