"""Pose runs: the sequences of poses the checks sample, named by a short spec.

A run spec is one of:

    rest            the shape as drawn
    CLIP            every `step` frames of CLIP from 0 to its quantityframes (exclusive), or to its last
                    keyframe (inclusive) with `to_last`
    CLIP+B+C@F      CLIP as above with each further clip laid over it: B at the same frame modulo B's own
                    length, C held at frame F; offsets and turns add, stretches multiply
    CLIP@F~N        the pose of CLIP at frame F scaled from nothing to whole in N equal steps (N + 1 poses):
                    a screw or gear run from rest to a held setting at the rates its keys give
    turn:NAMES:AXIS:FROM:TO:STEP
                    a turn code makes with no clip: each element of the comma list NAMES turned about its own
                    rotationOrigin on AXIS (x, y or z) by an angle added to its stored rotation, from FROM to TO
                    degrees inclusive every STEP, the last pose at TO even when STEP does not divide the span

Poses are dicts of element NAME to `anim.Pose`, as `geom.world_matrices` takes them.
"""
from __future__ import annotations

from dataclasses import dataclass

import numpy as np

from . import anim
from .anim import Pose
from .shape import Shape


@dataclass
class Layer:
    clip: str
    hold: float | None = None


def parse(spec: str) -> tuple[list[Layer], int | None]:
    """The layers of a run spec and its ramp step count (None unless the spec ends in ~N).

    Raises ValueError on an empty layer, a ramp with more than one layer, or a ramp without a held frame.
    """
    ramp = None
    if "~" in spec:
        spec, n = spec.rsplit("~", 1)
        ramp = int(n)
    layers = []
    for part in spec.split("+"):
        if not part:
            raise ValueError(f"empty layer in run {spec!r}")
        clip, _, hold = part.partition("@")
        layers.append(Layer(clip, float(hold) if hold else None))
    if ramp is not None and (len(layers) != 1 or layers[0].hold is None):
        raise ValueError(f"a ramp is one clip at a held frame, CLIP@F~N: {spec!r}")
    return layers, ramp


def merge(a: dict, b: dict) -> dict:
    """Two pose dicts laid together per element name: offsets and turns add, stretches multiply."""
    out = {k: Pose(p.offset.copy(), p.rot.copy(), p.stretch.copy()) for k, p in a.items()}
    for k, p in b.items():
        if k in out:
            out[k].offset = out[k].offset + p.offset
            out[k].rot = out[k].rot + p.rot
            out[k].stretch = out[k].stretch * p.stretch
        else:
            out[k] = Pose(p.offset.copy(), p.rot.copy(), p.stretch.copy())
    return out


def clip_frames(shape: Shape, clip: str, step: float = 1.0, to_last: bool = False) -> np.ndarray:
    """The frames a run of `clip` samples: 0 up to quantityframes exclusive, or to the last keyframe inclusive."""
    a = anim.clip(shape, clip)
    if to_last:
        last = max(k["frame"] for k in a.get("keyframes", [])) if a.get("keyframes") else 0.0
        return np.arange(0.0, last + 1e-9, step)
    q = float(a.get("quantityframes", 0) or 0)
    return np.arange(0.0, q - 1e-9, step) if q > 0 else np.array([0.0])


def pose(shape: Shape, layers: list[Layer], frame: float, clips: dict | None = None) -> dict:
    """The laid-together pose of `layers` at `frame` of the first. `clips` maps clip codes to their `anim.Clip`
    and gains any a layer lacks; a caller posing many frames passes one dict to every call."""
    clips = {} if clips is None else clips
    out: dict = {}
    for i, layer in enumerate(layers):
        if layer.hold is not None:
            f = layer.hold
        elif i == 0:
            f = frame
        else:
            q = float(anim.clip(shape, layer.clip).get("quantityframes", 0) or 0)
            f = frame % q if q else 0.0
        if layer.clip not in clips:
            clips[layer.clip] = anim.Clip(anim.clip(shape, layer.clip))
        out = merge(out, clips[layer.clip].pose(f))
    return out


def parse_turn(shape: Shape, spec: str) -> tuple[list[str], int, np.ndarray]:
    """(names, axis index, angles in degrees) of a `turn:NAMES:AXIS:FROM:TO:STEP` spec.

    Raises ValueError on a malformed spec, an axis other than x, y or z, or a STEP of zero or less; KeyError on a
    name the shape holds no element of.
    """
    parts = spec.split(":")
    if len(parts) != 6 or parts[0] != "turn" or parts[2] not in ("x", "y", "z"):
        raise ValueError(f"a turn run is turn:NAMES:AXIS:FROM:TO:STEP with AXIS x, y or z: {spec!r}")
    names = parts[1].split(",")
    held = {e.name for e in shape.walk()}
    for n in names:
        if n not in held:
            raise KeyError(f"no element {n!r} to turn in {spec!r}")
    lo, hi, step = float(parts[3]), float(parts[4]), float(parts[5])
    if step <= 0:
        raise ValueError(f"a turn run steps by more than zero: {spec!r}")
    n = int(np.floor(abs(hi - lo) / step + 1e-9))
    angles = lo + np.sign(hi - lo) * step * np.arange(n + 1)
    if abs(angles[-1] - hi) > 1e-9:
        angles = np.append(angles, hi)
    return names, "xyz".index(parts[2]), angles


def run(shape: Shape, spec: str, step: float = 1.0, to_last: bool = False) -> list[tuple[str, dict | None]]:
    """(label, poses) for every pose of a run; poses is None for `rest`. Labels read "CLIP fF" or, in a ramp,
    "CLIP tT"; a turn run's read "turn ANGLE". Raises KeyError on a clip or turned element the shape does not hold."""
    if spec == "rest":
        return [("rest", None)]
    if spec.startswith("turn:"):
        names, axis, angles = parse_turn(shape, spec)
        out = []
        for a in angles:
            rot = np.zeros(3)
            rot[axis] = a
            out.append((f"turn {a:g}", {n: Pose(rot=rot.copy()) for n in names}))
        return out
    layers, ramp = parse(spec)
    name = spec.split("~")[0]
    if ramp is not None:
        full = anim.pose_at(shape, layers[0].clip, layers[0].hold)
        return [(f"{name} t{t:.4f}", {k: Pose(p.offset * t, p.rot * t, p.stretch) for k, p in full.items()})
                for t in np.linspace(0.0, 1.0, ramp + 1)]
    base = layers[0]
    frames = [base.hold] if base.hold is not None else clip_frames(shape, base.clip, step, to_last)
    clips: dict = {}
    return [(f"{name} f{f:g}", pose(shape, layers, float(f), clips)) for f in frames]


def moving(shape: Shape, spec: str) -> set[str]:
    """Element names some layer of the run keys, or a turn run turns; empty for `rest`."""
    if spec == "rest":
        return set()
    if spec.startswith("turn:"):
        return set(parse_turn(shape, spec)[0])
    names: set[str] = set()
    for layer in parse(spec)[0]:
        names |= anim.keyframed_names(shape, layer.clip)
    return names


def all_clips(shape: Shape) -> list[str]:
    """Every clip's code (its name where it has none), in file order."""
    return [a.get("code") or a.get("name") for a in shape.animations]
