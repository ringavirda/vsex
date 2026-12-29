"""Coplanar, same-facing, overlapping faces of different leaves, at any turn, at rest or in a held pose.

`vsshape lint`'s z-fight check reads axis-aligned faces only; this one reads every face. Two faces are flush when
their normals agree (dot above 0.99999) and more than 0.01 square voxels of one lies inside the other, within
0.001 of it along the normal, and shows: no leaf covers the point 0.01 out along the normal (sampled on a 0.05
grid over their bounds). The separation is taken at each sample, so faces a hair off parallel are measured where
they overlap, not by their planes' offsets from the origin. Faces are bucketed by their normal rounded to 0.02
and their plane offset rounded to a step of at least 0.02 and twice the largest offset difference a flush pair of
the shape can have (0.001 plus the tilt the normal test admits times the shape's reach from the origin), each
compared with its own and the neighbouring buckets. A face of no area (a side of an element with a zero-size axis)
draws nothing in the game and is left out. Prints each flush pair (the two faces and the shared area) and a total.

--clip CLIP --frame F poses the shape as `vsshape.poses` does (CLIP may lay clips together, CLIP+B+C@F; keyed
turns lerp raw). --every STEP sweeps --clip, or every clip without it, at frames 0, STEP, ... below its
quantityframes, printing each pose's pairs and count under "CLIP fF". --hide leaves a subtree out, its faces and
its cover alike (repeatable; any ref form): the view a block draws without another job's work. With --spec, the
checks JSON's "views" object {NAME: {"clip": CLIP, "frame": F, "every": STEP, "hide": [REF, ...]}, ...} (each key
optional: no clip is rest, or every clip with "every"; the frame defaults to 0) is run view by view in place of
the whole shape, each view printing its own pairs and counts. The exit is 1 when any pose of any view has a flush
pair. A clip or hidden path the shape does not hold, a ramp or a step not above 0 is a usage error (2).
"""
from __future__ import annotations

import argparse

import numpy as np

from .. import geom, poses
from ..shape import Shape
from .common import load_spec, matches

GRID = 0.05
PARALLEL = 0.99999
APART = 0.001
# the largest angle (rad) between two normals whose dot passes PARALLEL
TILT = float(np.sqrt(2 * (1 - PARALLEL)))


def inside(pts, quad):
    """Points (n x 2) inside the convex quad (4 x 2), boundary excluded by 1e-6."""
    ok = np.ones(len(pts), bool)
    area = sum(quad[i][0] * quad[(i + 1) % 4][1] - quad[(i + 1) % 4][0] * quad[i][1] for i in range(4))
    s = 1.0 if area > 0 else -1.0
    for i in range(4):
        p, q = quad[i], quad[(i + 1) % 4]
        ok &= s * ((q[0] - p[0]) * (pts[:, 1] - p[1]) - (q[1] - p[1]) * (pts[:, 0] - p[0])) > 1e-6
    return ok


def flush_pairs(sh: Shape, pose: dict | None = None, hide=()) -> tuple[int, list]:
    """(face count, [(path, face, path, face, shown area)]) for the shape posed by `pose` (element name to
    anim.Pose, None for rest), with the subtrees the `hide` refs name and the leaves the pose stretches to nothing
    left out."""
    wm = geom.world_matrices(sh, pose)
    # a leaf a clip stretches to nothing on an axis draws no faces
    leaves = [e for e in sh.leaves() if not any(matches(e.path, h) for h in hide)
              and abs(np.linalg.det(wm[e.path][:3, :3])) > 1e-12]
    quads = [(el.path, q) for el in leaves for q in geom.face_quads(el, wm[el.path])]
    if quads:
        pts = np.array([q.pts for _, q in quads])
        area = np.linalg.norm(np.cross(pts[:, 2] - pts[:, 0], pts[:, 3] - pts[:, 1]), axis=1) / 2
        quads = [pq for pq, a in zip(quads, area) if a > 1e-6]
    if not quads:
        return 0, []
    faces = [(p, q.face, q.pts, q.normal, float(np.dot(q.normal, q.pts[0]))) for p, q in quads]
    shows = uncovered(leaves, wm)
    normals = np.array([f[3] for f in faces])
    planes = np.array([f[4] for f in faces])
    owner = np.unique([f[0] for f in faces], return_inverse=True)[1]
    corners = np.array([f[2] for f in faces])
    box_lo, box_hi = corners.min(axis=1), corners.max(axis=1)
    # a flush pair's offsets differ by at most APART plus the tilt times its distance from the origin
    step = max(0.02, 2 * (APART + TILT * float(np.abs(corners).max()) * np.sqrt(3)))
    buckets = {}
    for i, key in enumerate(map(tuple, np.round(np.c_[normals / 0.02, planes / step]).astype(int))):
        buckets.setdefault(key, []).append(i)
    offsets = list(np.ndindex(3, 3, 3, 3))
    pairs = []
    for key, members in buckets.items():
        near = np.array(sorted({j for off in offsets
                                for j in buckets.get(tuple(k + o - 1 for k, o in zip(key, off)), ())}))
        for i in members:
            J = near[near > i]
            # the boxes' slack (0.002) must exceed APART: a flush pair's boxes may miss by it
            lo, hi = np.maximum(box_lo[J], box_lo[i]), np.minimum(box_hi[J], box_hi[i])
            J = J[(normals[J] @ normals[i] >= PARALLEL) & (owner[J] != owner[i]) & np.all(hi - lo > -0.002, axis=1)]
            lo, hi = np.maximum(box_lo[J], box_lo[i]), np.minimum(box_hi[J], box_hi[i])
            mid = (lo + hi) / 2
            # the separation at the shared box's centre, and how far the tilt can move it within that box
            gap = ((planes[J] - np.sum(normals[J] * mid, axis=1)) / (normals[J] @ normals[i])
                   - (planes[i] - mid @ normals[i]))
            swing = np.linalg.norm(normals[J] - normals[i], axis=1) * np.linalg.norm(hi - lo, axis=1) / 2
            J = J[np.abs(gap) <= APART + swing + 1e-6]
            pairs += [(i, int(j)) for j in J]
    found = []
    for i, j in sorted(pairs):
        p1, f1, w1, n1, d1 = faces[i]
        p2, f2, w2, n2, d2 = faces[j]
        area = shown_overlap(w1, n1, d1, w2, n2, d2, shows)
        if area > 0.01:
            found.append((p1, f1, p2, f2, area))
    return len(faces), found


def uncovered(leaves, wm: dict):
    """A test of world points (n x 3) against the boxes of `leaves` posed by `wm`: True where no leaf holds the
    point, a hair (1e-6) inside its faces counting as held."""
    inv = np.array([np.linalg.inv(wm[e.path]) for e in leaves])
    sizes = np.array([e.size for e in leaves])
    boxes = np.array([geom.aabb(geom.corners(wm[e.path], e.size)) for e in leaves])

    def shows(world):
        near = np.all((boxes[:, 0] <= world.max(0) + 1e-6) & (boxes[:, 1] >= world.min(0) - 1e-6), axis=1)
        h = np.c_[world, np.ones(len(world))].T
        loc = (inv[near] @ h)[:, :3, :]
        inside_any = np.all((loc > -1e-6) & (loc < sizes[near][:, :, None] + 1e-6), axis=1).any(axis=0)
        return ~inside_any
    return shows


def shown_overlap(w1, n1, d1, w2, n2, d2, shows, apart: float = APART) -> float:
    """Square voxels of the overlap of near-parallel quads w1 and w2 (4 x 3 world corners; n1, d1 and n2, d2 their
    planes), counted where the second lies within `apart` of the first along n1 and `shows` finds the point 0.01 out
    along n1, past the nearer face of the two, uncovered; 0 when that overlap is 0.01 or less."""
    u = w1[1] - w1[0]
    u /= np.linalg.norm(u)
    v = np.cross(n1, u)
    q1 = np.c_[w1 @ u, w1 @ v]
    q2 = np.c_[w2 @ u, w2 @ v]
    lo = np.maximum(q1.min(0), q2.min(0))
    hi = np.minimum(q1.max(0), q2.max(0))
    if np.any(hi - lo <= 0):
        return 0.0
    X, Y = np.meshgrid(np.arange(lo[0] + GRID / 2, hi[0], GRID), np.arange(lo[1] + GRID / 2, hi[1], GRID))
    pts = np.c_[X.ravel(), Y.ravel()]
    if not len(pts):
        return 0.0
    pts = pts[inside(pts, q1) & inside(pts, q2)]
    on1 = np.outer(pts[:, 0], u) + np.outer(pts[:, 1], v) + d1 * n1
    off = (d2 - on1 @ n2) / (n1 @ n2)
    keep = np.abs(off) <= apart
    pts, off = pts[keep], off[keep]
    if len(pts) * GRID * GRID <= 0.01:
        return 0.0
    world = np.outer(pts[:, 0], u) + np.outer(pts[:, 1], v) + np.outer(d1 + 0.01 + np.maximum(off, 0), n1)
    return float(np.sum(shows(world))) * GRID * GRID


def view_poses(sh: Shape, clip: str | None, frame: float = 0.0, every: float | None = None) -> list:
    """(label, pose) for each pose of a view. Without `every`: the pose of `clip` (CLIP or CLIP+B+C@F) at `frame`,
    labelled None, or rest (pose None) without a clip. With `every`: `clip`, or each clip of the shape when there
    is none, at every `every` frames from 0 to its quantityframes (exclusive), labelled "CLIP fF". Raises KeyError
    on a clip the shape does not hold, ValueError on a ramp (CLIP@F~N), a malformed spec or `every` not above 0."""
    specs = [clip] if clip else []
    if every is not None:
        if every <= 0:
            raise ValueError(f"a frame step must be above 0, not {every:g}")
        specs = specs or poses.all_clips(sh)
    out, clips = [], {}
    for spec in specs:
        layers, ramp = poses.parse(spec)
        if ramp is not None:
            raise ValueError(f"a view holds frames, not a ramp: {spec!r}")
        if every is None:
            return [(None, poses.pose(sh, layers, frame))]
        frames = [layers[0].hold] if layers[0].hold is not None else poses.clip_frames(sh, layers[0].clip, every)
        out += [(f"{spec} f{f:g}", poses.pose(sh, layers, float(f), clips)) for f in frames]
    return out or [(None, None)]


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape check flushcheck", description=__doc__.split("\n")[0])
    ap.add_argument("shape")
    ap.add_argument("--clip", help="pose the shape at --frame of this clip (CLIP or CLIP+B+C@F)")
    ap.add_argument("--frame", type=float, default=0.0, help="the frame --clip is held at (default 0)")
    ap.add_argument("--every", type=float, help="sweep --clip, or every clip, at this frame step")
    ap.add_argument("--hide", action="append", default=[], help="a subtree left out (repeatable)")
    ap.add_argument("--spec", help="checks JSON whose \"views\" object is run view by view")
    a = ap.parse_args(argv)
    sh = Shape.load(a.shape)
    if a.spec:
        if a.clip or a.hide or a.every:
            print("--spec runs its views; --clip, --every and --hide belong in them")
            return 2
        views = load_spec(a.spec, "views")
        if not views:
            print(f"{a.spec}: no \"views\" object")
            return 2
    else:
        views = {None: {"clip": a.clip, "frame": a.frame, "every": a.every, "hide": a.hide}}
    paths = [e.path for e in sh.walk()]
    total = count = 0
    for name, v in views.items():
        head = "" if name is None else f"view {name}: "
        hide = v.get("hide", [])
        missing = [h for h in hide if not any(matches(p, h) for p in paths)]
        if missing:
            print(f"{head}no element {', '.join(missing)}")
            return 2
        try:
            every = v.get("every")
            runs = view_poses(sh, v.get("clip"), float(v.get("frame", 0)), None if every is None else float(every))
        except (KeyError, ValueError) as e:
            print(f"{head}{e}")
            return 2
        for label, pose in runs:
            at = head + ("" if label is None else f"{label}: ")
            n, found = flush_pairs(sh, pose, hide)
            for p1, f1, p2, f2, area in found:
                print(f"{at}flush  {p1} {f1} | {p2} {f2}  area {area:.2f}")
            print(f"{at}{n} faces; {len(found)} flush pairs")
            total += len(found)
            count += 1
    if a.spec or count > 1:
        print(f"{len(views)} views, {count} poses; {total} flush pairs")
    return 1 if total else 0


