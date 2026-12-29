"""Whether every octagonal bar a copy builds takes fallen's construction and proportions.

An octagon is an element with a size that has children turned 45 deg about one of its axes. Its construction,
as the drill press's Shaft2 with Cube8..Cube12: one unturned child that is the element's cross section
transposed about the same centre; four children turned +-45 deg about the axis, each pivoted on its own outer
corner of the element's cross section; the transposed box's ends and the chamfers' stand at least 0.005 from
the element's and from each other's, and each runs the element's length to within 0.05. Midway along, the six
boxes' union is cut on 1440 bearings round the axis and walked out in 0.002 steps; the reach on each bearing is
held to the octagon the two boxes' outer corners span (flats on the axes and on the diagonals), and a reach
short of it by more than 0.02, or 0.01 of its corner radius where that is more, is a hole, one past it a bump.
The octagon takes fallen's proportions, each arm of its cross half its across (Shaft2's 4 x 2), unless its path
matches a --regular glob (a plain path matches itself): then its arms are across tan 22.5 deg and its diagonal flats within 0.01 of its axis
flats. A child turned 90 deg about the axis with the element's own size is the four-turned-plates form.
A chamfered rectangular bar (a cast section with its corners taken off, the watt lane's rect_bar) is held in place of
the arms rule: its one unturned child shares its centre, is `n` shorter each side along the first cross axis and `n`
longer each side along the second (the same `n` on both) without being the exact transpose, and the four chamfers
pivot on the bar's own corners; the hole and bump rule then holds the two boxes and the chamfers to the chamfered
section. A child turned 45 deg whose pivot lies on no corner of its parent is not a chamfer and is not counted (a
fillet under a crown) unless its name stands in the shipped shape; a parent with no X box (neither the exact
transpose nor the rectangular bar's) whose solid 45 deg children are all such is not read.
A parent with no chamfer counted is never fallen's own.
A bored gear hub (gears.py's Hub1 with its four Eye chamfers, turned +-45 or +-135 deg) is not a bar and is passed unheld: its
four chamfers pivot on the corners of a regular octagonal eye, the rectangle (+-e, +-e tan 22.5 deg) about one centre in either
orientation, and on none of the element's outer corners.
Octagons whose turned children all stand (by name) in the shipped shape are fallen's own and reported, not held.
A plate ring (ringcheck's `plate_rings`: a zero-size group of plates turned by multiples of 45 deg about one axis, on
the flats and on the diagonals) is an octagon too, hollow. Midway along the span all its plates cover, its section is
cut on the same bearings about the plates' pivot and walked out from the axis: the first covered point is the bore's
reach, the first uncovered one past it the outside's. Both are held to fallen's octagon, the outside's flats at the
flat plates' median outer reach (h) and its diagonal flats on |x| + |z| = 1.5 h, the bore's at their median inner
reach; a ring whose plates are all one plate (ringcheck's `is_regular`, the plated pipe's) is held to the regular
octagon. A plate's pieces (ringcheck's `plate_pieces`) cover with it. A reach off by more than RING_TOL is a fault: a
bearing nothing covers is open, a bore reach short of its octagon is a plate in the bore, one past it or an outside
reach short of its octagon a hole, an outside reach past it a bump.
A group that would be a plate ring but for one or two plates turned off the 45 deg steps (ringcheck's `plate_rings`
with STRAY) is held as one, and each such plate is a fault of its own. A zero-size group of 16 plates turned about one
axis (a 16-gon, which facetcheck reads) is not read: each prints a SKIPPED line naming it. --expect N exits 1 when
fewer than N octagons and plate rings are read (shipped ones included), printing the count found.
"""
from __future__ import annotations

import argparse
import fnmatch
import itertools

import numpy as np

from .. import geom
from ..shape import Shape
from .common import inside_any
from .ringcheck import GON, STRAY, is_regular, plate_pieces, plate_rings, ring_frame, sixteen_gons, world_axis

END = 0.005
RUN = 0.05
TOL = 0.02
TAN = 0.4142
STEP = 0.002
TH = np.radians(np.arange(0.0, 360.0, 0.25))
RING_TOL = 0.03  # a mitred piece's plates facing its bend's normal stand 0.02 in


def turned(el):
    """(axis, degrees) when el is turned about exactly one axis, else None; (None, 0) when unturned."""
    axes = [i for i in range(3) if abs(el.rot[i]) > 1e-9]
    if not axes:
        return None, 0.0
    return (axes[0], float(el.rot[axes[0]])) if len(axes) == 1 else None


def on_corner(head, k, ax):
    """True when k's pivot lies on an outer corner of head's cross section about `ax`."""
    a, b = [i for i in range(3) if i != ax]
    return any(abs(k.origin[a] - u) < 1e-3 and abs(k.origin[b] - v) < 1e-3
               for u in (0.0, head.size[a]) for v in (0.0, head.size[b]))


def _rel(el, head, wm):
    return np.linalg.inv(wm[head.path]) @ wm[el.path]


def _inside(pts, els, head, wm):
    hit = np.zeros(len(pts), bool)
    for el in els:
        loc = (np.linalg.inv(_rel(el, head, wm)) @ np.c_[pts, np.ones(len(pts))].T).T[:, :3]
        hit |= np.all((loc > -1e-6) & (loc < el.size + 1e-6), axis=1)
    return hit


def is_eye(head, chamfers, ax):
    """True when some four of the chamfers pivot on the corners of a regular octagonal eye (flats 2e across): the rectangle
    (+-e, +-e tan 22.5 deg) or its transpose about one centre, none on an outer corner of head's cross section."""
    return any(_eye_four(head, four, ax) for four in itertools.combinations(chamfers, 4))


def _eye_four(head, chamfers, ax):
    a, b = [i for i in range(3) if i != ax]
    pts = np.array([[k.origin[a], k.origin[b]] for k in chamfers])
    for p in pts:
        if any(abs(p[0] - u) < 1e-3 and abs(p[1] - v) < 1e-3
               for u in (0.0, head.size[a]) for v in (0.0, head.size[b])):
            return False
    lo, hi = pts.min(0), pts.max(0)
    if not np.allclose(sorted(pts[:, 0]), [lo[0], lo[0], hi[0], hi[0]], atol=1e-3) \
            or not np.allclose(sorted(pts[:, 1]), [lo[1], lo[1], hi[1], hi[1]], atol=1e-3):
        return False
    wa, wb = hi - lo
    return wa > 1e-3 and wb > 1e-3 and (abs(wb - wa * TAN) < 2e-3 or abs(wa - wb * TAN) < 2e-3)


def octagon_reach(ha, hb, sa, sb):
    """Per bearing of TH, the distance from the centre to the octagon through (ha, sb) and (sa, hb) in each
    quadrant: flats ha and hb out on the two axes, diagonal flats joining them."""
    u, v = np.abs(np.cos(TH)), np.abs(np.sin(TH))
    # The ray's exit is its nearest side.
    dn = (hb - sb) * u + (ha - sa) * v
    diag = np.where(dn > 1e-12, ((hb - sb) * ha + (ha - sa) * sb) / np.where(dn > 1e-12, dn, 1.0), np.inf)
    return np.minimum.reduce([np.where(u > 1e-12, ha / np.where(u > 1e-12, u, 1.0), np.inf),
                              np.where(v > 1e-12, hb / np.where(v > 1e-12, v, 1.0), np.inf), diag])


def measure_ring(g, ax, kids, pivot, wm):
    """(measures, faults) of a plate ring about its group's axis `ax`. measures: (across the flats, across the
    diagonals, bore across the flats, worst deviation of either reach, regular)."""
    a, b = [i for i in range(3) if i != ax]
    h, k_in, lo, hi = ring_frame(g, ax, kids, pivot, wm)
    regular = is_regular(kids, ax, pivot)
    s = TAN if regular else 0.5
    diag = 1.0 if regular else 1.5 / np.sqrt(2)
    rr = np.arange(0.0, 1.3 * diag * h + 0.5, STEP)
    loc = np.zeros((len(rr), len(TH), 3))
    loc[..., ax] = pivot[ax] + (lo + hi) / 2
    loc[..., a] = pivot[a] + rr[:, None] * np.cos(TH)
    loc[..., b] = pivot[b] + rr[:, None] * np.sin(TH)
    loc = loc.reshape(-1, 3)
    pts = (wm[g.path] @ np.c_[loc, np.ones(len(loc))].T).T[:, :3]
    hit = inside_any(pts, plate_pieces(kids), wm, tol=1e-6).reshape(len(rr), len(TH))
    faults = []
    some = hit.any(0)
    if not some.all():
        i = int(np.argmin(some))
        faults.append(f"{g.path}: open on {int(np.sum(~some))} bearings, from {np.degrees(TH[i]):.2f} deg")
    first = np.argmax(hit, 0)
    past = np.where(np.arange(len(rr))[:, None] >= first, ~hit, False)
    bore = rr[first]
    outside = np.where(past.any(0), rr[np.argmax(past, 0)], rr[-1])
    dev_in = np.where(some, bore - octagon_reach(k_in, k_in, s * k_in, s * k_in), 0.0)
    dev_out = np.where(some, outside - octagon_reach(h, h, s * h, s * h), 0.0)
    for dev, sign, what in ((dev_in, -1, "a plate {:.3f} into the bore"), (dev_in, 1, "a hole {:.3f} deep in the bore"),
                            (dev_out, -1, "a hole {:.3f} deep"), (dev_out, 1, "a bump {:.3f} proud")):
        i = int(np.argmax(sign * dev))
        if sign * dev[i] > RING_TOL:
            faults.append(f"{g.path}: {what.format(abs(dev[i]))} at {np.degrees(TH[i]):.2f} deg")
    worst = float(max(np.abs(dev_in).max(), np.abs(dev_out).max()))
    return (2 * h, 2 * diag * h, 2 * k_in, worst, regular), faults


def measure(head, ax, shipped_names, wm):
    """(own, measures, faults, rect) of the octagon headed by `head` about its axis `ax`. own: every chamfer's name
    stands in the shipped shape. measures: (across on the first axis, on the second, across the diagonals,
    corner reach, worst deviation) or None when the construction has no single transposed box. rect: the box is
    a chamfered rectangular bar's, not the exact transpose."""
    faults = []
    a, b = [i for i in range(3) if i != ax]
    size = head.size
    kids = [k for k in head.children if np.all(k.size > 1e-6)]
    chamfers = [k for k in kids if turned(k) and turned(k)[0] == ax and abs(abs(turned(k)[1]) - 45.0) < 1e-6
                and (on_corner(head, k, ax) or k.name in shipped_names)]
    own = bool(chamfers) and all(k.name in shipped_names for k in chamfers)
    for k in kids:
        t = turned(k)
        if t and t[0] == ax and abs(abs(t[1]) - 90.0) < 1e-6 and np.allclose(k.size, size, atol=1e-3):
            faults.append(f"{k.path}: a plate turned {t[1]:g} deg with the bar's own size (four turned plates)")
    c = size / 2.0

    def lo_hi(el):
        p = geom.corners(_rel(el, head, wm), el.size)
        return p.min(0), p.max(0)
    xs = [k for k in kids if turned(k) == (None, 0.0) and abs(k.size[a] - size[b]) < 1e-3
          and abs(k.size[b] - size[a]) < 1e-3
          and np.allclose(((lambda lo, hi: (lo + hi) / 2)(*lo_hi(k)))[[a, b]], c[[a, b]], atol=1e-3)]
    rect = False
    if not xs:
        xs = [k for k in kids if turned(k) == (None, 0.0)
              and 1e-3 < size[a] - k.size[a] and 1e-3 < k.size[b] - size[b]
              and abs((size[a] - k.size[a]) - (k.size[b] - size[b])) < 2e-3
              and np.allclose(((lambda lo, hi: (lo + hi) / 2)(*lo_hi(k)))[[a, b]], c[[a, b]], atol=1e-3)]
        rect = len(xs) == 1
    if len(xs) != 1:
        faults.append(f"{head.path}: {len(xs)} transposed boxes, not 1")
    if len(chamfers) != 4:
        faults.append(f"{head.path}: {len(chamfers)} chamfers turned 45 deg, not 4")
    corners = set()
    for k in chamfers:
        o = k.origin
        ca = min((0.0, size[a]), key=lambda v: abs(v - o[a]))
        cb = min((0.0, size[b]), key=lambda v: abs(v - o[b]))
        corners.add((ca, cb))
    if chamfers and len(corners) != len(chamfers):
        faults.append(f"{head.path}: chamfers share a corner")
    ends = [(0.0, size[ax])] + [tuple(v[ax] for v in lo_hi(k)) for k in xs + chamfers]
    for lo, hi in ends[1:]:
        if abs(lo) > RUN or abs(hi - size[ax]) > RUN:
            faults.append(f"{head.path}: a part runs {lo:.3f}..{hi:.3f} of 0..{size[ax]:.3f}")
    groups = [[ends[0]], [ends[1]] if xs else [], list(ends[1 + len(xs):])]
    for g1 in range(3):
        for g2 in range(g1 + 1, 3):
            for e1 in groups[g1]:
                for e2 in groups[g2]:
                    if min(abs(e1[0] - e2[0]), abs(e1[1] - e2[1])) < END:
                        faults.append(f"{head.path}: ends {e1[0]:.3f}..{e1[1]:.3f} and {e2[0]:.3f}..{e2[1]:.3f} "
                                      f"share a plane")
    if len(xs) != 1:
        return own, None, faults, False
    xl, xh = lo_hi(xs[0])
    ha, sb = size[a] / 2, size[b] / 2
    sa, hb = (xh[a] - xl[a]) / 2, (xh[b] - xl[b]) / 2
    rr = np.arange(0.0, 1.3 * max(np.hypot(ha, sb), np.hypot(sa, hb)), STEP)
    g = np.zeros((len(rr), len(TH), 3))
    g[..., ax] = size[ax] / 2
    g[..., a] = c[a] + rr[:, None] * np.cos(TH)
    g[..., b] = c[b] + rr[:, None] * np.sin(TH)
    hit = _inside(g.reshape(-1, 3), [head] + xs + chamfers, head, wm).reshape(len(rr), len(TH))
    reach = np.where(hit.all(0), rr[-1], rr[np.argmin(hit, 0)])
    ideal = octagon_reach(ha, hb, sa, sb)
    dev = reach - ideal
    tol = max(TOL, 0.01 * ideal.max())
    if dev.min() < -tol:
        i = int(np.argmin(dev))
        faults.append(f"{head.path}: a hole {-dev[i]:.3f} deep at {np.degrees(TH[i]):.2f} deg")
    if dev.max() > tol:
        i = int(np.argmax(dev))
        faults.append(f"{head.path}: a bump {dev[i]:.3f} proud at {np.degrees(TH[i]):.2f} deg")
    flat_d = ((hb - sb) * ha + (ha - sa) * sb) / np.hypot(hb - sb, ha - sa)
    return own, (2 * ha, 2 * hb, 2 * flat_d, reach.max(), float(np.abs(dev).max())), faults, rect


def regular_match(path: str, regular: set) -> bool:
    """True when `path` matches one of the --regular globs (fnmatch, case-sensitive)."""
    return any(fnmatch.fnmatchcase(path, g) for g in regular)


def check(sh: Shape, shipped_names: set, regular: set):
    """Per octagon (path, report line, faults, own); faults are empty for fallen's own."""
    wm = geom.world_matrices(sh)
    out = []
    for el in sh.walk():
        if not np.all(el.size > 1e-6):
            continue
        axes = {turned(k)[0] for k in el.children if turned(k) and turned(k)[0] is not None
                and abs(abs(turned(k)[1]) - 45.0) < 1e-6}
        for ax in sorted(axes):
            chs = [k for k in el.children if turned(k) and turned(k)[0] == ax
                   and min(abs(abs(turned(k)[1]) - d) for d in (45.0, 135.0)) < 1e-6]
            if is_eye(el, chs, ax):
                out.append((el.path, f"{el.path}  bored gear hub (eye chamfers), not held", [], True))
                continue
            solid = [k for k in chs if abs(abs(turned(k)[1]) - 45.0) < 1e-6 and np.all(k.size > 1e-6)]
            own, m, faults, rect = measure(el, ax, shipped_names, wm)
            if m is None and solid and not any(on_corner(el, k, ax) or k.name in shipped_names for k in solid):
                continue
            if m and not own and not rect:
                a, b = [i for i in range(3) if i != ax]
                want = el.size[a] * (TAN if regular_match(el.path, regular) else 0.5)
                if abs(el.size[b] - want) > 1e-3:
                    faults.append(f"{el.path}: arms {el.size[b]:.4f} wide on {el.size[a]:.4f} across, not {want:.4f} "
                                  f"({'regular' if regular_match(el.path, regular) else 'half its across'})")
                if regular_match(el.path, regular) and abs(m[2] - m[0]) > 0.01:
                    faults.append(f"{el.path}: {m[2]:.4f} across the diagonals against {m[0]:.4f} on the axes")
            span = geom.corners(wm[el.path], el.size)
            aw = int(np.argmax(np.abs(wm[el.path][:3, ax])))
            line = (f"{el.path}  axis {'xyz'[aw]} {span[:, aw].min():.3f}..{span[:, aw].max():.3f}"
                    + ("  (fallen's, shipped)" if own else ""))
            if m:
                line += (f"  across {m[0]:.4f} x {m[1]:.4f} on the axes, {m[2]:.4f} on the diagonals, corners "
                         f"{m[3]:.3f} out, worst {m[4]:.3f}")
            out.append((el.path, line, [] if own else faults, own))
    for g, ax, kids, pivot in plate_rings(sh, STRAY):
        own = all(k.name in shipped_names for k in kids)
        m, faults = measure_ring(g, ax, kids, pivot, wm)
        faults += [f"{k.path}: a plate turned {float(k.rot[ax]):g} deg, off the 45 deg steps" for k in kids
                   if round(float(k.rot[ax]) % 45, 4) not in (0.0, 45.0)]
        w = world_axis(g, ax, wm)
        ends = np.vstack([geom.corners(wm[k.path], k.size)[:, w] for k in kids])
        line = (f"{g.path}  {'regular ' if m[4] else ''}plate ring of {len(kids)} on {'xyz'[w]} "
                f"{ends.min():.3f}..{ends.max():.3f}"
                + ("  (fallen's, shipped)" if own else "")
                + f"  across {m[0]:.4f} on the flats, {m[1]:.4f} on the diagonals, bore {m[2]:.4f}, worst {m[3]:.3f}")
        out.append((g.path, line, [] if own else faults, own))
    return out


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape check octcheck", description=__doc__.split("\n")[0])
    ap.add_argument("shape")
    ap.add_argument("shipped", nargs="?", help="the shape the copy was made from; its octagons are not held")
    ap.add_argument("--regular", nargs="*", default=[], help="paths or fnmatch globs of octagons a mesh needs regular ('*' every bar)")
    ap.add_argument("--expect", type=int, metavar="N",
                    help="fail when fewer than N octagons and plate rings are read")
    a = ap.parse_args(argv)
    sh = Shape.load(a.shape)
    names = {e.name for e in Shape.load(a.shipped).walk()} if a.shipped else set()
    res = check(sh, names, set(a.regular))
    failed = False
    for _, line, faults, own in res:
        print(line)
        for f in faults:
            print("  FAULT", f)
        failed |= bool(faults)
    for path in sixteen_gons(sh):
        print(f"SKIPPED {path}  {GON} plates, a {GON}-gon: held by facetcheck, not by octcheck")
    count = sum(1 for r in res if not r[3])
    print(f"{count} octagons the copy builds; {'faults' if failed else 'no fault'}")
    if a.expect is not None and len(res) < a.expect:
        print(f"expected {a.expect} octagons read, found {len(res)}")
        return 1
    return 1 if failed else 0
