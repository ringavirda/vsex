"""Bearing standards: one cast frame plate rising from a base, bored for every shaft that passes through it,
each bore dressed with a brass boss on both faces, a bolted foot below and a cap above.

A standard is built for its shafts rather than assembled from stacked housings: the plate is cut into
horizontal bands between the bores, the side strips of each bore complete the wall, and the bosses are
square rings around the shaft section.
"""
from __future__ import annotations

import numpy as np

from .core import Group
from .frames import bolts, plate
from .pipes import AXES, axis_letter, tube
from ..shape import Element


def standard(g: Group, name, x_range, z_range, base_y: float, shafts, tex_cast, tex_boss, top_clear: float = 2.0,
             boss_out=(1.0, 1.0), boss_wall: float = 1.5, foot: bool = True, cap_out=(0.3, 0.3, 0.3, 0.3),
             bush: bool = True, parent: Element | None = None) -> list[Element]:
    """A standard whose plate spans `x_range` (thickness) and `z_range` (depth) from `base_y` up to
    `top_clear` above the highest shaft. `shafts` is a list of (y, z, section) for shafts along x passing
    through the plate; `boss_out` gives the boss protrusion on the (-x, +x) faces (0 for none) and
    `cap_out` the cap's overhang on (-x, +x, -z, +z). With `bush` each boss bore is filled by a block
    of the shaft section (the owner's practice: an octagonal shaft through a square bore would show its
    corner gaps). Bosses are wrought, the owner's choice; brass is for glands and small bars."""
    x0, x1 = float(x_range[0]), float(x_range[1])
    z0, z1 = float(z_range[0]), float(z_range[1])
    shafts = sorted(shafts, key=lambda s: s[0])
    top_y = max(y + sec / 2.0 for y, _, sec in shafts) + top_clear
    out: list[Element] = []

    def add(nm, frm, to, tex):
        el = plate(g, nm, frm, to, tex, parent=parent)
        out.append(el)
        return el

    # foot: a wider bolted base plate; the bolt heads sit on the margins outside the plate's footprint
    y = base_y
    if foot:
        add(f"{name}Foot", (x0 - 1.0, base_y, z0 - 0.5), (x1 + 1.0, base_y + 1.0, z1 + 0.5), tex_cast)
        out.extend(bolts(g, f"{name}FootBolt", [(x0 - 0.55, base_y + 1.0, z0 + 1.0), (x0 - 0.55, base_y + 1.0, z1 - 1.0),
                                                 (x1 + 0.55, base_y + 1.0, z0 + 1.0), (x1 + 0.55, base_y + 1.0, z1 - 1.0)],
                         1.0, tex_cast, "y", parent=parent))
        y = base_y + 1.0

    # plate as bands between bores, side strips beside each bore
    for k, (sy, sz, sec) in enumerate(shafts):
        half = sec / 2.0 + 0.1
        if sy - half > y + 1e-6:
            add(f"{name}Band{k}", (x0, y, z0), (x1, sy - half, z1), tex_cast)
        add(f"{name}Strip{k}N", (x0, sy - half, z0), (x1, sy + half, sz - half), tex_cast)
        add(f"{name}Strip{k}S", (x0, sy - half, sz + half), (x1, sy + half, z1), tex_cast)
        y = sy + half
    add(f"{name}Band{len(shafts)}", (x0, y, z0), (x1, top_y, z1), tex_cast)
    add(f"{name}Cap", (x0 - cap_out[0], top_y, z0 - cap_out[2]), (x1 + cap_out[1], top_y + 0.8, z1 + cap_out[3]), tex_cast)

    # bosses: square brass rings around each shaft, protruding on both faces
    for k, (sy, sz, sec) in enumerate(shafts):
        # a boss face flush with the plate face would fight it: recess a non-protruding side by 0.03
        bx0 = x0 - float(boss_out[0]) if boss_out[0] else x0 + 0.03
        bx1 = x1 + float(boss_out[1]) if boss_out[1] else x1 - 0.03
        start = np.array([bx0, sy, sz])
        out.extend(tube(g, f"{name}Boss{k}", start, "x", bx1 - bx0, tex_boss, outer=sec + 2 * boss_wall, wall=boss_wall, parent=parent))
        if bush:
            # 0.03 inside the bore on every side, so the bush's faces never share the ring's planes
            add(f"{name}Bush{k}", (bx0 + 0.03, sy - sec / 2.0 + 0.03, sz - sec / 2.0 + 0.03),
                (bx1 - 0.03, sy + sec / 2.0 - 0.03, sz + sec / 2.0 - 0.03), tex_boss)
    return out
