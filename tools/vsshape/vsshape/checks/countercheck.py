"""The stroke counter of the proposed cast and wood MP pumps: its hanging lever's keys against the cam on the crank shaft, its
case against the parts round it, and its lid through its clips.

usage: vsshape check countercheck SHAPE steps|depth|rest|standing|lid|closed [--driver PATH]...
  steps     the lever's rotationX keys in cycle, frame to frame and across the wrap: exits 1 on a step over STEP deg
  depth     the driver in the lever and the lever in the driver at every half frame of cycle: exits 1 past DEPTH
  rest      the clearance from the lever to the cam at each frame of cycle that keys the lever at 0: exits 1 under
            REST
  lid       the lid's leaves against every other leaf at each frame of counterlidopen: exits 1 past DEPTH
  closed    the clip counterlidclosed: keys CounterLid alone, with counterlidopen's frame count, from counterlidopen's
            last pose back to its first, and ends on Hold: exits 1 naming each of these that fails
  standing  at rest, every leaf of Counter/ but the lever and the lid against every leaf outside Counter/ and Bed/:
            exits 1 when one stands inside another
The drivers are the leaves under each --driver PATH (a slash path from the root); without one, the leaves outside
Counter/ whose own name starts with Counter: the cast's CounterCam and CounterCollar plates, the wood's CounterCam.
Gaps and depths are voxels, read from each leaf's surface samples (SAMPLE apart) to the other leaf's box: a gap is
negative by the depth a sample lies inside.
"""
from __future__ import annotations

import argparse

import numpy as np

from .. import anim, geom
from ..shape import Shape
from .common import surface_points

LEVER, LID = "Counter/CounterLever", "Counter/CounterLid"
STEP, DEPTH, REST = 15.0, 0.03, 0.02
SAMPLE = 0.01


def under(path, ref):
    return path == ref or path.startswith(ref + "/")


def leaves(sh, keep):
    return [e for e in sh.walk() if np.all(e.size > 1e-6) and keep(e.path)]


def is_driver(path, drivers):
    if drivers:
        return any(under(path, d) for d in drivers)
    return not under(path, "Counter") and path.rsplit("/", 1)[-1].startswith("Counter")


def box_gap(pts, m, size):
    """Signed distance from each world point in pts to the box of `size` placed by world matrix m."""
    loc = (np.linalg.inv(m) @ np.c_[pts, np.ones(len(pts))].T).T[:, :3]
    q = np.abs(loc - size / 2) - size / 2
    return np.linalg.norm(np.maximum(q, 0.0), axis=1) + np.minimum(q.max(axis=1), 0.0)


def gaps(a_els, b_els, wm, pts):
    """Per pair (a, b) whose boxes come within 0.5: the least gap either way between the two leaves."""
    out = {}
    world = {e.path: (wm[e.path] @ np.c_[pts[e.path], np.ones(len(pts[e.path]))].T).T[:, :3] for e in a_els + b_els}
    for a in a_els:
        wa = world[a.path]
        for b in b_els:
            wb = world[b.path]
            if np.any(wa.min(0) > wb.max(0) + 0.5) or np.any(wb.min(0) > wa.max(0) + 0.5):
                continue
            out[(a.path, b.path)] = min(box_gap(wa, wm[b.path], b.size).min(), box_gap(wb, wm[a.path], a.size).min())
    return out


def lever_keys(sh):
    clip = anim.clip(sh, "cycle")
    return {k["frame"]: float(k["elements"]["CounterLever"].get("rotationX", 0.0))
            for k in clip["keyframes"] if "CounterLever" in k["elements"]}


def steps(sh):
    keys = lever_keys(sh)
    fs = sorted(keys)
    worst = max(((abs(keys[fs[(i + 1) % len(fs)]] - keys[f]), f, fs[(i + 1) % len(fs)]) for i, f in enumerate(fs)))
    print(f"{len(fs)} lever keys, {min(keys.values()):+.2f}..{max(keys.values()):+.2f} deg; largest step "
          f"{worst[0]:.2f} deg f{worst[1]:g}..f{worst[2]:g}, limit {STEP}")
    return worst[0] > STEP


def lever_driver(sh, frames, drivers):
    clip = anim.Clip(anim.clip(sh, "cycle"))
    a_els = leaves(sh, lambda p: under(p, LEVER))
    b_els = leaves(sh, lambda p: is_driver(p, drivers))
    pts = {e.path: surface_points(e.size, SAMPLE) for e in a_els + b_els}
    out = []
    for f in frames:
        g = gaps(a_els, b_els, geom.world_matrices(sh, clip.pose(f)), pts)
        least = min(g.items(), key=lambda kv: kv[1]) if g else (("", ""), np.inf)
        out.append((f, least[1], least[0]))
    return out


def depth(sh, drivers):
    rows = lever_driver(sh, np.arange(0.0, float(anim.clip(sh, "cycle")["quantityframes"]), 0.5), drivers)
    f, g, (a, b) = min(rows, key=lambda r: r[1])
    bad = [r for r in rows if -r[1] > DEPTH]
    for rf, rg, (ra, rb) in bad:
        print(f"  f{rf:g}: {ra} x {rb} {-rg:.3f} deep")
    print(f"{len(rows)} half frames; deepest {max(-g, 0.0):.3f} at f{f:g} ({a} x {b}), limit {DEPTH}; "
          f"{len(bad)} past")
    return bool(bad)


def rest(sh, drivers):
    keys = lever_keys(sh)
    frames = [f for f in sorted(keys) if keys[f] == 0.0]
    rows = lever_driver(sh, frames, drivers)
    f, g, (a, b) = min(rows, key=lambda r: r[1])
    bad = [r for r in rows if r[1] < REST]
    for rf, rg, (ra, rb) in bad:
        print(f"  f{rf:g}: {ra} x {rb} {rg:+.3f}")
    print(f"{len(rows)} frames keyed 0; least clearance {g:+.3f} at f{f:g} ({a} x {b}), limit {REST}; {len(bad)} under")
    return bool(bad)


def lid(sh):
    clip = anim.Clip(anim.clip(sh, "counterlidopen"))
    a_els = leaves(sh, lambda p: under(p, LID))
    b_els = leaves(sh, lambda p: not under(p, LID))
    pts = {e.path: surface_points(e.size, 0.05) for e in a_els + b_els}
    rows = []
    for f in np.arange(0.0, float(clip.q), 1.0):
        g = gaps(a_els, b_els, geom.world_matrices(sh, clip.pose(f)), pts)
        least = min(g.items(), key=lambda kv: kv[1]) if g else (("", ""), np.inf)
        rows.append((f, least[1], least[0]))
    bad = [r for r in rows if -r[1] > DEPTH]
    for rf, rg, (ra, rb) in bad:
        print(f"  f{rf:g}: {ra} x {rb} {-rg:.3f} deep")
    f, g, (a, b) = min(rows, key=lambda r: r[1])
    print(f"{len(rows)} frames; least gap {g:+.3f} at f{f:g} ({a} x {b}), depth limit {DEPTH}; {len(bad)} past")
    return bool(bad)


def same_pose(p, q):
    return p is not None and q is not None and all(
        np.allclose(getattr(p, k), getattr(q, k), atol=1e-6) for k in ("offset", "rot", "stretch"))


def closed(sh):
    try:
        shut_raw = anim.clip(sh, "counterlidclosed")
    except KeyError:
        print("counterlidclosed: no such clip")
        return True
    opened_raw = anim.clip(sh, "counterlidopen")
    shut = anim.Clip(shut_raw)
    opened = anim.Clip(opened_raw)
    faults = []
    if set(anim.keyframed_names(sh, "counterlidclosed")) != {"CounterLid"}:
        faults.append("keys other than CounterLid")
    if shut_raw["quantityframes"] != opened_raw["quantityframes"]:
        faults.append(f"{shut_raw['quantityframes']} frames, counterlidopen has {opened_raw['quantityframes']}")
    if not same_pose(shut.pose(0.0).get("CounterLid"), opened.pose(opened.q - 1.0).get("CounterLid")):
        faults.append("first pose is not counterlidopen's last")
    if not same_pose(shut.pose(shut.q - 1.0).get("CounterLid"), opened.pose(0.0).get("CounterLid")):
        faults.append("last pose is not counterlidopen's first")
    if not shut.hold:
        faults.append("does not end on Hold")
    if faults:
        print("counterlidclosed fails: " + "; ".join(faults))
    else:
        print(f"counterlidclosed: keys CounterLid alone, {shut_raw['quantityframes']} frames, back to counterlidopen's "
              f"first pose, ends on Hold; no fault")
    return bool(faults)


def standing(sh):
    a_els = leaves(sh, lambda p: under(p, "Counter") and not under(p, LEVER) and not under(p, LID))
    b_els = leaves(sh, lambda p: not under(p, "Counter") and not under(p, "Bed"))
    pts = {e.path: surface_points(e.size, 0.05) for e in a_els + b_els}
    g = gaps(a_els, b_els, geom.world_matrices(sh), pts)
    bad = sorted((v, k) for k, v in g.items() if v < -1e-3)
    for v, (a, b) in bad:
        print(f"  {a} x {b} {-v:.3f} deep")
    least = min(((v, k) for k, v in g.items()), default=(np.inf, ("", "")))
    print(f"{len(a_els)} counter leaves against {len(b_els)} others, {len(g)} pairs within 0.5; least gap "
          f"{least[0]:+.3f} ({least[1][0]} x {least[1][1]}); {len(bad)} inside")
    return bool(bad)


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape check countercheck", description=__doc__.split("\n")[0])
    ap.add_argument("shape")
    ap.add_argument("mode", choices=("steps", "depth", "rest", "standing", "lid", "closed"))
    ap.add_argument("--driver", action="append", default=[], metavar="PATH",
                    help="a slash path whose leaves drive the lever (repeatable)")
    a = ap.parse_args(argv)
    sh = Shape.load(a.shape)
    bad = {
        "steps": lambda: steps(sh),
        "depth": lambda: depth(sh, a.driver),
        "rest": lambda: rest(sh, a.driver),
        "standing": lambda: standing(sh),
        "lid": lambda: lid(sh),
        "closed": lambda: closed(sh),
    }[a.mode]()
    return 1 if bad else 0
