"""Whether the mitres and branch seats of round runs are closed, at rest: the joints of plates turned about two axes,
which curvecheck cannot judge.

A ring is an element whose leaf children stand at 6 or more distinct turns about one and the same axis of it,
every turned one through one rotation origin (one may be unturned), with a wall thicker than twice RIM: the chord
plates of a regular polygon, as a propose script's `ring` draws them. Its axis, section and span are read from its
plates in world voxels: each plate's radial direction and its inner and outer flat (the medians over the plates are
the ring's), and the span along the axis that its plates cover. Its wall is the set of points RIM inside every
plate's outer flat and more than RIM outside some plate's inner flat (projections on the plates' radial
directions), so a ring whose diagonal plates stand farther out than its flats (fallen's octagon) has no wall outside
its flats.

A collar is a ring that stands on another's wall (a flange, a band, a ring of bolt heads): its inner flat inside
that ring's wall, both its end points within 0.3 of that ring's axis and inside its span. A collar's ends are not
judged. Each end of every other ring is, in this order:

- a mitre: another ring's axis meets this one's within 0.3, the runs turn by under 179 deg there, and the meeting
  point stands no farther past either ring's end than that ring's outer flat times the tangent of half the turn,
  nor more than twice that inside it (a run the other passes through is a seat, not a mitre). Ends are
  paired nearest first, by the sum over both ends of the meeting point's distance from where that end's outline
  puts a mitre of that turn (its outer flat times the tangent of half the turn inside the end), so on a tight
  elbow of short pieces an end pairs with its neighbour, not with the piece beyond it. The mitre plane passes through
  the meeting point, its normal the bisector of the two runs. Points of the first ring's wall on that plane, on a
  GRID grid, and points 0.1, 0.25 and 0.5 off it that lie in the wall of the ring on their side, must each lie
  inside some leaf. A sample within PORT of either ring's other end, or past it, is not judged when that end is a
  port: past it stands the next cell's piece, which the shape does not draw. A depth beyond a ring's span (the
  length its plates cover along its axis) less 0.1 is not sampled on that ring's side: it stands in the next piece.
- a port: the ring runs along a world axis and the end lies within 0.1 of a cell face (a multiple of 16); not
  judged.
- a seat, where a run stands on what it joins (a branch on a body). Points round the ring's wall, RIM inside each of
  its plates' outer flats, GRID apart, must each lie inside a leaf that is not one of the ring's plates, 0.05 inside
  the end or 0.02 past it. The plates of a ring on the run's own axis (a lap or band over the barrel, standing flush
  with its end) are no body: they cover the sample inside the end no more than the run's own plates do, so a barrel
  open between its end and its wall reads open whatever ring stands at the end.
  An end named with --open (the ring's path and lo or hi, its ends along the ring's axis) is left open on purpose,
  its body not drawn yet: it is listed and not judged, and the mitre samples inside its wall at or past its end plane
  (less 0.1), those of any run's mitre, are not judged.
  An end named with --branch-seat (the ring's path and lo or hi) is a branch on a body whose surface its end does
  not meet in one plane, as an equal-bore tee's branch meets its run: its plates end at different lengths. Each of
  the same points round its wall is judged along its own line parallel to the axis, STEP apart from the ring's outer
  flat inside the end to SEAT_OUT past it: the ring's plates must cover the line unbroken from that start until a
  leaf that is not one of them, nor a plate of a ring on its axis, covers it. A point whose line leaves the plates
  and meets no body by more than STEP is open; the open point printed is the last one the plates cover.

Every ring that is not a collar must also have its plates' turns on the step of its commonest gap (facetcheck's
skewed_turns, within TURN_TOL deg): a plate turned off its place leaves a mitre and a seat judged at the wrong plate.

Prints one line per mitre, seat and --open end (the rings and ends, the turn, the meeting point or end in world
voxels, the points sampled, the open count and the first open point), one per ring with turns off its step, then the
rings, ports and collars found and a total. Exits 1 on any open point, on a ring with turns off its step, on an --open
or --branch-seat naming no end that would be judged as a seat, or when --joints is given and the mitres and seats
judged number otherwise; 2 on a shape that cannot be read or a malformed --open or --branch-seat.
"""
from __future__ import annotations

import argparse
import math

import numpy as np

from .. import geom
from ..shape import Shape
from .common import turn_mod
from .facetcheck import skewed_turns

MIN_PLATES = 6
MEET = 0.3
PORT = 0.1
CELL = 16.0
RIM = 0.05
GRID = 0.1
SPAN_MARGIN = 0.1
DEPTHS = (0.1, 0.25, 0.5)
SEAT_IN, SEAT_OUT = 0.05, 0.02
STEP = 0.01
TURN_TOL = 0.05


class Ring:
    """A ring's world axis (point `o`, unit `u`), its plates' radial directions and their inner and outer flats
    `los`, `his`, the medians of those `lo`, `hi`, the span `t0`..`t1` its plates cover along `u` from `o`, and its
    plates' distinct `turns` about the axis in degrees mod 360, ascending."""

    def __init__(self, el, leaves, o, u, dirs, los, his, t0, t1, turns=()):
        self.el, self.leaves, self.o, self.u, self.dirs = el, leaves, o, u, dirs
        self.turns = list(turns)
        self.los, self.his = np.asarray(los, float), np.asarray(his, float)
        self.lo, self.hi = float(np.median(los)), float(np.median(his))
        self.t0, self.t1 = t0, t1

    def norm(self, pts: np.ndarray) -> np.ndarray:
        """Polygon distance of world points from the axis: the largest projection on a plate's radial direction."""
        d = pts - self.o
        d = d - np.outer(d @ self.u, self.u)
        return (d @ self.dirs.T).max(axis=1)

    def in_wall(self, pts: np.ndarray) -> np.ndarray:
        d = pts - self.o
        d = d - np.outer(d @ self.u, self.u)
        proj = d @ self.dirs.T
        return np.all(proj < self.his - RIM, axis=1) & np.any(proj > self.los + RIM, axis=1)

    def end(self, which: int) -> float:
        return self.t1 if which else self.t0

    def point(self, t: float) -> np.ndarray:
        return self.o + t * self.u


def rings(sh: Shape, wm: dict) -> list[Ring]:
    """Every ring of the shape at rest."""
    out = []
    for el in sh.walk():
        leaves = [c for c in el.children if c.is_leaf()]
        if len({tuple(np.round(c.rot % 360.0, 4)) for c in leaves}) < MIN_PLATES:
            continue
        turned = [c for c in leaves if c.is_rotated()]
        k = int(np.flatnonzero(np.abs(turned[0].rot) > 1e-9)[0])
        if any(set(np.flatnonzero(np.abs(c.rot) > 1e-9)) != {k} for c in turned):
            continue
        if any(np.abs(c.origin - turned[0].origin).max() > 1e-6 for c in turned):
            continue
        pm = wm[el.path]
        o = (pm @ np.r_[turned[0].origin, 1.0])[:3]
        u = pm[:3, :3] @ np.eye(3)[k]
        u = u / np.linalg.norm(u)
        dirs, los, his, ts = [], [], [], []
        for c in leaves:
            cw = geom.corners(wm[c.path], c.size) - o
            t = cw @ u
            perp = cw - np.outer(t, u)
            r = perp.mean(axis=0)
            if np.linalg.norm(r) < 1e-6:
                break
            r = r / np.linalg.norm(r)
            dirs.append(r)
            los.append((perp @ r).min())
            his.append((perp @ r).max())
            ts += [t.min(), t.max()]
        else:
            lo, hi = float(np.median(los)), float(np.median(his))
            if hi - lo > 2 * RIM:
                turns = sorted({turn_mod(c.rot[k]) for c in leaves})
                out.append(Ring(el, {c.path for c in leaves}, o, u, np.array(dirs), los, his, min(ts), max(ts), turns))
    return out


def axis_gap(r: Ring, p: np.ndarray) -> float:
    d = p - r.o
    return float(np.linalg.norm(d - (d @ r.u) * r.u))


def is_collar(c: Ring, all_rings: list[Ring]) -> bool:
    """Whether `c` stands on the wall of another ring: its inner flat inside that ring's wall, both its end points
    within MEET of that ring's axis and inside that ring's span."""
    for r in all_rings:
        if not r.lo < c.lo < r.hi:
            continue
        ends = [c.point(c.t0), c.point(c.t1)]
        if max(axis_gap(r, p) for p in ends) > MEET:
            continue
        ts = [float((p - r.o) @ r.u) for p in ends]
        if min(ts) >= r.t0 - 0.05 and max(ts) <= r.t1 + 0.05:
            return True
    return False


def is_port(r: Ring, which: int) -> bool:
    a = int(np.argmax(np.abs(r.u)))
    if abs(r.u[a]) < 0.999:
        return False
    x = r.point(r.end(which))[a]
    return abs(x - CELL * round(x / CELL)) <= PORT


def meet(a: Ring, b: Ring):
    """The midpoint of the closest approach of two rings' axes and its gap, or None for parallel axes."""
    w = a.o - b.o
    uu, ub, vv = 1.0, float(a.u @ b.u), 1.0
    den = uu * vv - ub * ub
    if den < 1e-9:
        return None
    s = (ub * float(w @ b.u) - vv * float(w @ a.u)) / den
    t = (uu * float(w @ b.u) - ub * float(w @ a.u)) / den
    p, q = a.o + s * a.u, b.o + t * b.u
    return (p + q) / 2, float(np.linalg.norm(p - q))


def run_dir(r: Ring, which: int, toward: bool) -> np.ndarray:
    """The run's direction at an end: toward the end (out of the ring) or away from it (into the ring)."""
    out = r.u if which else -r.u
    return out if toward else -out


def mitres(rs: list[Ring]):
    """(ring A, end, ring B, end, meeting point, turn deg) for the paired mitre ends, nearest pairs first."""
    cands = []
    for i, a in enumerate(rs):
        for b in rs[i + 1:]:
            m = meet(a, b)
            if m is None or m[1] > MEET:
                continue
            x = m[0]
            ta, tb = float((x - a.o) @ a.u), float((x - b.o) @ b.u)
            ea = int(abs(ta - a.t1) < abs(ta - a.t0))
            eb = int(abs(tb - b.t1) < abs(tb - b.t0))
            sa, sb = run_dir(a, ea, True), run_dir(b, eb, False)
            turn = math.degrees(math.acos(max(-1.0, min(1.0, float(sa @ sb)))))
            if turn >= 179.0:
                continue
            half = math.tan(math.radians(turn / 2))
            past_a = (ta - a.t1) if ea else (a.t0 - ta)
            past_b = (tb - b.t1) if eb else (b.t0 - tb)
            if past_a > a.hi * half or past_b > b.hi * half:
                continue
            if past_a < -2 * a.hi * half or past_b < -2 * b.hi * half:
                continue
            cands.append((abs(past_a + a.hi * half) + abs(past_b + b.hi * half), a, ea, b, eb, x, turn))
    used, out = set(), []
    for _, a, ea, b, eb, x, turn in sorted(cands, key=lambda c: c[0]):
        if (id(a), ea) in used or (id(b), eb) in used:
            continue
        used |= {(id(a), ea), (id(b), eb)}
        out.append((a, ea, b, eb, x, turn))
    return out


class Cover:
    """Point-in-leaf tests against every leaf of the shape at rest, with some leaves left out on request."""

    def __init__(self, sh: Shape, wm: dict):
        self.leaves = sh.leaves()
        self.paths = [e.path for e in self.leaves]
        ms = np.array([wm[e.path] for e in self.leaves])
        self.sizes = np.array([e.size for e in self.leaves])
        self.inv = np.linalg.inv(ms)
        cw = np.array([geom.corners(m, s) for m, s in zip(ms, self.sizes)])
        self.lo, self.hi = cw.min(axis=1), cw.max(axis=1)

    def covered(self, pts: np.ndarray, without: set = frozenset()) -> np.ndarray:
        near = np.all((self.lo < pts.max(0) + 1e-4) & (self.hi > pts.min(0) - 1e-4), axis=1)
        near &= np.array([p not in without for p in self.paths])
        h = np.c_[pts, np.ones(len(pts))].T
        loc = np.einsum("lij,jn->lni", self.inv[near, :3, :], h)
        inside = (loc > -1e-6) & (loc < self.sizes[near][:, None, :] + 1e-6)
        return np.any(np.all(inside, axis=2), axis=0)


def basis(n: np.ndarray):
    a = np.eye(3)[int(np.argmin(np.abs(n)))]
    e1 = np.cross(n, a)
    e1 /= np.linalg.norm(e1)
    return e1, np.cross(n, e1)


def short_of_port(r: Ring, which: int, pts: np.ndarray) -> np.ndarray:
    """The points of `pts` that stand more than PORT short of ring `r`'s end opposite `which`, all of them when that
    end is no port."""
    far = 1 - which
    if not is_port(r, far):
        return pts
    t = (pts - r.o) @ r.u
    return pts[t < r.t1 - PORT] if far else pts[t > r.t0 + PORT]


def short_of_open(pts: np.ndarray, open_ends: list) -> np.ndarray:
    """The points of `pts` that are not inside the wall of an `open_ends` ring (ring, end pairs named with --open)
    at or past that end's plane, less PORT. A mitre of any run is trimmed, not only the run the end belongs to."""
    for r, w in open_ends:
        t = (pts - r.o) @ r.u
        past = (t >= r.t1 - PORT) if w else (t <= r.t0 + PORT)
        pts = pts[~(past & r.in_wall(pts))]
    return pts


def judge_mitre(cov: Cover, a: Ring, ea: int, b: Ring, eb: int, x: np.ndarray, open_ends: list = ()):
    """(points sampled, open points) of one mitre; samples past an --open end are not judged, nor the samples at a
    depth beyond a piece's span (less SPAN_MARGIN), which stand in the next piece."""
    n = run_dir(a, ea, True) + run_dir(b, eb, False)
    n /= np.linalg.norm(n)
    e1, e2 = basis(n)
    reach = max(a.hi, b.hi) / max(float(n @ run_dir(a, ea, True)), 0.1) + 0.5
    g = np.arange(-reach, reach + 1e-9, GRID)
    U, V = np.meshgrid(g, g)
    plane = x + np.outer(U.ravel(), e1) + np.outer(V.ravel(), e2)
    plane = plane[a.in_wall(plane)]
    pts = [short_of_port(a, ea, plane)]
    for d in DEPTHS:
        back, on = plane - d * n, plane + d * n
        if d <= a.t1 - a.t0 - SPAN_MARGIN:
            pts.append(short_of_port(a, ea, back[a.in_wall(back)]))
        if d <= b.t1 - b.t0 - SPAN_MARGIN:
            pts.append(short_of_port(b, eb, on[b.in_wall(on)]))
    pts = short_of_open(np.vstack(pts), open_ends)
    return len(pts), pts[~cov.covered(pts)]


def coaxial_leaves(r: Ring, rs: list[Ring]) -> set:
    """The plate paths of every ring on `r`'s axis (parallel within 0.001 and passing within MEET), its own included."""
    out = set(r.leaves)
    for o in rs:
        if abs(float(o.u @ r.u)) > 0.999 and axis_gap(o, r.o) <= MEET:
            out |= o.leaves
    return out


def wall_points(r: Ring) -> np.ndarray:
    """Offsets from the axis, GRID apart round ring `r`, RIM inside each of its plates' outer flats."""
    e1, e2 = basis(r.u)
    ang = np.linspace(0, 2 * math.pi, max(16, int(2 * math.pi * r.hi / GRID)), endpoint=False)
    ring = np.outer(np.cos(ang), e1) + np.outer(np.sin(ang), e2)
    proj = ring @ r.dirs.T
    reach = np.where(proj > 1e-9, (r.his - RIM) / np.where(proj > 1e-9, proj, 1.0), np.inf)
    return ring * reach.min(axis=1)[:, None]


def judge_seat(cov: Cover, r: Ring, which: int, rs: list[Ring] = ()):
    """(points sampled, open points) of one seat; `rs` are the shape's rings, whose plates on the run's axis do not
    cover the sample inside the end."""
    ring = wall_points(r)
    out = run_dir(r, which, True)
    t = r.end(which)
    inside = r.point(t) - SEAT_IN * out + ring
    past = r.point(t) + SEAT_OUT * out + ring
    ok = cov.covered(inside, coaxial_leaves(r, rs) if rs else r.leaves) | cov.covered(past, r.leaves)
    return len(ring), inside[~ok]


def judge_branch_seat(cov: Cover, r: Ring, which: int, rs: list[Ring]):
    """(points sampled, open points) of one --branch-seat end, each point judged along its line parallel to the axis
    from r.hi inside the end (no farther than SPAN_MARGIN inside the other end) to SEAT_OUT past it; `rs` are the
    shape's rings, whose plates on the run's axis are no body. An open point is the last on its line the ring's
    plates cover, or the line's start when they do not cover that."""
    ring = wall_points(r)
    out = run_dir(r, which, True)
    depth = min(r.hi, r.t1 - r.t0 - SPAN_MARGIN)
    steps = np.arange(-depth, SEAT_OUT + 1e-9, STEP)
    pts = (r.point(r.end(which))[None, None, :] + steps[None, :, None] * out[None, None, :]
           + ring[:, None, :]).reshape(-1, 3)
    shape = (len(ring), len(steps))
    own = cov.covered(pts, set(cov.paths) - set(r.leaves)).reshape(shape)
    body = cov.covered(pts, coaxial_leaves(r, rs)).reshape(shape)
    bad = []
    for i in range(len(ring)):
        run = len(steps) if own[i].all() else int(np.argmin(own[i]))
        hit = np.flatnonzero(body[i])
        if not len(hit) or hit[0] > run:
            bad.append(pts.reshape(*shape, 3)[i, max(run - 1, 0)])
    return len(ring), np.array(bad).reshape(-1, 3)


def fmt(p) -> str:
    p = np.round(p, 2) + 0.0
    return f"({p[0]:.2f}, {p[1]:.2f}, {p[2]:.2f})"


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape check mitrecheck", description=__doc__.split("\n")[0])
    ap.add_argument("shape")
    ap.add_argument("--joints", type=int, help="fail unless the mitres and seats judged number this many")
    ap.add_argument("--open", action="append", default=[], metavar="RING:END",
                    help="an end left open on purpose, not judged: the ring's path and lo or hi (repeatable)")
    ap.add_argument("--branch-seat", action="append", default=[], metavar="RING:END",
                    help="a seat judged along each wall point's own line to the body, a branch whose end is no plane: "
                         "the ring's path and lo or hi (repeatable)")
    a = ap.parse_args(argv)
    left, branch = set(), set()
    for flag, named, given in (("--open", left, a.open), ("--branch-seat", branch, a.branch_seat)):
        for o in given:
            path, _, end = o.rpartition(":")
            if not path or end not in ("lo", "hi"):
                print(f"{flag} {o}: expected RING:lo or RING:hi")
                return 2
            named.add((path, end))
    try:
        sh = Shape.load(a.shape)
    except (OSError, ValueError) as e:
        print(e)
        return 2
    wm = geom.world_matrices(sh)
    rs = rings(sh, wm)
    collars = [r for r in rs if is_collar(r, rs)]
    runs = [r for r in rs if not any(r is c for c in collars)]
    ends = {(id(r), w) for r in runs for w in (0, 1)}
    open_ends = [(r, w) for r in runs for w in (0, 1) if (r.el.path, "lo hi".split()[w]) in left]
    cov = Cover(sh, wm)
    opened, judged = 0, 0
    for ra, ea, rb, eb, x, turn in mitres(runs):
        ends -= {(id(ra), ea), (id(rb), eb)}
        n, bad = judge_mitre(cov, ra, ea, rb, eb, x, open_ends)
        judged += 1
        opened += bool(len(bad))
        first = f"  first {fmt(bad[0])}" if len(bad) else ""
        print(f"mitre  {ra.el.path} {'lo hi'.split()[ea]} | {rb.el.path} {'lo hi'.split()[eb]}  {turn:.1f} deg  "
              f"at {fmt(x)}  {n} points, open {len(bad)}{first}")
    ports = {(i, w) for i, w in ends if is_port(next(r for r in runs if id(r) == i), w)}
    for r in runs:
        for w in (0, 1):
            if (id(r), w) not in ends or (id(r), w) in ports:
                continue
            if (r.el.path, "lo hi".split()[w]) in left:
                left.discard((r.el.path, "lo hi".split()[w]))
                print(f"open   {r.el.path} {'lo hi'.split()[w]}  at {fmt(r.point(r.end(w)))}  left open, not judged")
                continue
            key = (r.el.path, "lo hi".split()[w])
            if key in branch:
                branch.discard(key)
                n, bad = judge_branch_seat(cov, r, w, rs)
            else:
                n, bad = judge_seat(cov, r, w, rs)
            judged += 1
            opened += bool(len(bad))
            first = f"  first {fmt(bad[0])}" if len(bad) else ""
            print(f"seat   {r.el.path} {'lo hi'.split()[w]}  at {fmt(r.point(r.end(w)))}  {n} points, "
                  f"open {len(bad)}{first}")
    skewed = 0
    for r in runs:
        off = skewed_turns(r.turns, TURN_TOL)
        skewed += bool(off)
        if off:
            print(f"turns  {r.el.path}  {len(r.turns)} turns, off their step: " + ", ".join(f"{t:g}" for t in off) + " deg")
    print(f"{len(rs)} rings: {len(ports)} ports, {len(collars)} collars; {judged} joints judged, {opened} open"
          + (f", {skewed} with turns off their step" if skewed else ""))
    if left:
        print("no seat end " + ", ".join(f"{p}:{e}" for p, e in sorted(left)) + " to leave open")
        return 1
    if branch:
        print("no seat end " + ", ".join(f"{p}:{e}" for p, e in sorted(branch)) + " to judge as a branch")
        return 1
    if a.joints is not None and judged != a.joints:
        print(f"expected {a.joints} joints, judged {judged}")
        return 1
    return 1 if opened or skewed else 0
