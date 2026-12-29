"""Shape file model.

A shape is a tree of elements. A child's `from`, `to` and `rotationOrigin` are relative to its parent's
`from`; nothing here converts them, `geom` does. `Shape.raw` keeps the parsed JSON so a save reproduces
what Model Creator wrote, and `edit_number` changes one number in a file without touching any other byte.
"""
from __future__ import annotations

import collections
import json
import re
from dataclasses import dataclass, field
from pathlib import Path
from typing import Iterator

import numpy as np


@dataclass
class Element:
    name: str
    frm: np.ndarray
    to: np.ndarray
    origin: np.ndarray
    rot: np.ndarray
    faces: dict
    children: list["Element"]
    raw: dict
    path: str   # parent path + "/" + name; the 2nd and later sibling of one name end "#2", "#3", so every path is unique
    parent: "Element | None" = field(default=None, repr=False)

    @property
    def size(self) -> np.ndarray:
        return self.to - self.frm

    def is_leaf(self) -> bool:
        """Draws faces: has enabled faces and a non-zero size (Model Creator writes faces on zero-size groups too)."""
        return bool(self.faces) and bool(np.any(self.size > 1e-9))

    def is_rotated(self) -> bool:
        return bool(np.any(np.abs(self.rot) > 1e-9))


def _vec(v, default):
    return np.array(v if v is not None else default, dtype=float)


def _build_siblings(raws: list, parent: Element | None, prefix: str) -> list[Element]:
    seen: dict[str, int] = {}
    out = []
    for raw in raws:
        name = str(raw.get("name", "?"))
        seen[name] = seen.get(name, 0) + 1
        out.append(_build(raw, parent, prefix, seen[name]))
    return out


def _build(raw: dict, parent: Element | None, prefix: str, nth: int = 1) -> Element:
    frm = _vec(raw.get("from"), [0, 0, 0])
    el = Element(
        name=str(raw.get("name", "?")),
        frm=frm,
        to=_vec(raw.get("to"), [0, 0, 0]),
        origin=_vec(raw.get("rotationOrigin"), frm),
        rot=np.array([float(raw.get("rotation" + a, 0) or 0) for a in "XYZ"]),
        faces={k: v for k, v in (raw.get("faces") or {}).items() if v.get("enabled", True)},
        children=[],
        raw=raw,
        path=(prefix + "/" if prefix else "") + str(raw.get("name", "?")) + (f"#{nth}" if nth > 1 else ""),
        parent=parent,
    )
    el.children = _build_siblings(raw.get("children") or [], el, el.path)
    return el


def is_texture_key(value: str) -> bool:
    """A library-form `textures` value: a registry key, with neither `/` nor `:`."""
    return bool(value) and "/" not in value and ":" not in value


def find_registry(path: Path) -> dict | None:
    """The parsed `shapetool.json` of the nearest ancestor of `path`, None when there is none."""
    from .json5 import read_json5
    for d in Path(path).resolve().parents:
        f = d / "shapetool.json"
        if f.is_file():
            return read_json5(f)
    return None


def editable_path(registry: dict, key: str) -> str | None:
    """The editable path of registry row `key` with each `{variant}` placeholder filled by its editable value, None when the registry has no such row."""
    row = (registry.get("textures") or {}).get(key)
    if not row:
        return None
    out = row["editable"]
    for name, v in (row.get("variants") or {}).items():
        out = out.replace("{" + name + "}", v["editable"])
    return out


def resolve_textures(textures: dict, path: Path | None) -> dict[str, str]:
    """`textures` with every library-form value replaced by its registry row's editable path; a value the registry lacks, or all of them when no registry lies above `path`, are kept."""
    out = dict(textures)
    keys = [k for k, v in out.items() if is_texture_key(v)]
    registry = find_registry(path) if keys and path else None
    if registry:
        for k in keys:
            out[k] = editable_path(registry, out[k]) or out[k]
    return out


class Shape:
    def __init__(self, raw: dict, path: Path | None = None):
        self.raw = raw
        self.path = Path(path) if path else None
        self.textures: dict[str, str] = resolve_textures(raw.get("textures") or {}, self.path)
        self.elements: list[Element] = _build_siblings(raw.get("elements") or [], None, "")
        self.animations: list[dict] = list(raw.get("animations") or [])

    @classmethod
    def load(cls, path) -> "Shape":
        with open(path, encoding="utf-8") as fh:
            raw = json.load(fh, object_pairs_hook=collections.OrderedDict)
        return cls(raw, Path(path))

    def walk(self) -> Iterator[Element]:
        stack = list(reversed(self.elements))
        while stack:
            el = stack.pop()
            yield el
            stack.extend(reversed(el.children))

    def leaves(self) -> list[Element]:
        return [e for e in self.walk() if e.is_leaf()]

    def find(self, name_or_path: str) -> Element | None:
        for el in self.walk():
            if el.path == name_or_path:
                return el
        for el in self.walk():
            if el.name == name_or_path:
                return el
        return None

    def save(self, path) -> None:
        """Writes the raw tree in Model Creator layout: tab indentation, one value per line."""
        with open(path, "w", encoding="utf-8", newline="\n") as fh:
            json.dump(self.raw, fh, indent="\t", ensure_ascii=False)
            fh.write("\n")


_NUM = r"-?[0-9]+(?:\.[0-9]+)?(?:[eE][-+]?[0-9]+)?"


def _object_span(text: str, name_pos: int) -> tuple[int, int]:
    start = text.rfind("{", 0, name_pos)
    depth = 0
    i = start
    while i < len(text):
        c = text[i]
        if c == '"':
            i = text.find('"', i + 1)
            while text[i - 1] == "\\":
                i = text.find('"', i + 1)
        elif c == "{":
            depth += 1
        elif c == "}":
            depth -= 1
            if depth == 0:
                return start, i + 1
        i += 1
    raise ValueError("unbalanced braces")


def edit_number(path, element_name: str, key: str, value: float) -> None:
    """Sets a numeric key that sits directly on the named element, leaving every other byte as it was.

    The key must already exist on that element; a missing key raises KeyError. Nested objects (faces,
    children) are masked so a child's key of the same name is never touched.
    """
    text = Path(path).read_text(encoding="utf-8")
    m = re.search(r'"name"\s*:\s*"%s"' % re.escape(element_name), text)
    if not m:
        raise KeyError(f"no element named {element_name!r} in {path}")
    a, b = _object_span(text, m.start())
    obj = text[a:b]
    depth = 0
    masked = []
    for c in obj:
        if c in "{[":
            depth += 1
        masked.append(c if depth <= 1 else " ")
        if c in "}]":
            depth -= 1
    km = re.search(r'("%s"\s*:\s*)(%s)' % (re.escape(key), _NUM), "".join(masked))
    if not km:
        raise KeyError(f"element {element_name!r} has no numeric key {key!r}")
    s, e = km.span(2)
    rendered = repr(float(value)) if isinstance(value, float) or "." in km.group(2) else str(value)
    text = text[:a] + obj[:s] + rendered + obj[e:] + text[b:]
    json.loads(text)
    Path(path).write_text(text, encoding="utf-8", newline="\n")
