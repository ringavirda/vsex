"""Whether every turned part 6 voxels or more across is a 16-gon, at rest.

A turned part is either of two constructions:

- A ring: a set of sibling elements turned about one axis of their parent through one origin (common.turned_sets),
  at 4 or more distinct turns, whose members close a polygon: per turn, the solid leaves of the members at it span,
  across their radial direction, at least CLOSE of the chord of a regular polygon of that many sides at their outer
  flat. Spokes, teeth and bolt rings leave gaps between their members and are no ring. A ring's facets are its
  distinct turns; its across is twice the median outer flat (the plates' farthest reach along their radial
  direction from the axis).
- An octagonal bar (octcheck's construction): an element with four children turned 45 deg about one of its axes,
  not a bored gear hub's eye. Its facets are 8; its across is the larger of its two sides off that axis.
- A solid polygon: a turned set whose every member is centred on the axis (is_centred), each a bar across it whose
  two ends are facets, as recipes.worms draws a worm's core. Its facets are its turns and the turns 180 deg on; its
  across is twice the median half-length of its bars; it closes when each bar is at least CLOSE of the polygon's side
  wide.

A part ACROSS or more across with fewer than FACETS facets is a fault, and so is a ring whose turns do not all lie on
the step of its commonest gap: a plate turned a hair off its place still closes the polygon and leaves a facet
skewed. A ring's teeth (split_teeth) are not its plates: a leaf narrower than TOOTH_WIDTH of the widest at its turn
and standing past that plate's outer face by no more than TOOTH_REACH of its radial depth, a child of the plate or a
sibling, is left out of the polygon and of the across. Parts --except names (refs as `pick` reads them; any of the part's solid elements named is enough)
are printed, not held: a plated pipe's octagon of flat plates is assembled, not turned.

A member centred on the axis covers the turn 180 deg on as well as its own, a square one the quarter turns on too.
A turned set (4 or more turns) whose turns step equally round the axis, the least step dividing 360 deg, and leave
a gap of one or more steps is open: a ring with a plate missing, or one drawn short of closing. Each prints an OPEN
line (its path, its member count, the missing turns in degrees) and is held, whether or not the plates close a
polygon where they stand. Sets --arcs names (refs as `pick` reads them, any of the set's members or solid
elements named is enough, or fnmatch globs of the set's printed path) are printed as `open on purpose` and not held:
an arc of girth strap plates over a shell's top. A set whose turns do not step equally is no ring and is not read.

Prints one line per turned part (its path, facets, across, and the fault), one per open set, then the counts. Exits 1
on a fault or an open set, 2 on a shape that cannot be read.
"""
from __future__ import annotations

import argparse
import fnmatch
import math
from types import SimpleNamespace

import numpy as np

from .. import geom
from ..shape import Shape
from .common import pick, quarter_turn, solid, turn_mod, turned_sets
from .octcheck import is_eye, turned

ACROSS = 6.0
FACETS = 16
LEAST = 4
CLOSE = 0.98
SAME_SIDE = 0.05
TOOTH_WIDTH = 0.75
TOOTH_REACH = 2.0


def split_teeth(ts, wm: dict, at: list, r: np.ndarray, t: np.ndarray) -> tuple[list, list]:
    """(rim plates, teeth) of the solid leaves `at` one turn of a set, `r` the radial direction there and `t` the
    tangent, read as corner arrays about the axis. The rim plate is the leaf widest along `t`; a tooth is any other
    leaf narrower than TOOTH_WIDTH of that plate whose outer end stands past the plate's outer face by no more than
    TOOTH_REACH of the plate's radial depth. Names are not read."""
    pts = [geom.corners(wm[e.path], e.size) - ts.o for e in at]
    pts = [p - np.outer(p @ ts.u, ts.u) for p in pts]
    widths = [float(np.ptp(p @ t)) for p in pts]
    k = int(np.argmax(widths))
    face = float((pts[k] @ r).max())
    depth = face - float((pts[k] @ r).min())
    rim, teeth = [], []
    for p, w in zip(pts, widths):
        past = float((p @ r).max()) - face
        tooth = w < TOOTH_WIDTH * widths[k] and 1e-3 < past <= TOOTH_REACH * depth
        (teeth if tooth else rim).append(p)
    return rim, teeth


def ring_measure(ts, wm: dict) -> tuple[float, bool]:
    """(across the flats, closed) of a turned set: per distinct turn, its members' leaves read as one plate, teeth
    (split_teeth) left out of the plate and its outer flat."""
    n = len(ts.turns)
    his, widths = [], []
    for turn in ts.turns:
        at = [m for m in ts.members if ts.turn(m) == turn]
        leaves = [e for m in at for e in ts.leaves(m)]
        pts = np.vstack([geom.corners(wm[e.path], e.size) for e in leaves]) - ts.o
        perp = pts - np.outer(pts @ ts.u, ts.u)
        r = perp.mean(axis=0)
        if np.linalg.norm(r) < 1e-6:
            return 0.0, False
        r /= np.linalg.norm(r)
        rim, teeth = split_teeth(ts, wm, leaves, r, np.cross(ts.u, r))
        if teeth:
            perp = np.vstack(rim)
            r = perp.mean(axis=0)
            if np.linalg.norm(r) < 1e-6:
                return 0.0, False
            r /= np.linalg.norm(r)
        t = np.cross(ts.u, r)
        his.append(float((perp @ r).max()))
        widths.append(float(np.ptp(perp @ t)))
    closed = all(w >= CLOSE * 2 * h * math.tan(math.pi / n) for w, h in zip(widths, his))
    return 2 * float(np.median(his)), closed


STEP_TOL = 0.01


def missing_turns(turns: list[float]) -> list[float]:
    """The turns (deg) a set stepping equally lacks to close, [] when it closes or its turns do not step equally.
    The step is the least gap between neighbouring turns (the wrap-around gap included) and must divide 360."""
    gaps = [(b - a) for a, b in zip(turns, turns[1:] + [turns[0] + 360.0])]
    step = min(gaps)
    if step <= STEP_TOL or abs(360.0 / step - round(360.0 / step)) * step > STEP_TOL:
        return []
    if any(abs(g / step - round(g / step)) * step > STEP_TOL for g in gaps):
        return []
    out = []
    for a, g in zip(turns, gaps):
        out += [round((a + step * i) % 360.0, 3) for i in range(1, round(g / step))]
    return out


def skewed_turns(turns: list[float], tol: float = STEP_TOL) -> list[float]:
    """The turns (deg) off the step of a set's distinct turns, read from the base turn that leaves fewest off. The
    step is the commonest gap between neighbouring turns (the wrap-around gap included; the least on a tie) and must
    divide 360, else the set is read as no grid and nothing is off; [] when every turn lies on it within `tol` deg."""
    gaps = [round(b - a, 3) for a, b in zip(turns, turns[1:] + [turns[0] + 360.0])]
    step = min(set(gaps), key=lambda g: (-gaps.count(g), g))
    if step <= tol or abs(360.0 / step - round(360.0 / step)) * step > tol:
        return []
    best = []
    for base in turns:
        off = [t for t in turns if abs((t - base) / step - round((t - base) / step)) * step > tol]
        if base is turns[0] or len(off) < len(best):
            best = off
    return best


def slab_turns(ts, siblings) -> set[float]:
    """The quarter turns of the unturned `siblings` outside the set that fit it in cross-section: a mitred ring's
    unturned plate is longer or shorter along the axis than the turned ones, so turned_sets leaves it out."""
    turned = [m for m in ts.members if m.is_rotated()]
    out = set()
    for c in siblings:
        if c.is_rotated() or c in ts.members or not np.allclose(c.origin, turned[0].origin):
            continue
        for t in turned:
            frm, to = np.array(c.frm, dtype=float), np.array(c.to, dtype=float)
            frm[ts.k], to[ts.k] = t.frm[ts.k], t.to[ts.k]
            q = quarter_turn(SimpleNamespace(frm=frm, to=to), [t], ts.k, t.origin)
            if q is not None:
                out.add(q)
    return out


def _spans(ts, m, wm: dict) -> tuple[np.ndarray, np.ndarray]:
    """The member's solid leaves' corners read along its own two axes off the set's axis, from the axis."""
    pm = wm[m.path][:3, :3]
    a, b = [pm[:, i] / np.linalg.norm(pm[:, i]) for i in range(3) if i != ts.k]
    pts = np.vstack([geom.corners(wm[e.path], e.size) for e in ts.leaves(m)]) - ts.o
    return pts @ a, pts @ b


def is_centred(ts, m, wm: dict) -> bool:
    """Whether the member's solid leaves stand centred on the set's axis along both its own axes off it: a bar across
    the axis, which covers its turn and the turn 180 deg on."""
    ra, rb = _spans(ts, m, wm)
    return max(abs(ra.min() + ra.max()), abs(rb.min() + rb.max())) <= SAME_SIDE


def is_square(ts, m, wm: dict) -> bool:
    """Whether the member's solid leaves fill a square about the set's axis, centred on it: the member covers its
    turn and the turns 90, 180 and 270 deg on."""
    ra, rb = _spans(ts, m, wm)
    return is_centred(ts, m, wm) and abs(np.ptp(ra) - np.ptp(rb)) <= SAME_SIDE


def covered_turns(ts, wm: dict) -> set[float]:
    """The set's turns with the turn 180 deg on of each centred member (is_centred) and the quarter turns on of each
    square one (is_square)."""
    out = set(ts.turns)
    for m in ts.members:
        if ts.leaves(m) and is_centred(ts, m, wm):
            out |= {turn_mod(ts.turn(m) + q) for q in ((90.0, 180.0, 270.0) if is_square(ts, m, wm) else (180.0,))}
    return out


def solid_measure(ts, wm: dict):
    """(facets, across, closed, turns) of a turned set whose every member is centred on its axis (is_centred), None
    for any other: the facets are the covered turns (covered_turns), the across twice the median of the members'
    half-lengths, and it closes when every member is at least CLOSE of the polygon's side wide."""
    if not all(ts.leaves(m) and is_centred(ts, m, wm) for m in ts.members):
        return None
    turns = sorted(covered_turns(ts, wm))
    long, short = [], []
    for m in ts.members:
        sides = sorted(float(np.ptp(r)) for r in _spans(ts, m, wm))
        short.append(sides[0])
        long.append(sides[1])
    across = float(np.median(long))
    closed = all(w >= CLOSE * across * math.tan(math.pi / len(turns)) for w in short)
    return len(turns), across, closed, turns


def open_sets(sh: Shape):
    """(path, member paths, member count, missing turns) of every turned set that does not close."""
    wm = geom.world_matrices(sh)
    out = []
    for ts in turned_sets(sh, wm, LEAST):
        siblings = ts.parent.children if ts.parent is not None else sh.elements
        gone = missing_turns(sorted(covered_turns(ts, wm) | slab_turns(ts, siblings)))
        if gone:
            path = ts.parent.path if ts.parent is not None else ts.members[0].path
            out.append((path, {m.path for m in ts.members} | {e.path for e in ts.leaves()}, len(ts.members), gone))
    return out


def octagons(sh: Shape):
    """(element, across) of each octagonal bar."""
    for el in sh.walk():
        if not solid(el):
            continue
        for ax in sorted({turned(k)[0] for k in el.children if turned(k) and turned(k)[0] is not None}):
            chs = [k for k in el.children if turned(k) and turned(k)[0] == ax
                   and min(abs(abs(turned(k)[1]) - d) for d in (45.0, 135.0)) < 1e-6]
            if len(chs) >= 4 and not is_eye(el, chs, ax):
                a, b = [i for i in range(3) if i != ax]
                yield el, float(max(el.size[a], el.size[b]))


def parts(sh: Shape):
    """(path, solid element paths, facets, across, skewed turns) of every turned part."""
    wm = geom.world_matrices(sh)
    out = []
    for ts in turned_sets(sh, wm, LEAST):
        path = ts.parent.path if ts.parent is not None else ts.members[0].path
        solid_gon = solid_measure(ts, wm)
        if solid_gon is not None:
            n, across, closed, turns = solid_gon
            if closed:
                out.append((path, {e.path for e in ts.leaves()}, n, across, skewed_turns(turns)))
            continue
        across, closed = ring_measure(ts, wm)
        if closed:
            out.append((path, {e.path for e in ts.leaves()}, len(ts.turns), across,
                        skewed_turns(sorted(set(ts.turns)))))
    for el, across in octagons(sh):
        out.append((el.path, {el.path} | {k.path for k in el.children}, 8, across, []))
    return out


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape check facetcheck", description=__doc__.split("\n")[0])
    ap.add_argument("shape")
    ap.add_argument("--except", dest="leave", action="append", default=[],
                    help="refs of parts drawn polygonal on purpose (printed, not held)")
    ap.add_argument("--arcs", nargs="+", default=[], metavar="GLOB",
                    help="turned sets drawn open on purpose (printed, not held): refs as --except, or globs of the set's path")
    a = ap.parse_args(argv)
    try:
        sh = Shape.load(a.shape)
    except (OSError, ValueError) as e:
        print(e)
        return 2
    left = {e.path for e in pick(sh, a.leave)} if a.leave else set()
    found = parts(sh)
    width = max((len(p[0]) for p in found), default=0)
    faults = 0
    for path, paths, n, across, skew in found:
        bad = across >= ACROSS - 1e-3 and n < FACETS
        held = not (paths & left)
        faults += (bad or bool(skew)) and held
        why = ([f"under {FACETS} facets at {ACROSS:g} or more across"] if bad else []) + (
            ["turns off their step: " + ", ".join(f"{t:g}" for t in skew) + " deg"] if skew else [])
        print(f"{path:{width}s}  {n:2d} facets, {across:.2f} across"
              + ("" if not why else "  FAULT: " + "; ".join(why) if held else "  left out (--except)"))
    print(f"{len(found)} turned parts; {faults} at fault")
    arcs = {e.path for e in pick(sh, a.arcs)} if a.arcs else set()
    gaps = 0
    for path, paths, count, gone in open_sets(sh):
        held = not (paths & arcs or any(fnmatch.fnmatchcase(path, g) for g in a.arcs))
        gaps += held
        turns = ", ".join(f"{t:g}" for t in gone)
        print(f"OPEN {path}  {count} plates, {len(gone)} turns missing: {turns} deg" + ("" if held else "  open on purpose (--arcs)"))
    print(f"{gaps} open sets")
    return 1 if faults or gaps else 0
