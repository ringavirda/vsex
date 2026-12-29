"""Whether each spoke reaches its rim and each brace ends on the member it meets, at rest.

A bar is a solid element read along its longest side; its two ends are the faces across that side. Two kinds are
judged:

- A spoke: an element whose name holds "spoke" (any case): it runs from a hub to a rim, and both its ends must meet.
- A brace: a bar turned off the axes, a diagonal: its longest side at least ELONG times its next, that side more than
  OFF_AXIS degrees off every axis of its top-level element (of the world, for a top-level element), so a support
  turned whole for a bend is read in its own frame and a chamfer turned about its bar's length is no brace. Members
  of a turned set (common.turned_sets: spokes, teeth) with 3 or more distinct turns of their own, a family of ring
  plates and a plate ring are no braces, nor is an element --except names (refs as `pick` reads them).
  An unturned plate counts toward a ring only when it is of the turned plates' name family and section; any other box
  beside a brace does not, so a brace stays a bar beside a bolt or beside one other turned brace.

Each end is sampled on a grid STEP apart, EDGE in from the face's edges, and each sample is cast outward along the
bar: its gap is how far it runs before entering any solid element that is not the bar or under it (0 for a sample
already inside one), up to the bar's length. The end's gap is its samples' largest: a square end meeting a face at a
slant or a rim drawn out past the spoke leave samples short. Samples that meet nothing within the bar's length (an
end that overhangs its member's edge, or stops in air) are counted apart. An end with a gap over GAP, or with a
sample meeting nothing that lies more than GAP outside the element most samples meet, is a fault, printed with the element most of its samples meet, the largest gap of the samples that
meet, in voxels, and the count that meet nothing with the farthest of them from that element's box.

Prints one line per judged end, then the count. Exits 1 on a fault, 2 on a shape that cannot be read. --expect N
exits 1 when fewer than N bars are read, printing the count found.
"""
from __future__ import annotations

import argparse
import math
import re
from collections import Counter

import numpy as np

from .. import geom
from ..shape import Shape
from .common import SAME_BOX, pick, solid, subtree, turn_mod, turned_sets
from .ringcheck import plate_rings

ELONG = 2.0
OFF_AXIS = 1.0
STEP = 0.1
EDGE = 0.01
GAP = 0.05
GROW = 1e-4


def long_axis(el) -> int:
    return int(np.argmax(el.size))


def direction(wm: dict, el) -> np.ndarray:
    v = wm[el.path][:3, :3] @ np.eye(3)[long_axis(el)]
    return v / np.linalg.norm(v)


def family(el) -> str:
    return re.sub(r"[\d_]+$", "", el.name)


def ring_families(sh: Shape) -> set[str]:
    """Paths of the solid elements under each family of sibling bar-shaped plates (longest side ELONG times the
    next) read as one ring: names alike less trailing digits and underscores, one section (sorted size, within SAME_BOX), turned about one axis of their parent through
    one origin across it (an offset along it is allowed, as `plate_rings` allows), and 3 or more distinct turns among
    them, an unturned plate counting as turn 0. The editor's default name `Cube` is no family."""
    out = set()
    for kids in [sh.elements] + [e.children for e in sh.walk()]:
        fams: dict = {}
        for c in kids:
            if np.all(c.size > 1e-6) and np.sort(c.size)[2] >= ELONG * np.sort(c.size)[1]:
                fams.setdefault(family(c), []).append(c)
        for name, plates in fams.items():
            for k in range(3 if name != "Cube" else 0):
                turned = [c for c in plates if np.flatnonzero(np.abs(c.rot) > 1e-9).tolist() == [k]]
                if not turned:
                    continue
                cross = [i for i in range(3) if i != k]
                near = [c for c in turned if np.all(np.abs(c.origin[cross] - turned[0].origin[cross]) <= 1e-3)]
                ring = [c for c in plates if (not c.is_rotated() or c in near)
                        and np.allclose(np.sort(c.size), np.sort(turned[0].size), atol=SAME_BOX)]
                if len({turn_mod(c.rot[k]) for c in ring}) >= 3:
                    out |= {e.path for c in ring for e in subtree(c) if solid(e)}
    return out


def turned_members(sh: Shape, wm: dict) -> set[str]:
    """Paths of the solid elements in a turned set that is no brace: one with 3 or more distinct turns among its
    turned members themselves, as a spoke wheel or a tooth set has, a family of ring plates (`ring_families`), or
    the plates of a plate ring (`ringcheck.plate_rings`). An unturned sibling joined at a quarter turn does not count
    toward a set's turns."""
    out = ring_families(sh)
    for ts in turned_sets(sh, wm, 3):
        if len({turn_mod(c.rot[ts.k]) for c in ts.members if c.is_rotated()}) >= 3:
            out |= {e.path for e in ts.leaves()}
    for _, _, plates, _ in plate_rings(sh):
        out |= {e.path for k in plates for e in subtree(k) if solid(e)}
    return out


def bars(sh: Shape, wm: dict, leave_out=()):
    """(element, kind) of each spoke and brace."""
    ring = turned_members(sh, wm)
    out = []
    for el in sh.walk():
        if not solid(el) or el.path in leave_out:
            continue
        if "spoke" in el.name.lower():
            out.append((el, "spoke"))
            continue
        s = np.sort(el.size)
        if s[2] < ELONG * s[1] or el.path in ring:
            continue
        top = el
        while top.parent is not None:
            top = top.parent
        d = direction(wm, el) if top is el else wm[top.path][:3, :3].T @ direction(wm, el)
        if np.abs(d).max() / np.linalg.norm(d) >= math.cos(math.radians(OFF_AXIS)):
            continue
        out.append((el, "brace"))
    return out


def end_samples(el, wm: dict, which: int):
    """(world points, outward unit) on one end face of a bar."""
    k = long_axis(el)
    a, b = [i for i in range(3) if i != k]
    axes = []
    for i in (a, b):
        span = max(el.size[i] - 2 * EDGE, 0.0)
        axes.append(np.linspace(EDGE, EDGE + span, max(2, int(math.ceil(span / STEP)) + 1)))
    ga, gb = np.meshgrid(*axes, indexing="ij")
    loc = np.zeros((ga.size, 3))
    loc[:, a], loc[:, b], loc[:, k] = ga.ravel(), gb.ravel(), el.size[k] * which
    m = wm[el.path]
    out = m[:3, :3] @ (np.eye(3)[k] * (1.0 if which else -1.0))
    return (m @ np.c_[loc, np.ones(len(loc))].T).T[:, :3], out / np.linalg.norm(out)


class Targets:
    """Ray casts against the solid elements of a shape at rest."""

    def __init__(self, sh: Shape, wm: dict):
        self.els = [e for e in sh.walk() if solid(e)]
        ms = np.array([wm[e.path] for e in self.els])
        self.inv = np.linalg.inv(ms)
        self.sizes = np.array([e.size for e in self.els])
        cw = np.array([geom.corners(m, s) for m, s in zip(ms, self.sizes)])
        self.lo, self.hi = cw.min(axis=1), cw.max(axis=1)

    def outside(self, pts: np.ndarray, i: int) -> float:
        """The farthest of the world points from element i's box, in voxels."""
        o = (self.inv[i] @ np.c_[pts, np.ones(len(pts))].T)[:3].T
        return float(np.linalg.norm(np.maximum(np.maximum(-o, o - self.sizes[i]), 0.0), axis=1).max())

    def cast(self, pts: np.ndarray, d: np.ndarray, reach: float, without: set):
        """Per point, the distance along `d` to the first element entered (inf past `reach`) and that element's
        index (-1 for none)."""
        best = np.full(len(pts), np.inf)
        who = np.full(len(pts), -1)
        far = pts + reach * d
        lo, hi = np.minimum(pts, far).min(0), np.maximum(pts, far).max(0)
        near = np.flatnonzero(np.all((self.lo <= hi + GROW) & (self.hi >= lo - GROW), axis=1))
        for i in near:
            if self.els[i].path in without:
                continue
            o = (self.inv[i] @ np.c_[pts, np.ones(len(pts))].T)[:3].T
            dl = self.inv[i][:3, :3] @ d
            tn = np.full(len(pts), -np.inf)
            tx = np.full(len(pts), np.inf)
            for ax in range(3):
                lo_, hi_ = -GROW, self.sizes[i][ax] + GROW
                if abs(dl[ax]) < 1e-12:
                    inside = (o[:, ax] >= lo_) & (o[:, ax] <= hi_)
                    tn = np.where(inside, tn, np.inf)
                    tx = np.where(inside, tx, -np.inf)
                    continue
                t1, t2 = (lo_ - o[:, ax]) / dl[ax], (hi_ - o[:, ax]) / dl[ax]
                tn = np.maximum(tn, np.minimum(t1, t2))
                tx = np.minimum(tx, np.maximum(t1, t2))
            first = np.maximum(tn, 0.0)
            hit = (tx >= first) & (first <= reach)
            better = hit & (first < best)
            best[better] = first[better]
            who[better] = i
        return best, who


def judge(sh: Shape, leave_out=()):
    """(element, kind, end 0 or 1, largest gap of the samples that meet in voxels (inf when none meet), samples
    meeting nothing, the farthest of those from the element most samples meet, that element's path or None) per bar
    end."""
    wm = geom.world_matrices(sh)
    tg = Targets(sh, wm)
    out = []
    for el, kind in bars(sh, wm, leave_out):
        own = {e.path for e in subtree(el)}
        for which in (0, 1):
            pts, d = end_samples(el, wm, which)
            gap, who = tg.cast(pts, d, float(el.size[long_axis(el)]), own)
            met = Counter(int(w) for w in who if w >= 0).most_common(1)
            hit = np.isfinite(gap)
            over = tg.outside(pts[~hit], met[0][0]) if met and not hit.all() else 0.0
            out.append((el, kind, which, float(gap[hit].max()) if hit.any() else math.inf, int((~hit).sum()),
                        over, tg.els[met[0][0]].path if met else None))
    return out


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape check barcheck", description=__doc__.split("\n")[0])
    ap.add_argument("shape")
    ap.add_argument("--except", dest="leave", action="append", default=[],
                    help="refs of elements that are no braces (a lever, a free end)")
    ap.add_argument("--expect", type=int, metavar="N",
                    help="exit 1 when fewer than N bars are read, printing the count found")
    a = ap.parse_args(argv)
    try:
        sh = Shape.load(a.shape)
    except (OSError, ValueError) as e:
        print(e)
        return 2
    left = {e.path for e in pick(sh, a.leave)} if a.leave else set()
    res = judge(sh, left)
    width = max((len(r[0].path) for r in res), default=0)
    faults = 0
    for el, kind, which, gap, miss, over, met in res:
        bad = gap > GAP or over > GAP
        faults += bad
        line = f"{kind:5s} {el.path:{width}s} {'lo hi'.split()[which]}  "
        if met is None:
            line += f"FAULT: meets nothing within {el.size[long_axis(el)]:.2f}"
        else:
            line += f"meets {met}, gap {gap:.2f}" + (f", {miss} samples meet nothing, {over:.2f} past its box" if miss else "")
            line += f"  FAULT: short by {gap:.2f}" if gap > GAP else f"  FAULT: overhangs by {over:.2f}" if over > GAP else ""
        print(line)
    print(f"{len(res) // 2} bars, {len(res)} ends; {faults} at fault")
    if a.expect is not None and len(res) // 2 < a.expect:
        print(f"expected {a.expect} bars read, found {len(res) // 2}")
        return 1
    return 1 if faults else 0
