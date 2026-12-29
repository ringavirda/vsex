"""Layout files (`layouts/<group>/<name>.json`, exlib's build/schemas/layout.1.json) from the rows a block has today.

`vsshape layout to-asset SOURCE --stages A,B,C [--definition FILE] [--type KEY] [--out FILE]`

SOURCE is a blocktype golden, which holds a `*Boxes.cs` table as the definition writes it out, or a planned layout
(`layout-recap/1`), whose controls are the ones a box, door or track carries (a track
is not written: its boxes go in the file's `moving`). A golden that already names a layout
file is read through it. The construction's elements come from the golden, or from --definition beside a plan.
--stages names the construction's stages in order, one name each. --type merges attributesByType[KEY] over the
golden's attributes. The file goes to --out, or to standard output.

What stays in the definition is printed on standard error: the fillerOffsets rows holding what a cell does, and any
difference between the shape's selectiveElements and the first stage's elements, which the game refuses.
Exit 2 is a bad source: another schema, a stage count that differs, a key no layout holds.
"""
from __future__ import annotations

import argparse
import copy
import json
import sys
from pathlib import Path

from .checks.common import resolved_golden

CORNERS = ("x1", "y1", "z1", "x2", "y2", "z2")
BEHAVIOUR = ("behaviors", "allowAttach", "attachFaces", "portFace", "portNetwork")
LISTS = {"collisionBoxes": "collision", "selectionBoxes": "selection", "particleCollisionBoxes": "particle"}
SINGLE = {"collisionBox": "collision", "selectionBox": "selection"}
CONSTRUCTION = "ExRightClickConstructable"


class SourceError(Exception):
    pass


def number(v):
    return int(v) if v == int(v) else v


def six(box: dict) -> list:
    return [number(box[k] * 16) for k in CORNERS]


def stage_name(index: int, stages: list, where: str) -> str:
    if not 0 <= index < len(stages):
        raise SourceError(f"{where}: stage {index} has no name; --stages gives {len(stages)}")
    return stages[index]


def spanned(box: dict, stages: list, where: str) -> dict:
    extra = set(box) - {*CORNERS, "stage", "until"}
    if extra:
        raise SourceError(f"{where}: a box holds {', '.join(sorted(extra))}")
    out = {"box": six(box)}
    if box.get("stage"):
        out["stage"] = stage_name(box["stage"], stages, where)
    if "until" in box:
        out["until"] = stage_name(box["until"], stages, where)
    return out


def body(row: dict, stages: list, where: str) -> dict:
    known = {"x", "y", "z", "controls", "doors", "reach", *LISTS, *SINGLE, *BEHAVIOUR}
    extra = set(row) - known
    if extra:
        raise SourceError(f"{where}: no layout key for {', '.join(sorted(extra))}")
    out = {}
    for key, name in SINGLE.items():
        if key in row:
            out[name] = [spanned(row[key], stages, where)]
    for key, name in LISTS.items():
        if key in row:
            out[name] = [spanned(b, stages, where) for b in row[key]]
    if row.get("controls"):
        out["controls"] = [{"id": c["id"], "box": spanned(c["box"], stages, where)} for c in row["controls"]]
    if row.get("doors"):
        out["doors"] = [door(d) for d in row["doors"]]
    if row.get("reach"):
        out["reach"] = [{"at": place(r), **body(r, stages, where)} for r in row["reach"]]
    return out


def door(d: dict) -> dict:
    out = {"control": d["control"], **{k: [six(b) for b in d.get(k) or []] for k in ("shut", "open", "opening")}}
    if d.get("openCollides"):
        out["openCollides"] = True
    if d.get("within"):
        out["within"] = d["within"]
    return out


def place(row: dict) -> list:
    return [int(row.get(k, 0)) for k in "xyz"]


def element(ref: str) -> str:
    """A plan's element reference as a layout's path, which starts at a top-level element."""
    minus = "-" if ref.startswith("-") else ""
    return minus + ref[len(minus):].removeprefix("Root/")


def control(c: dict, stages: list) -> dict:
    out = {"id": c["id"]}
    if c.get("kind"):
        out["kind"] = c["kind"]
    if c.get("alsoIds"):
        out["alsoIds"] = c["alsoIds"]
    if c.get("stage"):
        out["stage"] = stage_name(c["stage"], stages, f"control {c['id']}")
    if c.get("elements"):
        out["elements"] = [element(e) for e in c["elements"]]
    if c.get("track"):
        print(f"control {c['id']}: its boxes go in `moving`, written by hand", file=sys.stderr)
    return out


def plan_attributes(plan: dict) -> dict:
    """A plan as definition attributes: the boxes a later control brings carry its stage, and a control no box,
    door or track carries is left out. A tracked control keeps its `track`, which `control` reports and does not write."""
    from vsshape.layout import staged_controls

    planned = plan["planned"]
    stages = {c["id"]: int(c.get("stage", 0)) for c in planned["controls"]}

    def staged(row: dict) -> dict:
        row = copy.deepcopy(row)
        held = staged_controls(row, stages)
        owned = [(copy.copy(c["box"]), held[c["id"]]) for c in row.get("controls", []) if c["id"] in held]
        if "selectionBoxes" in row:
            row["selectionBoxes"] = [b for b in row["selectionBoxes"] if all(b != o for o, _ in owned)]
        for b in row.get("collisionBoxes") or []:
            stage = next((s for o, s in owned if o == b), 0)
            if stage:
                b["stage"] = stage
        for c in row.get("controls", []):
            if c["id"] in held:
                c["box"]["stage"] = held[c["id"]]
        return row

    fillers = [staged(r) for r in plan["attributes"].get("fillerOffsets") or []]
    principal = staged(planned.get("principal") or {})
    carried = {c["id"] for r in [principal, *fillers] for c in r.get("controls", [])}
    carried |= {d["control"] for r in [principal, *fillers] for d in r.get("doors", [])}
    controls = []
    for c in planned["controls"]:
        tracked = isinstance(c.get("track"), dict)
        if c["id"] in carried or tracked:
            row = {k: c[k] for k in ("id", "kind", "alsoIds", "stage", "elements") if k in c}
            if tracked:
                row["track"] = {"rest": c["track"]["box"], "clips": c["track"]["keys"]}
            controls.append(row)
    return {"fillerOffsets": fillers, "principalCell": principal, "controls": controls}


def construction(definition: dict | None) -> list:
    for b in (definition or {}).get("entityBehaviors") or []:
        if b.get("name") == CONSTRUCTION:
            return b["properties"].get("stages") or []
    return []


def to_asset(attributes: dict, built: list, names: list) -> dict:
    """The layout file of a block's attributes and its construction's stage rows."""
    if len(names) != len(built):
        raise SourceError(f"the construction has {len(built)} stages, --stages names {len(names)}")
    if len(set(names)) != len(names) or "" in names:
        raise SourceError("--stages needs one name a stage, each its own")
    rows = [{**(attributes.get("principalCell") or {}), "x": 0, "y": 0, "z": 0}, *(attributes.get("fillerOffsets") or [])]
    cells = []
    for row in rows:
        at = place(row)
        cell = body(row, names, f"cell {tuple(at)}")
        cells.append({"at": at, **cell})
    out = {"schema": 1}
    if attributes.get("controls"):
        out["controls"] = [control(c, names) for c in attributes["controls"]]
    if built:
        out["stages"] = []
        for name, stage in zip(names, built):
            drawn = {"name": name, "elements": stage.get("addElements") or []}
            if stage.get("removeElements"):
                drawn["removes"] = stage["removeElements"]
            out["stages"].append(drawn)
    out["cells"] = cells
    return out


MEASURED = ("collision", "selection", "particle", "controls", "doors")
CONTROL_KEYS = ("kind", "alsoIds", "stage", "elements")


def rounded(node):
    """`node` with every number at the 4 decimals a plan writes."""
    if isinstance(node, float):
        value = round(node, 4)
        return int(value) if value.is_integer() else value
    if isinstance(node, list):
        return [rounded(v) for v in node]
    if isinstance(node, dict):
        return {k: rounded(v) for k, v in node.items()}
    return node


def comparable(key: str, value):
    """A cell or control value with box order, empty entries and digits past the fourth decimal set aside."""
    if key == "collision" and value is None:
        value = [{"box": [0, 0, 0, 16, 16, 16]}]
    if key == "doors":
        value = [{k: v for k, v in d.items() if v} for d in value or []]
    if key in MEASURED:
        return sorted(json.dumps(rounded(v), sort_keys=True) for v in value or [])
    return rounded(value)


def pinned_list(key: str, value: list) -> bool:
    if key == "controls":
        return any(c["box"].get("pinned") for c in value)
    return any(b.get("pinned") for b in value if key != "doors")


def remeasured(layout: dict, attributes: dict) -> tuple[dict, list[str]]:
    """(`layout` with its unmarked values taken from a plan's `attributes`, a line per value that differs). A cell
    marked `pinned` or `emptied` and a box list holding a `pinned` box stand, as does a control's `stage` where the
    plan's control carries none. Raises SourceError."""
    names = [s["name"] for s in layout.get("stages", [])]
    measured = {}
    for row in [{**(attributes.get("principalCell") or {}), "x": 0, "y": 0, "z": 0}, *(attributes.get("fillerOffsets") or [])]:
        row = {k: v for k, v in row.items() if k not in BEHAVIOUR}
        measured[tuple(place(row))] = body(row, names, f"cell {tuple(place(row))}")
    changed, cells = [], []
    for held in layout["cells"]:
        at = tuple(held["at"])
        new = measured.pop(at, None)
        if held.get("pinned") or held.get("emptied"):
            cells.append(held)
            continue
        if new is None:
            changed.append(f"cell {at} is no longer measured")
            continue
        cell = dict(held)
        for key in MEASURED:
            if pinned_list(key, held.get(key, [])) or comparable(key, held.get(key)) == comparable(key, new.get(key)):
                continue
            changed.append(f"cell {at} {key}")
            if key in new:
                cell[key] = new[key]
            else:
                del cell[key]
        cells.append(cell)
    for at, new in measured.items():
        changed.append(f"cell {at} is new")
        cells.append({"at": list(at), **new})
    out = {**layout, "cells": cells}
    found = {c["id"]: control(c, names) for c in attributes.get("controls") or []}
    controls = []
    for held in layout.get("controls", []):
        new = found.pop(held["id"], None)
        if new is not None:
            differs = [k for k in CONTROL_KEYS if (k != "stage" or k in new)
                       and comparable(k, held.get(k)) != comparable(k, new.get(k))]
            changed += [f"control {held['id']} {k}" for k in differs]
            held = {k: v for k, v in {**held, **{k: new.get(k) for k in differs}}.items() if v is not None}
        controls.append(held)
    for new in found.values():
        changed.append(f"control {new['id']} is new")
        controls.append(new)
    if controls:
        out["controls"] = controls
    return out, changed


def text_of(node, pad: str = "") -> str:
    """JSON at two spaces, a node that fits the line on one."""
    flat = json.dumps(node)
    if len(pad) + len(flat) <= 80 or not isinstance(node, (dict, list)) or not node:
        return flat
    inner = pad + "  "
    if isinstance(node, dict):
        return "{\n" + ",\n".join(f"{inner}{json.dumps(k)}: {text_of(v, inner)}" for k, v in node.items()) + f"\n{pad}}}"
    return "[\n" + ",\n".join(inner + text_of(v, inner) for v in node) + f"\n{pad}]"


def left_behind(attributes: dict, definition: dict | None, built: list) -> list[str]:
    """What the definition keeps or has to change, a line each."""
    lines = []
    for row in attributes.get("fillerOffsets") or []:
        kept = {k: row[k] for k in BEHAVIOUR if k in row}
        if kept:
            lines.append(f"definition keeps {tuple(place(row))}: {json.dumps(kept)}")
    if not built:
        return lines
    first = {e + "/*" for e in built[0].get("addElements") or []}
    shapes = [(definition or {}).get("shape") or {}, *((definition or {}).get("shapebytype") or {}).values()]
    for drawn in {tuple(s["selectiveElements"]) for s in shapes if s.get("selectiveElements")}:
        if set(drawn) != first:
            lines.append(
                f"selectiveElements differ from the first stage: only the shape {sorted(set(drawn) - first)}, "
                f"only the stage {sorted(first - set(drawn))}"
            )
    return lines


def run(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape layout to-asset")
    ap.add_argument("source")
    ap.add_argument("--stages", default="")
    ap.add_argument("--definition")
    ap.add_argument("--type")
    ap.add_argument("--out")
    a = ap.parse_args(argv)
    try:
        source = json.loads(Path(a.source).read_text(encoding="utf-8"))
        definition = json.loads(Path(a.definition).read_text(encoding="utf-8")) if a.definition else None
        if "schema" in source:
            if source["schema"] != "layout-recap/1":
                raise SourceError(f"{a.source}: schema is {source['schema']!r}, not 'layout-recap/1'")
            attributes = plan_attributes(source)
        else:
            definition = resolved_golden(a.source, a.type)
            attributes = dict(definition.get("attributes") or {})
            if a.type:
                attributes.update(definition["attributesByType"][a.type])
            attributes.pop("layout", None)
        built = construction(definition)
        names = a.stages.split(",") if a.stages else []
        text = text_of(to_asset(attributes, built, names)) + "\n"
    except KeyError as ex:
        print(f"{a.source}: no {ex}", file=sys.stderr)
        return 2
    except (SourceError, OSError, ValueError) as ex:
        print(ex, file=sys.stderr)
        return 2
    for line in left_behind(attributes, definition, built):
        print(line, file=sys.stderr)
    if a.out:
        Path(a.out).parent.mkdir(parents=True, exist_ok=True)
        Path(a.out).write_text(text, encoding="utf-8")
    else:
        sys.stdout.write(text)
    return 0
