"""Animation clips posed as the game draws them: vsapi's Animation.cs resolves keyframes, ClientAnimator lerps between them.

Poses are per element NAME (game keyframes address elements by name, not path); the same name
in two branches of the tree receives the same pose. `geom.world_matrices(shape, poses)` applies
each pose while composing the tree, so a keyframed parent and child both move.
"""
from __future__ import annotations

import argparse
import math
from dataclasses import dataclass, field

import numpy as np

from .shape import Shape

CHANNELS = {
    "offset": ("offsetX", "offsetY", "offsetZ", 0.0),
    "rot": ("rotationX", "rotationY", "rotationZ", 0.0),
    "stretch": ("stretchX", "stretchY", "stretchZ", 1.0),
}


@dataclass
class Pose:
    offset: np.ndarray = field(default_factory=lambda: np.zeros(3))
    rot: np.ndarray = field(default_factory=lambda: np.zeros(3))
    stretch: np.ndarray = field(default_factory=lambda: np.ones(3))


def clip(shape: Shape, name: str) -> dict:
    """The animation dict whose `code` or `name` matches; KeyError lists the available clips."""
    for a in shape.animations:
        if a.get("code") == name or a.get("name") == name:
            return a
    names = sorted({a.get("code") or a.get("name") for a in shape.animations})
    raise KeyError(f"no clip {name!r}; available: {', '.join(names)}")


def keyframed_names(shape: Shape, clip_name: str) -> set[str]:
    """Element names that appear in at least one keyframe of the clip."""
    names: set[str] = set()
    for kf in clip(shape, clip_name).get("keyframes", []):
        names.update(kf.get("elements", {}).keys())
    return names


def angle_distance(a: float, b: float) -> float:
    """GameMath.AngleDegDistance: b - a brought into [-180, 180), with C#'s truncating remainder."""
    return (math.fmod(b - a, 360.0) + 540.0) % 360.0 - 180.0


def resolved(keys: list[dict], q: int, name: str, frame: int) -> tuple[Pose, list[bool]]:
    """The element's pose at keyframe `frame` as Animation.GenerateFrameForElement resolves it, and its
    rotShortestDistance flags. Each channel group (offset, rotation, stretch) lerps raw between the element's keys
    that set it, from the last such key to the first across the clip's end; a group no key sets stays at rest. The flags are those of the left key of the last
    group the element keys, in that order, as the game overwrites them group by group.

    Raises ValueError when a key sets some but not all three components of a group; the game casts all three."""
    values, flags = {}, [False, False, False]
    for group, (*chans, rest) in CHANNELS.items():
        idx = [i for i, kf in enumerate(keys) if any(c in (kf.get("elements") or {}).get(name, {}) for c in chans)]
        if not idx:
            values[group] = np.full(3, rest)
            continue
        for i in idx:
            have = [c for c in chans if c in keys[i]["elements"][name]]
            if len(have) != 3:
                raise ValueError(f"{name!r} at frame {keys[i]['frame']} sets only {have} of {group}; the game needs all three")
        right = next((j for j, i in enumerate(idx) if keys[i]["frame"] > frame), 0)
        left = (right - 1) % len(idx)
        lk, rk = keys[idx[left]], keys[idx[right]]
        lf, rf = lk["frame"], rk["frame"]
        if left == right:
            t = 0.0
        elif rf < lf:
            t = ((frame - lf) % q) / (rf + q - lf)
        else:
            t = (frame - lf) / (rf - lf)
        a = np.array([float(lk["elements"][name][c]) for c in chans])
        b = np.array([float(rk["elements"][name][c]) for c in chans])
        values[group] = a + (b - a) * t
        flags = [bool(lk["elements"][name].get("rotShortestDistance" + x)) for x in "XYZ"]
    return Pose(**values), flags


class Clip:
    """A clip as the game draws it: every keyed element resolved at each keyframe (`resolved`), then, as
    ClientAnimator does at render time, each pose between two consecutive keyframes lerped from the left one to the
    right, a rotation axis the short way round where the left pose carries rotShortestDistance on it. Past the last
    keyframe the right one is the first, across the clip's end; a Hold clip holds the left pose in its final frame.

    Raises ValueError when a keyframe lies at or past quantityframes, which the game refuses.
    """

    def __init__(self, raw: dict):
        self.keys = sorted(raw.get("keyframes") or [], key=lambda kf: kf["frame"])
        self.q = int(raw.get("quantityframes") or 0)
        self.hold = raw.get("onAnimationEnd") == "Hold"
        self.frames = sorted({kf["frame"] for kf in self.keys})
        if self.frames and self.frames[-1] >= self.q:
            code = raw.get("code") or raw.get("name")
            raise ValueError(f"clip {code!r}: keyframe at frame {self.frames[-1]} not below quantityframes {self.q}")
        self.names = sorted({n for kf in self.keys for n in (kf.get("elements") or {})})
        self.cache = {f: {n: resolved(self.keys, self.q, n, f) for n in self.names} for f in self.frames}

    def pose(self, x: float) -> dict[str, Pose]:
        """Pose of every keyed element at frame `x`, fractional or outside 0..quantityframes (taken modulo it);
        empty for a clip without keyframes."""
        if not self.frames:
            return {}
        x %= self.q
        left = max((f for f in self.frames if f <= x), default=self.frames[-1])
        right = next((f for f in self.frames if f > left), self.frames[0])
        if self.hold and int(x) + 1 == self.q:
            right = left
        dist = right - left if right > left else self.q - left + right
        l = ((x - left) if x >= left else (self.q - left + x)) / dist
        out = {}
        for n in self.names:
            (a, flags), (b, _) = self.cache[left][n], self.cache[right][n]
            rot = np.array([a.rot[i] + (angle_distance(a.rot[i], b.rot[i]) if flags[i] else b.rot[i] - a.rot[i]) * l
                            for i in range(3)])
            out[n] = Pose(offset=a.offset + (b.offset - a.offset) * l, rot=rot,
                          stretch=a.stretch + (b.stretch - a.stretch) * l)
        return out


def pose_at(shape: Shape, clip_name: str, frame: float) -> dict[str, Pose]:
    """Pose of every keyed element of `clip_name` at `frame` (fractional, taken modulo quantityframes), as the game
    draws it (`Clip`). A caller posing one clip at many frames builds its `Clip` once instead. Raises KeyError on a
    clip the shape does not hold, ValueError on a keyframe at or past quantityframes."""
    return Clip(clip(shape, clip_name)).pose(frame)


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape anim")
    ap.add_argument("file")
    ap.add_argument("--clip", required=True)
    ap.add_argument("--frame", type=float, default=None)
    a = ap.parse_args(argv)
    shape = Shape.load(a.file)
    anim = clip(shape, a.clip)
    if a.frame is None:
        names = sorted(keyframed_names(shape, a.clip))
        frames = sorted({kf["frame"] for kf in anim.get("keyframes", [])})
        print(f"clip {a.clip}: {anim.get('quantityframes')} frames, onAnimationEnd={anim.get('onAnimationEnd')}")
        print(f"keyframe frames: {frames}")
        print(f"elements: {', '.join(names)}")
        return 0
    poses = pose_at(shape, a.clip, a.frame)
    for name in sorted(poses):
        p = poses[name]
        print(f"{name}: offset={p.offset.tolist()} rot={p.rot.tolist()} stretch={p.stretch.tolist()}")
    return 0
