"""A worm and its worm wheel: a core with a helical thread of turned plates, and a spur_wheel with its teeth set at the
thread's lead angle.

The worm's thread is right-handed. Its pitch radius, where the wheel's pitch circle touches it, is the middle of the
thread's depth (`worm_pitch_r`); the wheel's teeth stand on its pitch circle at the worm's axial pitch, so a worm and
a wheel drawn at one pitch, root and depth mesh at `worm_mesh`'s centre distance and turn at its ratio.
"""
from __future__ import annotations

import math

import numpy as np

from .gears import PITCH, SPUR_TOOTH, TOOTH_EMBED, _boxer, _child, _r4, _sides, spur_wheel
from .pipes import axis_letter

THREAD_SHARE = 0.4   # a thread's default axial thickness, of the axial pitch
PLATE_LAP = 0.05     # voxels a thread plate runs past the arc to its neighbour's centre, each side
ROOT_SEAT = 0.02     # voxels a thread plate's inner corners stand inside the root's inscribed circle

# Rows map the canonical frame (axis +z, radial zero +y) onto each axis; the radial zero is the axis before it in
# x, y, z cyclic order.
_FRAME = {"z": np.eye(3),
          "x": np.array([[0.0, 0.0, 1.0], [1.0, 0.0, 0.0], [0.0, 1.0, 0.0]]),
          "y": np.array([[0.0, 1.0, 0.0], [0.0, 0.0, 1.0], [1.0, 0.0, 0.0]])}


def _rz(deg: float) -> np.ndarray:
    c, s = math.cos(math.radians(deg)), math.sin(math.radians(deg))
    return np.array([[c, -s, 0.0], [s, c, 0.0], [0.0, 0.0, 1.0]])


def _ry(deg: float) -> np.ndarray:
    c, s = math.cos(math.radians(deg)), math.sin(math.radians(deg))
    return np.array([[c, 0.0, s], [0.0, 1.0, 0.0], [-s, 0.0, c]])


def _euler(m: np.ndarray) -> dict:
    """The element rotation {letter: degrees} whose Rx . Ry . Rz (geom.rotate_by_xyz) is the 3x3 rotation `m`; zero
    angles left out, None for no turn."""
    sy = max(-1.0, min(1.0, m[0, 2]))
    ry = math.degrees(math.asin(sy))
    if abs(sy) > 1.0 - 1e-9:
        rx, rz = math.degrees(math.atan2(m[2, 1], m[1, 1])), 0.0
    else:
        rx, rz = math.degrees(math.atan2(-m[1, 2], m[2, 2])), math.degrees(math.atan2(-m[0, 1], m[0, 0]))
    rot = {k: round(v, 4) for k, v in (("X", rx), ("Y", ry), ("Z", rz)) if abs(round(v, 4)) > 0.0}
    return rot or None


def _check_worm(fn: str, pitch: float, starts: int, root_across: float, depth: float) -> None:
    if starts < 1:
        raise ValueError("%s: starts must be 1 or more, got %d" % (fn, starts))
    if pitch <= 0.0:
        raise ValueError("%s: pitch must be over 0, got %g" % (fn, pitch))
    if root_across <= 0.0:
        raise ValueError("%s: root_across must be over 0, got %g" % (fn, root_across))
    if depth <= 0.0:
        raise ValueError("%s: depth must be over 0, got %g" % (fn, depth))


def worm_pitch_r(root_across: float, depth: float) -> float:
    """The pitch radius, in voxels, of a `worm` whose root is `root_across` across its flats and whose thread stands
    `depth` proud of it: the middle of the thread, root_across / 2 + depth / 2. No range is checked."""
    return root_across / 2.0 + depth / 2.0


def worm_mesh(teeth: int, pitch: float, *, root_across: float, depth: float, starts: int = 1,
              degrees: float = 360.0) -> tuple[float, float]:
    """(centre distance, wheel turn) of a `worm` and its `worm_wheel` drawn at one axial `pitch`, root and depth: the
    distance in voxels between the worm's axis and the wheel's, worm_pitch_r + teeth * pitch / (2 pi), and the
    degrees the wheel of `teeth` teeth turns for the worm's `degrees`, degrees * starts / teeth. A worm turned by
    positive degrees about its axis draws its thread back along the axis; the wheel turns the way that carries its
    pitch circle there with it, and the caller orients that turn.

    teeth: the wheel's tooth count, 3 or more.
    pitch: the worm's axial pitch, the distance between neighbouring threads along its axis, over 0.
    root_across, depth: the worm's root across its flats and its thread's stand proud of the root, each over 0.
    starts: the worm's thread starts, 1 or more.
    degrees: the worm's turn, any value.

    Raises ValueError on teeth under 3, starts under 1, or a pitch, root or depth of 0 or less.
    """
    if teeth < 3:
        raise ValueError("worm_mesh: teeth must be 3 or more, got %d" % teeth)
    _check_worm("worm_mesh", pitch, starts, root_across, depth)
    return worm_pitch_r(root_across, depth) + teeth * pitch / (2.0 * math.pi), degrees * starts / teeth


def worm(into: list, *, length: float, pitch: float, starts: int = 1, root_across: float, depth: float,
         thread: float | None = None, plates: int | None = None, phase: float = 0.0, axis: str = "z",
         origin=(0.0, 0.0, 0.0), core: bool = True, name: str = "", tex: str = "cast-iron1",
         place=None) -> list[dict]:
    """Appends a worm to `into`: one zero-size group `Worm` on the axis whose children are its core (`Core`, unless
    `core` is False) and its right-handed thread (`Thread`).

    The worm's frame is the frame `into` belongs to (a shape's elements list, or an element's children, relative to
    that element's from). The group stands at `origin`, the axis point at the core's start, and the worm runs `length`
    along +`axis` from there. The radial zero is the axis before `axis` in x, y, z cyclic order (+y for z, +z for x,
    +x for y), and angles turn about +`axis` by the right-hand rule. Start s's thread crosses the radial at angle a
    at (a - phase) / 360 * starts * pitch + s * pitch along the axis, modulo the lead starts * pitch: so a worm
    drawn at `phase` is the worm at 0 turned `phase` about its axis, and its thread crosses any line along the axis
    once a pitch.

    The core is a solid regular polygon `root_across` across its flats, its flats parallel to the radial zero:
    RIM_SIDES-sided at ROUND_ACROSS or more across, else 8, drawn as half that many bars across the flats, bar k
    turned 360 k / sides and its ends 0.01 k in (`Core01`..). The thread is a run of flat plates, `plates` a turn
    for each start (`Tooth001`.., named so `gears.teeth_collisions` and the meshes check take them as teeth): plate
    i of start s stands at angle phase + 360 i / plates, its middle on the helix, `thread` thick along the axis,
    reaching `depth` proud of the root, its inner corners ROOT_SEAT inside the root's inscribed circle, and tilted
    about its radial line by the lead angle at the pitch radius (`worm_pitch_r`). Each plate is wide enough to
    reach PLATE_LAP past its neighbour's centre line at the crest, so no gap opens along the helix. Only plates whose
    every corner stands inside the core's length are drawn. Every length is in voxels, every angle in degrees.

    into: the list the group (`Worm`, prefixed by `name`) is appended to.
    length: the core's length along the axis, over 0; it must hold one plate.
    pitch: the axial pitch, the distance between neighbouring threads along the axis, over 0; the lead is
        starts * pitch.
    starts: the thread's starts, 1 or more.
    root_across: the root's width across its flats, over 0.
    depth: the thread's stand proud of the root, over 0.
    thread: the thread's thickness along the axis, over 0 and under pitch; None is THREAD_SHARE of the pitch.
    plates: the plates a turn for each start, 3 or more; None is the core's rule for the crest's width across
        (RIM_SIDES at ROUND_ACROSS or more, else 8) times the starts, so a plate steps the same along the axis
        whatever the starts. Too few plates for the root to seat them is an error.
    phase: the worm's turn about its axis.
    axis: 'x', 'y' or 'z', the worm's axis in `into`'s frame.
    origin: (x, y, z) of the axis point at the core's start.
    core: False draws the thread alone, for a worm cut on a shaft the caller draws `root_across` across.
    name: prefixed to every element name, so two worms can share a shape.
    tex: every face's texture key.
    place: called as place(face_dict, u, v) for every face created, u x v its rect (a `UvMap.place`); None leaves the
        faces without uv.

    Returns the one appended element, the `Worm` group.
    Raises ValueError on starts under 1, a pitch, root_across, depth or length of 0 or less, a thread of 0 or less or
    as thick as the pitch, plates under 3, plates too few a turn to seat on the root, a length that holds no plate,
    or an unknown axis letter.
    """
    frame = _FRAME[axis_letter(axis)]
    _check_worm("worm", pitch, starts, root_across, depth)
    if length <= 0.0:
        raise ValueError("worm: length must be over 0, got %g" % length)
    thread = THREAD_SHARE * pitch if thread is None else float(thread)
    if thread <= 0.0:
        raise ValueError("worm: thread must be over 0, got %g" % thread)
    if thread >= pitch:
        raise ValueError("worm: a thread %g thick fills the pitch %g" % (thread, pitch))
    r_root, r_tip = root_across / 2.0, root_across / 2.0 + depth
    plates = _sides(2.0 * r_tip) * starts if plates is None else int(plates)
    if plates < 3:
        raise ValueError("worm: plates must be 3 or more, got %d" % plates)
    lead = starts * pitch
    tilt = math.degrees(math.atan2(lead, 2.0 * math.pi * worm_pitch_r(root_across, depth)))
    steep = math.atan2(lead, 2.0 * math.pi * r_root)
    half = r_tip * math.sin(math.pi / plates) / math.cos(steep) + PLATE_LAP
    if half >= r_root - ROOT_SEAT:
        raise ValueError("worm: %d plates a turn are too few to seat on a root %g across" % (plates, root_across))
    inner = min(r_root - TOOTH_EMBED, math.sqrt((r_root - ROOT_SEAT) ** 2 - half ** 2))
    reach = thread / 2.0 * math.cos(math.radians(tilt)) + half * math.sin(math.radians(tilt)) + 0.01
    if length < 2.0 * reach:
        raise ValueError("worm: length %g holds no plate %g long" % (length, 2.0 * reach))

    box = _boxer(name, tex, place)
    org = [float(c) for c in origin]
    grp = box("Worm", org, org)

    def placed(lo, hi, centre, rot):
        """A canonical box lo..hi turned by the canonical 3x3 `rot` about `centre`, in the group's frame."""
        return (list(frame @ np.asarray(lo, float)), list(frame @ np.asarray(hi, float)),
                list(frame @ np.asarray(centre, float)), _euler(frame @ rot @ frame.T))

    if core:
        sides = _sides(root_across)
        a = r_root * math.tan(math.pi / sides)
        core_g = _child(grp, box("Core", [0.0] * 3, [0.0] * 3))
        for k in range(sides // 2):
            d = 0.01 * k
            lo, hi, centre, rot = placed([-r_root, -a, d], [r_root, a, length - d], [0.0, 0.0, 0.0],
                                         _rz(360.0 * k / sides))
            _child(core_g, box("Core%02d" % (k + 1), lo, hi, centre, rot))

    thread_g = _child(grp, box("Thread", [0.0] * 3, [0.0] * 3))
    n = 0
    for s in range(starts):
        first = math.ceil((reach - s * pitch) * plates / lead - 1e-9)
        last = math.floor((length - reach - s * pitch) * plates / lead + 1e-9)
        for i in range(first, last + 1):
            z = s * pitch + i * lead / plates
            lo, hi, centre, rot = placed([-half, inner, z - thread / 2.0], [half, r_tip, z + thread / 2.0],
                                         [0.0, 0.0, z], _rz(phase + 360.0 * i / plates) @ _ry(tilt))
            n += 1
            _child(thread_g, box("Tooth%03d" % n, lo, hi, centre, rot))
    into.append(grp)
    return [grp]


def worm_wheel(into: list, *, teeth: int, pitch: float, root_across: float, depth: float, starts: int = 1,
               **kw) -> list[dict]:
    """Appends the worm wheel of a `worm` drawn at `pitch`, `root_across`, `depth` and `starts` to `into`: a
    `spur_wheel` of `teeth` teeth at the worm's axial `pitch` on its pitch circle, each tooth tilted about its own
    radial line, through the middle of its face, by the thread's lead angle at the worm's pitch radius
    (`worm_pitch_r`), right-handed as the thread is. The wheel's axis, tooth phase, rim, arms, hub and eye follow
    spur_wheel's conventions; a tilted tooth's corners stand past its tooth_z by half its width times the lead angle's
    sine. The pair meshes at `worm_mesh`'s centre distance with the worm's axis square to the wheel's in the plane of
    the teeth's middle.

    teeth: the tooth count, 3 or more.
    pitch: the worm's axial pitch, over 0; it is the wheel's circular pitch.
    root_across, depth, starts: the worm's, as `worm` takes them: root and depth over 0, starts 1 or more.
    kw: spur_wheel's other keywords (phase, tooth_w, addendum, dedendum, tooth_z, rim_thick, rim_z, hub, hub_z, eye,
        round_hub, arms, arm_w, arm_z, arm_in, axis, name, tex, place), each as there; not pitch_r. The addendum must
        be under half the depth (the tips clear the worm's root) and the dedendum over it (the rim clears the crest).

    Returns spur_wheel's list: hub, arms group, rim group, teeth group (hub, rim and teeth with the web as hub).
    Raises ValueError on starts under 1, a pitch, root or depth of 0 or less, a pitch_r given, an addendum of half
    the depth or more, a dedendum of half the depth or less, and on every input spur_wheel refuses.
    """
    _check_worm("worm_wheel", pitch, starts, root_across, depth)
    if "pitch_r" in kw:
        raise ValueError("worm_wheel: the pitch radius follows from teeth and pitch; pitch_r is not taken")
    scale = pitch / PITCH
    addendum = kw.get("addendum")
    dedendum = kw.get("dedendum")
    addendum = SPUR_TOOTH["addendum"] * scale if addendum is None else float(addendum)
    dedendum = SPUR_TOOTH["dedendum"] * scale if dedendum is None else float(dedendum)
    if addendum >= depth / 2.0:
        raise ValueError("worm_wheel: tips %g proud reach the worm's root, half the depth %g" % (addendum, depth / 2.0))
    if dedendum <= depth / 2.0:
        raise ValueError("worm_wheel: a rim %g in meets the worm's crest, half the depth %g" % (dedendum, depth / 2.0))
    out = spur_wheel(into, teeth=teeth, pitch=pitch, **kw)
    tilt = math.degrees(math.atan2(starts * pitch, 2.0 * math.pi * worm_pitch_r(root_across, depth)))
    phase = float(kw.get("phase", 0.0))
    for k, tooth in enumerate(out[-1]["children"]):
        faces = tooth.pop("faces")
        for letter in "XYZ":
            tooth.pop("rotation" + letter, None)
        tooth["rotationOrigin"] = _r4([0.0, 0.0, (tooth["to"][2] - tooth["from"][2]) / 2.0])
        for letter, deg in (_euler(_rz(phase + 360.0 * k / teeth) @ _ry(-tilt)) or {}).items():
            tooth["rotation" + letter] = deg
        tooth["faces"] = faces
    return out
