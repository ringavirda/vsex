"""Every clip of a shape against the lane's spec: its seconds, its turns, how it closes and whether it holds.

usage: vsshape check clipcheck SHAPE --spec SPEC [--exmods DIR]
SPEC holds `clips`, a list of {"clip", "action", "seconds": [MIN, MAX], "turns": MAX (optional), "closing", "reason",
"hold"}, and optionally `golden` (a blocktype json, relative to the tree root) and `attr` (read
`attributesByType[attr]` instead of `attributes`).
  seconds  the clip's duration: the golden's clip action `seconds` when it declares one for the clip, else
           (quantityframes - 1) / 30; bounds inclusive
  turns    the most any keyed element turns about any one rotation axis in the clip, summed between consecutive
           integer frames 0..quantityframes-1, in full turns
  closing  "frame": the golden's action for the clip has `pose` "frame", or no `pose` and the clip does not end on
           Repeat; a clip name: that clip keys the same elements and runs from this clip's last pose to its first;
           "none": nothing is checked, `reason` is required
  hold     true: the clip ends on Hold and its last key is on the last frame
Every shape clip is judged: one the spec does not list is a fault. The tree root is --exmods, else
VSSHAPE_EXMODS, else the nearest folder holding exmod.json, from the working directory up. Exits 1 naming each fault, 2 on a spec or golden that cannot be read.
"""
from __future__ import annotations

import argparse
import json
from pathlib import Path

from .. import anim
from ..layout import SpecError, exmods_root
from ..shape import Shape
from .countercheck import same_pose

FPS = 30.0
ROW_KEYS = ("clip", "action", "seconds", "closing", "hold")


class UsageError(Exception):
    pass


def check_rows(rows) -> None:
    if not isinstance(rows, list) or not rows:
        raise UsageError('no "clips" list')
    for i, row in enumerate(rows):
        if not isinstance(row, dict):
            raise UsageError(f"clips[{i}]: not an object")
        for key in ROW_KEYS:
            if key not in row:
                raise UsageError(f"clips[{i}]: no {key!r}")
        sec = row["seconds"]
        if not (isinstance(sec, list) and len(sec) == 2
                and all(isinstance(v, (int, float)) and not isinstance(v, bool) for v in sec)):
            raise UsageError(f"clips[{i}]: seconds is not [MIN, MAX]")
        if row["closing"] == "none" and not row.get("reason"):
            raise UsageError(f"clips[{i}]: closing \"none\" needs a reason")


def golden_actions(spec: dict, exmods: str | None) -> list[dict]:
    """The `clipActions` of the spec's golden under its `attr` or `attributes`; [] when the spec names no golden or
    the golden lacks the key, the attr or the list. Raises UsageError on a golden that cannot be read."""
    if not spec.get("golden"):
        return []
    try:
        path = exmods_root(exmods) / spec["golden"]
    except SpecError as e:
        raise UsageError(str(e))
    try:
        data = json.loads(path.read_text(encoding="utf-8"))
        if spec.get("attr"):
            block = (data.get("attributesByType") or {}).get(spec["attr"])
        else:
            block = data.get("attributes")
        actions = (block or {}).get("clipActions") or []
    except (OSError, ValueError, AttributeError) as e:
        raise UsageError(f"golden {path}: {e}")
    return [x for x in actions if isinstance(x, dict)]


def turns_of(c: anim.Clip) -> tuple[float, str]:
    """The largest full-turn count over the clip's keyed elements and three rotation axes, and the element it belongs to."""
    poses = [c.pose(float(f)) for f in range(c.q)]
    best, who = 0.0, ""
    for n in c.names:
        total = max(sum(abs(float(poses[f + 1][n].rot[i] - poses[f][n].rot[i])) for f in range(c.q - 1))
                    for i in range(3)) / 360.0
        if total > best:
            best, who = total, n
    return best, who


def declares_frame(action: dict | None, raw: dict) -> bool:
    if action is None:
        return False
    if action.get("pose") is not None:
        return str(action["pose"]).lower() == "frame"
    return (raw.get("onAnimationEnd") or "Repeat") != "Repeat"


def closing_faults(sh: Shape, row: dict, c: anim.Clip, action: dict | None, raw: dict) -> list[str]:
    name, closing = row["clip"], row["closing"]
    if closing == "none":
        return []
    if closing == "frame":
        if declares_frame(action, raw):
            return []
        return [f"{name}: closing by frame, but the golden declares no frame action for it"]
    try:
        shut = anim.Clip(anim.clip(sh, closing))
    except KeyError:
        return [f"{name}: closing clip {closing} is missing"]
    faults = []
    own, back = anim.keyframed_names(sh, name), anim.keyframed_names(sh, closing)
    if own != back:
        faults.append(f"{name}: {closing} keys {', '.join(sorted(back))}, {name} keys {', '.join(sorted(own))}")
    common = own & back
    first, last = c.pose(0.0), c.pose(c.q - 1.0)
    shut_first, shut_last = shut.pose(0.0), shut.pose(shut.q - 1.0)
    if not all(same_pose(shut_first.get(n), last.get(n)) for n in common):
        faults.append(f"{name}: {closing} does not start at {name}'s last pose")
    if not all(same_pose(shut_last.get(n), first.get(n)) for n in common):
        faults.append(f"{name}: {closing} does not end at {name}'s first pose")
    return faults


def clip_faults(sh: Shape, row: dict, actions: list[dict]) -> list[str]:
    name = row["clip"]
    raw = anim.clip(sh, name)
    c = anim.Clip(raw)
    action = next((x for x in actions if x.get("clip") == name), None)
    faults = []
    lo, hi = row["seconds"]
    declared = action.get("seconds") if action else None
    if isinstance(declared, (int, float)) and not isinstance(declared, bool):
        secs, source = float(declared), "clip action"
    else:
        secs = (c.q - 1) / FPS
        source = f"{c.q} frames at 30 fps, " + ("clip action without seconds" if action else "no clip action")
    if not lo <= secs <= hi:
        faults.append(f"{name}: {row['action']} takes {secs:.2f} s ({source}), the spec allows {lo:g}-{hi:g} s")
    if "turns" in row:
        turned, who = turns_of(c)
        if turned > row["turns"] + 1e-6:
            faults.append(f"{name}: {who} turns {turned:.2f} times, the spec allows {row['turns']:g}")
    faults += closing_faults(sh, row, c, action, raw)
    if row["hold"]:
        end = raw.get("onAnimationEnd") or "Repeat"
        if end != "Hold":
            faults.append(f"{name}: holds, but ends on {end}")
        if c.frames and c.frames[-1] != c.q - 1:
            faults.append(f"{name}: holds, but its last key is at frame {c.frames[-1]}, not {c.q - 1}")
    return faults


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape check clipcheck", description=__doc__.split("\n")[0])
    ap.add_argument("shape")
    ap.add_argument("--spec", help="checks JSON with a \"clips\" list")
    ap.add_argument("--exmods", help="tree root the spec's golden is relative to")
    a = ap.parse_args(argv)
    if not a.spec:
        print("vsshape check clipcheck: give --spec")
        return 2
    try:
        sh = Shape.load(a.shape)
        spec = json.loads(Path(a.spec).read_text(encoding="utf-8"))
        if not isinstance(spec, dict):
            raise UsageError(f"{a.spec}: not an object")
        check_rows(spec.get("clips"))
        actions = golden_actions(spec, a.exmods)
        faults = []
        for row in spec["clips"]:
            try:
                anim.clip(sh, row["clip"])
            except KeyError:
                faults.append(f"{row['clip']}: no such clip in the shape")
                continue
            faults += clip_faults(sh, row, actions)
        listed = {row["clip"] for row in spec["clips"]}
        for raw in sh.animations:
            code = raw.get("code") or raw.get("name")
            if code not in listed:
                faults.append(f"{code}: in the shape, not in the spec")
    except (OSError, ValueError, UsageError) as e:
        print(e)
        return 2
    for f in faults:
        print(f)
    if faults:
        return 1
    print(f"clipcheck: {len(spec['clips'])} clips ok")
    return 0
