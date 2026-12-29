"""Whether every joint of a curve built of turned boxes is closed, at rest and in every pose of its clips.

A joint is two sibling leaves turned about the same one axis of their parent (one may be unturned), at least one
turned, whose sections across that axis have corners within 0.3 of each other, the two boxes lying on opposite
sides of that corner; each box's end edge there is its edge at the corner facing the other box, and the two end
edges stand 1 to 89 deg apart. A leaf's turn and place are its own plus its keyed pose, so a curve keyed per pose
is judged in each pose, and two leaves may form a joint in one pose and none in another. The region between the
two end edges (their convex hull, less 0.02 at its rim) is sampled on a 0.05 grid at five depths across the pair's
common span along the axis; a point that no leaf of the shape covers in that pose is open (a gap or a step that
shows through).

Judges every pose of each run (default rest and every integer frame of every clip; `--run` as `vsshape.poses`
gives them), or with --clip CLIP --frame F that one held pose alone. Prints each joint open in some pose (the
parent, the two leaves, the angle, the corner in world voxels, the open count and the widest open run, all in the
pose where the open count is largest, that pose's label and in how many of its judged poses it is open), then per
run its poses, its joints and the open count of its worst pose, then a total. Exits 1 on any open joint, 2 on a
clip the shape does not hold or a malformed run.
"""
from __future__ import annotations

import itertools
import argparse

import numpy as np

from .. import geom, poses
from ..shape import Shape
from .common import add_run_args

TOL = 0.3
GRID = 0.05
RIM = 0.02


def section(el, pose=None):
    """The box's corners in its parent's frame under `pose` (an `anim.Pose` or None for rest) and its turn axis
    k (None when unturned), or None when it is turned about more than one axis."""
    rot = el.rot if pose is None else el.rot + np.asarray(pose.rot, float)
    k = [i for i in range(3) if abs(rot[i]) > 1e-9]
    k = k[0] if len(k) == 1 else (None if not k else -1)
    if k == -1:
        return None
    m = geom.local_matrix(el, pose)
    c = geom.corners(m, el.size)
    return c, k


def rect(c, k):
    a, b = [i for i in range(3) if i != k]
    pts = c[:, [a, b]]
    uniq = pts[np.unique(np.round(pts, 5), axis=0, return_index=True)[1]]
    cen = uniq.mean(0)
    ang = np.arctan2(uniq[:, 1] - cen[1], uniq[:, 0] - cen[0])
    return uniq[np.argsort(ang)], (c[:, k].min(), c[:, k].max()), (a, b)


def end_edge(poly, i, toward):
    """Of the two edges of `poly` at its corner i, the one facing the point `toward`: its outward normal has the
    larger component towards it."""
    best = None
    cen = poly.mean(0)
    for j in ((i + 1) % 4, (i - 1) % 4):
        e = (poly[i], poly[j])
        mid = (e[0] + e[1]) / 2
        d = e[1] - e[0]
        n = np.array([d[1], -d[0]]) / np.linalg.norm(d)
        if np.dot(n, mid - cen) < 0:
            n = -n
        score = np.dot(n, toward - poly[i])
        if best is None or score > best[0]:
            best = (score, e)
    return best[1]


def in_hull(pts, hull):
    """Points inside the convex polygon `hull` (any winding) by at least RIM."""
    n = len(hull)
    area = sum(hull[i][0] * hull[(i + 1) % n][1] - hull[(i + 1) % n][0] * hull[i][1] for i in range(n))
    s = 1.0 if area > 0 else -1.0
    ok = np.ones(len(pts), bool)
    for i in range(n):
        p, q = hull[i], hull[(i + 1) % n]
        d = q - p
        ln = np.linalg.norm(d)
        if ln < 1e-9:
            continue
        cross = s * (d[0] * (pts[:, 1] - p[1]) - d[1] * (pts[:, 0] - p[0])) / ln
        ok &= cross > RIM
    return ok


def convex_hull(pts):
    pts = sorted(map(tuple, pts))
    if len(pts) < 3:
        return np.array(pts)

    def half(seq):
        out = []
        for p in seq:
            while len(out) >= 2 and ((out[-1][0] - out[-2][0]) * (p[1] - out[-2][1])
                                     - (out[-1][1] - out[-2][1]) * (p[0] - out[-2][0])) <= 1e-12:
                out.pop()
            out.append(p)
        return out
    lo, hi = half(pts), half(reversed(pts))
    return np.array(lo[:-1] + hi[:-1])


def judge(sh: Shape, pose: dict | None) -> list[tuple]:
    """Per joint of the shape posed by `pose` (element NAME to `anim.Pose`, None for rest): (parent path, first
    leaf, second leaf, angle deg, corner in world voxels, open sample count, widest open run)."""
    pose = pose or {}
    wm = geom.world_matrices(sh, pose)
    leaves = sh.leaves()
    sizes = np.array([e.size for e in leaves])
    cache = {}

    def covered(world):
        if not cache:
            ms = np.array([wm[e.path] for e in leaves])
            unit = np.array([[x, y, z, 1.0] for x in (0, 1) for y in (0, 1) for z in (0, 1)])
            cw = np.einsum("lij,lcj->lci", ms, unit[None, :, :] * np.c_[sizes, np.ones(len(sizes))][:, None, :])
            cache.update(inv=np.linalg.inv(ms), lo=cw[:, :, :3].min(1), hi=cw[:, :, :3].max(1))
        near = np.all((cache["lo"] < world.max(0) + 1e-4) & (cache["hi"] > world.min(0) - 1e-4), axis=1)
        h = np.c_[world, np.ones(len(world))].T
        loc = np.einsum("lij,jn->lni", cache["inv"][near, :3, :], h)
        inside = (loc > -1e-6) & (loc < sizes[near][:, None, :] + 1e-6)
        return np.any(np.all(inside, axis=2), axis=0)

    out = []
    for parent in sh.walk():
        kids = [c for c in parent.children if c.is_leaf()]
        secs = {}
        for c in kids:
            s = section(c, pose.get(c.name))
            if s is not None:
                secs[c.path] = s
        pm = wm[parent.path]
        rects = {}
        for A, B in itertools.combinations([c for c in kids if c.path in secs], 2):
            (ca, ka), (cb, kb) = secs[A.path], secs[B.path]
            if ka is None and kb is None:
                continue
            k = ka if ka is not None else kb
            if kb is not None and kb != k:
                continue
            for path, c in ((A.path, ca), (B.path, cb)):
                if (path, k) not in rects:
                    rects[path, k] = rect(c, k)
            pa, sa, (a, b) = rects[A.path, k]
            pb, sb, _ = rects[B.path, k]
            if len(pa) != 4 or len(pb) != 4:
                continue
            lo, hi = max(sa[0], sb[0]), min(sa[1], sb[1])
            if hi - lo < 0.05:
                continue
            best = None
            for i in range(4):
                for j in range(4):
                    gap = np.linalg.norm(pa[i] - pb[j])
                    if gap > TOL or (best and gap >= best[0]):
                        continue
                    corner = (pa[i] + pb[j]) / 2
                    if np.dot(pa.mean(0) - corner, pb.mean(0) - corner) >= 0:
                        continue
                    ea, eb = end_edge(pa, i, pb.mean(0)), end_edge(pb, j, pa.mean(0))
                    da, db = ea[1] - ea[0], eb[1] - eb[0]
                    cos = abs(np.dot(da, db)) / np.linalg.norm(da) / np.linalg.norm(db)
                    ang = np.degrees(np.arccos(min(1.0, cos)))
                    if not 1.0 < ang < 89.0:
                        continue
                    best = (gap, ea, eb, corner, ang)
            if best is None:
                continue
            _, ea, eb, corner, ang = best
            at = np.zeros(3)
            at[a], at[b], at[k] = corner[0], corner[1], (lo + hi) / 2
            cw = (pm @ np.r_[at, 1.0])[:3]
            bad, worst = 0, 0.0
            hull = convex_hull(np.array([ea[0], ea[1], eb[0], eb[1]]))
            if len(hull) >= 3:
                x0, y0 = hull.min(0)
                x1, y1 = hull.max(0)
                X, Y = np.meshgrid(np.arange(x0, x1 + 1e-9, GRID), np.arange(y0, y1 + 1e-9, GRID))
                pts = np.c_[X.ravel(), Y.ravel()]
                pts = pts[in_hull(pts, hull)]
                for d in np.linspace(lo + RIM, hi - RIM, 5) if len(pts) else ():
                    loc = np.zeros((len(pts), 3))
                    loc[:, a], loc[:, b], loc[:, k] = pts[:, 0], pts[:, 1], d
                    world = (pm @ np.c_[loc, np.ones(len(loc))].T).T[:, :3]
                    miss = ~covered(world)
                    bad += int(miss.sum())
                    if miss.any():
                        worst = max(worst, float(np.ptp(pts[miss], axis=0).max()) + GRID)
            out.append((parent.path, A.name, B.name, ang, cw, bad, worst))
    return out


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape check curvecheck", description=__doc__.split("\n")[0])
    ap.add_argument("shape")
    ap.add_argument("--clip", help="judge the pose at --frame of this clip (CLIP or CLIP+B+C@F) alone")
    ap.add_argument("--frame", type=float, default=0.0, help="the frame --clip is held at (default 0)")
    add_run_args(ap, 1.0)
    a = ap.parse_args(argv)
    sh = Shape.load(a.shape)
    try:
        if a.clip:
            if a.run:
                print("--clip judges one pose; --run belongs without it")
                return 2
            layers, ramp = poses.parse(a.clip)
            if ramp is not None:
                raise ValueError(f"--clip holds a frame, not a ramp: {a.clip!r}")
            runs = [(a.clip, [(f"{a.clip} f{a.frame:g}", poses.pose(sh, layers, a.frame))])]
        else:
            runs = [(r, poses.run(sh, r, a.step, a.to_last)) for r in a.run or ["rest"] + poses.all_clips(sh)]
    except (KeyError, ValueError) as e:
        print(e)
        return 2
    seen: dict = {}
    joints: dict = {}
    lines = []
    for spec, run in runs:
        found, worst = set(), (-1, None)
        for label, pose in run:
            key = None if not pose else tuple(sorted(
                (n, tuple(np.round(np.r_[p.offset, p.rot, p.stretch], 6))) for n, p in pose.items()))
            if key not in seen:
                seen[key] = judge(sh, pose)
            opened = 0
            for parent, na, nb, ang, cw, bad, wide in seen[key]:
                j = joints.setdefault((parent, na, nb), {"poses": 0, "open": 0, "worst": None})
                j["poses"] += 1
                found.add((parent, na, nb))
                if bad:
                    j["open"] += 1
                    opened += 1
                    if j["worst"] is None or (bad, wide) > j["worst"][:2]:
                        j["worst"] = (bad, wide, ang, cw, label)
            if opened > worst[0]:
                worst = (opened, label)
        lines.append(f"run {spec}: {len(run)} poses, {len(found)} joints; {max(worst[0], 0)} open"
                     + (f" at worst ({worst[1]})" if worst[0] > 0 else ""))
    opened = 0
    for (parent, na, nb), j in joints.items():
        if j["worst"] is None:
            continue
        opened += 1
        bad, wide, ang, cw, label = j["worst"]
        print(f"open  {parent}  {na} | {nb}  {ang:.1f} deg  at ({cw[0]:.2f}, {cw[1]:.2f}, {cw[2]:.2f})  open {bad}  "
              f"widest {wide:.2f}  worst at {label}, open in {j['open']} of {j['poses']} poses")
    for line in lines:
        print(line)
    total = sum(len(r) for _, r in runs)
    print(f"{len(joints)} joints over {total} poses; {opened} open")
    return 1 if opened else 0
