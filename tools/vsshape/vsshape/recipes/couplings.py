"""Fairbairn's circular half-lap coupling (Treatise on Mills pt. II p. 81, fig. 213) on a shaft end at a port face.

Works on the raw dict of an editable shape, as a propose script holds it. For a shaft d across flats the shaft runs
out past the face swelled to 1.41 d across flats (twice its area): a full section to END / 4 past the face, then the
lap, the lower half of the section at rest, to 3 END / 4; the lap's other half and the box's last END / 4 are the
inserted axle's. Over it a cast 16-gon box 2.4 d across flats (fig. 213 measured), bored 0.02 inside the lap's
flats, stands from 0.05 past the face to END past it, keyed on top. Inside the cell the swell stands `swell_in` past
the face and a step 1.225 d across stands for fig. 213's shoulder, ending `shoulder_in` from the face. Round parts
are 16-gons of chord plates, plate k turned 22.5k deg about the axis, ends 0.01 (k mod 4) in, so no two overlapping
plates share an end plane. The whole is a child of the shaft and turns with it.

`sides` sets the round parts' plate count (a multiple of 4, 8 or more; plate k turned 360 k / sides deg). With
`straddle` the coupling joins two shafts meeting at the face: the box runs from -END / 2 to END / 2 about it, the
first shaft's swell and lower half-lap and the second's upper half-lap and swell inside it in the same quarters,
and past each box end the swell, then the shoulder, stand where a port coupling's stand past the face.
"""
from __future__ import annotations

import math
from collections import OrderedDict as OD

from .uvmap import rect

SIDES = 16
END = 4.0  # voxels past the port face the box ends: footsweep's default limit
GAP = 0.05  # voxels the box's inner end stands past the port face, clear of frame members ending on it
FACES = {"north": (2, -1), "south": (2, 1), "west": (0, -1), "east": (0, 1), "down": (1, -1), "up": (1, 1)}
# The cross axes (a, b) the plates are laid in: plate 0 runs out along +a, b is world up for a level shaft, so the
# lap's face lies level at rest and the key stands on top.
PLANES = {0: (2, 1), 1: (0, 2), 2: (0, 1)}
# Per axis, the cross axes a positive rotation turns the first toward the second (RotateByXYZ: rotationX turns +y
# toward +z, rotationY +z toward +x, rotationZ +x toward +y).
TURNS = {0: (1, 2), 1: (2, 0), 2: (0, 1)}
BOX = 1.2  # the box's flats out, in d
LAP = math.sqrt(2.0) / 2.0  # the lap's flats out, in d
SHOULDER, SHOULDER_CORE = 0.6125, 0.375  # the shoulder's flats out and its plates' start, in d
# The key's width and height over the box's top flat, in d; its ends' inset from the box's, in voxels.
KEY_W, KEY_UP, KEY_IN = 0.25, 0.075, 0.1
BORE_IN = 0.02  # voxels the bore's corners stand inside the lap's flats


def _r4(v) -> list[float]:
    return [round(float(x), 4) for x in v]


def _find(elements: list, path: str) -> list[dict]:
    """The chain of element dicts from the top level down to `path`; a leading "Root/" on the path or a top-level
    Root group in the shape is looked through. Raises KeyError when no element has that path."""
    want = path[5:] if path.startswith("Root/") else path

    def walk(els, prefix, chain):
        for e in els:
            p = prefix + e["name"]
            bare = p[5:] if p.startswith("Root/") else p
            if bare == want and p != "Root":
                return chain + [e]
            hit = walk(e.get("children", []), p + "/", chain + [e])
            if hit:
                return hit
        return None
    hit = walk(elements, "", [])
    if hit is None:
        raise KeyError(path)
    return hit


def half_lap(doc: dict, shaft: str, face: str, d: float, axis: str, cell=(0, 0, 0), name: str | None = None,
             end: float = END, swell_in: float | None = None, shoulder_in: float | None = None,
             tex: str = "cast-iron1", key_tex: str = "iron5", place=None, sides: int = SIDES,
             straddle: bool = False) -> dict:
    """Adds a half-lap coupling on the shaft at `shaft` where it crosses the port face `face` of `cell`.

    doc: the editable shape's raw dict; the coupling is appended to the shaft element's children.
    shaft: the shaft element's path ("ShaftGroup/Shaft1"); its rotationOrigin lies on the shaft's axis, and neither
        it nor any ancestor carries a static rotation.
    face: "north", "south", "west", "east", "down" or "up", the face of `cell` the axle comes in through.
    d: the shaft's across flats, voxels (4 for the mp-block-shaft profile).
    axis: "x", "y" or "z", the shaft's axis; the face lies across it.
    cell: the cell (x, y, z in 16-voxel cells, principal 0, 0, 0) whose face it is.
    name: the coupling group's name, default "Coupling" and the face's initial ("CouplingN"); every leaf is named
        from it (<name>Lap1.., <name>LapCore, <name>LapCoreUp, <name>Shoulder1.., <name>Box1.., <name>Key).
    end: voxels past the face the box ends, default END.
    swell_in: voxels inside the face the swell starts, default 0.1 d.
    shoulder_in: voxels inside the face the shoulder ends, default 0.22 d; it must stop short of the shaft's
        bearing.
    tex, key_tex: texture keys of the cast parts and the wrought key.
    place: called as place(face_dict, u, v) for every face created, u x v its rect, to map its uv (a
        `UvMap.place`); None leaves the faces without uv, for `UvMap.fit`.
    sides: plates per round part, default 16; a multiple of 4, at least 8.
    straddle: the face is the joint between two shafts, not a port. The box spans `end` about the face (from
        -end / 2 to end / 2), `swell_in` and `shoulder_in` count from each box end outward, and the group holds
        both shafts' laps; the second shaft's parts stand in the group too, so the owner draws the whole joint.

    Returns the coupling's group, a zero-size element on the axis at the face.
    Raises KeyError when no element has the path `shaft`; ValueError when the face does not lie across `axis`,
    or when the shaft or an ancestor carries a static rotation, or when `sides` is not a multiple of 4 or is under 8.
    """
    if sides < 8 or sides % 4:
        raise ValueError("sides %d is not a multiple of 4, at least 8" % sides)
    ax = "xyz".index(axis)
    if face not in FACES or FACES[face][0] != ax:
        raise ValueError("face %s does not lie across the %s axis" % (face, axis))
    out = FACES[face][1]
    chain = _find(doc["elements"], shaft)
    for e in chain:
        if any(abs(e.get("rotation" + c, 0.0) or 0.0) > 1e-9 for c in "XYZ"):
            raise ValueError("%s carries a static rotation" % e["name"])
    at = [sum(e["from"][i] for e in chain) for i in range(3)]
    parent_at = [at[i] - chain[-1]["from"][i] for i in range(3)]
    centre = [parent_at[i] + chain[-1]["rotationOrigin"][i] for i in range(3)]
    plane = cell[ax] * 16.0 + (16.0 if out > 0 else 0.0)
    a, b = PLANES[ax]
    sense = 1.0 if TURNS[ax] == (a, b) else -1.0
    ca, cb = centre[a], centre[b]
    name = name or "Coupling" + face[0].upper()
    swell_in = 0.1 * d if swell_in is None else swell_in
    shoulder_in = 0.22 * d if shoulder_in is None else shoulder_in
    lap = LAP * d
    # A lower plate starting nearer than this puts its inner corners above the lap's face.
    core = math.ceil(lap * math.tan(math.pi / sides) / math.tan(2.0 * math.pi / sides) * 100.0 - 1e-9) / 100.0
    box_out = BOX * d
    bore = (lap - BORE_IN) * math.cos(math.pi / sides)

    def point(pa, pb, t):
        p = [0.0] * 3
        p[a], p[b], p[ax] = pa, pb, t
        return p

    def span(t0, t1):
        return tuple(sorted((plane + out * t0, plane + out * t1)))

    world = {id(chain[-1]): at}

    def add(parent, nm, wf, wt, texture, origin=None, deg=None):
        base = world[id(parent)]
        lo = [min(wf[i], wt[i]) for i in range(3)]
        hi = [max(wf[i], wt[i]) for i in range(3)]
        el = OD([("name", nm), ("from", _r4([lo[i] - base[i] for i in range(3)])),
                 ("to", _r4([hi[i] - base[i] for i in range(3)])),
                 ("rotationOrigin", _r4([(origin or lo)[i] - base[i] for i in range(3)]))])
        if deg:
            el["rotation" + "XYZ"[ax]] = round(deg, 4)
        faces = OD()
        size = [hi[i] - lo[i] for i in range(3)]
        for f in ("north", "east", "south", "west", "up", "down"):
            faces[f] = OD([("texture", "#" + texture)])
            if place is not None:
                place(faces[f], *rect(f, size))
        el["faces"] = faces
        parent.setdefault("children", []).append(el)
        world[id(el)] = lo
        return el

    def group(parent, nm, t):
        return add(parent, nm, point(ca, cb, t), point(ca, cb, t), tex)
    head = group(chain[-1], name, plane)

    def plate(g, k, r0, r1, sp, half=0, at=None):
        """Plate k from r0 to r1 out along the span sp; half 1 keeps the half toward +b at rest, -1 toward -b. Its
        rotation origin stands on the axis at `at` (default the span's low end), so one part's plates share it."""
        w = r1 * math.tan(math.pi / sides)
        if not half:
            lo, hi = cb - w, cb + w
        else:
            lo, hi = (cb - w, cb) if half * (1 if k < sides / 2 else -1) < 0 else (cb, cb + w)
        ins = 0.01 * (k % 4)
        n = len(g.get("children", [])) + 1
        add(g, "%s%d" % (g["name"], n), point(ca + r0, lo, sp[0] + ins), point(ca + r1, hi, sp[1] - ins), tex,
            origin=point(ca, cb, sp[0] if at is None else at), deg=sense * 360.0 * k / sides)

    if straddle:
        half = end / 2.0
        reach = GAP + swell_in
        bs = span(-half, half)
        lower = (span(-half - reach, -half / 2.0), span(-half - reach, half / 2.0))
        upper = (span(half / 2.0, half + reach), span(-half / 2.0, half + reach))
        shoulders = (span(-half - GAP - shoulder_in, -half - GAP - swell_in + 0.05),
                     span(half + GAP + swell_in - 0.05, half + GAP + shoulder_in))
        parts = (("Lap", lower, 1), ("LapB", upper, -1))
    else:
        bs = span(GAP, end)
        full, halfspan = span(-swell_in, end / 4.0), span(-swell_in, 3.0 * end / 4.0)
        shoulders = (span(-shoulder_in, -swell_in + 0.05),)
        parts = (("Lap", (full, halfspan), 1),)
    # side 1: the lap's half lies toward -b (a port's lap, a joint's first shaft); -1: toward +b (its second).
    for suffix, (full, halfspan), side in parts:
        lg = group(head, name + suffix, plane)
        at = min(full[0], halfspan[0]) if straddle else None
        for k in range(sides):
            if 0 < k < sides / 2:
                plate(lg, k, core, lap, full if side > 0 else halfspan, at=at)
            elif k > sides / 2:
                plate(lg, k, core, lap, halfspan if side > 0 else full, at=at)
            else:
                plate(lg, k, core, lap, full, half=side, at=at)
                plate(lg, k, core, lap, halfspan, half=-side, at=at)
        top, bottom = (full, halfspan) if side > 0 else (halfspan, full)
        add(lg, name + suffix + "CoreUp", point(ca - core, cb, top[0]), point(ca + core, cb + core, top[1]), tex)
        add(lg, name + suffix + "Core", point(ca - core, cb - core, bottom[0]), point(ca + core, cb, bottom[1]), tex)
    for i, sp in enumerate(shoulders):
        sg = group(head, name + "Shoulder" + ("" if len(shoulders) == 1 else "AB"[i]), plane)
        for k in range(sides):
            plate(sg, k, SHOULDER_CORE * d, SHOULDER * d, sp)
    bg = group(head, name + "Box", plane)
    for k in range(sides):
        plate(bg, k, bore, box_out, bs)
    kw = KEY_W * d / 2.0
    add(head, name + "Key", point(ca - kw, cb + box_out - 0.02, bs[0] + KEY_IN),
        point(ca + kw, cb + box_out + KEY_UP * d, bs[1] - KEY_IN), key_tex)
    return head
