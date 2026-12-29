"""Whether each looping clip's wrap, the segment from its last keyframe back to its first, moves its keyed parts as
the frames beside it do.

The game renders the wrap like any other segment, and the clip is posed as the game draws it (anim.Clip): vsapi's
Animation.cs resolves each keyframe's pose, lerping a channel from an element's last keyframe to its first over
(first + quantityframes - last) frames, and ClientAnimator lerps between the resolved keyframes at render time, a
rotation axis the short way round when the element's key left of that point sets rotShortestDistance on it. A clip loops when onAnimationEnd is Repeat or absent and it holds
two keyframes or more. Every keyed element of a looping clip is posed that way, and each leaf of its subtree
measured: its travel is the path of its farthest-running corner, voxels per frame, sampled so that no step turns
a keyed angle more than 5 deg. The wrap step is that travel across the wrap segment, per frame; the neighbours are
the frame before the last keyframe and the frame after the first.

A leaf POPs when its wrap step exceeds FLOOR (0.1) and POP (3) times the larger neighbour: a turn unwinding back
through the wrap, a part snapping home. It HITCHes when both neighbours exceed FLOOR, the wrap step is under HITCH
(a tenth) of the smaller, and the leaf does not reverse there (its corners' motion in the frame before the last
keyframe does not run against their motion in the frame after the first): a turn keyed 360 at the last frame with
the flag, standing still across the wrap. A part that reverses at the wrap, a crosshead at dead centre, stops
there by its nature. An element keyed at the clip's first keyframe and not its last, the reverse, or neither, is
ONE-END, as exlib's LoopingAnimations guard reads it. --spec FILE's `wraps` lists [{clip, element, reason}] the
machine's code drives; a listed element passes with its reason printed, an unused entry is printed, and an entry
naming a clip or element the shape lacks exits 2. Exits 1 on any other POP, HITCH or ONE-END.
"""
from __future__ import annotations

import argparse
import math

import numpy as np

from .. import anim, geom
from ..shape import Shape
from .common import load_spec

FLOOR = 0.1
POP = 3.0
HITCH = 0.1
MAXTURN = 5.0


def looping(clip: dict) -> bool:
    return clip.get("onAnimationEnd") in (None, "Repeat") and len(clip.get("keyframes") or []) >= 2


def travel(sh: Shape, clip: anim.Clip, leaves: list, x0: float, x1: float) -> tuple[np.ndarray, np.ndarray]:
    """Per leaf, the path its farthest-running corner takes from frame x0 to x1 (voxels), and the displacement of
    its eight corners (24 values); x0 and x1 lie in one segment between resolved keyframes."""
    p0, p1 = clip.pose(x0), clip.pose(x1)
    turn = max((float(np.abs(p1[n].rot - p0[n].rot).max()) for n in p0), default=0.0)
    steps = max(4, math.ceil(turn / MAXTURN))
    start = prev = None
    path = np.zeros((len(leaves), 8))
    for i in range(steps + 1):
        wm = geom.world_matrices(sh, clip.pose(x0 + (x1 - x0) * i / steps))
        pts = np.stack([geom.corners(wm[e.path], e.size) for e in leaves])
        if prev is None:
            start = pts
        else:
            path += np.linalg.norm(pts - prev, axis=2)
        prev = pts
    return path.max(axis=1), (prev - start).reshape(len(leaves), -1)


def verdict(wrap: float, before: float, after: float, reverses: bool) -> str:
    """POP, HITCH or ok for one leaf's steps (voxels per frame); `reverses` when its motion in the frame before the
    last keyframe runs against its motion in the frame after the first."""
    if wrap > FLOOR and wrap > POP * max(before, after):
        return "POP"
    if not reverses and min(before, after) > FLOOR and wrap < HITCH * min(before, after):
        return "HITCH"
    return "ok"


def check(sh: Shape) -> list[tuple]:
    """(clip, element name, wrap step, before, after, verdict, deciding leaf path) per keyed element of every
    looping clip; steps in voxels per frame, verdict ok, POP, HITCH or ONE-END. A keyed name the shape lacks is
    left out."""
    out = []
    for raw in sh.animations:
        if not looping(raw):
            continue
        code = raw.get("code") or raw.get("name")
        clip = anim.Clip(raw)
        first, last = clip.frames[0], clip.frames[-1]
        named = [n for n in clip.names if any(e.name == n for e in sh.walk())]
        subs = {n: [e for e in sh.walk() if e.is_leaf() and any(a.name == n for a in ancestry(e))] for n in named}
        paths = {e.path for n in named for e in subs[n]}
        leaves = [e for e in sh.leaves() if e.path in paths]
        index = {e.path: i for i, e in enumerate(leaves)}
        if leaves:
            wrap, _ = travel(sh, clip, leaves, last, first + clip.q)
            wrap /= first + clip.q - last
            before, into = travel(sh, clip, leaves, last - 1, last)
            after, out_of = travel(sh, clip, leaves, first, first + 1)
            reverses = np.einsum("ij,ij->i", into, out_of) < 0
        for n in named:
            keyed = {kf["frame"] for kf in clip.keys if n in (kf.get("elements") or {})}
            judged = sorted(((verdict(wrap[i], before[i], after[i], reverses[i]), wrap[i], before[i], after[i], e.path)
                             for e in subs[n] for i in [index[e.path]]),
                            key=lambda r: (("POP", "HITCH", "ok").index(r[0]), -r[1]))
            v, w, b, a, p = judged[0] if judged else ("ok", 0.0, 0.0, 0.0, sh.find(n).path)
            if not (first in keyed and last in keyed):
                v = "ONE-END"
            out.append((code, n, w, b, a, v, p))
    return out


def ancestry(el) -> list:
    out = []
    while el is not None:
        out.append(el)
        el = el.parent
    return out


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape check wrapcheck", description=__doc__.split("\n")[0])
    ap.add_argument("shape")
    ap.add_argument("--spec", help="checks JSON whose `wraps` lists wraps the machine's code drives")
    a = ap.parse_args(argv)
    sh = Shape.load(a.shape)
    wraps = (load_spec(a.spec, "wraps") or []) if a.spec else []
    codes = {c.get("code") or c.get("name") for c in sh.animations}
    missing = [w for w in wraps if w["clip"] not in codes or sh.find(w["element"]) is None]
    for w in missing:
        print(f"wraps: no {'clip ' + w['clip'] if w['clip'] not in codes else 'element ' + w['element']}")
    if missing:
        return 2
    allow = {(w["clip"], w["element"]): w for w in wraps}
    used, faults = set(), 0
    print(f"{'clip':18s} {'element':16s} {'wrap':>6s} {'before':>6s} {'after':>6s}  verdict  leaf")
    for code, name, w, b, af, v, path in check(sh):
        note = ""
        if v != "ok" and (code, name) in allow:
            used.add((code, name))
            note = f"  allowed: {allow[(code, name)]['reason']}"
        elif v != "ok":
            faults += 1
        print(f"{code:18s} {name:16s} {w:6.3f} {b:6.3f} {af:6.3f}  {v:7s}  {path}{note}")
    for key, w in allow.items():
        if key not in used:
            print(f"wraps: {w['clip']} {w['element']} unused, the wrap passes as drawn")
    print(f"{faults} wraps at fault")
    return 1 if faults else 0
