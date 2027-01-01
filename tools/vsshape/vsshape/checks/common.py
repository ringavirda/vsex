"""Helpers the checks share: surface samples, point-in-box depth, element references and per-machine specs."""
from __future__ import annotations

import argparse
import json
import math
from pathlib import Path

import numpy as np

from .. import geom
from ..json5 import read_json5
from ..shape import Element, Shape

SOLID = 1e-6


def solid(el: Element) -> bool:
    """A box with volume: every side longer than 1e-6 voxels."""
    return bool(np.all(el.size > SOLID))


def surface_points(size, step: float = 0.25) -> np.ndarray:
    """Local points on a box's six faces, at most `step` apart, corners and edges included, deduplicated."""
    axes = [np.linspace(0, s, max(2, int(math.ceil(s / step)) + 1)) for s in size]
    pts = []
    for fixed in range(3):
        a, b = [i for i in range(3) if i != fixed]
        ga, gb = np.meshgrid(axes[a], axes[b], indexing="ij")
        for v in (0.0, size[fixed]):
            p = np.zeros((ga.size, 3))
            p[:, a], p[:, b], p[:, fixed] = ga.ravel(), gb.ravel(), v
            pts.append(p)
    return np.unique(np.round(np.vstack(pts), 4), axis=0)


def to_world(m: np.ndarray, local: np.ndarray) -> np.ndarray:
    return (m @ np.c_[local, np.ones(len(local))].T).T[:, :3]


def depth_inside(points_w: np.ndarray, m: np.ndarray, size) -> float:
    """The deepest of the world points inside the box of world matrix `m`: its least distance to a face, in
    voxels; negative when every point lies outside, -1.0 for no points."""
    if not len(points_w):
        return -1.0
    loc = (np.linalg.inv(m) @ np.c_[points_w, np.ones(len(points_w))].T).T[:, :3]
    return float(np.minimum(loc, np.asarray(size) - loc).min(axis=1).max())


def inside_any(pts: np.ndarray, els, wm: dict, tol: float = 1e-4) -> np.ndarray:
    """Per world point, whether it lies in some element's box of `els` (posed by `wm`), grown by `tol`."""
    hit = np.zeros(len(pts), bool)
    h = np.c_[pts, np.ones(len(pts))].T
    for el in els:
        loc = (np.linalg.inv(wm[el.path]) @ h).T[:, :3]
        hit |= np.all((loc > -tol) & (loc < el.size + tol), axis=1)
    return hit


def bare(path: str) -> str:
    """The path without a leading "Root/", which a runtime copy's elements carry."""
    return path[5:] if path.startswith("Root/") else path


def under(path: str, ref: str) -> bool:
    """Whether `path` is `ref` or lies in its subtree (whole path segments; a leading Root/ on either is ignored)."""
    p, r = bare(path), bare(ref)
    return p == r or p.startswith(r + "/")


def matches(path: str, ref: str) -> bool:
    """One element reference: "PATH" its subtree, "PATH=" that element alone, "*NAME" every element named NAME
    and its subtree, "*NAME/" the subtrees below them only."""
    if ref.startswith("*"):
        segs = path.split("/")
        return ref[1:-1] in segs[:-1] if ref.endswith("/") else ref[1:] in segs
    if ref.endswith("="):
        return bare(path) == bare(ref[:-1])
    return under(path, ref)


def pick(shape: Shape, refs, leave_out=()) -> list[Element]:
    """Solid elements that `refs` name, less `leave_out` refs. A ref is "PATH" (its subtree), "PATH=" (that
    element alone), "*NAME" (every element so named, with its subtree), "*NAME/" (only what lies below them),
    "PATH#N" (its first N children, each alone) or "-REF" (what REF names, left out)."""
    out, seen = [], set()
    plain = [r for r in refs if "#" not in r and not r.startswith("-")]
    minus = [r[1:] for r in refs if r.startswith("-")] + list(leave_out)
    firsts = []
    for r in refs:
        if "#" in r:
            path, n = r.split("#")
            head = next((e for e in shape.walk() if bare(e.path) == bare(path)), None)
            if head is None:
                raise KeyError(f"no element {path!r}")
            firsts += head.children[:int(n)]
    first_ids = {id(e) for e in firsts}
    for el in list(shape.walk()) + firsts:
        if el.path in seen or not solid(el):
            continue
        if any(matches(el.path, m) for m in minus):
            continue
        if id(el) in first_ids or any(matches(el.path, r) for r in plain):
            out.append(el)
            seen.add(el.path)
    return out


def load_spec(path, section: str):
    """The `section` of a per-machine checks file (JSON), or None when the file has none."""
    data = json.loads(Path(path).read_text(encoding="utf-8"))
    return data.get(section)


def filler_offsets(path, attr: str | None = None) -> list:
    """The `fillerOffsets` entries of a blocktype golden: under `attributes`, or under `attributesByType[attr]`
    when `attr` names that key, as `resolved_golden` reads them, so a golden that names a layout file gives the
    rows that file stands for. A golden without `attributes` or without `fillerOffsets` gives []. Raises KeyError
    when `attr` names a key the golden lacks, LayoutFileError when its layout file is missing or invalid."""
    data = resolved_golden(path, attr)
    block = data["attributesByType"][attr] if attr else data.get("attributes", {})
    return block.get("fillerOffsets", [])


class LayoutFileError(ValueError):
    """A layout file a golden names is missing or invalid: `file`, the `field` of the file or definition that is
    wrong (empty for the file as a whole) and the `problem`."""

    def __init__(self, file: str, field: str, problem: str):
        super().__init__(f"{file}: {field + ': ' if field else ''}{problem}")
        self.file, self.field, self.problem = file, field, problem


_ROW_KEYS = {"x", "y", "z", "behaviors", "allowAttach", "attachFaces", "portFace", "portNetwork"}
_CORNERS = ("x1", "y1", "z1", "x2", "y2", "z2")
_CONSTRUCTION = "ExRightClickConstructable"


def resolved_golden(path, attr: str | None = None) -> dict:
    """A blocktype golden as JSON, with the layout file its `attributes.layout` names read into it: the
    `fillerOffsets`, `principalCell` and `controls` the file stands for, and its elements written into the
    construction's stages. exlib's `BlockLayouts.Resolve`, over JSON.

    `path` is the golden; the layout is looked for from its folder up, in the `assets` of each mod under
    `mods`, `src` or `samples` and of the folder itself, as far as the repository root. With `attr`, the entry
    `attributesByType[attr]` is laid over `attributes` (objects merge, arrays join) and written back whole.
    Boxes are in fractions of the cell and stages are indices, as a golden with no layout holds them;
    `principalCell` is left out when the layout gives the principal no box. A golden that names no layout is
    returned as the file holds it. Raises LayoutFileError when the layout is missing or breaks a rule the
    definition needs; the schema's own checks are exlib's and exshapes'."""
    with open(path, encoding="utf-8") as fh:
        data = json.load(fh)
    block = data.get("attributes") or {}
    if attr:
        block = _merge(block, data["attributesByType"][attr])
    if not isinstance(block, dict) or "layout" not in block:
        return data
    attributes = json.loads(json.dumps(block))
    named = attributes["layout"]
    if not isinstance(named, str):
        raise LayoutFileError(str(named), "attributes.layout", "must be a string")
    stages = next(
        (b.get("properties", {}).get("stages") for b in data.get("entityBehaviors") or data.get("entitybehaviors") or []
         if b.get("name") == _CONSTRUCTION), None)
    _Join(_locate(named, Path(path)), attributes, stages).write()
    if attr:
        data["attributesByType"][attr] = attributes
    else:
        data["attributes"] = attributes
    return data


def _merge(shared, own):
    if isinstance(shared, dict) and isinstance(own, dict):
        return {**{k: _merge(shared[k], own[k]) if k in own else shared[k] for k in shared},
                **{k: v for k, v in own.items() if k not in shared}}
    if isinstance(shared, list) and isinstance(own, list):
        return [*shared, *own]
    return own


def _locate(reference: str, golden: Path) -> Path:
    domain, _, rest = reference.partition(":")
    if not domain or not rest or any(s in ("", "..") for s in rest.split("/")):
        raise LayoutFileError(reference, "attributes.layout", "is not '<domain>:<path>'")
    asset = Path("assets", domain, "layouts", *rest.split("/")).with_suffix(".json")
    for folder in golden.resolve().parents:
        mods = sorted(m for tree in ("mods", "src", "samples") if (folder / tree).is_dir()
                      for m in (folder / tree).iterdir() if m.is_dir())
        for mod in (folder, *mods):
            if (mod / asset).is_file():
                return mod / asset
        if (folder / ".git").exists():
            break
    raise LayoutFileError(f"{domain}:layouts/{rest}.json", "",
                          f"no such file (named by attributes.layout '{reference}' of {golden})")


class _Join:
    def __init__(self, file: Path, attributes: dict, stages: list | None):
        self.file, self.attributes, self.stages = str(file), attributes, stages or []
        self.names: list = []
        self.controls: set = set()
        self.occupied: set = set()

    def fail(self, field: str, problem: str) -> LayoutFileError:
        return LayoutFileError(self.file, field, problem)

    def write(self) -> None:
        a = self.attributes
        for key in ("principalCell", "controls"):
            if a.get(key) is not None:
                raise self.fail(f"attributes.{key}", "stands beside attributes.layout, which holds it")
        rows = self.rows()
        self.stage_names()
        layout = self.read()
        for i, control in enumerate(layout.get("controls", [])):
            if control["id"] in self.controls:
                raise self.fail(f"controls[{i}].id", f"control '{control['id']}' is declared twice")
            self.controls.add(control["id"])
        cells = layout["cells"]
        for i, cell in enumerate(cells):
            at = tuple(cell["at"])
            if at in self.occupied:
                raise self.fail(f"cells[{i}].at", f"cell {at} is listed twice")
            self.occupied.add(at)
        for at in rows:
            if at not in self.occupied:
                raise self.fail("cells", f"has no cell {at}, which the definition's fillerOffsets give a behaviour")
        fillers = []
        for i, cell in enumerate(cells):
            at = tuple(cell["at"])
            boxes = self.row(cell, at, f"cells[{i}]")
            if at == (0, 0, 0):
                if boxes:
                    a["principalCell"] = boxes
                if "attachFaces" in cell:
                    a["principalAttachFaces"] = cell["attachFaces"]
                continue
            row = {"x": at[0], "y": at[1], "z": at[2], **boxes}
            if "attachFaces" in cell:
                beside = rows.get(at, {})
                if "attachFaces" in beside or beside.get("allowAttach") is True:
                    raise self.fail(
                        f"cells {at}.attachFaces",
                        "stands beside the attachFaces or allowAttach of the definition's fillerOffsets row",
                    )
                row["attachFaces"] = cell["attachFaces"]
            for key, value in rows.get(at, {}).items():
                row.setdefault(key, value)
            fillers.append(row)
        del a["layout"]
        a["fillerOffsets"] = fillers
        if self.controls:
            a["controls"] = [self.control(c, f"controls[{i}]") for i, c in enumerate(layout["controls"])]
        if "moving" in layout:
            a["moving"] = layout["moving"]
        self.draw(layout.get("stages", []))

    def rows(self) -> dict:
        found: dict = {}
        node = self.attributes.get("fillerOffsets")
        if node is None:
            return found
        if not isinstance(node, list):
            raise self.fail("attributes.fillerOffsets", "must be an array")
        for i, row in enumerate(node):
            field = f"attributes.fillerOffsets[{i}]"
            if not isinstance(row, dict):
                raise self.fail(field, "must be an object")
            for key in row:
                if key not in _ROW_KEYS:
                    raise self.fail(f"{field}.{key}", "stands beside attributes.layout, which holds a cell's boxes")
            at = (row.get("x", 0), row.get("y", 0), row.get("z", 0))
            if at == (0, 0, 0):
                raise self.fail(field, "is the principal's own cell, which has no filler")
            if at in found:
                raise self.fail(field, f"cell {at} is listed twice")
            found[at] = row
        return found

    def stage_names(self) -> None:
        for i, stage in enumerate(self.stages):
            field = f"{_CONSTRUCTION}.stages[{i}]"
            for key in ("addElements", "removeElements"):
                if stage.get(key) is not None:
                    raise self.fail(f"{field}.{key}", "stands beside attributes.layout, which holds a stage's elements")
            name = stage.get("name")
            if not isinstance(name, str) or not name:
                raise self.fail(f"{field}.name", "is missing; a layout refers to a stage by its name")
            if name in self.names:
                raise self.fail(f"{field}.name", f"stage '{name}' is named twice")
            self.names.append(name)

    def read(self) -> dict:
        try:
            layout = read_json5(self.file)
        except (json.JSONDecodeError, OSError) as e:
            raise self.fail("", str(e)) from e
        if not isinstance(layout, dict) or layout.get("schema") != 1:
            raise self.fail("schema", "must be 1")
        if not isinstance(layout.get("cells"), list):
            raise self.fail("cells", "is required and must be an array")
        return layout

    def declared(self, owner: dict, key: str, field: str) -> str:
        if owner[key] not in self.controls:
            raise self.fail(f"{field}.{key}", f"control '{owner[key]}' is not declared in controls")
        return owner[key]

    def stage(self, owner: dict, key: str, field: str) -> int:
        if owner[key] not in self.names:
            raise self.fail(f"{field}.{key}", f"stage '{owner[key]}' is not a stage of the definition")
        return self.names.index(owner[key])

    def corners(self, six: list, field: str) -> dict:
        if any(six[i] >= six[i + 3] for i in range(3)):
            raise self.fail(field, "has a corner that is not below its opposite")
        return {k: six[i] / 16 for i, k in enumerate(_CORNERS)}

    def spanned(self, box: dict, field: str) -> dict:
        corners = self.corners(box["box"], f"{field}.box")
        start = self.stage(box, "stage", field) if "stage" in box else 0
        if start > 0:
            corners["stage"] = start
        if "until" in box:
            until = self.stage(box, "until", field)
            if "stage" in box and until <= start:
                raise self.fail(f"{field}.until", f"stage '{box['until']}' is not after '{box['stage']}'")
            corners["until"] = until
        return corners

    def row(self, cell: dict, at: tuple, field: str) -> dict:
        emptied = bool(cell.get("emptied"))
        if emptied and (cell.get("collision") or cell.get("selection")):
            raise self.fail(f"{field}.emptied", "cell has collision or selection boxes")
        row: dict = {}
        for key, name in (("collision", "collisionBoxes"), ("selection", "selectionBoxes"), ("particle", "particleCollisionBoxes")):
            if key in cell or (emptied and key != "particle"):
                row[name] = [self.spanned(b, f"{field}.{key}[{i}]") for i, b in enumerate(cell.get(key) or [])]
        if cell.get("controls"):
            row["controls"] = [{"id": self.declared(c, "id", f"{field}.controls[{i}]"),
                                "box": self.spanned(c["box"], f"{field}.controls[{i}].box")}
                               for i, c in enumerate(cell["controls"])]
        if cell.get("doors"):
            row["doors"] = [self.door(d, f"{field}.doors[{i}]") for i, d in enumerate(cell["doors"])]
        if cell.get("reach"):
            row["reach"] = [self.reach(r, at, f"{field}.reach[{i}]") for i, r in enumerate(cell["reach"])]
        return row

    def door(self, door: dict, field: str) -> dict:
        row = {"control": self.declared(door, "control", field)}
        for key in ("opening", "open", "shut"):
            row[key] = [self.corners(b, f"{field}.{key}[{i}]") for i, b in enumerate(door.get(key) or [])]
        row["openCollides"] = bool(door.get("openCollides"))
        if "within" in door:
            row["within"] = self.declared(door, "within", field)
        return row

    def reach(self, reach: dict, origin: tuple, field: str) -> dict:
        by = tuple(reach["at"])
        if by == (0, 0, 0):
            raise self.fail(f"{field}.at", "reaches the cell itself")
        if tuple(o + b for o, b in zip(origin, by)) in self.occupied:
            raise self.fail(f"{field}.at", f"reaches {by} from {origin}, a cell the layout occupies")
        return {**self.row(reach, origin, field), "x": by[0], "y": by[1], "z": by[2]}

    def control(self, control: dict, field: str) -> dict:
        row = {"id": control["id"], "kind": control.get("kind", ""), "alsoIds": control.get("alsoIds", []),
               "stage": self.stage(control, "stage", field) if "stage" in control else 0}
        if "elements" in control:
            row["elements"] = control["elements"]
        return row

    def draw(self, drawn: list) -> None:
        seen: set = set()
        for i, entry in enumerate(drawn):
            at = self.stage(entry, "name", f"stages[{i}]")
            if at in seen:
                raise self.fail(f"stages[{i}].name", f"stage '{entry['name']}' is listed twice")
            seen.add(at)
            self.stages[at]["addElements"] = list(entry["elements"])
            if entry.get("removes"):
                self.stages[at]["removeElements"] = list(entry["removes"])
        for i, name in enumerate(self.names):
            if i not in seen:
                raise self.fail("stages", f"stage '{name}' of the definition has no entry")


def vec(text: str) -> list[float]:
    return [float(v) for v in text.split(",")]


def add_run_args(ap: argparse.ArgumentParser, default_step: float) -> None:
    """--run, --step and --to-last, the pose-run options every posing check takes."""
    ap.add_argument("--run", action="append", default=[],
                    help="pose run: rest, CLIP, CLIP+B+C@F or CLIP@F~N (repeatable; default rest and every clip)")
    ap.add_argument("--step", type=float, default=default_step, help=f"frames between samples (default {default_step:g})")
    ap.add_argument("--to-last", action="store_true", help="sample each clip only to its last keyframe")


def subtree(el: Element):
    """The element and every element under it."""
    stack = [el]
    while stack:
        e = stack.pop()
        yield e
        stack.extend(e.children)


class TurnedSet:
    """Children of one element (or top-level elements) turned about one of its axes through one origin: `members`,
    their parent's axis `k`, their world axis (point `o`, unit `u`) and their distinct turns in degrees mod 360, an
    unturned member's the quarter turn `quarters` maps its path to (0 when absent)."""

    def __init__(self, parent, members, k, o, u, turns, quarters=None):
        self.parent, self.members, self.k, self.o, self.u, self.turns = parent, members, k, o, u, turns
        self.quarters = quarters or {}

    def turn(self, member) -> float:
        if not member.is_rotated():
            return self.quarters.get(member.path, 0.0)
        return turn_mod(member.rot[self.k])

    def leaves(self, member=None) -> list[Element]:
        """The solid elements under `member`, or under every member."""
        return [e for m in ([member] if member is not None else self.members) for e in subtree(m) if solid(e)]


SAME_BOX = 0.05


def turn_mod(deg: float) -> float:
    return round(float(deg) % 360.0, 3) % 360.0


def quarter_turn(c: Element, turned: list[Element], k: int, org) -> float | None:
    """The quarter turn (0, 90, 180 or 270 deg) about axis `k` through `org` at which the unturned `c`'s box lies
    inside a turned member's local box, so turned, grown by SAME_BOX (the same plate drawn unturned, or part of one);
    None when it lies in none."""
    o = np.array(org, dtype=float)
    for q in (0.0, 90.0, 180.0, 270.0):
        m = geom.rotate_by_xyz(*[q if i == k else 0.0 for i in range(3)])[:3, :3]
        for t in turned:
            lo, hi = geom.aabb((m @ (geom.corners(np.eye(4), t.size) + t.frm - o).T).T + o)
            if np.all(c.frm >= lo - SAME_BOX) and np.all(c.to <= hi + SAME_BOX):
                return q
    return None


def turned_sets(sh: Shape, wm: dict, least: int = 3) -> list[TurnedSet]:
    """Every set of sibling elements turned about one and the same axis of their parent through one rotation
    origin (origins that differ only along the axis are one, a turn about an axis not moving with its origin along it),
    at `least` or more distinct turns, at rest. An unturned sibling joins the set at a quarter turn
    (quarter_turn: a turned member's plate drawn unturned at 0, 90, 180 or 270 deg, as a ring's axis plates are);
    siblings turned about two axes join none. A set with no solid element under it is left out."""
    out = []
    for parent, kids in [(None, sh.elements)] + [(e, e.children) for e in sh.walk()]:
        pm = wm[parent.path] if parent is not None else np.eye(4)
        groups: dict = {}
        for c in kids:
            axes = np.flatnonzero(np.abs(c.rot) > 1e-9)
            if len(axes) == 1:
                k = int(axes[0])
                key = tuple(0.0 if i == k else v for i, v in enumerate(np.round(c.origin, 4)))
                groups.setdefault((k, key), [c, []])[1].append(c)
        for (k, _), (first, turned) in groups.items():
            org = tuple(np.round(first.origin, 4))
            quarters = {c.path: q for c in kids if not c.is_rotated()
                        for q in [quarter_turn(c, turned, k, org)] if q is not None}
            plain = [c for c in kids if c.path in quarters]
            turns = sorted({turn_mod(c.rot[k]) for c in turned} | set(quarters.values()))
            if len(turns) < least:
                continue
            u = pm[:3, :3] @ np.eye(3)[k]
            ts = TurnedSet(parent, plain + turned, k, (pm @ np.r_[np.array(org), 1.0])[:3], u / np.linalg.norm(u),
                           turns, quarters)
            if ts.leaves():
                out.append(ts)
    return out
