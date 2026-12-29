"""Uv placement for faces a copy creates or resizes, by a texture table (bearings/README.md section 4).

Works on raw face dicts ({"texture": "#key", "uv": [...], "rotation": ...}) as a propose script builds them. The
table maps a texture key to "random" (a plain texture: a random origin, as Model Creator's randomize gives) or to
(u, v, rotation) (a patterned one: the origin and rotation fallen's own faces of it use); rotation may be a tuple
of allowed rotations, the first of which a created face takes. A face fallen drew keeps its uv. A "position" row
(masonry) is not placed here: its faces take geom.position_uv from their place in the block.
"""
from __future__ import annotations

import copy
import random
from dataclasses import dataclass

import numpy as np

from .. import geom

FACE_UV = {"north": (0, 1), "south": (0, 1), "east": (2, 1), "west": (2, 1), "up": (0, 2), "down": (0, 2)}
SEED = 20260929
SEAM_REACH = 0.25

_ROWS = {
    "random": "cast-iron1 iron5 iron slag1 greensand1 millscale1 puddlingfettle1 powderedslag1 pigbit1 castslag1 "
              "cast-iron-turned1 burden1 brass sand ironingot metal iron2 steel steel1 steel3 steel5 tinbronze "
              "normal4 bituminous charcoal coke quartz",
    "wood": "oak generic wood charred",
    "aligned": "plain iron3 iron4 steel32 steel42 copper3 leather rubber burned",
    "position": "fire1 clinker",
}
ROW_KINDS = {key: kind for kind, keys in _ROWS.items() for key in keys.split()}


def row_kind(key: str) -> str | None:
    """The kind of the texture table row (bearings/README.md section 4) for texture `key` (without a leading
    '#'): "random" (a plain texture), "wood", "aligned" or "position"; None for a key the table does not hold."""
    return ROW_KINDS.get(key.lstrip("#"))


def rect(face: str, size) -> tuple[float, float]:
    """The u x v rect a face of a box of `size` (x, y, z) spans."""
    ua, va = FACE_UV[face]
    return size[ua], size[va]


def _rotations(mode) -> tuple:
    r = mode[2]
    return tuple(r) if isinstance(r, (list, tuple)) else (r,)


class UvMap:
    """Places uv rects by `table` on a TEX x TEX texture, origins in `step` units, drawing from its own
    random.Random(seed), so a script that places the same faces in the same order writes the same file."""

    def __init__(self, table: dict, seed: int = SEED, tex: float = 16.0, step: float = 0.5):
        self.table = table
        self.tex = tex
        self.step = step
        self.rng = random.Random(seed)

    def _mode(self, key: str):
        """The table's row for `key`. Raises KeyError on a key it does not hold, ValueError on a "position" row."""
        mode = self.table[key]
        if mode == "position":
            raise ValueError(f"texture {key!r} is a position row: map its faces by geom.position_uv")
        return mode

    def place(self, face: dict, u: float, v: float, created: bool = True) -> None:
        """Maps `face` to a u x v rect: a "random" key a random origin that keeps the rect inside the texture,
        never 0,0 where another fits (0 on an axis the rect over-runs); a patterned key the table's origin and
        first rotation on a created face, and the face's own origin, moved back in where the rect would run past
        the texture, on a resized one. A quarter-turned face takes the rect swapped.

        Raises KeyError on a texture key the table does not hold, ValueError on a "position" row.
        """
        mode = self._mode(face["texture"].lstrip("#"))
        if mode != "random" and created and _rotations(mode)[0]:
            face["rotation"] = _rotations(mode)[0]
        if face.get("rotation", 0) in (90, 270):
            u, v = v, u
        if mode == "random":
            us = [i * self.step for i in range(int((self.tex - u) / self.step + 1e-6) + 1)] or [0.0]
            vs = [i * self.step for i in range(int((self.tex - v) / self.step + 1e-6) + 1)] or [0.0]
            while True:
                u0, v0 = self.rng.choice(us), self.rng.choice(vs)
                if u0 or v0 or len(us) == len(vs) == 1:
                    break
        else:
            u0, v0 = mode[:2] if created else face["uv"][:2]
            u0, v0 = max(0.0, min(u0, self.tex - u)), max(0.0, min(v0, self.tex - v))
        face["uv"] = [round(u0, 4), round(v0, 4), round(u0 + u, 4), round(v0 + v, 4)]

    def resize(self, el: dict, before=None) -> None:
        """Maps again each face of element `el` whose rect no longer fits its size. `before` is the size the
        element was loaded with (None for one the copy created, whose faces' own rects are compared). A face
        whose size holds, to 1e-6, keeps its uv."""
        size = [b - a for a, b in zip(el["from"], el["to"])]
        for f, face in (el.get("faces") or {}).items():
            u, v = rect(f, size)
            if before is not None:
                bu, bv = rect(f, before)
                same = abs(bu - u) < 1e-6 and abs(bv - v) < 1e-6
            else:
                pu, pv = abs(face["uv"][2] - face["uv"][0]), abs(face["uv"][3] - face["uv"][1])
                if face.get("rotation", 0) in (90, 270):
                    pu, pv = pv, pu
                same = abs(pu - u) < 1e-6 and abs(pv - v) < 1e-6
            if not same:
                self.place(face, u, v, created=before is None)

    def fit(self, els: list, ref: dict, walk) -> None:
        """Maps every face under `els` (walked by `walk(els)`, yielding element dicts) against `ref`, fallen's
        elements by name: a face whose rect there has this face's size takes his uv and rotation; a zero-size
        group of his name takes his faces whole; any other face of a plain texture a random origin, of a
        patterned one the table's origin, turned 90 where the element's `_grain` axis (removed here) runs along
        the face's v.

        Raises KeyError on a texture key the table does not hold, ValueError on a "position" row.
        """
        for e in walk(els):
            grain = e.pop("_grain", None)
            size = [b - a for a, b in zip(e["from"], e["to"])]
            old = ref.get(e["name"])
            if old is not None and all(abs(s) < 1e-9 for s in size) and old.get("faces"):
                e["faces"] = copy.deepcopy(old["faces"])
                continue
            for f, face in e["faces"].items():
                u, v = rect(f, size)
                was = (old or {}).get("faces", {}).get(f)
                if was is not None and "uv" in was:
                    pu, pv = abs(was["uv"][2] - was["uv"][0]), abs(was["uv"][3] - was["uv"][1])
                    want = (v, u) if was.get("rotation", 0) in (90, 270) else (u, v)
                    if abs(pu - want[0]) < 1e-6 and abs(pv - want[1]) < 1e-6:
                        face["uv"] = list(was["uv"])
                        if "rotation" in was:
                            face["rotation"] = was["rotation"]
                        continue
                face.pop("rotation", None)
                mode = self._mode(face["texture"].lstrip("#"))
                if mode == "random":
                    self.place(face, u, v)
                else:
                    turn = grain is not None and grain == FACE_UV[f][1]
                    w, h = (v, u) if turn else (u, v)
                    face["uv"] = [mode[0], mode[1], round(mode[0] + w, 4), round(mode[1] + h, 4)]
                    if turn:
                        face["rotation"] = 90


def _axial_span(face: str, frm, to, uv_axis: int, tile: float) -> tuple[float, float]:
    """The (start, end) of the uv rect along uv axis `uv_axis` (0 u, 1 v) by the box's place on the block, as
    geom.position_uv gives it; a span that would cross a tile slides back to end on the tile's edge."""
    try:
        r = geom.position_uv(face, frm, to, tile)
        return r[uv_axis], r[uv_axis + 2]
    except ValueError:
        a = geom.FACE_UV_AXES[face][uv_axis]
        lo, hi = sorted((float(frm[a]), float(to[a])))
        o = round((-hi if geom.FACE_CORNERS[face][2][a] else lo) % tile, 6)
        if o > tile - 1e-6:
            o = 0.0
        o = min(o, tile - (hi - lo))
        return o, o + hi - lo


def unroll(run, axis: int, origin: float | None = None, tex: float = 16.0, seed: int = SEED, step: float = 0.5,
           directed: Directed | None = None) -> None:
    """Maps the outward faces of a round run (staves, a bar and its chamfers, any boxes turned about one axis) so
    one texture runs on round it unbroken, and writes each face's `uv` in place.

    `run` lists (element, face name) in angular order round the axis, each element a raw dict whose "from" and
    "to" are the unturned box in block coordinates (as geom.position_uv takes them, so call before they are made
    parent-relative) and whose face dict carries "texture". `axis` is the index (0 x, 1 y, 2 z) of the box axis
    the run turns about; the other uv axis of each face is its circumference. `tex` is the texture's size in
    voxels, `seed` and `step` draw the first rect's circumferential start when `origin` is None, from a
    random.Random(seed) in `step` units, so the same arguments write the same bytes.

    Along the circumference each rect starts where the previous one ends and spans the face's size on that axis,
    and the face runs on in the order given, so the circumferential uv axis of every face should run with it; a
    rect that would leave the texture starts at 0 instead. Along the axis the rect is the box's place on the
    block as geom.position_uv gives it, slid back to end on the tile's edge where it would cross one. `origin` is
    the first rect's circumferential start in voxels; one that would leave the texture takes 0.

    With `directed` the run is mapped by the world direction its faces take (`axis` is then unused): each face's
    rotation (0, 90, 180 or 270, written to "rotation" where it is not 0 or already present) and rect are set so the
    texel along the axis grows the same way on every face, u on wood and whichever of u and v needs fewer quarter
    turns on a plain texture, and the texel round the axis grows with the run's order, every shared edge meeting
    one texel; along the axis a texel is its place in the world, along the circumference a rect starts where the
    previous ends, the whole run starting at a rect drawn from random.Random(seed) in `step` units that keeps it
    in the texture (`origin`, when given, is the first rect's circumferential start) and a face that would leave
    it starting over at 0. Nothing is written when it raises ValueError: a face whose edges are not within 60 deg
    of the axis, an axial span or a face's circumference past the texture.

    Raises ValueError on a face of a quarter-turned rotation, a face whose uv axes do not include `axis` (an end
    face, which is not on the circumference), or one whose circumferential size exceeds `tex`.
    """
    if directed is not None:
        _unroll_directed(run, directed, origin, tex, seed, step)
        return
    rng = random.Random(seed)
    end = None
    for el, face in run:
        spec = el["faces"][face]
        if spec.get("rotation", 0) in (90, 270):
            raise ValueError(f"{el.get('name')} {face} is turned a quarter: its uv axes are swapped")
        axes = geom.FACE_UV_AXES[face]
        if axis not in axes:
            raise ValueError(f"{el.get('name')} {face} is an end face of axis {axis}, not on the circumference")
        a = axes.index(axis)
        c = 1 - a
        span = abs(el["to"][axes[c]] - el["from"][axes[c]])
        if span > tex + 1e-6:
            raise ValueError(f"{el.get('name')} {face} spans {span:g} round, past the {tex:g} texture")
        if end is None and origin is None:
            c0 = rng.choice([i * step for i in range(int((tex - span) / step + 1e-6) + 1)])
        else:
            c0 = origin if end is None else end
        if c0 + span > tex + 1e-6:
            c0 = 0.0
        lo, hi = _axial_span(face, el["from"], el["to"], a, tex)
        uv = [0.0] * 4
        uv[a], uv[a + 2] = lo, hi
        uv[c], uv[c + 2] = c0, c0 + span
        spec["uv"] = [round(v, 4) for v in uv]
        end = c0 + span


@dataclass
class Directed:
    """The world frame of a run for unroll's directed mode.

    `mats` is the 4x4 world matrix (voxels, as geom.world_matrices gives) of each run item's element, in the run's
    order; `d` the unit axis the run turns about, the run's order being the right-handed turn about it; `wood` is
    true when the texture's grain runs along u, which then runs along the axis."""
    mats: list
    d: np.ndarray
    wood: bool = False


def _texel_dirs(w: np.ndarray, h: np.ndarray, s: int) -> tuple[np.ndarray, np.ndarray]:
    """The world vectors u and v grow along, as long as the face edge they run along, for a face of rotation
    90 * s whose bottom edge runs `w` (left to right) and right edge `h` (bottom to top)."""
    return ((w, -h), (-h, -w), (-w, h), (h, w))[s]


def _unroll_directed(run, directed: Directed, origin, tex, seed, step) -> None:
    d = np.asarray(directed.d, float)
    d = d / np.linalg.norm(d)
    faces = []
    for (el, face), m in zip(run, directed.mats):
        m = np.asarray(m, float)
        pts = geom.face_points(m, np.array(el["to"], float) - np.array(el["from"], float), face)
        n = m[:3, :3] @ geom.FACE_NORMAL[face]
        faces.append((pts, n / np.linalg.norm(n), pts[0] - pts[3], pts[1] - pts[0]))

    def turns(axial, sign):
        out = []
        for _, _, w, h in faces:
            vecs = [_texel_dirs(w, h, s)[axial] for s in range(4)]
            fits = [float(v @ (sign * d)) / float(np.linalg.norm(v)) for v in vecs]
            s = max(range(4), key=lambda i: fits[i])
            if fits[s] < 0.5:
                raise ValueError("a face does not run along the axis")
            out.append(s)
        return out

    def plan(axial):
        sign = 1.0
        s0 = turns(axial, sign)[0]
        if _texel_dirs(faces[0][2], faces[0][3], s0)[1 - axial] @ np.cross(d, faces[0][1]) < 0:
            sign = -1.0
        return sign, turns(axial, sign)

    if directed.wood:
        axial = 0
        sign, spins = plan(0)
    else:
        (sign, spins), axial = min(((plan(a), a) for a in (0, 1)), key=lambda x: sum(s % 2 for s in x[0][1]))
    ax = sign * d
    n = len(faces)
    quads = [geom.Quad(face, f[0], np.zeros(4), 0, "", f[1], "") for (_, face), f in zip(run, faces)]
    circ = []
    for (pts, _, w, h), s in zip(faces, spins):
        vec = _texel_dirs(w, h, s)[1 - axial]
        circ.append(vec / np.linalg.norm(vec))
    qmin = [float((f[0] @ c).min()) for f, c in zip(faces, circ)]
    length = [float((f[0] @ c).max()) - lo for f, c, lo in zip(faces, circ, qmin)]
    lo = [float((f[0] @ ax).min()) for f in faces]
    la = [float((f[0] @ ax).max()) - o for f, o in zip(faces, lo)]
    enter, leave = [None] * n, [None] * n
    for i in range(n if n > 2 else n - 1):
        j = (i + 1) % n
        pts = geom.seam_points(quads[i], quads[j])
        mid = sum(pts) / len(pts)
        if all(_reach(f[0], mid) <= SEAM_REACH for f in (faces[i], faces[j])):
            leave[i], enter[j] = mid, mid
    base = min(lo)
    a_total = max(o - base + a for o, a in zip(lo, la))
    c_total = sum(length)
    if a_total > tex + 1e-6:
        raise ValueError("the axial span passes the texture")
    if max(length) > tex + 1e-6:
        raise ValueError("the circumference passes the texture")
    rng = random.Random(seed)
    a_slack = int((tex - a_total) / step + 1e-6) + 1
    c_slack = int(((tex - c_total) if c_total <= tex + 1e-6 else (tex - length[0])) / step + 1e-6) + 1
    while True:
        a0 = rng.randrange(a_slack) * step
        c0 = origin if origin is not None else rng.randrange(c_slack) * step
        if a0 or c0 or a_slack == c_slack == 1 or origin is not None:
            break
    exit_texel = None
    for k, ((el, face), c) in enumerate(zip(run, circ)):
        off = float(enter[k] @ c) - qmin[k] if enter[k] is not None else 0.0
        start = c0 if k == 0 else exit_texel - off
        if k and (start + length[k] > tex + 1e-6 or start < -1e-6):
            start = 0.0
        exit_texel = start + (float(leave[k] @ c) - qmin[k] if leave[k] is not None else length[k])
        u0 = a0 + lo[k] - base
        rect = [u0, start, u0 + la[k], start + length[k]] if axial == 0 else [start, u0, start + length[k], u0 + la[k]]
        spec = el["faces"][face]
        spec["uv"] = [round(v, 4) for v in rect]
        if spins[k] or "rotation" in spec:
            spec["rotation"] = 90 * spins[k]


def _reach(pts: np.ndarray, p: np.ndarray) -> float:
    """How far world point `p`, on the plane of the quad with corners `pts` (game order), lies from the quad."""
    e1, e2 = pts[1] - pts[0], pts[3] - pts[0]
    a, b = float((p - pts[0]) @ e1 / np.linalg.norm(e1)), float((p - pts[0]) @ e2 / np.linalg.norm(e2))
    return float(np.hypot(max(0.0, -a, a - np.linalg.norm(e1)), max(0.0, -b, b - np.linalg.norm(e2))))

