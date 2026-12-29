"""A chain hung from a lever's tip to a door's eye bar, seated, clear at the sides and in its eye, over the clip poses.

usage: vsshape check chain SHAPE [--ramp N] [--seat 0.2] [--step 0.5] [--eye BracketEye]
SHAPE is the door as drawn, with its lifts held. It names TipPin (on the Lever), Links Link1..LinkN (the highest
number is the top link), Shackle and the eye bar (BracketEye, or the element `--eye` names). Poses: rest, and every `--step` frames of each clip that keys Lever,
Door or Chain, to its last keyframe. In each, measured in the top link's own frame, the tip pin's axis must lie
inside the link's opening with the pin's corners clear of both side bars, and the top bar's underside 0 to `--seat`
voxels over the pin's highest corner; measured in the shackle's frame, the eye bar must lie inside the shackle's loop
in y and z. `--ramp N` also prints, without gating, the worst seat and side error over the switch between the two
lifts: one held at its last frame while the other eases in over its first EASE frames, in N steps, the two poses
mixed by the ease's weight. Prints one line per clip and check with its worst pose; exits 1 on a fault, 2 on a shape
that lacks the parts.
"""
from __future__ import annotations

import argparse
import re

import numpy as np

from .. import anim, geom, poses
from ..anim import Pose
from ..shape import Shape

# The frames a clip advances while it eases in: BlockEntityFurnacePart.PoseOneOf starts it at AnimationSpeed 1.5 with
# EaseInSpeed 6, so 1/6 s at 30 frames a second times 1.5.
EASE = 7.5


def leaves(sh, el):
    return [e for e in sh.walk() if e.is_leaf() and (e.path == el.path or e.path.startswith(el.path + "/"))]


def local_box(sh, wm, frame_el, els):
    """The box, in frame_el's own frame, round the corners of els as posed."""
    inv = np.linalg.inv(wm[frame_el.path])
    pts = np.vstack([geom.corners(wm[e.path], e.size) for e in els])
    loc = (inv @ np.c_[pts, np.ones(len(pts))].T).T[:, :3]
    return loc.min(axis=0), loc.max(axis=0)


def measure(sh, wm, eye_name="BracketEye"):
    """(seat gap, side clearance, eye clearance) in one pose."""
    pin = sh.find("TipPin")
    axis_w = wm[pin.parent.path] @ np.r_[pin.origin, 1.0]
    corners = np.vstack([geom.corners(wm[e.path], e.size) for e in leaves(sh, pin)])
    r = np.max(np.hypot(corners[:, 0] - axis_w[0], corners[:, 1] - axis_w[1]))
    links = sorted((e for e in sh.walk() if re.fullmatch(r"Link\d+", e.name)), key=lambda e: int(e.name[4:]))
    top = links[-1]
    axis = (np.linalg.inv(wm[top.path]) @ axis_w)[:3]
    bars = [local_box(sh, wm, top, [e]) for e in leaves(sh, top)]
    top_bar = max(bars, key=lambda b: b[0][1])
    sides = [b for b in bars if b[1][1] - b[0][1] > 1.0]
    gap = np.abs((sides[1][0] + sides[1][1]) - (sides[0][0] + sides[0][1]))
    k = 0 if gap[0] > gap[2] else 2
    sides.sort(key=lambda b: b[0][k])
    seat = top_bar[0][1] - (axis[1] + r)
    side = min(axis[k] - r - sides[0][1][k], sides[-1][0][k] - (axis[k] + r))
    # The eye bar runs along x through the shackle: its section inside the shackle's x span, in the shackle's frame.
    shackle = sh.find("Shackle")
    loop = leaves(sh, shackle)
    span = np.vstack([geom.corners(wm[e.path], e.size) for e in loop])
    eye = sh.find(eye_name)
    lo_w = (wm[eye.path] @ np.r_[0.0, 0.0, 0.0, 1.0])[:3]
    hi_w = (wm[eye.path] @ np.r_[eye.size, 1.0])[:3]
    inv = np.linalg.inv(wm[shackle.path])
    cut = np.array([[x, y, z, 1.0] for x in (span[:, 0].min(), span[:, 0].max())
                    for y in (lo_w[1], hi_w[1]) for z in (lo_w[2], hi_w[2])])
    sec = (inv @ cut.T).T[:, :3]
    boxes = [local_box(sh, wm, shackle, [e]) for e in loop]
    rungs = sorted((b for b in boxes if b[1][2] - b[0][2] > 1.0 and b[1][1] - b[0][1] < 1.0), key=lambda b: b[0][1])
    cheeks = sorted((b for b in boxes if b[1][1] - b[0][1] > 1.0), key=lambda b: b[0][2])
    lo = (rungs[0][1][1], cheeks[0][1][2])
    hi = (rungs[-1][0][1], cheeks[-1][0][2])
    eye_clear = min(min(sec[:, i].min() - lo[j], hi[j] - sec[:, i].max()) for j, i in enumerate((1, 2)))
    return seat, side, eye_clear


def mix(a, b, w):
    """Pose dicts a and b mixed by weight w of b: offsets and turns lerped per element, a missing key read as rest."""
    out = {}
    for n in set(a) | set(b):
        pa, pb = a.get(n), b.get(n)
        oa = pa.offset if pa else np.zeros(3)
        ob = pb.offset if pb else np.zeros(3)
        ra = pa.rot if pa else np.zeros(3)
        rb = pb.rot if pb else np.zeros(3)
        out[n] = Pose(oa + (ob - oa) * w, ra + (rb - ra) * w, np.ones(3))
    return out


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape check chain", description=__doc__.split("\n")[0])
    ap.add_argument("shape")
    ap.add_argument("--ramp", type=int, default=0)
    ap.add_argument("--seat", type=float, default=0.2)
    ap.add_argument("--step", type=float, default=0.5)
    ap.add_argument("--eye", default="BracketEye")
    a = ap.parse_args(argv)
    sh = Shape.load(a.shape)
    if not all(sh.find(n) for n in ("TipPin", "Shackle", a.eye, "Lever")):
        print(f"the shape lacks TipPin, Shackle, {a.eye} or Lever")
        return 2
    lifts = [c for c in poses.all_clips(sh) if anim.keyframed_names(sh, c) & {"Lever", "Door", "Chain"}]
    groups = [("rest", [("rest", None)])] + [(c, poses.run(sh, c, a.step, to_last=True)) for c in lifts]
    faults = 0
    for name, runs in groups:
        worst = None
        bad = 0
        for label, p in runs:
            seat, side, eye = measure(sh, geom.world_matrices(sh, p), a.eye)
            ok = 0 <= seat <= a.seat and side >= 0 and eye >= 0
            bad += not ok
            score = min(seat, a.seat - seat, side, eye)
            if worst is None or score < worst[0]:
                worst = (score, label, seat, side, eye)
        faults += bad
        _, label, seat, side, eye = worst
        print(f"{name:8s} {len(runs):3d} poses, {bad} at fault; worst {label:12s} seat {seat:7.3f}  side {side:7.3f}  "
              f"eye {eye:7.3f}")
    if a.ramp and len(lifts) == 2:
        rest_seat = measure(sh, geom.world_matrices(sh, None), a.eye)[0]
        for held, easing in (lifts, lifts[::-1]):
            q = max(k["frame"] for k in anim.clip(sh, held)["keyframes"])
            end = anim.pose_at(sh, held, q)
            worst_seat, worst_side = 0.0, np.inf
            for k in range(a.ramp + 1):
                w = k / a.ramp
                p = mix(end, anim.pose_at(sh, easing, EASE * w), w)
                seat, side, _ = measure(sh, geom.world_matrices(sh, p), a.eye)
                worst_seat = max(worst_seat, abs(seat - rest_seat))
                worst_side = min(worst_side, side)
            print(f"switch {held} held, {easing} easing in over {EASE:g} frames, {a.ramp} steps (not gated): seat off "
                  f"its rest by up to {worst_seat:.3f}, least side clearance {worst_side:.3f}")
    print(f"{faults} fault(s)")
    return 1 if faults else 0
