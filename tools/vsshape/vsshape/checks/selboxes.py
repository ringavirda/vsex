"""A layout spec's control judgement as a lane check: the plan the copy needs now, built in memory, against the
written plan.

usage: vsshape check selboxes SPEC [--plan FILE] [--exmods DIR]
SPEC is a `vsshape layout` spec. The plan is built with `layout.build` and nothing is written. One line per fault:
  interactable PATH  a drawn element named like an instrument or work place that no control names
  unclaimed PATH     a moved element named like a control that no control or ignoreControls entry names; `layout
                     measure` exits 0 on these, this check does not
  failure TEXT       a box failure of the built plan, multi-cell or oneCell
  plan differs       a cell whose selectionBoxes, controls or doors differ from the written plan, exactly, no tolerance
  no plan            the written plan (--plan, else the spec's out) is missing, or the spec has no out to read
Collision rows (`uncovered`), doors and the collision a control excludes are not judged. The tree root is --exmods,
else VSSHAPE_EXMODS, else the nearest folder holding exmod.json, from the working directory up. Exits 1 naming each fault, 2 on a spec that cannot be built.
"""
from __future__ import annotations

import argparse
import json
from pathlib import Path

from .. import layout

KEYS = ("selectionBoxes", "controls", "doors")


def cells_of(plan: dict) -> dict:
    cells = dict(layout.plan_entries(plan))
    cells[(0, 0, 0)] = plan["planned"]["principal"]
    return cells


def plan_faults(built: dict, written: dict) -> list[str]:
    a, b = cells_of(built), cells_of(written)
    faults = []
    for at in sorted(set(a) | set(b)):
        differ = [k for k in KEYS if a.get(at, {}).get(k) != b.get(at, {}).get(k)]
        if differ:
            faults.append(f"plan differs at ({at[0]}, {at[1]}, {at[2]}): {', '.join(differ)}")
    return faults


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape check selboxes", description=__doc__.split("\n")[0])
    ap.add_argument("spec")
    ap.add_argument("--plan", help="written plan to compare (default the spec's out)")
    ap.add_argument("--exmods")
    a = ap.parse_args(argv)
    try:
        root = layout.exmods_root(a.exmods)
        spec = layout.load_spec(a.spec)
        built = layout.build(spec, root)
    except layout.SpecError as ex:
        print(ex)
        return 2
    built["planned"].pop("_print", None)
    built["planned"].pop("_overlay", None)
    built = json.loads(json.dumps(built))
    planned = built["planned"]
    faults = [f"interactable {p}: named like an instrument or work place, and no control names it"
              for p in planned["undeclared"]]
    faults += [f"unclaimed {p}: moved, named like a control, and no control names it" for p in planned["unclaimed"]]
    faults += [f"failure: {t}" for t in planned.get("failures", []) + planned.get("oneCell", {}).get("failures", [])]
    path = Path(a.plan) if a.plan else layout.default_out(spec, root)
    if path is None:
        faults.append(f"no plan for {a.spec}: it names no out")
    else:
        try:
            written = json.loads(path.read_text(encoding="utf-8"))
        except FileNotFoundError:
            faults.append(f"no plan at {path}: run vsshape layout measure {a.spec}")
        except (OSError, ValueError) as ex:
            print(f"plan {path}: {ex}")
            return 2
        else:
            faults += plan_faults(built, written)
    for f in faults:
        print(f)
    if faults:
        return 1
    print(f"selboxes: {len(planned['controls'])} controls, plan current")
    return 0
