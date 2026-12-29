"""Where a shape's drawn parts leave the declared footprint, at rest and over every clip.

The declared volume is the principal cell plus the cells of a golden blocktype's fillerOffsets (--golden, or --attr to
read its attributesByType entry; a cell with collisionBox or collisionBoxes counts only those boxes; a golden that names a
layout file gives the cells of that file), or of --cells, or
of a checks file's "footprint" object ({"cells": [CELL, ...], "extra": [CELL, ...]}), plus every --extra cell, less every --drop cell. A CELL is "x,y,z" or
"x,y,z:x1,y1,z1,x2,y2,z2" (the box in block fractions) on the command line, [x, y, z] or [x, y, z, [x1, y1, z1,
x2, y2, z2]] in the file. Samples the surface of every drawn element (faces and a size; 0.5 grid) at every pose
of each run (default rest and every integer frame of every clip) and reports, per cell a sample lands in (a sample
on a cell boundary counts in the cell on its element's side) and per part group (the path cut to --depth
segments), the largest distance from a sample to the nearest declared box (its largest per-axis gap, in voxels),
with the pose and element where it is largest, then the worst reach. A checks file's "reach" lists [{element,
cell, max, reason}] reaches accepted past the limit: the reach into that cell of the named element and of every
element under it passes up to `max` voxels, printed with its reason and left out of its group's line and the worst
reach; past `max` it fails. Where entries for one cell nest, the one nearest the element holds. An entry no element
reaches that cell past the limit under is printed unused, and one naming an element the shape
lacks exits 2. Exits 1 on any other reach past --limit (default 4, MegablockFrames.Misfit's allowance, held here
over every clip).
"""
from __future__ import annotations

import argparse

import numpy as np

from .. import geom, poses
from ..shape import Shape
from .common import LayoutFileError, add_run_args, bare, filler_offsets, load_spec, surface_points, to_world, under

FULL = (0.0, 0.0, 0.0, 1.0, 1.0, 1.0)


def parse_cell(text: str):
    c, _, box = text.partition(":")
    return tuple(int(v) for v in c.split(",")), tuple(float(v) for v in box.split(",")) if box else FULL


def file_cell(item):
    return tuple(int(v) for v in item[:3]), tuple(float(v) for v in item[3]) if len(item) > 3 else FULL


def golden_cells(path, attr: str | None = None) -> dict:
    """Cell -> box fractions list of a golden's fillerOffsets (`attributesByType[attr]` when `attr` is given). An
    entry's `collisionBoxes` are all its boxes, else its `collisionBox` is the one, else the whole cell."""
    out = {}
    for o in filler_offsets(path, attr):
        boxes = o.get("collisionBoxes") or ([o["collisionBox"]] if o.get("collisionBox") else [])
        out[(o["x"], o["y"], o["z"])] = [tuple(b[k] for k in ("x1", "y1", "z1", "x2", "y2", "z2")) for b in boxes] or [FULL]
    return out


def boxes_of(cells) -> list:
    """World boxes (lo, hi) of (cell, box fractions) pairs."""
    out = []
    for c, b in cells:
        base = np.array(c, float) * 16
        out.append((base + np.array(b[:3]) * 16, base + np.array(b[3:]) * 16))
    return out


def gap(p: np.ndarray, boxes: list) -> np.ndarray:
    """Per point, its largest per-axis distance to the nearest box."""
    g = np.full(len(p), np.inf)
    for lo, hi in boxes:
        g = np.minimum(g, np.maximum(np.maximum(lo - p, p - hi), 0).max(axis=1))
    return g


def sweep(sh: Shape, boxes: list, runs: list, grid: float = 0.5, step: float = 1.0, to_last: bool = False) -> dict:
    """(cell, element path) -> (reach, pose label) of the element's farthest sample past the boxes in that cell."""
    els = sh.leaves()
    sp = {e.path: surface_points(e.size, grid) for e in els}
    out: dict = {}
    for spec in runs:
        for label, p in poses.run(sh, spec, step, to_last):
            wm = geom.world_matrices(sh, p)
            for e in els:
                pts = to_world(wm[e.path], sp[e.path])
                g = gap(pts, boxes)
                sel = g >= 0.05
                if not sel.any():
                    continue
                q = pts[sel]
                mid = (wm[e.path] @ np.r_[e.size / 2, 1.0])[:3]
                cells = np.floor((q + 1e-6 * np.sign(mid - q)) / 16).astype(int)
                for c in {tuple(int(v) for v in x) for x in cells}:
                    d = float(g[sel][np.all(cells == np.array(c), axis=1)].max())
                    key = (c, e.path)
                    if key not in out or d > out[key][0]:
                        out[key] = (d, label)
    return out


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape check footsweep", description=__doc__.split("\n")[0])
    ap.add_argument("shape")
    ap.add_argument("--golden", help="blocktype golden whose fillerOffsets declare the cells")
    ap.add_argument("--attr", help="read the golden's attributesByType[ATTR] instead of its attributes")
    ap.add_argument("--cells", help="CELL;CELL;... declared instead of a golden's")
    ap.add_argument("--spec", help="checks JSON with a \"footprint\" object and a \"reach\" list")
    ap.add_argument("--extra", action="append", default=[], help="a CELL declared besides (repeatable)")
    ap.add_argument("--drop", action="append", default=[], help="x,y,z: a cell left out (repeatable)")
    add_run_args(ap, 1.0)
    ap.add_argument("--grid", type=float, default=0.5, help="surface grid step, voxels (default 0.5)")
    ap.add_argument("--depth", type=int, default=2, help="path segments naming a part group (default 2)")
    ap.add_argument("--limit", type=float, default=4.0, help="farthest reach allowed, voxels (default 4)")
    a = ap.parse_args(argv)
    sh = Shape.load(a.shape)
    reach = (load_spec(a.spec, "reach") or []) if a.spec else []
    paths = {bare(e.path) for e in sh.walk()}
    missing = [r for r in reach if bare(r["element"]) not in paths]
    for r in missing:
        print(f"reach: no element {r['element']}")
    if missing:
        return 2
    cells = {(0, 0, 0): [FULL]}
    fp = load_spec(a.spec, "footprint") if a.spec else None
    if a.golden:
        try:
            cells.update(golden_cells(a.golden, a.attr))
        except LayoutFileError as ex:
            print(ex)
            return 2
    if a.cells:
        cells.update((c, [b]) for c, b in map(parse_cell, filter(None, a.cells.split(";"))))
    if fp:
        cells.update((c, [b]) for c, b in map(file_cell, fp.get("cells", [])))
    extra = [parse_cell(c) for c in a.extra] + [file_cell(c) for c in (fp or {}).get("extra", [])]
    for d in a.drop:
        cells.pop(tuple(int(v) for v in d.split(",")), None)
    boxes = boxes_of([(c, b) for c, bs in cells.items() for b in bs] + extra)
    runs = a.run or ["rest"] + poses.all_clips(sh)
    allow = {(bare(r["element"]), tuple(int(v) for v in r["cell"])): r for r in reach}
    groups: dict = {}
    allowed, over, used = [], [], set()
    for (c, path), (d, label) in sweep(sh, boxes, runs, a.grid, a.step, a.to_last).items():
        hits = [k for k in allow if k[1] == c and under(path, k[0])]
        k = max(hits, key=lambda k: len(k[0])) if hits else None
        r = allow[k] if k else None
        if r is not None and d > a.limit + 1e-6:
            used.add(k)
            (allowed if d <= r["max"] + 1e-6 else over).append((c, path, d, label, r))
            continue
        key = (c, "/".join(path.split("/")[:a.depth]))
        if key not in groups or d > groups[key][0]:
            groups[key] = (d, label, path)
    worst = 0.0
    for (c, g), (d, label, path) in sorted(groups.items(), key=lambda kv: -kv[1][0]):
        print(f"cell {str(c):12s} {g:34s} reach {d:5.2f} ({label}) {path}")
        worst = max(worst, d)
    for c, path, d, label, r in allowed:
        print(f"cell {str(c):12s} reach {d:5.2f} ({label}) {path}  allowed to {r['max']:g}: {r['reason']}")
    for c, path, d, label, r in over:
        print(f"cell {str(c):12s} reach {d:5.2f} ({label}) {path}  past its allowed {r['max']:g}")
    for key, r in allow.items():
        if key not in used:
            print(f"reach: {r['element']} {list(key[1])} unused, the reach passes as drawn")
    print(f"worst reach {worst:.2f} past the footprint; limit {a.limit:g}")
    return 1 if worst > a.limit + 1e-6 or over else 0
