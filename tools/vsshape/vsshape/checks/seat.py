"""Whether each housed end is let into its member, and with --find whether every spoke and brace ends on something,
at rest.

Declared ends come from the "seats" section of --spec (a per-machine checks JSON):

- house: [least, most], the depth in voxels of an end's shallowest corner past the member's face; most may be null
  (no upper bound). Default [0.2, null].
- ends: objects {name, piece: ref, member: ref, face: "+y", "-z", ..., axis: "x" | "y" | "z" (optional), house:
  [least, most] (optional)}: the piece's end housed in the member through the member's face on that side (+y its
  top). A ref is a path as `pick` reads it and names one element. An end's `house` overrides the spec's for that end.

A piece's end is the four corners of the end of its local `axis` (default its longest) that lies deeper past the face
plane. Per end: its shallowest corner's depth past the face plane lies in `house`, so the cut on the face shows the
piece's whole section and stops short of nothing; and every one of the four corners lies inside the member's box (TOL
to spare), so the end stands in the member and does not run out of its far side or flanks. The member's box, its face
and the corners are read in the member's own frame, so a member turned at rest is read as drawn, its faces turned with
it.

--find reads no spec. Its bars are barcheck's (`barcheck.bars`): spokes by name, and braces (twice their next side
or longer, more than 1 deg off their top-level element's axes, outside turned sets). Each of a bar's two ends along
its longest side is free when one of its four corners lies more than FLUSH from every other solid element's box (the
bar's own subtree left out): an end stopped short, butted square on a slanted face, or run out of its member into
air. barcheck casts each end's samples along the bar and accepts a gap up to its GAP; this reads the end's corners
against every box. --allow refs (as `pick` reads them) are bars whose free ends are drawn on purpose (a lever's
handle): printed, not held.

Prints one line per declared end with its shallowest and deepest corner and its faults, then with --find one line
per free end with its corners in air and the farthest of them from any element, then the counts. Exits 1 on a fault
or an undeclared free end, 2 on a shape or spec that cannot be read, a ref naming no element or several, or neither
--spec nor --find.
"""
from __future__ import annotations

import argparse

import numpy as np

from .. import geom
from ..shape import Shape
from . import barcheck
from .common import bare, load_spec, pick, solid, subtree

TOL = 1e-3
FLUSH = 0.02


def one(sh: Shape, ref: str):
    """The element `ref` names: the one whose path is ref when it names a subtree, else its only element."""
    els = pick(sh, [ref])
    exact = [e for e in els if bare(e.path) == bare(ref.rstrip("="))]
    if len(exact) == 1:
        return exact[0]
    if len(els) != 1:
        raise KeyError(f"{ref!r} names {len(els)} elements")
    return els[0]


def end_corners(m: np.ndarray, size, axis: int) -> list[np.ndarray]:
    """The world corners of an element's two ends along local `axis`: [the end at 0, the end at size]."""
    pts = geom.corners(m, size)
    return [pts[[i for i in range(8) if (i >> (2 - axis)) & 1 == bit]] for bit in (0, 1)]


def measure(sh: Shape, wm: dict, end: dict, least: float, most: float | None):
    """(shallowest, deepest, faults) of one declared end."""
    piece, member = one(sh, end["piece"]), one(sh, end["member"])
    lo, hi = np.zeros(3), np.asarray(member.size, dtype=float)
    axis = "xyz".index(end["face"][1])
    sign = 1.0 if end["face"][0] == "+" else -1.0
    plane = hi[axis] if sign > 0 else lo[axis]
    long = "xyz".index(end["axis"]) if "axis" in end else int(np.argmax(piece.size))
    ends = end_corners(np.linalg.inv(wm[member.path]) @ wm[piece.path], piece.size, long)
    depth = [sign * (plane - p[:, axis]) for p in ends]
    k = int(np.argmax([d.mean() for d in depth]))
    shallow, deep = float(depth[k].min()), float(depth[k].max())
    bad = []
    if shallow < least - TOL or (most is not None and shallow > most + TOL):
        bad.append(f"shallowest corner {shallow:.3f} past the face, not {least}..{'' if most is None else most}")
    if not np.all((ends[k] >= lo - TOL) & (ends[k] <= hi + TOL)):
        bad.append("a corner outside the member's box")
    return shallow, deep, bad


def find_free(sh: Shape, wm: dict) -> list:
    """(bar, "lo" or "hi", corners in air, farthest of them from any element) per end with a corner in air."""
    els = [e for e in sh.walk() if solid(e)]
    inv = np.linalg.inv(np.array([wm[e.path] for e in els]))
    sizes = np.array([e.size for e in els])
    out = []
    for bar, _ in barcheck.bars(sh, wm):
        own = {e.path for e in subtree(bar)}
        keep = np.array([e.path not in own for e in els])
        for tag, pts in zip(("lo", "hi"), end_corners(wm[bar.path], bar.size, int(np.argmax(bar.size)))):
            loc = np.einsum("nij,kj->nki", inv[keep], np.c_[pts, np.ones(4)])[..., :3]
            gap = np.linalg.norm(np.maximum(np.maximum(-loc, loc - sizes[keep][:, None, :]), 0.0), axis=2).min(0)
            air = gap > FLUSH
            if air.any():
                out.append((bar, tag, int(air.sum()), float(gap.max())))
    return out


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape check seat", description=__doc__.split("\n")[0])
    ap.add_argument("shape")
    ap.add_argument("--spec", help="checks JSON with a \"seats\" section")
    ap.add_argument("--find", action="store_true", help="list every turned bar's free ends")
    ap.add_argument("--allow", action="append", default=[], help="refs of bars whose free ends are drawn on purpose")
    a = ap.parse_args(argv)
    if not a.spec and not a.find:
        print("vsshape check seat: give --spec, --find or both")
        return 2
    try:
        sh = Shape.load(a.shape)
        spec = load_spec(a.spec, "seats") if a.spec else None
    except (OSError, ValueError) as e:
        print(e)
        return 2
    if a.spec and spec is None:
        print(f"{a.spec}: no \"seats\" section")
        return 2
    wm = geom.world_matrices(sh)
    faults = 0
    if spec is not None:
        for end in spec["ends"]:
            least, most = end.get("house", spec.get("house", [0.2, None]))
            try:
                shallow, deep, bad = measure(sh, wm, end, least, most)
            except KeyError as e:
                print(f"{end['name']}: {e.args[0]}")
                return 2
            faults += bool(bad)
            print(f"{end['name']}: shallowest {shallow:.3f}, deepest {deep:.3f} past {end['member']} {end['face']}"
                  + "".join(f"\n  FAULT {b}" for b in bad))
        print(f"{len(spec['ends'])} ends, {faults} at fault")
    if a.find:
        try:
            allowed = {e.path for e in pick(sh, a.allow)} if a.allow else set()
        except KeyError as e:
            print(e.args[0])
            return 2
        free = find_free(sh, wm)
        held = 0
        for bar, tag, n, far in free:
            ok = bar.path in allowed
            held += not ok
            print(f"{'free on purpose (--allow)' if ok else 'FREE'} {bar.path} {tag}: {n} of 4 corners in air, "
                  f"farthest {far:.2f} from any element")
        print(f"--find: {len(barcheck.bars(sh, wm))} bars, {len(free)} free ends, {held} held")
        faults += held
    return 1 if faults else 0
