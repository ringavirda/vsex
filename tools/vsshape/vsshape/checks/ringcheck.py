"""Whether each bored octagon along y (a barrel course, a flange, a boss) and each plate ring on any axis is closed.

A bored octagon is a zero-size group whose children are four leaves turned 45 deg about y and one or more unturned
boxes; four turned leaves alone (a flange's bolt heads) are not one.
Its outer octagon takes fallen's proportions, its flats at the x arm's reach h from the axis and its diagonal
flats on |x| + |z| = 1.5 h; its hole is a square when a strip of the x arm spans the axis, else fallen's octagon
at the x arm's inner face. Midway along, the section is sampled on a 0.05 grid: a point inside the expected ring
that no child covers is a hole, one outside it that a child covers a bump; points within 0.03 of an expected
edge are not held.
A plate ring (`plate_rings`) is held the same way in its group's frame: its flats at the median outer reach of its
flat plates from the axis, its hole fallen's octagon at their median inner reach, sampled midway along the span all
its plates cover. A ring whose plates are all one plate, one reach and one width (`is_regular`, the plated pipe's)
is held to the regular octagon instead. A ring short of a plate is judged and shows its hole. A plate's pieces
(`plate_pieces`: a child spanning the plate's own box on two of its axes, the remainder of a plate over 16 cut
along the third) cover the section with it; any other child of a plate (a bolt head, a boss) does not.
A bored octagon with one or two of its four turned leaves gone (two or three left, beside an unturned box with an x
arm) and a plate ring of 6 or 7 plates are open courses: each prints an OPEN line (its path and the bearings it
lacks) and is held. Courses --arcs names (refs as `pick` reads them, any member or solid element named is enough,
or fnmatch globs of the course's path) are printed as `open on purpose` and not held, their holes and bumps with
them: a half course drawn to leave a shell's opening clear.
A group that would be a plate ring but for one or two plates turned off the 45 deg steps (4 or more stand on them) is
not read: each such plate prints a FAULT naming it and its turn, and the run exits 1. A zero-size group of 16 sized
plates turned about one axis (a 16-gon, which facetcheck reads) is not read either: each prints a SKIPPED line naming
it. --expect N exits 1 when fewer than N bored octagons and plate rings are read, printing the count found.
"""
from __future__ import annotations

import argparse
import fnmatch

import numpy as np

from .. import geom
from ..shape import Shape
from .common import inside_any, pick

GRID = 0.05
EDGE = 0.03
STRAY = 2
GON = 16


def octagon_depth(x, z, h):
    """Signed depth inside fallen's octagon `h` from the axis on its flats: positive inside, in voxels."""
    return np.minimum(np.minimum(h - np.abs(x), h - np.abs(z)), (1.5 * h - np.abs(x) - np.abs(z)) / np.sqrt(2))


def regular_depth(x, z, h):
    """Signed depth inside the regular octagon `h` from the axis on every flat: positive inside, in voxels."""
    diag = (h * np.sqrt(2) - np.abs(x) - np.abs(z)) / np.sqrt(2)
    return np.minimum(np.minimum(h - np.abs(x), h - np.abs(z)), diag)


def is_regular(kids, ax, pivot):
    """True when every plate of a plate ring is the same plate, its reach from the axis and its width within EDGE of
    the others' (the plated pipe's regular octagon of flat plates; a mitred piece's plates facing its bend's normal
    stand 0.02 in)."""
    a, b = [i for i in range(3) if i != ax]
    seen = []
    for k in kids:
        lo, hi = k.frm - pivot, k.to - pivot
        r, t = (a, b) if abs(lo[a] + hi[a]) > abs(lo[b] + hi[b]) else (b, a)
        seen.append((min(abs(lo[r]), abs(hi[r])), max(abs(lo[r]), abs(hi[r])), abs(hi[t] - lo[t])))
    return np.allclose(seen, seen[0], atol=EDGE)


def plate_pieces(kids) -> list:
    """The plates of a ring and their pieces: each plate's children that span the plate's own box, from its
    from to its to, on two of its three axes (the remainder of a plate cut to the 16-unit limit along the third)."""
    out = list(kids)
    for k in kids:
        out += [c for c in k.children
                if sum(abs(c.frm[i]) < 1e-3 and abs(c.size[i] - k.size[i]) < 1e-3 for i in range(3)) >= 2]
    return out


def plate_rings(sh: Shape, stray: int = 0):
    """(group, axis, plates, pivot) per plate ring: a zero-size group whose children, 4 to 8 and each sized, are
    plates turned by multiples of 45 deg about one axis `ax` (0, 1, 2 in the group's frame) through one pivot, no
    two by the same turn, some on the flats (0 mod 90) and some on the diagonals; a bolt ring's heads stand on the
    diagonals only and are not one, nor are bars each centred on the pivot across the axis (a solid polygon, as
    recipes.worms draws a worm's core, which facetcheck reads). Up to `stray` more plates may stand off the 45 deg
    steps, each on its own turn, while 4 or more stand on them. `pivot` is in the group's frame (voxels from its
    from)."""
    for g in sh.walk():
        if np.any(g.size > 1e-6):
            continue
        kids = [k for k in g.children if np.all(k.size > 1e-6)]
        if len(kids) < 4 or len(kids) != len(g.children):
            continue
        axes = {i for k in kids for i in range(3) if abs(k.rot[i]) > 1e-9}
        if len(axes) != 1:
            continue
        ax = axes.pop()
        turns = {round(float(k.rot[ax]) % 360, 4) for k in kids}
        steps = turns & {45.0 * j for j in range(8)}
        if len(turns) != len(kids) or len(turns - steps) > stray or len(steps) < 4 \
                or {t % 90 for t in steps} != {0.0, 45.0}:
            continue
        pivots = [k.origin for k in kids if abs(k.rot[ax]) > 1e-9]
        cross = [i for i in range(3) if i != ax]
        if any(np.any(np.abs(p[cross] - pivots[0][cross]) > 1e-3) for p in pivots):
            continue
        if all(np.all(np.abs((k.frm[cross] + k.to[cross]) / 2 - pivots[0][cross]) <= 1e-3) for k in kids):
            continue
        yield g, ax, kids, pivots[0]


def off_step_plates(sh: Shape) -> list[tuple[str, float]]:
    """(plate path, turn in degrees) per plate off the 45 deg steps of a group that `plate_rings` reads with STRAY
    but not without it."""
    read = {g.path for g, *_ in plate_rings(sh)}
    return [(k.path, float(k.rot[ax])) for g, ax, kids, _ in plate_rings(sh, STRAY) if g.path not in read
            for k in kids if round(float(k.rot[ax]) % 45, 4) not in (0.0, 45.0)]


def sixteen_gons(sh: Shape) -> list[str]:
    """The path of every zero-size group of 16 sized plates, all its children, turned about one and the same axis:
    a 16-gon, which neither ringcheck nor octcheck reads."""
    out = []
    for g in sh.walk():
        kids = g.children
        if np.any(g.size > 1e-6) or len(kids) != GON or any(np.any(k.size <= 1e-6) for k in kids):
            continue
        if len({i for k in kids for i in range(3) if abs(k.rot[i]) > 1e-9}) == 1:
            out.append(g.path)
    return out


def ring_frame(g, ax, kids, pivot, wm):
    """(h, k_in, lo, hi) of a plate ring: the median of its flat plates' outer reaches from the axis and of their
    inner ones, so one plate run out or in is held against the others, and the span along the axis all its plates
    cover, in the group's frame."""
    a, b = [i for i in range(3) if i != ax]
    inv = np.linalg.inv(wm[g.path])
    outs, ins, lo, hi = [], [], -np.inf, np.inf
    for k in kids:
        p = geom.corners(inv @ wm[k.path], k.size) - pivot
        lo, hi = max(lo, p[:, ax].min()), min(hi, p[:, ax].max())
        if round(float(k.rot[ax]) % 90, 4) != 0:
            continue
        c = (p.min(0) + p.max(0)) / 2
        r = a if abs(c[a]) > abs(c[b]) else b
        outs.append(np.abs(p[:, r]).max())
        ins.append(np.abs(p[:, r]).min())
    return float(np.median(outs)), float(np.median(ins)), lo, hi


def world_axis(g, ax, wm):
    """The world axis nearest the group's axis `ax`."""
    return int(np.argmax(np.abs(wm[g.path][:3, ax])))


def check_plate_rings(sh: Shape) -> list[tuple[str, str, int, int]]:
    """(group path, report line, holes, bumps) per plate ring."""
    wm = geom.world_matrices(sh)
    out = []
    for g, ax, kids, pivot in plate_rings(sh):
        a, b = [i for i in range(3) if i != ax]
        h, k_in, lo, hi = ring_frame(g, ax, kids, pivot, wm)
        xs = np.arange(-h - 0.5, h + 0.5 + 1e-9, GRID)
        X, Z = np.meshgrid(xs, xs)
        X, Z = X.ravel(), Z.ravel()
        depth = regular_depth if is_regular(kids, ax, pivot) else octagon_depth
        outer = depth(X, Z, h)
        inner = depth(X, Z, k_in)
        want = (outer > EDGE) & (inner < -EDGE)
        skip = (np.abs(outer) <= EDGE) | (np.abs(inner) <= EDGE)
        loc = np.tile(pivot, (len(X), 1))
        loc[:, ax] += (lo + hi) / 2
        loc[:, a] += X
        loc[:, b] += Z
        got = inside_any((wm[g.path] @ np.c_[loc, np.ones(len(X))].T).T[:, :3], plate_pieces(kids), wm, tol=1e-6)
        holes = int(np.sum(want & ~got & ~skip))
        bumps = int(np.sum(~want & got & ~skip))
        w = world_axis(g, ax, wm)
        ends = np.vstack([geom.corners(wm[k.path], k.size)[:, w] for k in kids])
        out.append((g.path, f"{g.path}  {'regular ' if depth is regular_depth else ''}plate ring of {len(kids)} on "
                            f"{'xyz'[w]} {ends.min():.3f}..{ends.max():.3f}  "
                            f"across {2 * h:.2f}  bore {2 * k_in:.2f}  holes {holes}  bumps {bumps}",
                    holes, bumps))
    return out


def check(sh: Shape) -> list[tuple[str, str, int, int]]:
    """(group path, report line, holes, bumps) per bored octagon along y."""
    wm = geom.world_matrices(sh)
    out = []
    for g in sh.walk():
        if np.any(g.size > 1e-6):
            continue
        kids = [k for k in g.children if np.all(k.size > 1e-6)]
        turned = [k for k in kids if abs(k.rot[0]) < 1e-9 and abs(k.rot[2]) < 1e-9
                  and abs(abs(k.rot[1]) % 90 - 45) < 1e-6]
        tid = {id(k) for k in turned}
        if len(turned) != 4 or any(np.any(np.abs(k.rot) > 1e-9) for k in kids if id(k) not in tid):
            continue
        o = wm[g.path][:3, 3]
        cx, cz = o[0], o[2]
        spans = {k.path: (geom.corners(wm[k.path], k.size).min(0), geom.corners(wm[k.path], k.size).max(0))
                 for k in kids}
        boxes = [spans[k.path] for k in kids if id(k) not in tid]
        if not boxes:
            continue
        lo = max(s[0][1] for s in spans.values())
        hi = min(s[1][1] for s in spans.values())
        y = (lo + hi) / 2
        h = max(max(abs(b[0][0] - cx), abs(b[1][0] - cx)) for b in boxes)
        xarm = [b for b in boxes if abs((b[1][2] + b[0][2]) / 2 - cz) < 1e-3 and b[1][2] - b[0][2] > h * 0.99]
        if not xarm:
            continue
        k_in = min(min(abs(b[0][0] - cx), abs(b[1][0] - cx)) for b in xarm)
        square = any(b[0][0] < cx < b[1][0] and max(abs(b[0][2] - cz), abs(b[1][2] - cz)) <= h / 2 + 1e-3
                     for b in boxes)
        xs = np.arange(-h - 0.5, h + 0.5 + 1e-9, GRID)
        X, Z = np.meshgrid(xs, xs)
        X, Z = X.ravel(), Z.ravel()
        outer = octagon_depth(X, Z, h)
        inner = np.minimum(k_in - np.abs(X), k_in - np.abs(Z)) if square else octagon_depth(X, Z, k_in)
        want = (outer > EDGE) & (inner < -EDGE)
        skip = (np.abs(outer) <= EDGE) | (np.abs(inner) <= EDGE)
        got = inside_any(np.c_[X + cx, np.full(len(X), y), Z + cz], kids, wm, tol=1e-6)
        holes = int(np.sum(want & ~got & ~skip))
        bumps = int(np.sum(~want & got & ~skip))
        out.append((g.path, f"{g.path}  y {lo:.3f}..{hi:.3f}  across {2 * h:.2f}  "
                            f"{'square hole' if square else 'bore'} {2 * k_in:.2f}  holes {holes}  bumps {bumps}",
                    holes, bumps))
    return out


def open_courses(sh: Shape) -> list[tuple[str, set[str], str]]:
    """(group path, member paths, OPEN line) per bored octagon along y with one or two diagonal leaves gone and per
    plate ring of 6 or 7 plates. A bored octagon's missing diagonals are named by the signs of their x and z side
    of the course's axis; a plate ring's missing plates by their turn in degrees about its axis."""
    wm = geom.world_matrices(sh)
    out = []
    for g in sh.walk():
        if np.any(g.size > 1e-6):
            continue
        kids = [k for k in g.children if np.all(k.size > 1e-6)]
        turned = [k for k in kids if abs(k.rot[0]) < 1e-9 and abs(k.rot[2]) < 1e-9
                  and abs(abs(k.rot[1]) % 90 - 45) < 1e-6]
        tid = {id(k) for k in turned}
        if len(turned) not in (2, 3) or any(np.any(np.abs(k.rot) > 1e-9) for k in kids if id(k) not in tid):
            continue
        o = wm[g.path][:3, 3]
        boxes = [(geom.corners(wm[k.path], k.size).min(0), geom.corners(wm[k.path], k.size).max(0))
                 for k in kids if id(k) not in tid]
        if not boxes:
            continue
        h = max(max(abs(b[0][0] - o[0]), abs(b[1][0] - o[0])) for b in boxes)
        if not any(abs((b[1][2] + b[0][2]) / 2 - o[2]) < 1e-3 and b[1][2] - b[0][2] > h * 0.99 for b in boxes):
            continue
        seen = set()
        for k in turned:
            c = geom.corners(wm[k.path], k.size).mean(0)
            seen.add((c[0] > o[0], c[2] > o[2]))
        if len(seen) != len(turned):
            continue
        gone = [f"{'+' if sx else '-'}x{'+' if sz else '-'}z" for sx in (True, False) for sz in (True, False)
                if (sx, sz) not in seen]
        out.append((g.path, {k.path for k in kids}, f"OPEN {g.path}  bored octagon, {len(turned)} of 4 diagonal "
                    f"leaves, {len(gone)} missing: {', '.join(gone)}"))
    for g, ax, kids, _ in plate_rings(sh):
        if len(kids) not in (6, 7):
            continue
        have = {round(float(k.rot[ax]) % 360, 4) for k in kids}
        gone = [f"{t:g}" for t in (45.0 * j for j in range(8)) if t not in have]
        out.append((g.path, {k.path for k in kids}, f"OPEN {g.path}  plate ring of {len(kids)}, {len(gone)} turns "
                    f"missing: {', '.join(gone)} deg"))
    return out


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape check ringcheck", description=__doc__.split("\n")[0])
    ap.add_argument("shape")
    ap.add_argument("--arcs", nargs="+", default=[], metavar="GLOB",
                    help="open courses drawn open on purpose (printed, not held): refs as --except, or globs of the course's path")
    ap.add_argument("--expect", type=int, metavar="N",
                    help="fail when fewer than N bored octagons and plate rings are read")
    a = ap.parse_args(argv)
    sh = Shape.load(a.shape)
    picked = {e.path for e in pick(sh, a.arcs)} if a.arcs else set()
    opens = {path: (paths, line) for path, paths, line in open_courses(sh)}

    def on_purpose(path):
        paths = opens[path][0] if path in opens else {path}
        return bool(paths & picked) or any(fnmatch.fnmatchcase(path, g) for g in a.arcs)

    res, plates = check(sh), check_plate_rings(sh)
    for _, line, _, _ in res + plates:
        print(line)
    held = [r for r in res + plates if r[0] not in opens or not on_purpose(r[0])]
    gaps = 0
    for path, (_, line) in opens.items():
        loose = not on_purpose(path)
        gaps += loose
        print(line + ("" if loose else "  open on purpose (--arcs)"))
    print(f"{gaps} open courses")
    stray = off_step_plates(sh)
    for path, turn in stray:
        print(f"  FAULT {path}: a plate turned {turn:g} deg, off the 45 deg steps; its ring is not read")
    for path in sixteen_gons(sh):
        print(f"SKIPPED {path}  {GON} plates, a {GON}-gon: held by facetcheck, not by ringcheck")
    bad = gaps or stray or any(h or b for _, _, h, b in held)
    print(f"{len(res)} bored octagons, {len(plates)} plate rings; {'faults' if bad else 'no fault'}")
    if a.expect is not None and len(res) + len(plates) < a.expect:
        print(f"expected {a.expect} rings read, found {len(res) + len(plates)}")
        return 1
    return 1 if bad else 0
