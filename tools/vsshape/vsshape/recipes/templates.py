"""Owner shapes as templates: a vendored shape is placed at a new position and axis by a proper rotation.

The template is read in absolute coordinates (its parents carry no rotation), every point is mapped by
`M` (a signed axis permutation with determinant +1, so a rotation about a template axis becomes the same
angle about the mapped axis), scaled and translated, then children are re-expressed relative to their
parent's new `from`. Faces are regenerated with uv rects equal to the face sizes.
"""
from __future__ import annotations

import copy
import json
from pathlib import Path

import numpy as np

from .core import Group, _face_dict, abs_from
from ..shape import Element

DATA = Path(__file__).with_name("data")

# canonical (x, y, z) -> target: cyclic permutations for parts whose only orientation is their axis
CYCLIC = {
    "z": np.eye(3),
    "x": np.array([[0, 0, 1], [1, 0, 0], [0, 1, 0]], float),   # ez -> ex, ex -> ey, ey -> ez
    "y": np.array([[0, 1, 0], [0, 0, 1], [1, 0, 0]], float),   # ez -> ey, ex -> ez, ey -> ex
}
# canonical z axis -> target axis while keeping +y up (rotations about y)
UPRIGHT = {
    "z": np.eye(3),
    "x": np.array([[0, 0, 1], [0, 1, 0], [-1, 0, 0]], float),  # R_y(+90): ez -> ex, ex -> -ez
}


def load_template(name: str) -> dict:
    with open(DATA / f"{name}.json", encoding="utf-8") as fh:
        return json.load(fh)


def _abs_nodes(node: dict, base: np.ndarray, out: list, parent_index: int | None) -> None:
    frm = np.asarray(node["from"], float) + base
    to = np.asarray(node["to"], float) + base
    origin = np.asarray(node.get("rotationOrigin", node["from"]), float) + base
    rot = np.array([float(node.get("rotation" + a, 0) or 0) for a in "XYZ"])
    idx = len(out)
    out.append({"name": node["name"], "from": frm, "to": to, "origin": origin, "rot": rot,
                "tex": _first_texture(node), "parent": parent_index})
    for c in node.get("children") or []:
        _abs_nodes(c, frm, out, idx)


def _first_texture(node: dict) -> str:
    for f in (node.get("faces") or {}).values():
        t = str(f.get("texture", ""))
        if t:
            return t.lstrip("#")
    return ""


def import_template(g: Group, name: str, template: str, canon_point, target_point, matrix: np.ndarray,
                    scale: float = 1.0, tex_map: dict | None = None, root_origin=None,
                    parent: Element | None = None) -> Element:
    """Places the template's root element (and its subtree) so that `canon_point` lands on `target_point`.

    `matrix` maps template coordinates to target coordinates (determinant +1). `tex_map` renames texture
    keys; a key not in the map is kept. `root_origin`, when given, becomes the root's rotationOrigin in
    target coordinates (the axis an animation spins the part about). Names are prefixed with `name`.
    """
    if abs(np.linalg.det(matrix) - 1.0) > 1e-9:
        raise ValueError("template matrix must be a proper rotation (determinant +1)")
    tpl = load_template(template)
    canon_point = np.asarray(canon_point, float)
    target_point = np.asarray(target_point, float)
    tex_map = tex_map or {}
    nodes: list[dict] = []
    _abs_nodes(copy.deepcopy(tpl["elements"][0]), np.zeros(3), nodes, None)

    def mapped(p):
        return matrix @ ((np.asarray(p, float) - canon_point) * scale) + target_point

    # rotation about template axis k by theta -> about the image axis by +-theta
    def map_rot(rot):
        out = np.zeros(3)
        for k in range(3):
            if abs(rot[k]) < 1e-9:
                continue
            img = matrix[:, k]
            j = int(np.argmax(np.abs(img)))
            out[j] += rot[k] * np.sign(img[j])
        return out

    new: list[dict] = []
    for n in nodes:
        a, b = mapped(n["from"]), mapped(n["to"])
        frm, to = np.minimum(a, b), np.maximum(a, b)
        new.append({"name": f"{name}{n['name']}", "from": frm, "to": to, "origin": mapped(n["origin"]),
                    "rot": map_rot(n["rot"]), "tex": tex_map.get(n["tex"], n["tex"]), "parent": n["parent"],
                    "children": []})
    for i, n in enumerate(new):
        if n["parent"] is not None:
            new[n["parent"]]["children"].append(i)

    def to_raw(i: int, parent_from: np.ndarray) -> dict:
        n = new[i]
        raw = {"name": n["name"], "from": (n["from"] - parent_from).tolist(), "to": (n["to"] - parent_from).tolist(),
               "rotationOrigin": (n["origin"] - parent_from).tolist()}
        if np.any(np.abs(n["rot"]) > 1e-9):
            raw["rotationX"], raw["rotationY"], raw["rotationZ"] = (float(v) for v in n["rot"])
        raw["faces"] = _face_dict(n["to"] - n["from"], n["tex"], None)
        raw["children"] = [to_raw(c, n["from"]) for c in n["children"]]
        return raw

    # a child's coordinates are relative to its parent's `from`, so the root is re-based on the parent
    # chain's absolute origin (valid while no ancestor is rotated, as for the group and root recipes)
    base = abs_from(parent) if parent is not None else np.zeros(3)
    raw = to_raw(0, base)
    if root_origin is not None:
        raw["rotationOrigin"] = [float(v) for v in (np.asarray(root_origin, float) - base)]
    return g.add_raw(raw, parent=parent)
