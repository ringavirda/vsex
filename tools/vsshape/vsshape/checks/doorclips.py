"""A door, lid or hatch's open and closed clips: the open clip a move of one element from rest to its open pose, the closed
clip the same move back.

usage: vsshape check doorclips [--group] SHAPE ELEMENT OPENCLIP CLOSEDCLIP
  OPENCLIP    keys ELEMENT at frame 0 at rest (no offset, no rotation, stretch 1) and at the last frame at a pose that
              is not rest, with at least two keys, and ends on Hold
  CLOSEDCLIP  keys ELEMENT alone, with OPENCLIP's frame count, from OPENCLIP's last pose back to its first, with at
              least two keys, and ends on Hold
ELEMENT is the bare name the clips key. Exits 1 naming each fault, 2 when a clip is missing.
--group      ELEMENT is a group that moves with its descendants: the moving set is every element OPENCLIP keys that is
             ELEMENT or below it in the shape tree. OPENCLIP keys nothing outside the set and CLOSEDCLIP keys exactly
             the set; each member is keyed at least twice in each clip, at rest on frame 0 of OPENCLIP, and CLOSEDCLIP
             runs it from OPENCLIP's last pose back to its first; at least one member ends OPENCLIP off rest. Frame
             counts, last key and Hold are as above. Exits 2 when ELEMENT is not in the shape.
"""
from __future__ import annotations

import argparse

from .. import anim
from ..shape import Shape
from .countercheck import same_pose


def keys_of(raw, element):
    return [kf for kf in raw.get("keyframes") or [] if element in (kf.get("elements") or {})]


def group_faults(sh, a, open_raw, shut_raw, opened, shut):
    root = sh.find(a.element)
    members, stack = set(), [root]
    while stack:
        el = stack.pop()
        members.add(el.name)
        stack.extend(el.children)
    moving = sorted(anim.keyframed_names(sh, a.open_clip) & members)
    rest = anim.Pose()
    faults = []
    if not moving:
        faults.append(f"{a.open_clip} keys nothing in {a.element}")
    for n in sorted(anim.keyframed_names(sh, a.open_clip) - members):
        faults.append(f"{a.open_clip} keys {n} outside {a.element}")
    closed_keyed = anim.keyframed_names(sh, a.closed_clip)
    for n in sorted(closed_keyed - set(moving)):
        faults.append(f"{a.closed_clip} keys {n} outside the moving set of {a.open_clip}")
    for n in moving:
        if n not in closed_keyed:
            faults.append(f"{a.closed_clip} does not key {n}")
    if opened.frames and opened.frames[-1] != opened.q - 1:
        faults.append(f"{a.open_clip} last key at frame {opened.frames[-1]}, not {opened.q - 1}")
    first, last = opened.pose(0.0), opened.pose(opened.q - 1.0)
    for n in moving:
        frames = [kf["frame"] for kf in keys_of(open_raw, n)]
        if len(frames) < 2:
            faults.append(f"{a.open_clip} keys {n} fewer than twice")
        if not same_pose(first.get(n), rest) or min(frames) != 0:
            faults.append(f"{a.open_clip} does not start {n} at rest on frame 0")
        if n in closed_keyed:
            if len(keys_of(shut_raw, n)) < 2:
                faults.append(f"{a.closed_clip} keys {n} fewer than twice")
            if not same_pose(shut.pose(0.0).get(n), last.get(n)):
                faults.append(f"{a.closed_clip} first pose of {n} is not {a.open_clip}'s last")
            if not same_pose(shut.pose(shut.q - 1.0).get(n), first.get(n)):
                faults.append(f"{a.closed_clip} last pose of {n} is not {a.open_clip}'s first")
    if moving and all(same_pose(last.get(n), rest) for n in moving):
        faults.append(f"{a.open_clip} ends every element of {a.element} at rest")
    if not opened.hold:
        faults.append(f"{a.open_clip} does not end on Hold")
    if shut_raw["quantityframes"] != open_raw["quantityframes"]:
        faults.append(f"{a.closed_clip} has {shut_raw['quantityframes']} frames, {a.open_clip} has "
                      f"{open_raw['quantityframes']}")
    if not shut.hold:
        faults.append(f"{a.closed_clip} does not end on Hold")
    return faults, moving


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape check doorclips", description=__doc__.split("\n")[0])
    ap.add_argument("--group", action="store_true")
    ap.add_argument("shape")
    ap.add_argument("element")
    ap.add_argument("open_clip")
    ap.add_argument("closed_clip")
    a = ap.parse_args(argv)
    sh = Shape.load(a.shape)
    try:
        open_raw = anim.clip(sh, a.open_clip)
        shut_raw = anim.clip(sh, a.closed_clip)
    except KeyError as e:
        print(e.args[0])
        return 2
    opened, shut = anim.Clip(open_raw), anim.Clip(shut_raw)
    if a.group:
        if sh.find(a.element) is None:
            print(f"no element {a.element!r} in {a.shape}")
            return 2
        faults, moving = group_faults(sh, a, open_raw, shut_raw, opened, shut)
        if faults:
            for f in faults:
                print("fault: " + f)
            return 1
        print(f"{a.element}: {a.open_clip} moves {len(moving)} elements ({', '.join(moving)}) from rest over "
              f"{open_raw['quantityframes']} frames and holds, {a.closed_clip} moves them back and holds; no fault")
        return 0
    rest = anim.Pose()
    first, last = opened.pose(0.0).get(a.element), opened.pose(opened.q - 1.0).get(a.element)
    faults = []
    if len(keys_of(open_raw, a.element)) < 2:
        faults.append(f"{a.open_clip} keys {a.element} fewer than twice")
    if opened.frames and opened.frames[-1] != opened.q - 1:
        faults.append(f"{a.open_clip} last key at frame {opened.frames[-1]}, not {opened.q - 1}")
    if not same_pose(first, rest) or (opened.frames and opened.frames[0] != 0):
        faults.append(f"{a.open_clip} does not start at rest on frame 0")
    if same_pose(last, rest):
        faults.append(f"{a.open_clip} ends at rest")
    if not opened.hold:
        faults.append(f"{a.open_clip} does not end on Hold")
    if len(keys_of(shut_raw, a.element)) < 2:
        faults.append(f"{a.closed_clip} keys {a.element} fewer than twice")
    if anim.keyframed_names(sh, a.closed_clip) != {a.element}:
        faults.append(f"{a.closed_clip} keys other than {a.element}")
    if shut_raw["quantityframes"] != open_raw["quantityframes"]:
        faults.append(f"{a.closed_clip} has {shut_raw['quantityframes']} frames, {a.open_clip} has "
                      f"{open_raw['quantityframes']}")
    if not same_pose(shut.pose(0.0).get(a.element), last):
        faults.append(f"{a.closed_clip} first pose is not {a.open_clip}'s last")
    if not same_pose(shut.pose(shut.q - 1.0).get(a.element), first):
        faults.append(f"{a.closed_clip} last pose is not {a.open_clip}'s first")
    if not shut.hold:
        faults.append(f"{a.closed_clip} does not end on Hold")
    if faults:
        for f in faults:
            print("fault: " + f)
        return 1
    print(f"{a.element}: {a.open_clip} moves it from rest over {open_raw['quantityframes']} frames and holds, "
          f"{a.closed_clip} moves it back and holds; no fault")
    return 0
