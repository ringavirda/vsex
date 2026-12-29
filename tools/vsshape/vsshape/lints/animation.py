"""Keyframe hygiene: double-moved children, partial offset/rotation triplets, Repeat seams, loop flags.

Works directly off the raw clip dicts (`shape.animations`); keyframes address elements by NAME, so an
element's path is resolved with `shape.find`.
"""
from __future__ import annotations

from ..shape import Shape
from . import Finding

_OFFSET = ("offsetX", "offsetY", "offsetZ")
_ROTATION = ("rotationX", "rotationY", "rotationZ")
_STRETCH = ("stretchX", "stretchY", "stretchZ")


def _keyframed_names(clip: dict) -> set[str]:
    names = set()
    for kf in clip.get("keyframes") or []:
        names.update((kf.get("elements") or {}).keys())
    return names


def _offset_names(clip: dict) -> set[str]:
    """Names keyframed with at least one offset channel somewhere in the clip.

    A child rotating independently while its parent translates (or rotates about a different pivot)
    is a normal linkage, not a double move: only compounded translation is unambiguously wrong.
    """
    names = set()
    for kf in clip.get("keyframes") or []:
        for name, channels in (kf.get("elements") or {}).items():
            if any(c in channels for c in _OFFSET):
                names.add(name)
    return names


def check(shape: Shape, ctx) -> list:
    findings = []

    for clip in shape.animations:
        clip_name = clip.get("name") or clip.get("code") or "?"
        keyframes = clip.get("keyframes") or []
        keyframed = _keyframed_names(clip)
        offset_names = _offset_names(clip)

        # (a) double move: a translated element with a translated ancestor in the same clip. An
        # ancestor rotating while a child also rotates is a normal linkage (a parallel-motion strap,
        # a counter-rotating guide) and not flagged.
        for name in sorted(offset_names):
            el = shape.find(name)
            if el is None:
                continue
            ancestor = el.parent
            while ancestor is not None:
                if ancestor.name in offset_names:
                    findings.append(Finding(
                        "error", "animation", "double_move", el.path,
                        f"{el.path} is keyframed in {clip_name!r} while its ancestor {ancestor.path} also is",
                    ))
                    break
                ancestor = ancestor.parent

        # (a2) nested rotation: legitimate for a counter-rotating linkage, a double turn when unintended
        for name in sorted(keyframed):
            el = shape.find(name)
            if el is None or name in offset_names:
                continue
            ancestor = el.parent
            while ancestor is not None:
                if ancestor.name in keyframed:
                    findings.append(Finding(
                        "info", "animation", "nested_rotation", el.path,
                        f"{el.path} rotates in {clip_name!r} under rotating ancestor {ancestor.path}; check it is a deliberate counter-rotation",
                    ))
                    break
                ancestor = ancestor.parent

        # (b) partial offset/rotation triplets.
        for kf in keyframes:
            for name, channels in (kf.get("elements") or {}).items():
                el = shape.find(name)
                path = el.path if el else name
                for triplet, label in ((_OFFSET, "offset"), (_ROTATION, "rotation"), (_STRETCH, "stretch")):
                    present = [c for c in triplet if c in channels]
                    if present and len(present) != 3:
                        findings.append(Finding(
                            "error", "animation", "partial_triplet", path,
                            f"{path} at frame {kf.get('frame')} in {clip_name!r} sets only {present} of {label}",
                        ))

        # (c) Repeat seams: rotation jumps between the last and first keyframe of an element.
        if clip.get("onAnimationEnd") == "Repeat":
            ordered = sorted(keyframes, key=lambda k: k.get("frame", 0))
            for name in sorted(keyframed):
                el = shape.find(name)
                path = el.path if el else name
                for axis, chan in enumerate(_ROTATION):
                    axname = "XYZ"[axis]
                    entries = [(kf, (kf.get("elements") or {}).get(name)) for kf in ordered]
                    entries = [(kf, e[chan]) for kf, e in entries if e and chan in e]
                    if len(entries) < 2:
                        continue
                    first_kf, first_v = entries[0]
                    last_kf, last_v = entries[-1]
                    if abs(last_v - first_v) <= 12:
                        continue
                    last_elems = (last_kf.get("elements") or {}).get(name) or {}
                    if last_elems.get(f"rotShortestDistance{axname}"):
                        continue
                    findings.append(Finding(
                        "warn", "animation", "seam", path,
                        f"{path} rotation{axname} jumps {abs(last_v - first_v):.1f} degrees at the {clip_name!r} loop point",
                        {"axis": axname, "first": first_v, "last": last_v},
                    ))

        # (d) loop flags on idle/cycle and *open clips.
        code = str(clip.get("code") or "")
        name_l = str(clip_name).lower()
        end = clip.get("onAnimationEnd")
        if (code.lower().startswith(("idle", "cycle")) or name_l.startswith(("idle", "cycle"))) and end != "Repeat":
            findings.append(Finding(
                "warn", "animation", "loop_flag", "",
                f"clip {clip_name!r} looks like a loop but onAnimationEnd is {end!r}, not Repeat",
            ))
        if name_l.endswith("open") and end != "Hold":
            findings.append(Finding(
                "warn", "animation", "loop_flag", "",
                f"clip {clip_name!r} ends 'open' but onAnimationEnd is {end!r}, not Hold",
            ))

    return findings
