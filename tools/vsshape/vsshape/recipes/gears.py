"""Gears imported from the owner's item-shaped-gearpinion (12 teeth) and item-shaped-gearspur (24), and the mitre
wheel, the bevel wheel and the spur wheel drawn from their numbers.

The vendored shapes are placed through `templates.import_template` with a cyclic axis permutation, so
the hub cross, spokes, eight rims and the teeth riding on them are exactly the owner's, turned to the
requested axis; the result is checked tooth by tooth against its rim. `bevel_wheel`, `mitre_wheel` and
`spur_wheel` work on raw element dicts, as a propose script holds them.
"""
from __future__ import annotations

import math
from collections import OrderedDict as OD

import numpy as np

from .core import Group, _face_dict
from .pipes import axis_letter
from .templates import CYCLIC, import_template, load_template
from .. import geom
from ..shape import Element, Shape

TEMPLATES = {12: "gearpinion", 24: "gearspur"}
_MIN_GAP = 0.0015   # the z-fight lint's coplanarity tolerance, with margin
_CANON_AXIS = (8.0, 8.0)


def gear(g: Group, name, centre, axis: str, teeth: int, tex, scale: float = 1.0,
         parent: Element | None = None, phase: float = 0.0) -> tuple[list[Element], list[str]]:
    """The owner's gear, centred on `centre` with its axis along `axis`, scaled by `scale`, every face
    textured `tex`, turned by `phase` degrees about its axis (tooth 1 points along the plane's first
    axis at phase 0: +y for an x or z gear). Returns the leaf elements and the single root name to
    keyframe (children ride along)."""
    if teeth not in TEMPLATES:
        raise ValueError(f"gear: teeth must be one of {sorted(TEMPLATES)}, got {teeth}")
    tpl = load_template(TEMPLATES[teeth])
    root = tpl["elements"][0]
    z_mid = (float(root["from"][2]) + float(root["to"][2])) / 2.0
    centre = np.asarray(centre, float)
    el = import_template(g, name, TEMPLATES[teeth], (_CANON_AXIS[0], _CANON_AXIS[1], z_mid), centre,
                         CYCLIC[axis_letter(axis)], scale=scale, tex_map={"cast-iron1": tex},
                         root_origin=centre, parent=parent)
    if phase:
        el.raw["rotationX"], el.raw["rotationY"], el.raw["rotationZ"] = 0.0, 0.0, 0.0
        el.raw["rotation" + axis_letter(axis).upper()] = float(phase)
        el.rot = np.array([el.raw["rotationX"], el.raw["rotationY"], el.raw["rotationZ"]])
    leaves = [e for e in _walk(el) if e.is_leaf()]
    # rims and teeth of the owner's gear share their side planes. Each part is inset along the axis by
    # the smallest amount that keeps both of its end faces at least MIN_GAP from every face already
    # placed; children are stored relative to their parent's `from`, so the stored numbers also undo the
    # parent's inset.
    d = "xyz".index(axis_letter(axis))
    own = Shape({"elements": [el.raw]})
    mats = geom.world_matrices(own)
    own_path = {id(o.raw): o.path for o in own.walk()}
    abs_from = {e.path: float(geom.corners(mats[own_path[id(e.raw)]], e.size)[:, d].min()) for e in _walk(el)}
    abs_to = {e.path: float(geom.corners(mats[own_path[id(e.raw)]], e.size)[:, d].max()) for e in _walk(el)}
    placed: list[float] = []
    insets: dict[str, float] = {}
    for e in _walk(el):
        inset = 0.002
        while any(abs(abs_from[e.path] + inset - f) < _MIN_GAP or abs(abs_to[e.path] - inset - f) < _MIN_GAP for f in placed):
            inset += 0.002
        insets[e.path] = inset
        placed += [abs_from[e.path] + inset, abs_to[e.path] - inset]
    for e in _walk(el):
        if not e.is_leaf():
            continue
        i_c = insets[e.path]
        i_p = insets.get(e.parent.path, 0.0) if e.parent is not None else 0.0
        e.raw["from"][d] = float(e.raw["from"][d] + i_c - i_p)
        e.raw["to"][d] = float(e.raw["to"][d] - i_c - i_p)
        e.frm[d] += i_c - i_p
        e.to[d] -= i_c + i_p
        e.raw["faces"] = _face_dict(e.to - e.frm, tex, None)
        e.faces = dict(e.raw["faces"])
    _check_teeth(el)
    return leaves, [el.name]


TIP_RADIUS = {12: 4.0, 24: 8.0}     # the owner's tooth tips at scale 1


def mesh_distance(teeth_a: int, teeth_b: int, scale: float = 1.0, tip_overlap: float = 0.6) -> float:
    """Centre distance for a meshing pair: the tips overlap by `tip_overlap` (at scale 1). The owner's
    teeth are drawn wider than half a pitch, so pitch circles touching would jam; at 0.6 to 0.8 of
    overlap exactly one phase clears."""
    return (TIP_RADIUS[teeth_a] + TIP_RADIUS[teeth_b] - tip_overlap) * scale


def mesh_phase(centre_a, teeth_a: int, phase_a: float, centre_b, teeth_b: int, axis: str,
               scale: float = 1.0, step: float = 0.25) -> float:
    """Phase (degrees about `axis`) for gear B so that no tooth of B intersects a tooth of A, found by
    building the pair and scanning one pitch of B in `step` increments; returns the centre of the widest
    collision-free run. Raises when no phase clears (the centre distance is too short: see mesh_distance)."""
    from .core import Builder
    pitch_b = 360.0 / teeth_b
    phases = np.arange(0.0, pitch_b, step)
    free = []
    for ph in phases:
        b = Builder({"t": "x"})
        g = b.group("G")
        gear(g, "A", centre_a, axis, teeth_a, "t", scale=scale, phase=phase_a)
        gear(g, "B", centre_b, axis, teeth_b, "t", scale=scale, phase=float(ph))
        free.append(not teeth_collisions(b.to_shape(), "G/A", "G/B"))
    if not any(free):
        raise ValueError("gears collide at every phase: increase the centre distance (mesh_distance)")
    # widest run of clear phases, treating the scan as circular
    n = len(free)
    best_len, best_start = 0, 0
    for start in range(n):
        if not free[start] or free[start - 1]:
            continue
        length = 0
        while length < n and free[(start + length) % n]:
            length += 1
        if length > best_len:
            best_len, best_start = length, start
    if best_len == n:
        return 0.0
    mid = (best_start + (best_len - 1) / 2.0) % n
    return float(phases[int(mid)] + (mid - int(mid)) * step)


def teeth_collisions(shape: Shape, prefix_a: str, prefix_b: str, samples: int = 3) -> list[tuple[str, str]]:
    """Pairs of teeth (one from each gear) whose volumes intersect: sampled points inside each tooth of A
    tested against every tooth of B in B's exact rotated frame."""
    mats = geom.world_matrices(shape)
    teeth_a = [e for e in shape.leaves() if e.path.startswith(prefix_a) and "Tooth" in e.name]
    teeth_b = [e for e in shape.leaves() if e.path.startswith(prefix_b) and "Tooth" in e.name]
    grid = np.linspace(0.1, 0.9, samples)
    inv_b = [(tb, np.linalg.inv(mats[tb.path])) for tb in teeth_b]
    hits = []
    for ta in teeth_a:
        pts = np.array([[ta.size[0] * u, ta.size[1] * v, ta.size[2] * w, 1.0] for u in grid for v in grid for w in grid])
        world = (mats[ta.path] @ pts.T).T
        for tb, inv in inv_b:
            local = (inv @ world.T).T[:, :3]
            inside = np.all(local >= -1e-9, axis=1) & np.all(local <= tb.size + 1e-9, axis=1)
            if inside.any():
                hits.append((ta.path, tb.path))
                break
    return hits


def _walk(el: Element):
    stack = [el]
    while stack:
        cur = stack.pop()
        yield cur
        stack.extend(cur.children)


def _check_teeth(root: Element) -> None:
    """Every tooth must touch the rim it is a child of."""
    top = root
    while top.parent is not None:
        top = top.parent
    shape = Shape({"elements": [top.raw]})
    boxes = geom.element_boxes(shape)
    for el in shape.leaves():
        if "Tooth" in el.name and el.parent is not None and el.parent.is_leaf():
            if not geom.touching(boxes[el.path], boxes[el.parent.path]):
                raise AssertionError(f"gear tooth {el.path} does not touch its rim")


RIM_SIDES = 16      # the rim plates on a bevel wheel's root cone
TOOTH_SINK = 0.05   # voxels a bevel tooth stands in its rim plates
SPOKE_SINK = 0.02  # voxels a bevel arm's band stands in its rim plate, and under the root cone at its front
TOOTH_SHARE = 0.45  # a bevel tooth's default width, of the pitch at its half's small end (Fairbairn II p. 33)
_FACES = ("north", "east", "south", "west", "up", "down")


def _r4(v) -> list[float]:
    return [round(float(x), 4) for x in v]


def _plate_off(deg: float) -> float:
    """Radians from an arm turned `deg` about the axis to the middle of its nearest rim plate."""
    step = 360.0 / RIM_SIDES
    return math.radians(abs((deg + step / 2.0) % step - step / 2.0))


def _spoke_end(deg: float, w: float, zl: float, root_c: float, root_thick: float, t: float) -> float:
    """The outer radius at which a band `w` wide of an arm turned `deg` has every corner of its end at its back `zl`
    SPOKE_SINK inside its nearest rim plate's inner face, the plane n.p + t z = root_c - root_thick."""
    off = _plate_off(deg)
    return (root_c - root_thick + SPOKE_SINK - t * zl + w / 2.0 * math.sin(off)) / math.cos(off)


def _spoke_bands(arms: int, arm_w: float, arm_z, root_c: float, root_thick: float, t: float) -> list:
    """(start past arm_in, back, front, width) of each band of the fewest whose ends reach the rim plates' inner face
    (`_spoke_end`) and keep every front corner SPOKE_SINK under the root cone r + t z = root_c, on every arm."""
    z0, z1 = float(arm_z[0]), float(arm_z[1])
    for n in range(1, 9):
        dz = (z1 - z0) / n
        bands = [(0.01 * i, z0 + i * dz - (0.05 if i else 0.0), z0 + (i + 1) * dz, arm_w - 0.02 * i) for i in range(n)]
        if all(_spoke_end(360.0 * k / arms, w, zl, root_c, root_thick, t) * math.cos(_plate_off(360.0 * k / arms))
               + w / 2.0 * math.sin(_plate_off(360.0 * k / arms)) + t * zh <= root_c - SPOKE_SINK
               for k in range(arms) for _, zl, zh, w in bands):
            return bands
    raise ValueError("bevel_wheel: no banding of the arms reaches the rim plates %.3f thick" % root_thick)


def _boxer(name: str, tex: str, place):
    """box(nm, frm, to, origin=None, rot=None): an element named `name` + nm, every face textured `tex` and given its
    uv by `place` (None leaves the faces without uv); origin None is its from, rot maps an axis letter to degrees."""
    from .uvmap import rect

    def box(nm, frm, to, origin=None, rot=None):
        size = [b - a for a, b in zip(frm, to)]
        el = OD([("name", name + nm), ("from", _r4(frm)), ("to", _r4(to)), ("rotationOrigin", _r4(origin or frm))])
        for k, deg in (rot or {}).items():
            el["rotation" + k] = float(deg)
        faces = OD()
        for f in _FACES:
            faces[f] = OD([("texture", "#" + tex)])
            if place is not None:
                place(faces[f], *rect(f, size))
        el["faces"] = faces
        return el
    return box


def _child(parent: dict, el: dict) -> dict:
    parent.setdefault("children", []).append(el)
    return el


def _cross_hub(box, ax: float, ay: float, h: float, s: float, e: float, z0: float, z1: float):
    """(Hub1, rel): the hub cross's first box, 2h along x by 2s along y over z0..z1, with Hub2, the same turned, as its
    child; with an eye (e, half its flats, over 0) Hub1 is the west wall and Hub2 the south wall only. rel maps a world
    point to Hub1's frame, where its children are placed."""
    base = [ax - h, ay - s, z0]

    def rel(p):
        return [p[i] - base[i] for i in range(3)]

    if e > 0.0:
        hub1 = box("Hub1", base, [ax - e, ay + s, z1], origin=[ax, ay, z0])
        _child(hub1, box("Hub2", rel([ax - s, ay - h, z0 + 0.01]), rel([ax + s, ay - e, z1 + 0.01])))
    else:
        hub1 = box("Hub1", base, [ax + h, ay + s, z1], origin=[ax, ay, z0])
        _child(hub1, box("Hub2", rel([ax - s, ay - h, z0 + 0.01]), rel([ax + s, ay + h, z1 + 0.01])))
    return hub1, rel


def _bore_eye(box, hub1: dict, rel, ax: float, ay: float, h: float, s: float, e: float, z0: float, z1: float) -> None:
    """Appends to `_cross_hub`'s Hub1 the east and north walls and the four chamfer boxes that close the eye, e its
    half-flats, to a regular octagon; nothing when e is 0."""
    if e <= 0.0:
        return
    _child(hub1, box("Hub3", rel([ax + e, ay - s, z0]), rel([ax + h, ay + s, z1])))
    _child(hub1, box("Hub4", rel([ax - s, ay + e, z0 + 0.01]), rel([ax + s, ay + h, z1 + 0.01])))
    # four boxes turned 45 deg about the axis close the square between the walls to a regular octagon
    s2 = math.sqrt(2.0)
    near = e * s2 - e
    length = (e - near) * s2
    depth = (2.0 * e - e * s2) / s2
    for n, (sx, sy) in enumerate(((1, 1), (-1, 1), (-1, -1), (1, -1))):
        p = [ax + sx * e, ay + sy * near]
        theta = math.degrees(math.atan2(sy, -sx))
        outward = -math.sin(math.radians(theta)) * sx + math.cos(math.radians(theta)) * sy > 0
        f = [p[0], p[1] if outward else p[1] - depth, z0 + 0.02]
        to = [p[0] + length, p[1] + depth if outward else p[1], z1 + 0.02]
        _child(hub1, box("Eye%d" % (n + 1), rel(f), rel(to), origin=rel([p[0], p[1], z0]),
                         rot={"Z": round(theta, 4)}))


def bevel_wheel(into: list, *, teeth: int, mate_teeth: int, pitch_r: float, face: float, apex: float, hub, eye: float,
                phase: float, addendum: float, dedendum: float, hub_z=(0.0, 4.0), tooth_w=None, arms: int = 6,
                arm_w: float = 1.6, arm_z=(0.5, 2.0), arm_in: float | None = None, arm_out: float | None = None,
                root_thick: float = 0.8, root_front: float | None = None, axis=(8.0, 8.0), name: str = "",
                tex: str = "cast-iron1", place=None) -> list[dict]:
    """Appends a bevel wheel to `into`: a hub cross with its eye, `arms` arms, RIM_SIDES rim plates on the root cone
    and `teeth` teeth on the band, for a mate of `mate_teeth` teeth at right angles.

    The wheel's frame is the frame `into` belongs to (a shape's elements list, or an element's children, relative
    to that element's from). Its axis runs along +z through (axis[0], axis[1]); z 0 is the wheel's back plane and
    the teeth face +z. The pitch cone is r = (apex - z) tan(delta), delta = atan(teeth / mate_teeth) its half-angle
    (45 degrees for equal counts), so a wheel set with its apex on a cell centre shares that apex with its mate at
    right angles to it; the caller turns a group round the wheel onto its axis. The root cone, tip cone and rim
    plates are the pitch cone moved radially by the dedendum, the addendum and `root_thick`.
    Every length is in voxels, every angle in degrees.

    into: the list the wheel's top elements (Hub1, Rim, Teeth, each prefixed by `name`) are appended to.
    teeth: the tooth count, 3 or more.
    mate_teeth: the mate's tooth count, over 0; a pair's pinion and wheel of 8 and 32 teeth are drawn with
        (8, 32) and (32, 8).
    pitch_r: the pitch radius at the band's back (large) end; the band's back stands at z apex - pitch_r / tan(delta).
    face: the band's length along the axis, over 0 and under pitch_r / tan(delta); the pitch radius at its front is
        pitch_r - face tan(delta).
    apex: the pitch cone's apex on the axis, above pitch_r / tan(delta).
    hub: (across, wide), the hub cross: one box `across` along x by `wide` along y, one the same turned; wide
        under across.
    eye: the eye's width across its flats, a regular octagon bored through the hub; 0 leaves the hub solid, else
        under `wide`.
    phase: the first tooth's turn about the axis from +y.
    addendum, dedendum: the tips' and the roots' radial stand outside and inside the pitch cone, over 0.
    hub_z: the hub's (back, front) along the axis.
    tooth_w: (large half, small half) tooth widths; each tooth is laid in two halves of face / 2 along the axis,
        tapering toward the apex. None gives each TOOTH_SHARE of the pitch at its half's small end, to 0.05.
    arms: the arms from the hub to the rim plates, 0 for none; arm k turned 360 k / arms.
    solid: draws a pinion that is its rim alone: RIM_SIDES plates, whatever their across, whose inner flats stand at the
        eye's apothem (eye/2), so `rim_thick` is not read; no hub, arms or web. Needs `eye` over 0 and arms 0.
    arm_w, arm_z: an arm's width and its (back, front) along the axis.
    arm_in, arm_out: an arm's inner and outer radius. arm_in None gives 0.5 inside the hub's across. arm_out None
        steps each arm into bands along the axis (`Spoke<k>` the back band, `Spoke<k>b`, `Spoke<k>c`... toward the
        front), as few as let every band end SPOKE_SINK inside the inner face of its nearest rim plate at the band's
        back and stay SPOKE_SINK under the root cone at its front; each band after the first runs 0.05 into the one
        behind it, 0.01 narrower each side and starting 0.01 further out. A number draws each arm as one box to it.
    root_thick: the rim plates' radial thickness under the root cone.
    root_front: where along the axis the rim plates end; None gives 0.2 past the arms' front, or where the root
        cone meets the hub's across with no arms. No rim plates are drawn when it falls behind their back end.
    axis: the axis' (x, y).
    name: prefixed to every element name, so two wheels can share a shape.
    tex: every face's texture key.
    place: called as place(face_dict, u, v) for every face created, u x v its rect (a `UvMap.place`); None leaves
        the faces without uv.

    Returns the three appended top elements (hub, rim group, teeth group).
    Raises ValueError on a count, span or size outside the ranges above, or when no number of bands lets the arms
    reach the rim plates (a rim too thin for the arms' width).
    """
    across, wide = float(hub[0]), float(hub[1])
    h, s, e = across / 2.0, wide / 2.0, eye / 2.0
    if teeth < 3:
        raise ValueError("bevel_wheel: teeth must be 3 or more, got %d" % teeth)
    if mate_teeth <= 0:
        raise ValueError("bevel_wheel: mate_teeth must be over 0, got %d" % mate_teeth)
    t = teeth / mate_teeth
    slant = pitch_r / t
    if not 0.0 < face < slant or apex <= slant or addendum <= 0.0 or dedendum <= 0.0:
        raise ValueError("bevel_wheel: needs 0 < face < pitch_r / tan(delta) < apex and addendum, dedendum over 0")
    if not 0.0 <= e < s < h or hub_z[1] <= hub_z[0]:
        raise ValueError("bevel_wheel: needs eye < wide < across and hub_z (back, front) with back < front")
    ax, ay = float(axis[0]), float(axis[1])
    sec = math.sqrt(1.0 + t * t)  # slant length per unit of axis, and 1 / cos(delta)
    lean = math.degrees(math.atan(1.0 / t))  # a plate's turn about its group's x from the radial
    root_c = t * apex - dedendum
    if tooth_w is None:
        tooth_w = tuple(round(TOOTH_SHARE * 2.0 * math.pi * (pitch_r - t * face * (i + 1) / 2.0) / teeth / 0.05) * 0.05
                        for i in range(2))
    if min(tooth_w) <= 0.0:
        raise ValueError("bevel_wheel: tooth widths %r must be over 0" % (tooth_w,))
    arm_in = h - 0.5 if arm_in is None else arm_in
    bands = [(0.0, float(arm_z[0]), float(arm_z[1]), arm_w)] if arm_out is not None else []
    if arms and arm_out is None:
        bands = _spoke_bands(arms, arm_w, arm_z, root_c, root_thick, t)
    ends = [[arm_out if arm_out is not None else _spoke_end(360.0 * k / arms, w, zl, root_c, root_thick, t)
             for _, zl, _, w in bands] for k in range(arms)]
    if arms and min(min(e) for e in ends) <= arm_in:
        raise ValueError("bevel_wheel: the arms end (%.3f) inside their start (%.3f)" % (min(min(e) for e in ends),
                                                                                        arm_in))

    box = _boxer(name, tex, place)
    z0, z1 = float(hub_z[0]), float(hub_z[1])
    hub1, rel = _cross_hub(box, ax, ay, h, s, e, z0, z1)
    for k in range(arms):
        deg = 360.0 * k / arms
        deg = deg - 360.0 if deg >= 180.0 else deg
        for i, (start, zl, zh, w) in enumerate(bands):
            _child(hub1, box("Spoke%02d%s" % (k + 1, "abcdefgh"[i] if i else ""),
                             rel([ax - w / 2.0, ay + arm_in + start, zl]), rel([ax + w / 2.0, ay + ends[k][i], zh]),
                             origin=rel([ax, ay, arm_z[0]]), rot={"Z": deg} if k else None))
    _bore_eye(box, hub1, rel, ax, ay, h, s, e, z0, z1)
    into.append(hub1)

    # rim plates: each root_thick radially under the root cone r + t z = root_c, its back corners 0.01 in front of
    # the back plane
    d_root = root_thick / sec
    z_back = root_thick * t / (1.0 + t * t) + 0.01
    r_back = root_c - t * z_back
    if root_front is None:
        root_front = arm_z[1] + 0.2 if arms else (root_c - h) / t
    root_w = 2.0 * r_back * math.tan(math.pi / RIM_SIDES)
    root = box("Rim", [ax, ay, z_back], [ax, ay, z_back])
    if root_front > z_back:
        for k in range(RIM_SIDES):
            g = _child(root, box("Rim%02d" % (k + 1), [0.0] * 3, [0.0] * 3, [0.0] * 3,
                                 rot={"Z": round(360.0 * k / RIM_SIDES, 4)} if k else None))
            _child(g, box("Rim%02da" % (k + 1), [-root_w / 2.0, r_back - (root_front - z_back) * sec, -d_root],
                          [root_w / 2.0, r_back, 0.0], [0.0, r_back, 0.0], rot={"X": -lean}))
    into.append(root)

    # teeth: each laid on the tip cone, the pitch cone moved out by the addendum, from the band's back, in a large and
    # a small half, both ends square to the cone; the small half runs 0.05 into the large one, its faces 0.01 inside it
    band_at = apex - slant
    tip_back = pitch_r + addendum
    half = face / 2.0 * sec
    depth = (addendum + dedendum) / sec + TOOTH_SINK
    tg = box("Teeth", [ax, ay, band_at], [ax, ay, band_at])
    for k in range(teeth):
        g = _child(tg, box("Tooth%02d" % (k + 1), [0.0] * 3, [0.0] * 3, [0.0] * 3,
                           rot={"Z": round(phase + 360.0 * k / teeth, 4)}))
        for i, w in enumerate(tooth_w):
            lo, hi = tip_back - half * (i + 1), tip_back - half * i + (0.05 if i else 0.0)
            _child(g, box("Tooth%02d%s" % (k + 1, "ab"[i]), [-w / 2.0, lo, -depth + 0.01 * i], [w / 2.0, hi, -0.01 * i],
                          [0.0, tip_back, 0.0], rot={"X": -lean}))
    into.append(tg)
    return [hub1, root, tg]


def mitre_wheel(into: list, *, teeth: int, **kw) -> list[dict]:
    """Appends a 45-degree bevel wheel to `into`: `bevel_wheel` with `mate_teeth` = `teeth`, every other parameter,
    the return and the exceptions as there."""
    return bevel_wheel(into, teeth=teeth, mate_teeth=teeth, **kw)


# The circular pitch of gear(12) and gear(24) at mesh_distance(12, 24), whose pitch circles, 3.8 and 7.6, split it 1:2.
PITCH = 2.0 * math.pi * 7.6 / 24.0
SPUR_TOOTH = dict(tooth_w=1.0, addendum=0.4, dedendum=1.1)  # gear(24)'s tooth at PITCH: tips 8.0, rim face 6.5
TOOTH_EMBED = 0.1   # voxels a spur tooth's foot stands inside the rim face, along its own radius
ROUND_ACROSS = 6.0  # a round part this many voxels or more across its flats is drawn RIM_SIDES-sided, under it 8
EYE_WALL = 0.5      # the radial thickness of a round hub's octagonal eye lining
WEB_LAP = 0.25      # voxels a spur web runs into the rim plates and into the hub


def spur_distance(teeth_a: int, teeth_b: int, pitch: float = PITCH) -> float:
    """The centre distance, in voxels, of two `spur_wheel`s of `teeth_a` and `teeth_b` teeth drawn at the same
    `pitch` (voxels of pitch circle a tooth): the sum of their pitch radii. spur_distance(12, 24) is
    mesh_distance(12, 24), 11.4."""
    return (teeth_a + teeth_b) * pitch / (2.0 * math.pi)


def _sides(across: float) -> int:
    return RIM_SIDES if across >= ROUND_ACROSS - 1e-9 else 8


def _turn(deg: float) -> float:
    d = round(deg % 360.0, 4)
    return d - 360.0 if d >= 180.0 else d


def _in_plate(x: float, y: float, alpha: float, n: int, lo: float, hi: float, half: float) -> bool:
    """Whether the point (x, y) of an arm's frame, the arm turned `alpha` deg, lies in one of n plates (plate j's
    normal turned 360 j / n) between radii lo and hi along that normal and within `half` of it across."""
    for j in range(n):
        phi = math.radians(360.0 * j / n - alpha)
        radial = y * math.cos(phi) - x * math.sin(phi)
        across = x * math.cos(phi) + y * math.sin(phi)
        if lo <= radial <= hi and abs(across) <= half:
            return True
    return False


def _arm_strips(arms: int, arm_w: float, n: int, rim_out: float, rim_thick: float) -> list:
    """Per arm, its strips as (x0, x1, end): the fewest side-by-side strips across the arm's width (each overlapping
    the next 0.05) whose end corners all lie SPOKE_SINK inside a rim plate, each strip ending where its middle stands
    at the plates' mid-depth along the normal of the plate nearest that middle. Raises ValueError when 8 strips do not
    seat."""
    mid = rim_out - rim_thick / 2.0
    lo, hi = rim_out - rim_thick + SPOKE_SINK, rim_out - SPOKE_SINK
    half = rim_out * math.tan(math.pi / n)
    for nb in range(1, 9):
        edges = [-arm_w / 2.0 + arm_w * i / nb for i in range(nb + 1)]
        spans = [(edges[i] - (0.025 if i else 0.0), edges[i + 1] + (0.025 if i < nb - 1 else 0.0)) for i in range(nb)]
        out, seated = [], True
        for k in range(arms):
            alpha = 360.0 * k / arms
            strips = []
            for x0, x1 in spans:
                at = alpha + math.degrees(math.atan2(-(x0 + x1) / 2.0, mid))
                phi = math.radians(360.0 / n * round(at * n / 360.0) - alpha)
                end = (mid + (x0 + x1) / 2.0 * math.sin(phi)) / math.cos(phi)
                seated &= all(_in_plate(x, end, alpha, n, lo, hi, half) for x in (x0, x1))
                strips.append((x0, x1, end))
            out.append(strips)
        if seated:
            return out
    raise ValueError("spur_wheel: no split of the arms %.3f wide seats in rim plates %.3f thick" % (arm_w, rim_thick))


def spur_wheel(into: list, *, teeth: int, pitch: float | None = None, pitch_r: float | None = None,
               phase: float = 0.0, tooth_w: float | None = None, addendum: float | None = None,
               dedendum: float | None = None, tooth_z=(0.6, 3.4), rim_thick: float = 1.0, rim_z=(0.5, 3.5),
               hub=(6.0, 4.8), hub_z=(0.0, 4.0), eye: float = 0.0, round_hub: bool = True, arms: int = 6,
               arm_w: float = 1.6, arm_z=(1.0, 3.0), arm_in: float | None = None, axis=(8.0, 8.0), name: str = "",
               tex: str = "cast-iron1", place=None, solid: bool = False) -> list[dict]:
    """Appends a spur wheel to `into`: a hub with its eye, `arms` arms or a web, rim plates and `teeth` teeth, by the
    numbers of the owner's 24-tooth spur (gearspur.json) unless told otherwise.

    The wheel's frame is the frame `into` belongs to (a shape's elements list, or an element's children, relative
    to that element's from). Its axis runs along +z through (axis[0], axis[1]); the caller turns a group round the
    wheel onto its axis. The rim is a ring of plates whose outer flats stand pitch_r - dedendum out, RIM_SIDES of them
    when those flats are ROUND_ACROSS or more across, else 8; plate 1's normal is +y. Each tooth is one box from
    TOOTH_EMBED inside the rim face to pitch_r + addendum, along its own radius, so a tooth between two plate centres
    stands deeper in the plates, never short of them. Every length is in voxels, every angle in degrees. At the
    defaults spur_wheel(teeth=24) puts each tooth where gear(24)'s is and meshes with gear(12) at mesh_distance(12, 24);
    two wheels drawn at one `pitch` mesh at spur_distance(teeth_a, teeth_b, pitch).

    into: the list the wheel's top elements (Hub or Hub1, Arms, Rim, Teeth, each prefixed by `name`) are appended to.
    teeth: the tooth count, 3 or more.
    pitch: the circular pitch, over 0; None is PITCH. The pitch radius is teeth * pitch / (2 pi).
    pitch_r: the pitch radius, over 0, given in place of `pitch`; giving both is an error.
    phase: the first tooth's turn about the axis from +y (toward -x); tooth k stands at phase + 360 (k - 1) / teeth.
    tooth_w, addendum, dedendum: a tooth's width across, its tip's stand outside the pitch circle and the rim face's
        stand inside it, each over 0; None is SPUR_TOOTH's, scaled by pitch / PITCH. The teeth must not touch at
        their feet: tooth_w under the chord of one pitch there.
    tooth_z: the teeth's (back, front) along the axis.
    rim_thick: the rim plates' radial thickness, over TOOTH_EMBED; their inner flats stand inside the rim face by it.
    rim_z: the rim plates' (back, front); every other plate's ends stand 0.01 in.
    hub: (across, wide), the hub cross: one box `across` along x by `wide` along y, one the same turned; wide under
        across, across under the rim plates' inner flats. With round_hub only `across` is read: the hub's flats. With
        arms 0 and `across` at or over the rim plates' inner flats no hub is drawn: the web is the hub (see arms).
    hub_z: the hub's (back, front) along the axis.
    eye: the eye's width across its flats, a regular octagon bored through the hub; 0 leaves the hub solid, else
        under `wide` (round_hub: room for an EYE_WALL lining inside `across`; the web as hub: under the rim plates'
        inner flats, room for the web's bore WEB_LAP inside the lining and outside the eye's corners).
    round_hub: False draws the owner's cross; True, the default, draws the hub as a ring of plates `across` across its
        flats
        (RIM_SIDES of them at ROUND_ACROSS or more, else 8): round an octagonal lining EYE_WALL thick (`Eye01`..) at
        most (in its group `Eye`), when it has an eye, round a square `Core` when it has none.
    arms: the arms from the hub to the rim plates, 0 for a web; arm k turned 360 k / arms from +y. Each arm ends
        where its middle stands at the rim plates' mid-depth along its nearest plate's normal; when an arm's end
        corners do not all lie SPOKE_SINK inside a plate, every arm is split across its width into the fewest strips
        that seat each strip so (`Spoke<k>`, `Spoke<k>b`, ...; each 0.05 over the next, its ends 0.01 further in).
        With arms 0 a ring of plates as many as the rim's runs over arm_z from inside the hub to WEB_LAP inside the
        rim plates (`Web01`..). With arms 0 and a hub that does not fit inside the rim (a pinion's solid body) the web
        is the hub: `Hub` holds the eye's octagonal lining (`Eye`, its corners 0.02 inside the rim face at most) or a
        square `Core`, and the web's plates over hub_z from WEB_LAP inside the lining (half the rim's inner flats
        out, with no eye) to WEB_LAP inside the rim plates; no Arms group is drawn.
    arm_w, arm_z: an arm's width and its (back, front) along the axis; the web's (back, front).
    arm_in: an arm's inner radius; None gives 0.5 inside the hub's across.
    axis: the axis' (x, y).
    name: prefixed to every element name, so two wheels can share a shape.
    tex: every face's texture key.
    place: called as place(face_dict, u, v) for every face created, u x v its rect (a `UvMap.place`); None leaves
        the faces without uv.

    Returns the appended top elements: hub, arms group, rim group, teeth group; with the web as hub, hub, rim group
    and teeth group; with `solid`, rim group and teeth group.
    Raises ValueError on a count, span or size outside the ranges above, on both `pitch` and `pitch_r`, on a hub
    with arms that does not fit inside the rim, on a round hub with no room for its eye's lining, on a web whose bore
    cuts the eye, and when no split of the arms seats them in the rim plates (a rim too thin for the arms' width).
    """
    if teeth < 3:
        raise ValueError("spur_wheel: teeth must be 3 or more, got %d" % teeth)
    if pitch is not None and pitch_r is not None:
        raise ValueError("spur_wheel: give pitch or pitch_r, not both")
    pitch = PITCH if pitch is None else float(pitch)
    pitch_r = teeth * pitch / (2.0 * math.pi) if pitch_r is None else float(pitch_r)
    if pitch <= 0.0 or pitch_r <= 0.0:
        raise ValueError("spur_wheel: pitch and pitch_r must be over 0")
    scale = pitch / PITCH
    tooth_w, addendum, dedendum = (SPUR_TOOTH[k] * scale if v is None else float(v) for k, v in
                                   (("tooth_w", tooth_w), ("addendum", addendum), ("dedendum", dedendum)))
    if min(tooth_w, addendum, dedendum) <= 0.0:
        raise ValueError("spur_wheel: tooth_w, addendum and dedendum must be over 0")
    rim_out = pitch_r - dedendum
    if solid:
        if eye <= 0.0 or arms != 0:
            raise ValueError("spur_wheel: a solid wheel needs an eye over 0 and arms 0")
        rim_thick = rim_out - eye / 2.0
    rim_in = rim_out - rim_thick
    foot = rim_out - TOOTH_EMBED
    if rim_thick <= TOOTH_EMBED or rim_in <= 0.0:
        raise ValueError("spur_wheel: rim_thick must be over %g and inside the rim face %.3f" % (TOOTH_EMBED, rim_out))
    if tooth_w >= 2.0 * foot * math.sin(math.pi / teeth):
        raise ValueError("spur_wheel: teeth %.3f wide touch at their feet" % tooth_w)
    across, wide = float(hub[0]), float(hub[1])
    h, s, e = across / 2.0, wide / 2.0, eye / 2.0
    web_hub = arms == 0 and h >= rim_in and not solid
    if h >= rim_in and not web_hub and not solid:
        raise ValueError("spur_wheel: a hub %.3f across is wider than the rim's inner flats %.3f" % (across,
                                                                                                  2.0 * rim_in))
    if not (solid or 0.0 <= e < s < h or round_hub and 0.0 <= e < h or web_hub and 0.0 <= e < rim_in) \
            or hub_z[1] <= hub_z[0]:
        raise ValueError("spur_wheel: needs eye < wide < across and hub_z back < front")
    if tooth_z[1] <= tooth_z[0] or rim_z[1] <= rim_z[0] or arm_z[1] <= arm_z[0] or arms < 0:
        raise ValueError("spur_wheel: tooth_z, rim_z and arm_z need back < front, arms 0 or more")
    ax, ay = float(axis[0]), float(axis[1])
    n = RIM_SIDES if solid else _sides(2.0 * rim_out)
    arm_in = h - 0.5 if arm_in is None else float(arm_in)
    strips = _arm_strips(arms, arm_w, n, rim_out, rim_thick) if arms else []
    if strips and min(st[2] for arm in strips for st in arm) <= arm_in:
        raise ValueError("spur_wheel: the arms end inside their start (%.3f)" % arm_in)
    box = _boxer(name, tex, place)
    z0, z1 = float(hub_z[0]), float(hub_z[1])

    def ring(group, label, count, r_in, r_out, lo, hi, inset):
        """count plates r_in..r_out out under the zero-size `group` on the axis at lo, plate j's ends inset(j) in."""
        w = r_out * math.tan(math.pi / count)
        for j in range(count):
            turn = _turn(360.0 * j / count)
            _child(group, box("%s%02d" % (label, j + 1), [-w, r_in, inset(j)], [w, r_out, hi - lo - inset(j)],
                              [0.0, 0.0, 0.0], rot={"Z": turn} if turn else None))

    if solid:
        hub1 = None
    elif web_hub:
        hub1 = box("Hub", [ax, ay, z0], [ax, ay, z0])
        if e > 0.0:
            wall = min(EYE_WALL, (rim_out - 0.02) * math.cos(math.pi / 8.0) - e)
            web_in = e + wall - WEB_LAP
            if web_in <= e / math.cos(math.pi / 8.0):
                raise ValueError("spur_wheel: the web's bore %.3f cuts the eye %.3f" % (web_in, eye))
            ring(_child(hub1, box("Eye", [0.0, 0.0, 0.0], [0.0, 0.0, 0.0])), "Eye", 8, e, e + wall, z0, z1,
                 lambda j: 0.02 + 0.01 * (j % 2))
        else:
            web_in = rim_in / 2.0
            c = web_in / math.cos(math.pi / n) + 0.05
            _child(hub1, box("Core", [-c, -c, 0.02], [c, c, z1 - z0 - 0.02]))
        ring(hub1, "Web", n, web_in, rim_in + WEB_LAP, z0, z1, lambda j: 0.01 * (j % 2))
        into.append(hub1)
    elif round_hub:
        hub1 = box("Hub", [ax, ay, z0], [ax, ay, z0])
        hn = _sides(across)
        if e > 0.0:
            # the lining's corners stand 0.02 inside the hub's plates
            off = math.radians(abs((22.5 + 180.0 / hn) % (360.0 / hn) - 180.0 / hn))
            wall = min(EYE_WALL, (h / math.cos(off) - 0.02) * math.cos(math.pi / 8.0) - e)
            if wall < 0.1:
                raise ValueError("spur_wheel: a round hub %.3f across leaves no lining round an eye %.3f" % (across,
                                                                                                         eye))
            ring(_child(hub1, box("Eye", [0.0, 0.0, 0.0], [0.0, 0.0, 0.0])), "Eye", 8, e, e + wall, z0, z1,
                 lambda j: 0.02 + 0.01 * (j % 2))
            r_core = e + wall - 0.05
        else:
            r_core = h / 2.0
            c = r_core / math.cos(math.pi / hn) + 0.05
            _child(hub1, box("Core", [-c, -c, 0.02], [c, c, z1 - z0 - 0.02]))
        ring(hub1, "Hub", hn, r_core, h, z0, z1, lambda j: 0.01 * (j % 2))
        inscribed = h
    else:
        hub1, rel = _cross_hub(box, ax, ay, h, s, e, z0, z1)
        _bore_eye(box, hub1, rel, ax, ay, h, s, e, z0, z1)
        inscribed = min(h, s * math.sqrt(2.0))
    if not web_hub and not solid:
        into.append(hub1)

    az0, az1 = float(arm_z[0]), float(arm_z[1])
    arm_g = box("Arms", [ax, ay, az0], [ax, ay, az0])
    if arms:
        for k, arm in enumerate(strips):
            turn = _turn(360.0 * k / arms)
            for i, (x0, x1, end) in enumerate(arm):
                _child(arm_g, box("Spoke%02d%s" % (k + 1, "abcdefgh"[i] if i else ""), [x0, arm_in, 0.01 * i],
                                  [x1, end, az1 - az0 - 0.01 * i], [0.0, 0.0, 0.0], rot={"Z": turn} if turn else None))
    elif not web_hub and not solid:
        web_in = (inscribed - WEB_LAP) * math.cos(math.pi / n)
        if web_in <= e / math.cos(math.pi / 8.0):
            raise ValueError("spur_wheel: the web's bore %.3f cuts the eye %.3f" % (web_in, eye))
        ring(arm_g, "Web", n, web_in, rim_in + WEB_LAP, az0, az1, lambda j: 0.01 * (j % 2))
    if not web_hub and not solid:
        into.append(arm_g)

    rim = box("Rim", [ax, ay, rim_z[0]], [ax, ay, rim_z[0]])
    ring(rim, "Rim", n, rim_in, rim_out, rim_z[0], rim_z[1], lambda j: 0.01 * (j % 2))
    into.append(rim)

    tg = box("Teeth", [ax, ay, tooth_z[0]], [ax, ay, tooth_z[0]])
    for k in range(teeth):
        turn = _turn(phase + 360.0 * k / teeth)
        _child(tg, box("Tooth%02d" % (k + 1), [-tooth_w / 2.0, foot, 0.0],
                       [tooth_w / 2.0, pitch_r + addendum, tooth_z[1] - tooth_z[0]], [0.0, 0.0, 0.0],
                       rot={"Z": turn} if turn else None))
    into.append(tg)
    return [rim, tg] if solid else [hub1, rim, tg] if web_hub else [hub1, arm_g, rim, tg]
