"""How each bearing closes on the shaft or journal that turns in it, over the poses a clip carries it through.

Bearings come from the "bearings" list of a per-machine checks file, each an object:

    name     label printed for it
    turning  refs of the parts that turn in it (their solid leaves are the shaft)
    axis     "x", "y" or "z": the shaft's axis in world space
    point    a point on the axis: [x, y, z]; {"origin": PATH}, that element's rotation origin as posed;
             {"centre": PATH}, that element's box centre as posed
    housing  refs of the housing; bush refs of its bush, when it has one; held refs of further stationary
             parts the shaft may lean on (all optional but housing)
    seat     refs of the housing leaves the bush's ends are measured against (default the housing)
    through  true: a slice the shaft does not reach is a full gap rather than skipped

A ref is "PATH" (its subtree), "PATH=" (that element alone), "*NAME" (every element so named, with its subtree),
"*NAME/" (only what lies below them), "PATH#N" (its first N children) or "-REF" (left out); turning leaves never
count as housing. A leading "Root/" is ignored on either side.

At each pose the housing's span along the axis is cut at three slices, 0.3 in from each end and midway. In a
slice the shaft's swept radius is the farthest corner, from the axis, of a turning leaf that spans it; on 120
bearings round the axis the reach is the first radius (0.02 steps from the axis) that lies in no leaf of the
housing, its bush, the held parts or the shaft. A reach short of the swept radius is a gap: open space round the
shaft that shows at that pose. A bearing no turning leaf spans at any slice of any pose holds nothing: a fault. The
cover is the least reach less the swept radius. Where the bearing has a bush, its ends stand in from the seat's by 0
(flush) to 0.25, never proud of the seat leaf that ends nearest.
"""
from __future__ import annotations

import argparse

import numpy as np

from .. import geom, poses
from ..shape import Shape
from .common import add_run_args, inside_any, load_spec, matches, pick, solid

TH = np.radians(np.arange(0, 360, 3.0))
BUSH_IN = 0.25


def _axis_point(p, sh, wm):
    if isinstance(p, dict) and "centre" in p:
        e = next(x for x in sh.walk() if matches(x.path, p["centre"] + "="))
        return (wm[e.path] @ np.r_[e.size / 2, 1.0])[:3]
    if isinstance(p, dict) and "origin" in p:
        e = next(x for x in sh.walk() if matches(x.path, p["origin"] + "="))
        pm = wm[e.parent.path] if e.parent is not None else np.eye(4)
        return (pm @ np.r_[e.origin, 1.0])[:3]
    return np.array(p, float)


def _extent(els, wm, ax):
    """Per leaf, its (low, high) along the axis."""
    return np.array([[c[:, ax].min(), c[:, ax].max()] for c in (geom.corners(wm[e.path], e.size) for e in els)])


def fit(sh: Shape, bearing: dict, labelled: list, rmax: float = 6.0, through: bool = False) -> dict:
    """Measures one bearing over (label, world matrices) poses. Returns span (at the first pose), swept, cover,
    slice, label, gaps and insets ((least, most) at the low end, the same at the high end, or None)."""
    ax = "xyz".index(bearing["axis"]) if isinstance(bearing["axis"], str) else int(bearing["axis"])
    a, b = [i for i in range(3) if i != ax]
    turning = bearing["turning"]
    shaft = pick(sh, turning)
    housing = pick(sh, bearing["housing"], turning)
    bush = pick(sh, bearing.get("bush", []), turning)
    held = housing + bush + pick(sh, bearing.get("held", []), turning)
    seat = pick(sh, bearing["seat"], turning) if "seat" in bearing else housing
    through = bearing.get("through", through)
    rr = np.arange(0.0, rmax, 0.02)
    worst = (np.inf, None, None, None)
    gaps, insets, span = 0, [], None
    for label, wm in labelled:
        p0 = _axis_point(bearing["point"], sh, wm)
        he = _extent(housing, wm, ax)
        lo, hi = he[:, 0].min(), he[:, 1].max()
        if span is None:
            span = (lo, hi)
        if bush:
            be, se = _extent(bush, wm, ax), _extent(seat, wm, ax)
            insets.append((be[:, 0].min() - se[:, 0].max(), be[:, 0].min() - se[:, 0].min(),
                           se[:, 1].min() - be[:, 1].max(), se[:, 1].max() - be[:, 1].max()))
        shaft_c = [geom.corners(wm[e.path], e.size) for e in shaft]
        for s in (lo + 0.3, (lo + hi) / 2, hi - 0.3):
            r = max((np.hypot(c[:, a] - p0[a], c[:, b] - p0[b]).max() for c in shaft_c
                     if c[:, ax].min() <= s <= c[:, ax].max()), default=0.0)
            if r == 0.0:
                if through:
                    gaps += len(TH)
                    if worst[0] > -np.inf:
                        worst = (-np.inf, s, 0.0, label + " (no shaft)")
                continue
            near = [e for e in held + shaft
                    if (lambda c: c[:, ax].min() - 1e-3 <= s <= c[:, ax].max() + 1e-3)(geom.corners(wm[e.path], e.size))]
            g = np.zeros((len(rr), len(TH), 3))
            g[..., ax] = s
            g[..., a] = p0[a] + rr[:, None] * np.cos(TH)
            g[..., b] = p0[b] + rr[:, None] * np.sin(TH)
            hit = inside_any(g.reshape(-1, 3), near, wm).reshape(len(rr), len(TH))
            reach = np.where(hit.all(0), rr[-1], rr[np.argmin(hit, 0)])
            gaps += int((reach < r - 1e-6).sum())
            c = reach.min() - r
            if c < worst[0]:
                worst = (c, s, r, label)
    c, s, r, label = worst
    ins = None
    if insets:
        i = np.array(insets)
        ins = ((i[:, 0].min(), i[:, 1].max()), (i[:, 2].min(), i[:, 3].max()))
    return {"span": span, "swept": r, "cover": c, "slice": s, "label": label, "gaps": gaps, "insets": ins}


def labelled_poses(sh: Shape, runs: list[str], step: float, to_last: bool) -> list:
    out = []
    for spec in runs:
        for label, p in poses.run(sh, spec, step, to_last):
            out.append((label, geom.world_matrices(sh, p)))
    return out


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape check bearingfit", description=__doc__.split("\n")[0])
    ap.add_argument("shape")
    ap.add_argument("--spec", required=True, help="checks JSON with a \"bearings\" list")
    add_run_args(ap, 0.5)
    ap.add_argument("--cover", type=float, default=0.0, help="least cover allowed, voxels (default 0: no gap)")
    ap.add_argument("--rmax", type=float, default=6.0, help="farthest radius walked, voxels (default 6)")
    ap.add_argument("--through", action="store_true", help="every bearing: a slice without shaft is a gap")
    a = ap.parse_args(argv)
    sh = Shape.load(a.shape)
    bearings = load_spec(a.spec, "bearings") or []
    runs = a.run or ["rest"] + poses.all_clips(sh)
    if runs[0] != "rest":
        runs = ["rest"] + runs
    labelled = labelled_poses(sh, runs, a.step, a.to_last)
    print(f"{len(labelled)} poses: {', '.join(runs)} every {a.step:g} frames")
    width = max((len(b["name"]) for b in bearings), default=0)
    failed = False
    for b in bearings:
        m = fit(sh, b, labelled, a.rmax, a.through)
        if m["swept"] is None:
            print(f"{b['name']:{width}s}  span {m['span'][0]:6.2f}..{m['span'][1]:6.2f}  no turning part in any slice"
                  "  FAULT")
            failed = True
            continue
        line = (f"{b['name']:{width}s}  span {m['span'][0]:6.2f}..{m['span'][1]:6.2f}  swept {m['swept']:5.3f}  "
                f"least cover {m['cover']:5.2f} at {m['slice']:6.2f} {m['label']}  gaps {m['gaps']}")
        bad = m["gaps"] > 0 or (a.cover > 0 and m["cover"] < a.cover - 1e-6)
        if m["insets"]:
            (l0, l1), (h0, h1) = m["insets"]
            line += f"  bush ends in {l0:.2f}..{l1:.2f} and {h0:.2f}..{h1:.2f}"
            bad |= min(l0, h0) < -1e-6 or max(l1, h1) > BUSH_IN + 1e-6
        print(line + ("  FAULT" if bad else ""))
        failed |= bad
    print(f"{len(bearings)} bearings; {'faults' if failed else 'no fault'}")
    return 1 if failed else 0
