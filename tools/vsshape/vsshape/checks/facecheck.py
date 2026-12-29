"""Faces that would draw untextured, or not at all, where they can be seen; and a copy's uvs against its source.

Every element with a non-zero size is checked on its six faces. A face is at fault when it is absent, disabled,
names no texture or a key the shape's `textures` does not hold, has a zero-area uv, or has a uv outside 0..the
texture's size (textureSizes, else textureWidth/textureHeight; the offline renderer wraps such a uv, so it draws
there as if sound). A faulty face is reported when it is visible: some point of a 0.25 grid on it, 0.02 outward,
lies inside no other element at rest or at any integer frame of any clip.

Given the shipped shape the copy was made from and a texture table, each face is also held to the table,
whatever its visibility. A copy's element is matched to the shipped one at its path, else to the last shipped
one of its name. A face of an element the shipped shape does not match is created, one whose uv rect differs in
size from the shipped face's is resized, any other is the shipped face and must keep its uv and rotation, unless its
texture key differs from the shipped face's, when it is free to take any uv of its size. A created or resized face
of a "random" texture is at fault at origin 0,0 unless its rect spans the whole texture on both axes; a created face of a patterned texture is at fault off the table's origin, or off its rotation (a
list of rotations allows any of them), and a kept one off the shipped uv and rotation, except an outward face of a
round run that `uvwrapcheck --directed` or the plain `uvwrapcheck` passes, which runs on from its neighbours and is held to neither. Every face of a "position" texture (masonry), created, resized or kept, is
at fault off the uv of its place in the block (geom.position_uv) or turned, and so is any face of it on an element
turned at rest, where no such uv exists; a kept one needs no "changes" entry to leave the shipped uv for its place.

A checks JSON given as the table may carry a "changes" list of shipped faces the copy changes on purpose, each
{"element": PATH, "face": FACE, "reason": TEXT}: a change to that face is printed with its reason and is not a
fault. An entry whose face the copy leaves as shipped is printed as unused; one naming an element the copy does
not hold is a usage error (2).
"""
from __future__ import annotations

import argparse
import ast
import json
from pathlib import Path

import numpy as np

from .. import anim, geom
from ..shape import Shape
from .common import bare
from .uvwrapcheck import round_runs, verdict, verdict_directed

GRID = 0.25
OUT = 0.02


def read_table(path) -> dict:
    """Texture key to "random", "position" or (u, v, rotations): from a propose.py's `UV = {...}` assignment, or
    from the "uv" object of a JSON checks file, where a patterned row is [u, v, rotation] or [u, v, [rotation, ...]].

    Raises KeyError when the file holds no table.
    """
    text = Path(path).read_text(encoding="utf-8")
    if str(path).endswith(".py"):
        tree = ast.parse(text)
        raw = next((ast.literal_eval(n.value) for n in tree.body if isinstance(n, ast.Assign)
                    and getattr(n.targets[0], "id", None) == "UV"), None)
    else:
        raw = json.loads(text).get("uv")
    if raw is None:
        raise KeyError(f"no UV table in {path}")
    out = {}
    for key, mode in raw.items():
        if mode in ("random", "position"):
            out[key] = mode
        else:
            rot = mode[2]
            out[key] = (float(mode[0]), float(mode[1]), tuple(rot) if isinstance(rot, (list, tuple)) else (rot,))
    return out


def read_changes(path) -> list[dict]:
    """The "changes" list of a JSON checks file: {"element", "face", "reason"} per shipped face the copy changes
    on purpose. Empty for a propose.py table or a file without the list."""
    if str(path).endswith(".py"):
        return []
    return list(json.loads(Path(path).read_text(encoding="utf-8")).get("changes") or [])


def texture_size(raw: dict, key: str) -> tuple[float, float]:
    tw, th = (raw.get("textureSizes") or {}).get(key, [raw.get("textureWidth", 16), raw.get("textureHeight", 16)])
    return float(tw), float(th)


def faults(sh: Shape, el) -> list[tuple[str, str]]:
    """(face, reason) for each face of `el` with an area that would not draw as textured."""
    raw = sh.raw
    out = []
    faces = el.raw.get("faces") or {}
    for face in geom.FACES:
        ua, va = geom.FACE_UV_AXES[face]
        if el.size[ua] < 1e-9 or el.size[va] < 1e-9:
            continue
        spec = faces.get(face)
        if spec is None:
            out.append((face, "absent"))
            continue
        if not spec.get("enabled", True):
            out.append((face, "disabled"))
            continue
        key = str(spec.get("texture") or "").lstrip("#")
        if not key or key == "null" or key not in raw.get("textures", {}):
            out.append((face, f"texture {spec.get('texture')!r}"))
            continue
        tw, th = texture_size(raw, key)
        uv = spec.get("uv")
        if uv is None:
            continue
        if abs(uv[2] - uv[0]) < 1e-6 or abs(uv[3] - uv[1]) < 1e-6:
            out.append((face, f"zero uv {uv}"))
        elif min(uv[0], uv[2]) < -1e-6 or max(uv[0], uv[2]) > tw + 1e-6 or \
                min(uv[1], uv[3]) < -1e-6 or max(uv[1], uv[3]) > th + 1e-6:
            out.append((face, f"uv {uv} outside {tw:g}x{th:g}"))
    return out


def unrolled(sh: Shape) -> set[tuple[str, str]]:
    """(element path, face) of each outward face of a round run that uvwrapcheck's directed verdict or its plain
    verdict passes; the plain one frees a run of turned staves unrolled without the world texel test."""
    out = set()
    for _, _, _, d, faces in round_runs(sh, nested=False):
        tex = texture_size(sh.raw, faces[0][2].texture)[0] if faces else 16.0
        if verdict_directed(faces, d, tex)[0] or verdict(faces, tex)[0]:
            out |= {(f[1].path, f[2].face) for f in faces}
    return out


def uv_faults(sh: Shape, shipped: Shape, table: dict, changes=()):
    """(element, face, reason) for each face that breaks the table against the shipped shape, the counts of
    faces created, resized and kept, and (element, face, reason, entry) for each kept face changed as an entry
    of `changes` allows."""
    by_name = {e.name: e for e in shipped.walk()}
    by_path = {e.path: e for e in shipped.walk()}
    out, allowed, n = [], [], {"created": 0, "resized": 0, "kept": 0}
    allow = {(bare(c["element"]), c["face"]): c for c in changes}
    rolled = unrolled(sh)

    def cornered(key, uv):
        tw, th = texture_size(sh.raw, key)
        return uv[0] == 0 and uv[1] == 0 and (abs(uv[2] - uv[0]) < tw - 1e-6 or abs(uv[3] - uv[1]) < th - 1e-6)

    def dims(uv):
        return abs(uv[2] - uv[0]), abs(uv[3] - uv[1])

    mats = {}

    def placed(el, face, key, uv, rot, kind):
        """The fault of a face of a "position" texture, None when it lies at its place's uv, unturned."""
        if not mats:
            mats.update(geom.world_matrices(sh))
        m = mats[el.path]
        if not np.allclose(m[:3, :3], np.eye(3), atol=1e-6):
            return f"{kind}, position texture {key!r} on an element turned at rest"
        lo = m[:3, 3]
        try:
            want = geom.position_uv(face, lo, lo + el.size)
        except ValueError as e:
            return f"{kind}, {e}"
        if rot != 0 or not np.allclose(uv, want, atol=1e-4):
            return f"{kind}, uv {uv} rotation {rot} off {key!r}'s position uv {want} rotation 0"
        return None

    for el in sh.walk():
        old = by_path[el.path] if el.path in by_path else by_name.get(el.name)
        for face, spec in (el.raw.get("faces") or {}).items():
            uv = spec.get("uv")
            if uv is None:
                continue
            key = str(spec.get("texture") or "").lstrip("#")
            mode = table.get(key)
            was = (old.raw.get("faces") or {}).get(face) if old is not None else None
            rot = spec.get("rotation", 0)
            if old is None:
                n["created"] += 1
                if mode is None:
                    out.append((el, face, f"texture {key!r} not in the UV table"))
                elif mode == "random" and cornered(key, uv):
                    out.append((el, face, f"created, origin 0,0 on random texture {key!r}"))
                elif mode == "position":
                    if why := placed(el, face, key, uv, rot, "created"):
                        out.append((el, face, why))
                elif mode != "random" and (el.path, face) not in rolled and (uv[:2] != list(mode[:2]) or rot not in mode[2]):
                    out.append((el, face, f"created, uv {uv} rotation {rot} off {key!r}'s aligned "
                                          f"{mode[0]:g},{mode[1]:g} rotation {'/'.join(map(str, mode[2]))}"))
            elif was is None or dims(was.get("uv", [0, 0, 0, 0])) != dims(uv):
                n["resized"] += 1
                if mode is None:
                    out.append((el, face, f"texture {key!r} not in the UV table"))
                elif mode == "random" and cornered(key, uv) and (el.path, face) not in rolled:
                    out.append((el, face, f"resized, origin 0,0 on random texture {key!r}"))
                elif mode == "position":
                    if why := placed(el, face, key, uv, rot, "resized"):
                        out.append((el, face, why))
            else:
                n["kept"] += 1
                if mode == "position":
                    if why := placed(el, face, key, uv, rot, "kept"):
                        out.append((el, face, why))
                elif key != str(was.get("texture") or "").lstrip("#"):
                    pass
                elif (el.path, face) not in rolled and (was.get("uv") != uv or was.get("rotation", 0) != rot):
                    why = (f"shipped face changed: uv {was.get('uv')} rotation {was.get('rotation', 0)} now {uv} "
                           f"rotation {rot}")
                    entry = allow.get((bare(el.path), face))
                    if entry is None:
                        out.append((el, face, why))
                    else:
                        allowed.append((el, face, why, entry))
    return out, n, allowed


def face_grid(el, face: str, step: float = GRID) -> np.ndarray:
    """Local points on a face, OUT outward from it."""
    ax = "xyz".index({"north": "z", "south": "z", "east": "x", "west": "x", "up": "y", "down": "y"}[face])
    lo, hi = np.zeros(3), el.size.copy()
    at = el.size[ax] + OUT if face in ("south", "east", "up") else -OUT
    lo[ax] = hi[ax] = at
    return geom.sample_points(lo, hi, step)


def visible(el, face: str, poses: list, solids: list) -> bool:
    """Whether some grid point of the face lies in no other solid in some pose."""
    local = face_grid(el, face)
    for wm in poses:
        w = (wm[el.path] @ np.c_[local, np.ones(len(local))].T).T
        hidden = np.zeros(len(w), bool)
        for o in solids:
            if o is el:
                continue
            loc = (np.linalg.inv(wm[o.path]) @ w.T).T[:, :3]
            hidden |= np.all((loc > -1e-4) & (loc < o.size + 1e-4), axis=1)
            if hidden.all():
                break
        if not hidden.all():
            return True
    return False


def check(sh: Shape, shipped: Shape | None = None, table: dict | None = None, changes=()):
    """(visible faults, all faults, uv faults, uv counts, element count, allowed changes). The last four but the
    element count are empty without a shipped shape and a table."""
    els = [e for e in sh.walk() if np.all(e.size > 1e-9) or (np.any(e.size > 1e-9) and e.raw.get("faces"))]
    solids = [e for e in els if np.all(e.size > 1e-6)]
    found = [(e, f, r) for e in els for f, r in faults(sh, e)]
    poses = [geom.world_matrices(sh)]
    if found:
        for a in sh.animations:
            clip = anim.Clip(a)
            poses += [geom.world_matrices(sh, clip.pose(f)) for f in range(int(a.get("quantityframes", 1)))]
    bad = [(e, f, r) for e, f, r in found if visible(e, f, poses, solids)]
    wrong, n, allowed = ([], {}, []) if shipped is None or table is None else uv_faults(sh, shipped, table, changes)
    return bad, found, wrong, n, len(els), allowed


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape check facecheck", description=__doc__.split("\n")[0])
    ap.add_argument("shape")
    ap.add_argument("shipped", nargs="?", help="the shape the copy was made from")
    ap.add_argument("--table", help="propose.py (its UV = {...}) or a checks JSON with a \"uv\" object; "
                                    "required with SHIPPED")
    a = ap.parse_args(argv)
    if a.shipped and not a.table:
        ap.error("SHIPPED needs --table")
    sh = Shape.load(a.shape)
    shipped = Shape.load(a.shipped) if a.shipped else None
    changes = read_changes(a.table) if a.shipped else []
    paths = {bare(e.path) for e in sh.walk()}
    missing = [c for c in changes if bare(c["element"]) not in paths]
    for c in missing:
        print(f"changes: no element {c['element']}")
    if missing:
        return 2
    bad, found, wrong, n, count, allowed = check(sh, shipped, read_table(a.table) if a.shipped else None, changes)
    for e, f, r in bad:
        print(f"{e.path} {f}: {r}")
    print(f"{count} elements, {6 * count} faces; {len(found)} at fault, {len(bad)} of them visible")
    if shipped is not None:
        for e, f, r in wrong:
            print(f"{e.path} {f}: {r}")
        for e, f, r, c in allowed:
            print(f"{e.path} {f}: {r}; allowed: {c['reason']}")
        used = {(bare(e.path), f) for e, f, _, _ in allowed}
        for c in changes:
            if (bare(c["element"]), c["face"]) not in used:
                print(f"changes: {c['element']} {c['face']} unused, the face is as shipped")
        print(f"uv against {Path(a.shipped).name}: {n['created']} faces created, {n['resized']} resized, "
              f"{n['kept']} kept; {len(wrong)} at fault")
    return 1 if bad or wrong else 0
