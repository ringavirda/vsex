"""Element builder: groups, cubes and children with correct uv rects and explicit rotation origins.

A `Group` is a zero-size top-level element (from = to = [0,0,0]); because it sits at the
world origin and carries no rotation, coordinates passed to `Group.cube` are world coordinates
even though the file stores them as the group's children (relative to the group's own `from`,
which is [0,0,0]). `Group.child` stores coordinates exactly as given, relative to the parent
element's `from`, matching the file format.
"""
from __future__ import annotations

from pathlib import Path

import numpy as np

from .. import geom
from ..shape import Element, Shape
from ..shape import _build as _build_element

FACES = geom.FACES


def _face_dict(size: np.ndarray, tex: str, which) -> dict:
    which = which if which is not None else FACES
    out = {}
    for face in which:
        ua, va = geom.FACE_UV_AXES[face]
        out[face] = {"texture": f"#{tex}", "uv": [0.0, 0.0, float(size[ua]), float(size[va])]}
    return out


def abs_from(el: Element) -> np.ndarray:
    """Sums `frm` up the parent chain. Only meaningful when no ancestor is rotated."""
    total = np.zeros(3)
    cur: Element | None = el
    while cur is not None:
        total = total + cur.frm
        cur = cur.parent
    return total


class Group:
    def __init__(self, name: str, builder: "Builder"):
        self.name = name
        self.builder = builder
        self.raw = {"name": name, "from": [0.0, 0.0, 0.0], "to": [0.0, 0.0, 0.0], "faces": {}, "children": []}
        self.el = _build_element(self.raw, None, "")
        self.elements: list[Element] = []

    def cube(self, name, frm, to, tex, faces=None, rotation=None, origin=None) -> Element:
        return self._make(self.raw, self.el, self.name, name, frm, to, tex, faces, rotation, origin)

    def child(self, parent: Element, name, frm, to, tex, faces=None, rotation=None, origin=None) -> Element:
        return self._make(parent.raw, parent, parent.path, name, frm, to, tex, faces, rotation, origin)

    def cube_abs_child(self, parent: Element, name, frm_abs, to_abs, tex, faces=None, rotation=None, origin_abs=None) -> Element:
        """As `child`, but `frm_abs`/`to_abs`/`origin_abs` are world coordinates, valid only when
        the chain from `parent` up to its group has no rotated ancestor."""
        base = abs_from(parent)
        frm = np.asarray(frm_abs, float) - base
        to = np.asarray(to_abs, float) - base
        origin = None if origin_abs is None else np.asarray(origin_abs, float) - base
        return self.child(parent, name, frm, to, tex, faces=faces, rotation=rotation, origin=origin)

    def add_raw(self, raw: dict, parent: Element | None = None) -> Element:
        """Attaches a prepared element subtree (raw dicts with `name`, `from`, `to`, faces, children) under
        `parent` or the group itself, registering every name; returns the attached root's Element view."""
        parent_raw = self.raw if parent is None else parent.raw
        parent_el = self.el if parent is None else parent
        prefix = self.name if parent is None else parent.path

        def register(node: dict) -> None:
            self.builder._check_name(node["name"])
            for c in node.get("children", []) or []:
                register(c)

        register(raw)
        parent_raw.setdefault("children", []).append(raw)
        el = _build_element(raw, parent_el, prefix)
        stack = [el]
        while stack:
            cur = stack.pop()
            if cur.is_leaf():
                self.elements.append(cur)
            stack.extend(cur.children)
        return el

    def _make(self, parent_raw, parent_el, prefix, name, frm, to, tex, faces, rotation, origin) -> Element:
        self.builder._check_name(name)
        frm = np.asarray(frm, float)
        to = np.asarray(to, float)
        raw: dict = {"name": name, "from": frm.tolist(), "to": to.tolist()}
        if rotation is not None:
            rx, ry, rz = rotation
            if origin is None:
                raise ValueError(f"element {name!r} is rotated but has no rotationOrigin")
            raw["rotationX"] = float(rx)
            raw["rotationY"] = float(ry)
            raw["rotationZ"] = float(rz)
            raw["rotationOrigin"] = [float(v) for v in origin]
        else:
            raw["rotationOrigin"] = [float(v) for v in (origin if origin is not None else frm)]
        raw["faces"] = _face_dict(to - frm, tex, faces)
        raw["children"] = []
        parent_raw["children"].append(raw)
        el = _build_element(raw, parent_el, prefix)
        self.elements.append(el)
        self.builder._register(el)
        return el


class Builder:
    def __init__(self, textures: dict[str, str]):
        self.textures = dict(textures)
        self.groups: list[Group] = []
        self._animations: list[dict] = []
        self._names: set[str] = set()

    def _check_name(self, name: str) -> None:
        if name in self._names:
            raise ValueError(f"duplicate element name: {name!r}")
        self._names.add(name)

    def _register(self, el: Element) -> None:
        pass

    def group(self, name: str) -> Group:
        g = Group(name, self)
        self.groups.append(g)
        return g

    def add_animation(self, anim: dict) -> None:
        self._animations.append(anim)

    def to_shape(self) -> Shape:
        raw = {
            "editor": {"collapsedPaths": "", "allAngles": False, "entityTextureMode": False},
            "textureWidth": 16,
            "textureHeight": 16,
            "textureSizes": {},
            "textures": dict(self.textures),
            "elements": [g.raw for g in self.groups],
            "animations": list(self._animations),
        }
        return Shape(raw)

    def write(self, path, editor: bool = True) -> Shape:
        shape = self.to_shape()
        if not editor:
            shape.raw.pop("editor", None)
            shape.raw.pop("textureSizes", None)
        shape.save(Path(path))
        return shape


def _leaf_pool(builder_or_elements) -> list[Element]:
    if isinstance(builder_or_elements, Builder):
        out: list[Element] = []
        for g in builder_or_elements.groups:
            out.extend(g.elements)
        return out
    if isinstance(builder_or_elements, Group):
        return list(builder_or_elements.elements)
    if isinstance(builder_or_elements, Element):
        return [builder_or_elements]
    return list(builder_or_elements)


def split_oversize(builder_or_elements) -> None:
    """Cuts any cube with an extent over 16 units into pieces <= 16 along the longest axis.

    Re-checks every piece so a 47x47 slab is cut on both axes. Requires each oversize element to
    have a parent (its raw dict must live inside a `children` list to be replaced); a top-level
    element with no container raises ValueError. Pieces are named `<name>_s<k>`; children of a
    split cube stay attached to the first piece.
    """
    pool = _leaf_pool(builder_or_elements)
    for el in pool:
        _split_one(el)


def _split_one(el: Element) -> None:
    size = el.size
    over = [a for a in range(3) if size[a] > 16.0 + 1e-9]
    if not over:
        return
    if el.parent is None:
        raise ValueError(f"element {el.name!r} exceeds 16 units but has no parent to split into")
    axis = max(over, key=lambda a: size[a])
    n = int(np.ceil(size[axis] / 16.0))
    step = size[axis] / n
    container = el.parent.raw["children"]
    idx = next(i for i, r in enumerate(container) if r is el.raw)
    pieces = []
    for k in range(n):
        raw = dict(el.raw)
        frm = list(el.raw["from"])
        to = list(el.raw["to"])
        frm[axis] = el.raw["from"][axis] + step * k
        to[axis] = el.raw["from"][axis] + step * (k + 1)
        raw = {**el.raw, "from": frm, "to": to, "name": f"{el.name}_s{k}"}
        piece_size = np.asarray(to, float) - np.asarray(frm, float)
        raw["faces"] = _face_dict(piece_size, _tex_of(el.raw["faces"]), list(el.raw["faces"].keys()))
        if k == 0:
            raw["children"] = list(el.raw.get("children") or [])
        else:
            raw["children"] = []
        if "rotationOrigin" in el.raw:
            raw["rotationOrigin"] = list(el.raw["rotationOrigin"])
        pieces.append(raw)
    container[idx:idx + 1] = pieces
    # rebuild Element views for the new pieces and re-check each one (a 47x47x2 slab needs both axes cut)
    new_els = [_build_element(r, el.parent, el.parent.path) for r in pieces]
    for ne in new_els:
        _split_one(ne)


def _tex_of(faces: dict) -> str:
    for spec in faces.values():
        return str(spec.get("texture", "")).lstrip("#")
    return ""
