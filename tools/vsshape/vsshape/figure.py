"""The player as a scale figure beside a machine, work items placed in it, and the reach of worked parts.

The player is vanilla 1.22's: hitbox 0.6 x 1.85 blocks (9.6 x 29.6 voxels, player.json), eye 1.7 blocks (27.2),
picking range 4.5 blocks from the eye (GlobalConstants.DefaultPickingRange); the seraph's hand hangs at 0.70
blocks (y11.2), its elbow at 1.14 (y18.24), its shoulder at 1.5 (y24), as measured on seraph.json. Coordinates
are voxels in the machine's own frame, y up, north -z, the principal cell at 0..16.

`vsshape figure SHAPE [OUT]` writes SHAPE with figures and work boxes added to OUT, and prints for each --spot
the height, body band, eye distance and sight angle of each --part.
"""
from __future__ import annotations

import argparse
import copy
import json
import math
import os

import numpy as np

from . import anim, geom
from .shape import Shape

FIG_W, FIG_H, EYE_Y = 9.6, 29.6, 27.2
HAND_Y, ELBOW_Y, SHOULDER_Y = 11.2, 18.24, 24.0
RANGE = 4.5
FIG_TEX = {
    "figlegs": "game:block/cloth/basic/blue",
    "figbody": "game:block/cloth/basic/red",
    "fighead": "game:block/cloth/basic/normal",
    "figeye": "game:block/black",
    "work": "game:block/metal/ingot/copper",
}
FACING = {"south": (0, 1), "north": (0, -1), "east": (1, 0), "west": (-1, 0)}


def absolutize(textures: dict, roots: dict) -> dict:
    """Maps every texture code whose domain `roots` holds to its file path without extension, so a composed file
    outside the mod's tree renders; other codes are left as they are. Mutates and returns `textures`."""
    for k, v in textures.items():
        dom, _, rest = v.partition(":")
        if dom in roots:
            textures[k] = os.path.join(roots[dom], rest)
    return textures


def cube(name: str, frm, to, tex: str, children=None, rot=None) -> dict:
    """An element box from `frm` to `to` with every face on #tex (uv rects the face's size, at most 16, at least
    0.5). `rot`, when given, is (axis letter, degrees, origin)."""
    size = [to[i] - frm[i] for i in range(3)]
    faces = {f: {"texture": "#" + tex, "uv": [0, 0, max(0.5, min(size[ua], 16)), max(0.5, min(size[va], 16))]}
             for f, (ua, va) in geom.FACE_UV_AXES.items()}
    e = {"name": name, "from": list(frm), "to": list(to), "rotationOrigin": list(frm), "faces": faces}
    if rot:
        axis, deg, origin = rot
        e["rotationOrigin"] = list(origin)
        e["rotation" + axis.upper()] = deg
    if children:
        e["children"] = children
    return e


def figure(x: float, z: float, face: str, name: str = "ScaleFigure") -> dict:
    """The hitbox as a figure standing with its centre at (x, z) and looking toward `face` ("north" looks -z,
    "south" +z, "east" +x, "west" -x; n, s, e, w too); the black eye band at y27.2 is on the side it looks out
    of. Returns a zero-size group element."""
    fx, fz = FACING[{"n": "north", "s": "south", "e": "east", "w": "west"}.get(face, face)]

    def span(a0, a1, y0, y1, d0, d1, tex, n):
        lo, hi = [0.0, y0, 0.0], [0.0, y1, 0.0]
        if fx:
            lo[2], hi[2] = z + a0, z + a1
            lo[0], hi[0] = sorted((x + fx * d0, x + fx * d1))
        else:
            lo[0], hi[0] = x + a0, x + a1
            lo[2], hi[2] = sorted((z + fz * d0, z + fz * d1))
        return cube(n, lo, hi, tex)

    kids = [
        span(-3.2, -0.2, 0, 13.6, -1.8, 1.8, "figlegs", "LegA"),
        span(0.2, 3.2, 0, 13.6, -1.8, 1.8, "figlegs", "LegB"),
        span(-3.2, 3.2, 13.6, 24.0, -2.2, 2.2, "figbody", "Torso"),
        span(-4.8, -3.2, 11.2, 24.0, -1.4, 1.4, "figbody", "ArmA"),
        span(3.2, 4.8, 11.2, 24.0, -1.4, 1.4, "figbody", "ArmB"),
        span(-2.4, 2.4, 24.0, 29.6, -2.4, 2.4, "fighead", "Head"),
        span(-2.4, 2.4, EYE_Y - 0.2, EYE_Y + 0.2, 2.4, 2.6, "figeye", "Eye"),
    ]
    return {"name": name, "from": [0, 0, 0], "to": [0, 0, 0], "children": kids}


def _rename(elements, prefix):
    for e in elements:
        e["name"] = prefix + e["name"]
        _rename(e.get("children", []), prefix)


def _retexture(elements, tex):
    for e in elements:
        for f in e.get("faces", {}).values():
            f["texture"] = "#" + tex
        _retexture(e.get("children", []), tex)


def _bbox_of(elements) -> tuple[np.ndarray, np.ndarray]:
    sh = Shape({"textures": {}, "elements": copy.deepcopy(elements)})
    wm = geom.world_matrices(sh)
    return geom.aabb(np.vstack([geom.corners(wm[e.path], e.size) for e in sh.walk() if np.all(e.size > 0)]))


def item(path, name="Work", select=None, rot=(0, 0, 0), centre=None, bottom=None, tex="work"):
    """One job item as the game draws it: the elements of item shape `path` (only the top-level elements named in
    `select`, when given), turned by `rot` (degrees about x, y, z, about the item's own centre) and moved so its
    box centre sits at `centre` (x, y, z), or with its underside at `bottom` (y) and its centre at centre's x and
    z. Every face wears `tex`; names are prefixed with `name` so no clip keys them. Returns the wrapper element
    and its placed box (lo, hi)."""
    with open(path, encoding="utf-8") as fh:
        src = json.load(fh)
    els = [copy.deepcopy(e) for e in src["elements"] if select is None or e["name"] in select]
    _retexture(els, tex)
    _rename(els, name)
    lo, hi = _bbox_of(els)
    c = (lo + hi) / 2
    inner = {"name": name + "Turn", "from": [0, 0, 0], "to": [0, 0, 0], "rotationOrigin": list(map(float, c)),
             "rotationX": rot[0], "rotationY": rot[1], "rotationZ": rot[2], "children": els}
    lo, hi = _bbox_of([inner])
    off = np.array(centre, float) - (lo + hi) / 2
    if bottom is not None:
        off[1] = bottom - lo[1]
    outer = {"name": name, "from": list(map(float, off)), "to": list(map(float, off)), "children": [inner]}
    return outer, _bbox_of([outer])


def boxitem(size, name="Work", centre=None, bottom=None, tex="work"):
    """A job item the game does not draw, as a box of its stated size (x, y, z), placed as `item` places.
    Returns the element and its box (lo, hi)."""
    c = np.array(centre, float)
    s = np.array(size, float)
    lo, hi = c - s / 2, c + s / 2
    if bottom is not None:
        lo[1], hi[1] = bottom, bottom + s[1]
    return cube(name, list(map(float, lo)), list(map(float, hi)), tex), (lo, hi)


def compose(d: dict, figures=(), extra=(), turn: float = 0, roots: dict | None = None) -> dict:
    """A copy of shape dict `d` with figures ((x, z, face) each) and extra element dicts added, the figure and
    work textures set, textures of `roots`' domains made absolute, and the whole turned `turn` degrees about y
    through the principal's centre (8, 0, 8)."""
    d = copy.deepcopy(d)
    d.setdefault("textures", {})
    absolutize(d["textures"], roots or {})
    d["textures"].update(FIG_TEX)
    for i, (x, z, face) in enumerate(figures):
        d["elements"].append(figure(x, z, face, "ScaleFigure" if i == 0 else f"ScaleFigure{i + 1}"))
    d["elements"].extend(copy.deepcopy(list(extra)))
    if turn:
        d["elements"] = [{"name": "Turned", "from": [0, 0, 0], "to": [0, 0, 0], "rotationOrigin": [8, 0, 8],
                          "rotationY": turn, "children": d["elements"]}]
    return d


def box(sh: Shape, path: str, clip: str | None = None, frame: float = 0.0, subtree: bool = True):
    """World box (lo, hi) of `path` and its subtree at rest or at a clip frame. Raises KeyError on no element."""
    wm = geom.world_matrices(sh, anim.pose_at(sh, clip, frame) if clip else None)
    pts = [geom.corners(wm[e.path], e.size) for e in sh.walk()
           if (e.path == path or (subtree and e.path.startswith(path + "/"))) and np.all(e.size > 0)]
    if not pts:
        raise KeyError(path)
    return geom.aabb(np.vstack(pts))


def body_band(y: float) -> str:
    """Where height y (voxels) stands against the figure's body."""
    marks = [(0.0, "floor"), (HAND_Y, "hanging hand"), (ELBOW_Y, "elbow"), (SHOULDER_Y, "shoulder"),
             (EYE_Y, "eye"), (FIG_H, "head top")]
    below = [m for m in marks if m[0] <= y + 1e-6]
    above = [m for m in marks if m[0] > y + 1e-6]
    if not above:
        return f"{(y - FIG_H) / 16:+.2f} over the head"
    if not below:
        return f"{y / 16:+.2f} under the floor"
    lo, hi = below[-1], above[0]
    if abs(y - lo[0]) <= 0.8:
        return f"at the {lo[1]}"
    if abs(y - hi[0]) <= 0.8:
        return f"at the {hi[1]}"
    return f"between {lo[1]} and {hi[1]}"


def reach(lo, hi, x: float, z: float) -> tuple[float, float]:
    """(distance in blocks from the eye of a figure centred at (x, z) to the box's nearest point, sight angle in
    degrees to its centre, up positive)."""
    lo, hi = np.asarray(lo, float), np.asarray(hi, float)
    eye = np.array([x, EYE_Y, z])
    c = (lo + hi) / 2
    d = float(np.linalg.norm(np.clip(eye, lo, hi) - eye) / 16)
    return d, math.degrees(math.atan2(c[1] - eye[1], math.hypot(c[0] - eye[0], c[2] - eye[2])))


def reach_table(rows, spots: dict) -> list[str]:
    """Markdown rows: per (label, lo, hi) its height in blocks, body band and, per spot {name: (x, z)}, the eye
    distance and sight angle, BEYOND past the picking range."""
    out = ["| Part | Height (blocks) | Against the body | " + " | ".join(f"From {n}" for n in spots) + " |",
           "|---|---|---|" + "---|" * len(spots)]
    for label, lo, hi in rows:
        lo, hi = np.asarray(lo, float), np.asarray(hi, float)
        c = (lo + hi) / 2
        cells = []
        for x, z in spots.values():
            d, ang = reach(lo, hi, x, z)
            cells.append(f"{d:.2f}, {ang:+.0f} deg{'' if d <= RANGE else ' BEYOND'}")
        h = f"{lo[1] / 16:.2f}-{hi[1] / 16:.2f}" if hi[1] - lo[1] > 0.8 else f"{c[1] / 16:.2f}"
        out.append(f"| {label} | {h} | {body_band(c[1])} | " + " | ".join(cells) + " |")
    return out


def overlaps(sh: Shape, wm: dict, lo, hi, skip=(), step: float = 0.25, min_depth: float = 0.05) -> list:
    """(path, entered volume in cubic voxels) of each element of `sh` (posed by `wm`) that box lo..hi enters: the
    box is sampled on a `step` grid and an element counts when it holds a sample at least `min_depth` inside its
    own faces, so parts only touching the box are not listed. Top groups in `skip` are ignored."""
    lo, hi = np.asarray(lo, float), np.asarray(hi, float)
    ax = [np.arange(lo[i] + step / 2, hi[i], step) for i in range(3)]
    g = np.stack(np.meshgrid(*ax, indexing="ij"), -1).reshape(-1, 3)
    gh = np.c_[g, np.ones(len(g))]
    out = []
    for e in sh.walk():
        if not np.all(e.size > 0) or e.path.split("/")[0] in skip:
            continue
        clo, chi = geom.aabb(geom.corners(wm[e.path], e.size))
        if np.any(chi <= lo) or np.any(clo >= hi):
            continue
        loc = (np.linalg.inv(wm[e.path]) @ gh.T).T[:, :3]
        n = int(np.all((loc > min_depth) & (loc < np.asarray(e.size) - min_depth), axis=1).sum())
        if n:
            out.append((e.path, n * step ** 3))
    return out


def _roots(items) -> dict:
    return dict(i.split("=", 1) for i in items)


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape figure", description=__doc__.split("\n")[0])
    ap.add_argument("shape")
    ap.add_argument("out", nargs="?", help="composed shape to write")
    ap.add_argument("--at", action="append", default=[], help="X,Z,FACE: a figure standing there (repeatable)")
    ap.add_argument("--box", action="append", default=[], help="NAME:x0,y0,z0:x1,y1,z1: a work box (repeatable)")
    ap.add_argument("--turn", type=float, default=0.0, help="turn the whole about y through (8, 0, 8), degrees")
    ap.add_argument("--texroot", action="append", default=[], help="DOMAIN=DIR: textures of that domain as files")
    ap.add_argument("--spot", action="append", default=[], help="NAME=X,Z: a standing spot for the reach table")
    ap.add_argument("--part", action="append", default=[], help="LABEL=PATH[@CLIP:FRAME]: a worked part")
    a = ap.parse_args(argv)
    if a.out:
        with open(a.shape, encoding="utf-8") as fh:
            d = json.load(fh)
        figs = [(float(x), float(z), f) for x, z, f in (s.split(",") for s in a.at)]
        boxes = []
        for b in a.box:
            name, lo, hi = b.split(":")
            boxes.append(cube(name, [float(v) for v in lo.split(",")], [float(v) for v in hi.split(",")], "work"))
        out = compose(d, figs, boxes, a.turn, _roots(a.texroot))
        os.makedirs(os.path.dirname(os.path.abspath(a.out)), exist_ok=True)
        with open(a.out, "w", encoding="utf-8") as fh:
            json.dump(out, fh, indent=1)
        print(f"wrote {a.out}: {len(figs)} figures, {len(boxes)} work boxes")
    if a.spot:
        sh = Shape.load(a.shape)
        spots = {n: tuple(float(v) for v in xz.split(",")) for n, xz in (s.split("=", 1) for s in a.spot)}
        rows = []
        for p in a.part:
            label, ref = p.split("=", 1)
            path, _, at = ref.partition("@")
            clip, _, frame = at.partition(":")
            lo, hi = box(sh, path, clip or None, float(frame or 0))
            rows.append((label, lo, hi))
        print("\n".join(reach_table(rows, spots)))
    return 0
