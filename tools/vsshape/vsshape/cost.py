"""`vsshape cost FILE [--clip CLIP]... [--bench [--animbench DIR]]`: what a shape costs the game's animator.

ClientAnimator walks every element of the tree each frame a clip runs, about 85 ns per element, so the cost is
linear in the whole tree and not in the joints. Joints are the distinct element names keyed in the shape's
animations; Animation.GenerateAllFrames throws at JOINT_CAP (GlobalConstants.MaxAnimatedElements = 46 * 5).
The moving set of a clip is every element keyed in it, under a keyed element, or an ancestor of one.
GPU cost and load-time tessellation are not measured.
"""
from __future__ import annotations

import argparse
import os
import subprocess
from pathlib import Path

from .shape import Element, Shape

JOINT_CAP = 230


def drawn_faces(shape: Shape) -> int:
    """Faces that are enabled and carry a texture, over the whole tree."""
    return sum(1 for el in shape.walk() for f in el.faces.values() if f.get("texture"))


def joints(shape: Shape) -> set[str]:
    """Distinct element names keyed in any clip of the shape."""
    return {n for a in shape.animations for kf in a.get("keyframes") or [] for n in (kf.get("elements") or {})}


def clip_keys(shape: Shape, code: str) -> set[str]:
    return {n for a in shape.animations if a.get("code") == code
            for kf in a.get("keyframes") or [] for n in (kf.get("elements") or {})}


def moving_count(shape: Shape, keyed: set[str]) -> int:
    """Elements keyed in a clip, under a keyed element, or an ancestor of one."""
    def count(els: list[Element], under: bool) -> int:
        moving = 0
        for e in els:
            k = under or e.name in keyed
            m = count(e.children, k)
            moving += m + (1 if k or m else 0)
        return moving
    return count(shape.elements, False)


def bench(animbench: Path, clip: str, path: str) -> float | None:
    """Microseconds per animator frame for the clip, from the animbench project folder `animbench`, built there on
    first use; None when the clip is missing."""
    dll = animbench / "bin" / "Release" / "net10.0" / "animbench.dll"
    if not dll.is_file():
        subprocess.run(["dotnet", "build", "-c", "Release", "-clp:ErrorsOnly", str(animbench)], check=True,
                       stdout=subprocess.DEVNULL)
    out = subprocess.run(["dotnet", str(dll), clip, path], check=True, capture_output=True, text=True)
    cols = out.stdout.strip().splitlines()[-1].split("\t")
    try:
        return float(cols[2])
    except ValueError:
        return None


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape cost", description="Animation cost of a shape: elements, faces, joints, moving set per clip.")
    ap.add_argument("file")
    ap.add_argument("--clip", action="append", default=[], help="a clip to report (repeatable; default every clip)")
    ap.add_argument("--bench", action="store_true", help="time each clip in the game's ClientAnimator (needs dotnet)")
    ap.add_argument("--animbench", metavar="DIR",
                    help="the animbench project --bench runs (default the environment variable VSSHAPE_ANIMBENCH)")
    a = ap.parse_args(argv)
    animbench = a.animbench or os.environ.get("VSSHAPE_ANIMBENCH")
    if a.bench and not animbench:
        print("--bench needs the animbench project: pass --animbench DIR or set VSSHAPE_ANIMBENCH")
        return 2
    try:
        shape = Shape.load(a.file)
    except (OSError, ValueError) as ex:
        print(f"cannot read {a.file}: {ex}")
        return 2

    total = sum(1 for _ in shape.walk())
    faces = drawn_faces(shape)
    njoints = len(joints(shape))
    print(f"elements {total}")
    print(f"faces {faces}")
    print(f"triangles {faces * 2}")
    print(f"joints {njoints} / {JOINT_CAP}")
    codes = [str(c.get("code", "?")) for c in shape.animations]
    for code in a.clip or codes:
        moving = moving_count(shape, clip_keys(shape, code))
        line = f"clip {code}: moving {moving} / {total} ({100 * moving / max(total, 1):.0f}%)"
        if a.bench:
            us = bench(Path(animbench), code, a.file)
            line += f", {us:.1f} us/frame" if us is not None else ", no such clip"
        print(line)
    if njoints >= JOINT_CAP:
        print(f"joints reach {JOINT_CAP}: the game refuses this shape")
        return 1
    return 0
