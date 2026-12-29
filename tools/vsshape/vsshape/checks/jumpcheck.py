"""Keyed parts that jump: move farther in one frame of a clip than the frames beside it carry them.

For each clip and each keyframed element, the travel in frame f is the path its subtree's leaf corners run from f
to f + 1, sampled every 0.25 frame (the farthest-moving corner per step, summed), the clip posed as the game draws
it (anim.Clip) and the last frame running to frame 0, except in a Hold clip, whose last frame the game holds. A
sample step over which some
keyed rotation of the clip, read from the interpolated keyframe angles and never reduced modulo 360, changes by more
than 30 deg is cut into steps of 30 deg or less, so a whole turn between two samples counts as travel. A frame is a
jump when its travel exceeds --limit (default 0.6 voxels) and it lies in no run of 4 frames that each
travel within a quarter of it (a steady turn or slide at any speed) and in no chain of 4 or more frames whose adjacent
pairs differ by at most a quarter of the larger (a part keyed every frame on a crank, accelerating and slowing
smoothly); a burst of one or two frames, or a single-frame spike, has edges that jump and is one. A jump in the wrap frame of an
element whose keyed rotation, or a keyed ancestor's, changes there by a whole number of 45 deg steps is listed as
WRAP: a part that turns on net over the clip, which a looping clip can only turn back in some frame; so is one in the
wrap frame of an element that --spec FILE's `wraps` ([{clip, element, reason}], wrapcheck's list) names for that
clip, a wrap the machine's code drives. A `trips` entry of --spec FILE ([{clip, element, limit, reason}]) is a
part a code-driven trip throws quickly: in that clip the element may travel up to its limit voxels a frame, every
other element keeping --limit. Each trip prints as TRIP with the worst travel of the frames it exempts (those over --limit that are no steady run); a trip whose clip or element the
shape lacks is an error (exit 2). --table
prints, per frame of --table-clip (default cycle), the travel of each element named. Exits 1 on a jump that is not
WRAP.
"""
from __future__ import annotations

import argparse

import numpy as np

from .. import anim, geom
from ..shape import Shape
from .common import load_spec

SUB = 4
MAXTURN = 30.0
STEADY = 0.25
STEADY_RUN = 4


def steady(t: np.ndarray, f: int) -> bool:
    """Whether frame f lies in a run of at least STEADY_RUN frames (cyclic) either all travelling within STEADY of
    t[f], or each within STEADY of the larger of it and the frame beside it (a ramp)."""
    q, d = len(t), t[f]
    run = 1
    for step in (1, -1):
        g = (f + step) % q
        while run < q and abs(t[g] - d) <= STEADY * d:
            run += 1
            g = (g + step) % q
    if run >= STEADY_RUN:
        return True
    run = 1
    for step in (1, -1):
        g = f
        while run < q:
            h = (g + step) % q
            if abs(t[h] - t[g]) > STEADY * max(t[h], t[g]):
                break
            run += 1
            g = h
    return run >= STEADY_RUN


def travels(sh: Shape, code: str, names: list):
    """(frame count, per keyed element name its travel in each frame of the clip)."""
    q = int(anim.clip(sh, code).get("quantityframes", 0) or 0)
    clip = anim.Clip(anim.clip(sh, code))
    subs = {n: [e for e in sh.walk() if e.is_leaf() and (e.path == sh.find(n).path
                                                         or e.path.startswith(sh.find(n).path + "/"))]
            for n in names}
    out = {n: np.zeros(q) for n in names}

    def corners_at(pose):
        wm = geom.world_matrices(sh, pose)
        return {n: np.vstack([geom.corners(wm[e.path], e.size) for e in subs[n]]) for n in names if subs[n]}

    def at(x):
        return clip.pose(min(x, q - 1) if clip.hold else x)

    prev_pose = at(0.0)
    prev = corners_at(prev_pose)
    for i in range(1, q * SUB + 1):
        pose = at(i / SUB)
        turn = max((np.abs(pose[k].rot - prev_pose[k].rot).max() for k in pose if k in prev_pose), default=0.0)
        cuts = max(1, int(np.ceil(turn / MAXTURN)))
        for j in range(1, cuts + 1):
            pts = corners_at(pose if j == cuts else at((i - 1 + j / cuts) / SUB))
            for n in pts:
                out[n][(i - 1) // SUB] += np.linalg.norm(pts[n] - prev[n], axis=1).max()
            prev = pts
        prev_pose = pose
    return q, out


def wrap_turn(sh: Shape, code: str, name: str, q: int) -> bool:
    """Whether name or a keyed ancestor turns by a whole number of 45 deg steps from the last frame to frame 0."""
    keyed = anim.keyframed_names(sh, code)
    a, b = anim.pose_at(sh, code, q - 1), anim.pose_at(sh, code, q)
    e = sh.find(name)
    while e is not None:
        if e.name in keyed:
            d = np.asarray(b[e.name].rot, float) - np.asarray(a[e.name].rot, float)
            steps = d / 45.0
            if np.any(np.abs(d) > 1e-3) and np.all(np.abs(steps - np.round(steps)) < 1e-3):
                return True
        e = e.parent
    return False


def check(sh: Shape, limit: float = 0.6, allow: frozenset = frozenset(), trips: dict | None = None):
    """(kind, clip, frame, frame count, name, travel, before, after) per jump or wrap, and the travels per clip.
    `allow` holds the (clip, element name) pairs whose wrap frame is a WRAP whatever it turns. `trips` maps a
    (clip, element name) to the limit that element may travel a frame in that clip."""
    trips = trips or {}
    found, tables = [], {}
    for clip in sh.animations:
        code = clip.get("code") or clip.get("name")
        names = sorted(n for n in anim.keyframed_names(sh, code) if sh.find(n) is not None)
        if not names or int(clip.get("quantityframes", 0) or 0) < 2:
            continue
        q, tr = travels(sh, code, names)
        tables[code] = tr
        for n in names:
            t = tr[n]
            for f in range(q):
                if t[f] <= trips.get((code, n), limit) or steady(t, f):
                    continue
                kind = "WRAP" if f == q - 1 and ((code, n) in allow or wrap_turn(sh, code, n, q)) else "JUMP"
                found.append((kind, code, f, q, n, t[f], t[f - 1], t[(f + 1) % q]))
    return found, tables


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape check jumpcheck", description=__doc__.split("\n")[0])
    ap.add_argument("shape")
    ap.add_argument("--limit", type=float, default=0.6, help="travel a frame may carry, voxels (default 0.6)")
    ap.add_argument("--table", nargs="*", default=[], help="element names whose per-frame travel to print")
    ap.add_argument("--table-clip", default="cycle", help="the clip --table reads (default cycle)")
    ap.add_argument("--spec", help="checks JSON whose `wraps` lists wraps the machine's code drives")
    a = ap.parse_args(argv)
    wraps = (load_spec(a.spec, "wraps") or []) if a.spec else []
    trips = (load_spec(a.spec, "trips") or []) if a.spec else []
    sh = Shape.load(a.shape)
    codes = {c.get("code") or c.get("name") for c in sh.animations}
    for t in trips:
        if t["clip"] not in codes:
            print("trips: no clip %s" % t["clip"])
            return 2
        if sh.find(t["element"]) is None:
            print("trips: no element %s" % t["element"])
            return 2
    found, tables = check(sh, a.limit, frozenset((w["clip"], w["element"]) for w in wraps),
                          {(t["clip"], t["element"]): t["limit"] for t in trips})
    for kind, code, f, q, n, d, before, after in found:
        print("%s %-17s f%-2d..%-2d %-14s travel %6.2f (frame before %5.2f, after %5.2f)"
              % (kind, code, f, (f + 1) % q, n, d, before, after))
    for t in trips:
        tt = tables.get(t["clip"], {}).get(t["element"])
        if tt is not None:
            worst = max((tt[f] for f in range(len(tt)) if tt[f] > a.limit and not steady(tt, f)), default=0.0)
            print("TRIP %-17s %-14s worst travel %6.2f of limit %.2f: %s"
                  % (t["clip"], t["element"], worst, t["limit"], t["reason"]))
    tr = tables.get(a.table_clip)
    if a.table and tr is not None:
        q = len(next(iter(tr.values())))
        print(f"per-frame travel in {a.table_clip}, voxels:")
        print("  f  " + " ".join("%13s" % n[:13] for n in a.table))
        for f in range(q):
            print("%3d  " % f + " ".join("%13.2f" % tr[n][f] if n in tr else "%13s" % "-" for n in a.table))
    jumps = sum(1 for x in found if x[0] == "JUMP")
    print("jumps %d (limit %.2f voxels a frame)" % (jumps, a.limit))
    return 1 if jumps else 0
