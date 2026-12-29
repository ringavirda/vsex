"""Tooth penetration of gear pairs, played by the shape's clips or by turns at given rates.

Pairs come from the "meshes" list of a per-machine checks file, each an object:

    name     label printed for it
    a, b     the two gears: a list of refs (their solid leaves; refs as bearingfit reads them), or {"refs": [...], "word": W} to count only leaves whose name holds W (for example "Tooth")
    pitch    optional: one tooth pitch of gear b in degrees (of the wheel, when b is a rack); a pair with it is a
             toothed pair, which --engage and axischeck judge. A pair of a wheel and a rack, either way round, is
             written the same way: the rack is the side with no turned set (a bar that slides), the wheel the other
    apex     optional, for a mitre pair (two equal bevel wheels): the point [x, y, z] where their pitch cones meet

The depth at a pose is the deepest point of a surface grid (0.25 unless --grid) of each leaf of one gear inside
any leaf of the other, both ways unless --one-way (a into b only). Clip mode (default) samples each --run (default
every clip) every --step frames. Rate mode (any --turn or --slide) builds its own poses: over --samples samples
each --turn NAME:DEG[:AXIS] turns NAME linearly from 0 to DEG about its key channel AXIS (default z) and each
--slide NAME:DX,DY,DZ moves it linearly by that much; the end pose is sampled too with --closed. In both modes
--phase NAME:DEG[:AXIS] adds a constant turn and --shift NAME:DX,DY,DZ a constant offset to every pose.

The share (--share F) holds the overlap to F of the thinner leaf's least dimension, for teeth so thin that --limit
lets one pass through the other: the deepest point inside a leaf, over the least of the two leaves' dimensions.

The apex (a pair with "apex") is where a mitre pair's wheels stand: the mean of a wheel's leaf centres lies on its
axis, and both wheels' means must lie the same distance from the apex, within --apex-tol; a wheel moved along its
axis toward or from the apex fails. Read at the pose the phases and shifts give; wheels of unequal size or a bevel
pair off 90 deg are not judged by it.

The engagement (--engage) is each toothed pair's working depth at the pose the phases and shifts give: how far each
gear's tips reach past the other's along the line of centres, read on the solids the gears' leaves sweep about their
axes (`engagement`). Each gear's axis is read as axischeck reads it; a gear with no turned set is a usage error, and
a gear that no turned set lies wholly inside (single teeth named out of a wheel whose set also holds its rim) takes
the axis of the set holding the most of its leaves. A pair under --limit does not mesh, however clean it runs; with
--depth, a pair more than --depth-tol off that depth is a fault, shallow or deep. Bevel wheels' depth is read square
to the pitch element, so a 45 deg mitre's is its radial addenda over sqrt(2). Skew axes (a worm and its wheel) are
read along their common perpendicular.

A pair of a wheel and a rack (one gear with a turned set, the other with none) reads the wheel's axis from its turned
set and the rack's tooth axis from its leaves (`rack_engagement`): the working depth is how far the rack's tooth tips
stand past the wheel's tip circle where it faces the rack, the two addenda about the pitch line when the wheel's pitch
circle touches it. The wheel's axis must lie over the rack's length, else the depth is 0. A rack moved off the pitch
line away from the wheel reads that much less, one moved toward it that much more. The rack is read at the pose
the phases and shifts give. Two gears with no turned set are still a usage error.
"""
from __future__ import annotations

import argparse
import math

import numpy as np

from .. import geom, poses
from ..anim import Pose
from ..shape import Shape
from .common import add_run_args, depth_inside, load_spec, pick, surface_points, to_world, turned_sets, vec

AXES = "xyz"


def _named(spec: str) -> tuple[str, str]:
    name, _, rest = spec.partition(":")
    return name, rest


def _turn(text: str):
    name, rest = _named(text)
    parts = rest.split(":")
    return name, float(parts[0]), AXES.index(parts[1]) if len(parts) > 1 else 2


def _slide(text: str):
    name, rest = _named(text)
    return name, np.array(vec(rest))


def _add(p: dict, name: str, rot=None, offset=None) -> dict:
    out = dict(p)
    old = out.get(name) or Pose()
    out[name] = Pose(old.offset + (offset if offset is not None else 0), old.rot + (rot if rot is not None else 0),
                     old.stretch.copy())
    return out


def gear_leaves(sh: Shape, side) -> list:
    refs, word = (side["refs"], side.get("word")) if isinstance(side, dict) else (side, None)
    return [e for e in pick(sh, refs) if word is None or word in e.name]


def overlap(wm: dict, A: list, B: list, pts: dict, one_way: bool = False) -> tuple[float, float]:
    """The deepest overlap (voxels) and the deepest overlap as a share of the least dimension of the thinner of
    the two leaves it lies between."""
    d = s = 0.0
    for X, Y in ((A, B),) if one_way else ((A, B), (B, A)):
        for x in X:
            px = to_world(wm[x.path], pts[x.path])
            for y in Y:
                v = depth_inside(px, wm[y.path], y.size)
                d = max(d, v)
                s = max(s, v / min(min(x.size), min(y.size)))
    return d, s


def centre(wm: dict, leaves: list) -> np.ndarray:
    """The mean of the leaves' box centres, in world voxels."""
    return np.mean([(wm[e.path] @ np.append(np.asarray(e.size) / 2, 1.0))[:3] for e in leaves], axis=0)


class Constants:
    """The --phase and --shift terms every pose takes."""

    def __init__(self, phases, shifts):
        self.phases = [_turn(p) for p in phases]
        self.shifts = [_slide(s) for s in shifts]

    def apply(self, p: dict | None) -> dict:
        p = dict(p or {})
        for name, deg, ax in self.phases:
            r = np.zeros(3)
            r[ax] = deg
            p = _add(p, name, rot=r)
        for name, d in self.shifts:
            p = _add(p, name, offset=d)
        return p


def rate_poses(turns, slides, samples: int, closed: bool) -> list[tuple[str, dict]]:
    out = []
    n = samples + 1 if closed else samples
    for i in range(n):
        t = i / samples
        p: dict = {}
        for name, deg, ax in turns:
            r = np.zeros(3)
            r[ax] = deg * t
            p = _add(p, name, rot=r)
        for name, d in slides:
            p = _add(p, name, offset=d * t)
        out.append((f"t{t:.4f}", p))
    return out


SWEEP = 1.0     # deg between the turns a point is swept through about a gear's axis on the line of centres
COARSE = 2.0    # the same, over the plane of the axes
GRID = 0.1      # voxels between samples of the plane of the axes, raised to keep them under GRID_MAX
GRID_MAX = 4000
STEP = 0.01     # voxels between samples along the line of centres
PAST = 2.0      # voxels the line of centres runs past the swept solids' overlap each way, to reach both tips
MEET = 0.3      # voxels: axes passing farther apart than this are skew


def gear_axis(sets, leaves):
    """(point, unit) of the turned set with the most turns among those wholly inside `leaves`, or None."""
    paths = {e.path for e in leaves}
    inside = [ts for ts in sets if all(e.path in paths for e in ts.leaves())]
    if not inside:
        return None
    best = max(inside, key=lambda ts: len(ts.turns))
    return best.o, best.u


def holding_axis(sets, leaves):
    """(point, unit) of the turned set holding the most of `leaves`, or None when none holds any."""
    paths = {e.path for e in leaves}
    held = [(sum(e.path in paths for e in ts.leaves()), ts) for ts in sets]
    n, best = max(held, key=lambda h: h[0], default=(0, None))
    return (best.o, best.u) if n else None


def closest(o1, u1, o2, u2):
    """(angle between the axes in degrees, 0..90; their least distance apart; the midpoint of the closest approach,
    None for parallel axes)."""
    c = float(abs(u1 @ u2))
    ang = math.degrees(math.acos(min(1.0, c)))
    w = o1 - o2
    den = 1.0 - float(u1 @ u2) ** 2
    if den < 1e-12:
        d = w - (w @ u2) * u2
        return ang, float(np.linalg.norm(d)), None
    b = float(u1 @ u2)
    s = (b * float(w @ u2) - float(w @ u1)) / den
    t = (float(w @ u2) - b * float(w @ u1)) / den
    p, q = o1 + s * u1, o2 + t * u2
    return ang, float(np.linalg.norm(p - q)), (p + q) / 2


def swept(wm: dict, leaves: list, o, u, pts: np.ndarray, sweep: float = SWEEP) -> np.ndarray:
    """Per world point, whether it lies in the solid the leaves sweep turning about the axis through `o` along unit
    `u`: some turn of it about that axis, in `sweep` degree steps across each leaf's angular span, inside the leaf's
    box."""
    p1 = np.cross(u, np.eye(3)[int(np.argmin(np.abs(u)))])
    p1 /= np.linalg.norm(p1)
    p2 = np.cross(u, p1)
    rel = pts - o
    h = rel @ u
    r = np.linalg.norm(rel - h[:, None] * u, axis=1)
    out = np.zeros(len(pts), bool)
    step = np.radians(sweep)
    for e in leaves:
        m, size = wm[e.path], np.asarray(e.size, float)
        c = geom.corners(m, size) - o
        ch = c @ u
        cr = np.linalg.norm(c - ch[:, None] * u, axis=1)
        idx = np.flatnonzero(~out & (h >= ch.min() - 1e-6) & (h <= ch.max() + 1e-6) & (r <= cr.max() + 1e-6))
        if not len(idx):
            continue
        mid = (m @ np.append(size / 2, 1.0))[:3] - o
        a0 = math.atan2(mid @ p2, mid @ p1)
        half = np.abs((np.arctan2(c @ p2, c @ p1) - a0 + np.pi) % (2 * np.pi) - np.pi).max() + step
        # a box within its largest side of the axis may wrap it: every turn
        phi = (np.arange(0.0, 2 * np.pi, step) if cr.min() < size.max() or half > np.pi / 2
               else a0 + np.arange(-half, half + step / 2, step))
        ring = np.cos(phi)[None, :, None] * p1 + np.sin(phi)[None, :, None] * p2
        at = o + h[idx, None, None] * u + r[idx, None, None] * ring
        inv = np.linalg.inv(m)
        loc = at @ inv[:3, :3].T + inv[:3, 3]
        out[idx] = np.all((loc >= -1e-6) & (loc <= size + 1e-6), axis=2).any(axis=1)
    return out


def _span(wm: dict, leaves: list, o, u, c0, e1, e2):
    """The (lo, hi) corners, in the plane's (e1, e2) coordinates from c0, of the box round the slice of the plane
    through the gear's axis with the cylinder its leaves sweep."""
    pts = np.vstack([geom.corners(wm[e.path], e.size) for e in leaves])
    rel = pts - o
    h = rel @ u
    r = float(np.linalg.norm(rel - h[:, None] * u, axis=1).max())
    v = np.cross(u, np.cross(e1, e2))
    ends = [o + a * u + b * r * v for a in (h.min(), h.max()) for b in (-1.0, 1.0)]
    st = np.array([[(p - c0) @ e1, (p - c0) @ e2] for p in ends])
    return st.min(axis=0), st.max(axis=0)


def engagement(wm: dict, A: list, B: list, axis_a, axis_b) -> float:
    """The working depth of a gear pair in voxels: how far each gear's tips reach past the other's, along the line
    of centres, read on the solids the gears' leaves sweep about their axes (a tip past the mate's root reads its
    full reach). The line lies in the plane of the two axes, through the middle of the swept solids' overlap in that
    plane, square to the pitch element: the axes' direction for parallel axes (spur), the line from where the axes
    meet for crossing ones (bevel). Skew axes, passing more than MEET apart (a worm and its wheel), are read along
    their common perpendicular from one axis to the other. Each axis is a (point, unit) pair in world voxels. 0.0 when
    the swept solids do not overlap."""
    (oa, ua), (ob, ub) = axis_a, axis_b
    _, dist, apex = closest(oa, ua, ob, ub)
    if apex is not None and dist > MEET:
        return _skew(wm, A, B, axis_a, axis_b, apex, dist)
    w = (ob - oa) if apex is None else ub
    e2 = w - (w @ ua) * ua
    e1, e2 = ua, e2 / np.linalg.norm(e2)
    c0 = oa if apex is None else apex
    (la, ha), (lb, hb) = (_span(wm, g, o, u, c0, e1, e2) for g, o, u in ((A, oa, ua), (B, ob, ub)))
    lo, hi = np.maximum(la, lb), np.minimum(ha, hb)
    if np.any(hi <= lo):
        return 0.0
    step = max(GRID, math.sqrt(float(np.prod(hi - lo)) / GRID_MAX))
    s, t = (np.arange(lo[i], hi[i] + step / 2, step) for i in range(2))
    st = np.array([(x, y) for x in s for y in t])
    world = c0 + st[:, :1] * e1 + st[:, 1:] * e2
    both = swept(wm, A, oa, ua, world, COARSE)
    both[both] = swept(wm, B, ob, ub, world[both], COARSE)
    if not both.any():
        return 0.0
    mid = st[both].mean(axis=0)
    d = np.array([1.0, 0.0]) if apex is None else mid / np.linalg.norm(mid)
    n = np.array([-d[1], d[0]])
    reach = float(np.linalg.norm(st[both] - mid, axis=1).max()) + 2 * step + PAST
    k = np.arange(-reach, reach + STEP / 2, STEP)
    line = c0 + (mid[0] + k * n[0])[:, None] * e1 + (mid[1] + k * n[1])[:, None] * e2
    hit_a, hit_b = swept(wm, A, oa, ua, line), swept(wm, B, ob, ub, line)
    lo_i, hi_i = _longest(hit_a & hit_b)
    if hi_i < lo_i:
        return 0.0
    gap = None if apex is not None else float(np.linalg.norm((ob - oa) - ((ob - oa) @ ua) * ua))
    tip_a, high_a = _tip(wm, A, oa, ua, line, hit_a, lo_i, gap)
    tip_b, _ = _tip(wm, B, ob, ub, line, hit_b, lo_i, gap)
    return max(0.0, ((tip_a - tip_b if high_a else tip_b - tip_a) + 1) * STEP)


def rack_engagement(wm: dict, wheel: list, rack: list, axis) -> float:
    """The working depth of a wheel and a rack in voxels: the rack's tooth tips' stand past the wheel's tip circle on
    the side facing the rack, along the rack's tooth axis. The tooth axis is the direction of a rack leaf's edges
    square to the wheel's axis `axis` (a (point, unit) pair in world voxels) along which that axis lies outside the
    rack's extent, the shorter extent when both or neither does; the rack's extent is its leaves' corners', its
    tip the end facing the wheel. The wheel's tip circle is the greatest distance of its leaves' corners from the
    axis. 0.0 when the axis does not lie over the rack's length or the tip circle does not reach the tips."""
    o, u = axis
    pts = {g: np.vstack([geom.corners(wm[e.path], e.size) for e in leaves]) for g, leaves in (("w", wheel), ("r", rack))}
    big = max(rack, key=lambda e: float(np.prod(e.size)))
    c = geom.corners(wm[big.path], big.size)
    edges = [(c[4] - c[0]), (c[2] - c[0]), (c[1] - c[0])]
    cand = [v / np.linalg.norm(v) for v in edges if np.linalg.norm(v) > 1e-9 and abs(v @ u) < 1e-3 * np.linalg.norm(v)]
    if len(cand) != 2:
        return 0.0
    ext = [(float((pts["r"] @ v).min()), float((pts["r"] @ v).max())) for v in cand]
    outside = [not lo - 1e-6 <= float(o @ v) <= hi + 1e-6 for v, (lo, hi) in zip(cand, ext)]
    if outside.count(True) == 1:
        k = outside.index(True)
    else:
        k = int(np.argmin([hi - lo for lo, hi in ext]))
    along = cand[1 - k]
    lo, hi = ext[1 - k]
    if not lo - 1e-6 <= float(o @ along) <= hi + 1e-6:
        return 0.0
    n, (lo, hi) = cand[k], ext[k]
    rel = pts["w"] - o
    reach = float(np.linalg.norm(rel - np.outer(rel @ u, u), axis=1).max())
    at = float(o @ n)
    return max(0.0, hi - (at - reach) if at >= hi else (at + reach) - lo)


def _skew(wm: dict, A: list, B: list, axis_a, axis_b, mid, dist: float) -> float:
    """engagement() for skew axes `dist` apart, their closest approach's midpoint `mid`: tip to tip along the common
    perpendicular from gear a's axis to gear b's."""
    (oa, ua), (ob, ub) = axis_a, axis_b
    n = np.cross(ua, ub)
    n /= np.linalg.norm(n)
    if (ob - oa) @ n < 0:
        n = -n
    k = np.arange(0.0, dist + STEP / 2, STEP)
    line = (mid - n * dist / 2) + k[:, None] * n
    hit_a, hit_b = swept(wm, A, oa, ua, line), swept(wm, B, ob, ub, line)
    lo_i, hi_i = _longest(hit_a & hit_b)
    if hi_i < lo_i:
        return 0.0
    tip_a, _ = _tip(wm, A, oa, ua, line, hit_a, lo_i, None)
    tip_b, _ = _tip(wm, B, ob, ub, line, hit_b, lo_i, None)
    return max(0.0, (tip_a - tip_b + 1) * STEP)


def _longest(hit: np.ndarray) -> tuple[int, int]:
    """The first and last index of the longest run of True; (0, -1) for none."""
    best, start, out = 0, 0, (0, -1)
    for i, h in enumerate(np.append(hit, False)):
        if not h:
            if i - start > best:
                best, out = i - start, (start, i - 1)
            start = i + 1
    return out


def _tip(wm: dict, leaves: list, o, u, line: np.ndarray, hit: np.ndarray, at: int, gap):
    """The index of the tip end of the gear's run along `line` holding index `at`, and whether it is the run's
    later end. The tip is the end farther from the gear's axis, the nearer for an internal gear: one whose leaves
    all stand farther from its axis than the mate's axis, `gap` away (None for crossing axes, never internal)."""
    i0 = at
    while i0 > 0 and hit[i0 - 1]:
        i0 -= 1
    i1 = at
    while i1 < len(hit) - 1 and hit[i1 + 1]:
        i1 += 1

    def radius(p):
        rel = p - o
        return float(np.linalg.norm(rel - (rel @ u) * u))

    inner = False
    if gap is not None:
        rel = np.vstack([geom.corners(wm[e.path], e.size) for e in leaves]) - o
        inner = bool(np.linalg.norm(rel - (rel @ u)[:, None] * u, axis=1).min() > gap)
    later = (radius(line[i1]) > radius(line[i0])) != inner
    return (i1 if later else i0), later


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape check mesh", description=__doc__.split("\n")[0])
    ap.add_argument("shape")
    ap.add_argument("--spec", required=True, help="checks JSON with a \"meshes\" list")
    ap.add_argument("--pair", action="append", default=[], help="only the pairs of these names")
    add_run_args(ap, 0.25)
    ap.add_argument("--turn", action="append", default=[], help="rate mode: NAME:DEG[:AXIS] over the sweep")
    ap.add_argument("--slide", action="append", default=[], help="rate mode: NAME:DX,DY,DZ over the sweep")
    ap.add_argument("--samples", type=int, default=120, help="rate mode: samples over the sweep (default 120)")
    ap.add_argument("--closed", action="store_true", help="rate mode: sample the end pose too")
    ap.add_argument("--phase", action="append", default=[], help="NAME:DEG[:AXIS] added to every pose")
    ap.add_argument("--shift", action="append", default=[], help="NAME:DX,DY,DZ added to every pose")
    ap.add_argument("--grid", type=float, default=0.25, help="surface grid step, voxels (default 0.25)")
    ap.add_argument("--one-way", action="store_true", help="measure a's points in b only")
    ap.add_argument("--limit", type=float, default=0.3, help="deepest allowed, voxels (default 0.3)")
    ap.add_argument("--share", type=float, help="also fault an overlap deeper than this share of the thinner leaf")
    ap.add_argument("--apex-tol", type=float, default=0.2,
                    help="most two wheels' distances from their pair's apex may differ, voxels (default 0.2)")
    ap.add_argument("--engage", action="store_true", help="also measure each pair's working depth")
    ap.add_argument("--depth", type=float, help="--engage: the working depth every pair is drawn to, voxels")
    ap.add_argument("--depth-tol", type=float, default=0.2,
                    help="most a working depth may differ from --depth, voxels (default 0.2)")
    a = ap.parse_args(argv)
    sh = Shape.load(a.shape)
    pairs = [p for p in load_spec(a.spec, "meshes") or [] if not a.pair or p["name"] in a.pair]
    const = Constants(a.phase, a.shift)
    gears = {}
    for p in pairs:
        A, B = gear_leaves(sh, p["a"]), gear_leaves(sh, p["b"])
        if not A or not B:
            print(f"{p['name']}: no leaves ({len(A)} and {len(B)})")
            return 2
        gears[p["name"]] = (A, B)
    pts = {e.path: surface_points(e.size, a.grid) for A, B in gears.values() for e in A + B}
    if a.turn or a.slide:
        runs = [("sweep", rate_poses([_turn(t) for t in a.turn], [_slide(s) for s in a.slide], a.samples, a.closed))]
    else:
        specs = a.run or poses.all_clips(sh)
        runs = [(s, poses.run(sh, s, a.step, a.to_last)) for s in specs]
    width = max((len(p["name"]) for p in pairs), default=0)
    failed = False
    for spec, labelled in runs:
        mats = [(label, geom.world_matrices(sh, const.apply(p))) for label, p in labelled]
        for p in pairs:
            A, B = gears[p["name"]]
            m = np.array([overlap(wm, A, B, pts, a.one_way) for _, wm in mats])
            v, frac = m[:, 0], m[:, 1]
            bad = v.max() > a.limit
            thin = a.share is not None and frac.max() > a.share
            failed |= bad or thin
            print(f"{spec:16s} {p['name']:{width}s}  worst {v.max():.2f} at {mats[int(v.argmax())][0]}  "
                  f"mean {v.mean():.2f}  deep(>{a.limit:g}) {100 * (v > a.limit).mean():3.0f}%"
                  + ("  FAULT" if bad else "")
                  + ("" if a.share is None else f"  share {frac.max():.2f}")
                  + ("  FAULT: past the share of the thinner tooth" if thin else ""))
    if a.engage:
        wm = geom.world_matrices(sh, const.apply(None))
        sets = turned_sets(sh, wm, 3)
        for p in pairs:
            if "pitch" not in p:
                continue
            A, B = gears[p["name"]]
            axes = [gear_axis(sets, g) or holding_axis(sets, g) for g in (A, B)]
            if axes.count(None) == 1:
                k = axes.index(None)
                e = rack_engagement(wm, (A, B)[1 - k], (A, B)[k], axes[1 - k])
            elif None in axes:
                print(f"{p['name']}: gear {'ab'[axes.index(None)]} has no turned set to read an axis from")
                return 2
            else:
                e = engagement(wm, A, B, *axes)
            if e < a.limit:
                verdict = "FAULT: does not mesh"
            elif a.depth is not None and abs(e - a.depth) > a.depth_tol:
                verdict = f"FAULT: wants {a.depth:.2f} within {a.depth_tol:g}"
            else:
                verdict = "meshes"
            failed |= verdict != "meshes"
            print(f"engagement {p['name']:{width}s} {e:.2f}  {verdict}")
    for p in pairs:
        if "apex" not in p:
            continue
        A, B = gears[p["name"]]
        wm = geom.world_matrices(sh, const.apply(None))
        apex = np.array(p["apex"], float)
        da, db = (float(np.linalg.norm(centre(wm, g) - apex)) for g in (A, B))
        bad = abs(da - db) > a.apex_tol
        failed |= bad
        print(f"apex {p['name']:{width}s} a {da:.2f} b {db:.2f} from {tuple(p['apex'])}  "
              + ("FAULT: wheels not at one apex" if bad else "meets"))
    return 1 if failed else 0
