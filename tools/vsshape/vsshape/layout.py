"""Filler layout of a finished shape: the cells it fills, measured in the machine's north frame, and their diff against
the shipped golden.

`vsshape layout measure SPEC [--out FILE] [--overlay FILE] [--check] [--exmods DIR]` writes the planned layout and prints the
frame line, the counts by band, the grid, the diff rows and the control rows; --overlay writes the copy with every
box drawn as 0.25-voxel edge bars (collision red, selection blue, open green, shut yellow) for `exmod render`; `diff SPEC [--plan FILE]` re-reads the written plan and the golden and
exits 1 on any row but `kept`; `stale SPEC [--plan FILE]` exits 1 when the copy's sha256 differs from the plan's.
Exit 2 is a bad spec (missing file, malformed JSON, an element ref the shape lacks, a clip it lacks). `measure` exits 1,
after writing the plan, when a colliding voxel (an element that is no control's and not under `noCollide`, at rest or in
any swept pose) lies in no collision box of its cell: an `uncovered` row names the cell and the elements. Every cell
holding colliding voxels and at least FLOOR voxels of drawing is declared and boxed, thin elements and small fragments
included; a smaller cell cannot be declared, so its voxels stay uncovered. A cell takes at most 4 boxes, a cell with a
door opening 8, and 16 where 8 leave colliding voxels uncovered. It exits 1 too on an `unselected` row, a collision
box of a declared cell that no selection box meets, neither one of the cell's nor one written past 0..16 in another,
naming the cell and the colliding elements in it; and on an `interactable` row: a
drawn element named like an instrument or work place (thermometer, gauge, anvil, die, deck, bed, cutter, tool ...) that no
control, door or instrument names and no ignoreControls entry excuses.

A SPEC is JSON. Paths `copy`, `golden`, `runtime`, `out` are relative to the tree root (--exmods, else the
environment variable VSSHAPE_EXMODS, else the nearest folder holding exmod.json, from the working directory up). An
absolute `copy` under the tree root is recorded in the plan as the relative path:

    machine   name, recorded in the plan
    page      label of the machine's design page, recorded in the plan
    copy      the shape measured (required)
    golden    blocktype golden whose fillerOffsets the plan is diffed against
    attr      read the golden's attributesByType[attr] instead of its attributes
    runtime   the shipped runtime shape the frame is checked on (default: the copy)
    out       where measure writes the plan; without it and without --out no plan is written
    frame     {"turn": 0|90|180|270, "anchor": [x, y, z], "evidence": TEXT}: the north frame is the copy's points
              turned by `turn` about the principal's centre (8, 8) the way ExOrientation.RotateXZ turns an offset
              (90: (x, z) -> (z, -x)), then shifted so the cell `anchor` is (0, 0, 0). Defaults 0 and [0, 0, 0].
    exclude   element refs left out of every measure (footsweep's grammar; default ["Items"])
    floor     lowest y of the principal's layer (default 0); cells below it are marked sunk
    sweep     pose runs unioned with rest (poses.run grammar; default every clip)
    reach     [{"element", "cell", "max", "reason"}]: an element's reach into a conflict cell accepted up to max
    ports     [{"cell": [x, y, z], "letter": GLYPH, ...attributes}]: the planned port cells; when present they
              replace the golden's port, host and attach cells. `portFace` is a face or a list of faces, and entries
              for one cell join their faces into a list
    host      [[x, y, z], ...]: cells another block owns (a sub-machine's drawing standing in this footprint); they
              are measured and boxed, glyph "h", and never declared, written to fillerOffsets or counted as added
    cellBox   true: each declared cell's selection boxes, overhang pieces included, are written as one box over their
              bounds, cut into pieces clear of the cell's control boxes; default false.
    overhang  [{"cells": [[x, y, z], ...], "into": [x, y, z]}]: cells a drawing hangs into past the face of the owning
              cell `into` (a door leaf and its fittings in front of a wall). Their collision voxels, measured in
              `into`'s frame so a box runs past 0..16 on that side, are fitted to boxes that join `into`'s collision
              and selection boxes; the cells are never declared, nor listed in the grid, the bands or the uncovered
              and overflow lines, and a control homed in one is homed in `into`. `cells` must not be a port, host,
              reserved, claim or feet cell nor `into`, and `into` must be a declared cell; a voxel more than 8 past
              its face is a bad spec (exit 2). One owner per entry; a control box in the cells is written in `into` past
              0..16
    reserved  [{"cell": [x, y, z], "glyph": GLYPH}]: cells declared with no collision box though nothing, or
              something walk-through, is drawn there
    claim     [[x, y, z], ...]: cells declared and boxed whatever the depth drawn into them (each must hold a drawn
              voxel and not be a host cell); `claimReason` says why. A cell holding colliding voxels is claimed
              without being listed, unless it is a host or reserved cell
    feet      [[x, y, z], ...]: cells claimed as `claim` is; `feetReason` says why
    proposed  [[x, y, z], ...]: the cells of the design page's latest Proposed grid, for the `page` diff row
    layout    a shipped layout file (layout.1.json), rewritten by measure: every cell it marks neither `pinned` nor
              `emptied` takes the measured boxes, but a box list holding a `pinned` box stands; a cell no longer
              measured is dropped and a new one added; each control takes its measured kind, stage, elements and track,
              keeping its stage where the measure gives none, as for every door. Stages take the file's names in
              order. With --check nothing is written and a difference or a failed measure exits 1
    noCollide element refs that never collide (rails, handrails, drawn pipe runs)
    controls  [{"id", "glyph", "kind", "elements", "runs", "verb", "open", "shut", "home", "collides", "stage", "exclusiveWith", "box", "fit", "reading", "cutAround", "track", "cutBy", "within"}]: the machine's controls, instruments, parts and doors,
              named here and never in the shape. `elements` are element refs; `kind` is "control" (default), "instrument"
              (a gauge, thermometer, glass or counter the player looks at for a HUD reading: boxed like a control, its
              elements collide unless `collides` is false, and its box is its own, never joined to another control's
              or instrument's; `verb` says what the HUD shows) or "door" (doors, lids, hatches, covers); `runs` the pose runs a control's box is the bounding box of (default
              rest and every clip keying one of its elements); `verb` what it does, and a control without one is
              decorative: listed for removal from the drawing, not boxed. A door gives `open` and `shut` as "rest"
              or "CLIP@F", and `within` the id of another door it is set in: its leaves stand only while that door is
              shut, and its `doors` records carry `within`. A control's or door's home cell is declared: the cell holding the largest share of its volume, or
              the cell its `home` key [x, y, z] names. A control or instrument claims a neighbour cell only where its box reaches more than
              REACH past the home cell's face with FLOOR volume, as a drawing's cell does; a lesser reach is overhang, its selection
              and control boxes written in the home cell past 0..16 on that side. A door claims a cell its shut leaf enters BOX_GRID or
              more on every axis. A selection, control or door box that crosses a face of its cell is also written, cut at
              the face, in each declared cell it crosses into, with the same id; the row keeps what lies inside its cell and
              what lies past a face with no declared cell beyond it, and a box left past 0..16 on two axes fails the plan. A control's elements never collide unless `collides` is true (a
              solid part the player works on, such as a roll set or a feed table): then they collide and keep their box.
              An instrument's collide unless `collides` is false. `track` true: the control's box moves with its clip; the
              plan keeps its box at rest and `keys` by clip (`track_keys`, voxels from cell (0, 0, 0)), a frame dropped where the interpolation of the
              kept neighbours is within TRACK_TOL on every face, and the box is not fitted with the static controls, parts
              or base (tracked controls among themselves follow the rules below; a tracked box cut in two fails). `cutBy`
              [ids]: the control's snapped box is cut at the facing plane of each named static control's or part's box, on the one
              axis and side losing least volume; the cells inside the named box are not lost parts of the cut control.
              Neither applies to a door, a oneCell block or a `fit` "elements" row, and `track` not to a row with a `box`.
              A "part" is a fixed piece the player looks at, outlined
              alone and routing no click: it needs no `verb`, its elements collide unless `collides` is false, `runs`
              defaults to rest only, and it claims no cell (its pieces in an undeclared cell are dropped and its home is
              not declared). Its box is cut around every control's box and every part placed before it, and it never
              cuts, re-snaps or hides a control; it is never reported unreached, nested or taken in. A plan with any part writes
              every declared cell's `selectionBoxes` as its control and part boxes only (`[]` for none), no base boxes.
              In any plan a declared cell with no collision box writes `collisionBoxes: []` and `selectionBoxes: []`.
              A cell writes at most MAX_BOXES selection boxes with no id, a cell holding a door's boxes as many as its
              collision boxes when that is more: past that its base boxes are joined, the pair adding least volume
              first, clear of its control boxes and door openings (a oneCell block's also clear of each other), and a
              box no pair can join is dropped.
              `box` [[x1, y1, z1], [x2, y2, z2]] (principal voxels, after turn and anchor; each x1 below x2, not a door) is the
              control's selection box in place of the bounds of its `elements` (which may then be empty); it is checked,
              cut around and snapped like any other.
              `stage` (default 0, not for doors) is the construction stage that builds the item, written to the plan row. `exclusiveWith` (control ids; naming one on either row is enough, the plan
              rows carry both) says two controls or instruments are never shown together: no cut, re-snap, nesting,
              take-in or hiding is measured between them, and their boxes may overlap. A part, a door, the row's own id
              or an id that is no row exits 2.
              `reading` (a part row's, default false): true keeps the hull cut at each cell, cut around controls, in place of the
              bounds of what the part draws in each cell; a part the player reads a HUD value off.
              `fit` ("hull", the default, or "elements") says how the row's selection boxes are made. "hull" is one box
              over all `elements`; a part's "hull" in a multi-cell plan is one box per cell, the bounds of the 0.5-voxel
              cubes its elements draw in that cell over its runs (the hull cut at each cell when they draw none).
              "elements" makes each `elements` ref its own fit group (a "-" ref is no group: it leaves its elements out
              of every group): a control's, instrument's or part's boxes are one per group, each the group's bounds over
              the runs snapped and cut as a lone box is, at most CONTROL_BOXES in all; a door's shut boxes are one per
              group over the shut pose and its open boxes one per group over the open pose, its opening the union of the
              groups'. All boxes answer the row's one id and never cut or hide one another, and the row claims, touches
              and is declared in the cells its boxes meet, not the hull's. Any other value, "elements" with `box` or
              with fewer than two group refs, and a ref naming no element exit 2.
              `cutAround` (control, instrument or door ids; a control, instrument, part or door row may carry it) carves this
              row's boxes around the named rows', after every row's boxes are made: a door's shut boxes around the named
              controls' and instruments' boxes and the named doors' shut boxes, its open boxes around the same controls'
              and the named doors' open boxes, its opening unchanged; a control's, instrument's or part's boxes around the
              named controls' and instruments' boxes and the named doors' shut and open boxes. The named rows are never cut
              by this row, and a piece of a control, instrument or part holding no drawn cell is dropped as in any cut. A
              non-list, a part, the row's own id or an id that is no row exits 2.
    ignoreControls  [{"element", "reason"}]: moving elements named like a control that are none, and drawn elements named like
              an instrument or work place (INTERACT_WORDS) that are none
    oneCell   true: the block is one cell (the principal). Nothing is declared beside or above it: its collision boxes
              and each control's selection boxes cover the drawing and the control sweeps wherever they reach, past 0..16
              on any side, unclipped, and never the full cube. A oneCell spec with golden, ports, claim, feet, host, reserved
              or a door control exits 2; a control's home is (0, 0, 0). Its collision takes every voxel any
              half-voxel cube of a thin element (two sizes at most THIN) draws, and the voxels the rest draws, in up to
              ONE_MAX_BOXES overlapping voxel-exact boxes, none holding more than 1 - ONE_FILL of air. A control's or
              instrument's selection box is its part over its runs snapped outward to ONE_GRID voxel (ONE_GRID_THIN
              where that makes it overlap a box whose part it does not touch); the base selection boxes, at most
              ONE_BASE_BOXES, cover the rest of the drawing clear of the controls' boxes and of each other, air allowed
              and within the drawing's bounds, the ones holding the fewest drawn voxels left out when more are needed
              (`oneCell.baseUncovered` counts those voxels); a block without controls has one, its drawing's bounds. No two
              selection boxes overlap, and each control's top face or at least one side face has under ONE_HIDDEN of its
              area hidden by other selection boxes in front of it; a failure exits 1 and is named in `oneCell.failures` of the plan

A control's or instrument's selection box in any plan is its part over its runs snapped outward to ONE_GRID voxel
(ONE_GRID_THIN where that makes it take in a drawn 0.25-voxel cell of another control), per cell it reaches. In a plan of
several cells, measured in structure voxels across cells, the boxes are fitted around the smaller controls: the controls
are placed smallest snapped box first (the spec's order among equals) and each box is cut by guillotine cuts around the
boxes of the controls already placed and around the drawn parts of the controls not yet placed (each element's bounds
snapped outward to the cutting control's grid), leaving out the control's own elements and those sharing a cell with it.
Only the pieces holding a 0.25-voxel cell the control draws are kept, at most CONTROL_BOXES (8), the ones holding the
most cells first (a part keeps at most CONTROL_BOXES in each cell); an element whose cells lie in no kept piece is named
as left uncovered and fails the plan. Elements overlapping by less than SEAM (0.25 voxel) on some axis meet at a seam and share no cell. A control whose top face and all
four side faces are each ONE_HIDDEN or more hidden by other selection boxes of any cell fails as unreachable; before that
failure its faces are tried, the least hidden first, until one is freed: the base selection boxes beyond the face are
cut back to its plane, then the boxes of larger controls (placed after it) beyond the face, where the cut loses none of
their drawn 0.25-voxel cells and leaves at most CONTROL_BOXES pieces; a smaller control's boxes are never cut
(`trimmed` in the plan).
Two controls whose boxes overlap while their drawn voxels (`own_cells`) share some are nested by design: the plan names the
pair and the elements on each side, and the pair goes to fallen as a question. A control whose box takes in another
control's drawn voxels without sharing any fails as "A's box takes in B's parts". Two controls drawn on the same parts are
written as one control that names the other's id in `alsoIds`; the plan keeps `alsoIds` and the one box serves every id,
the held item picking the verb. Base selection boxes are fitted clear of
every control box. Doors are not counted.
"""
from __future__ import annotations

import argparse
import datetime
import hashlib
import itertools
import json
import math
import os
import re
import subprocess
import sys
from pathlib import Path

import numpy as np

from . import geom, poses
from .checks.common import bare, filler_offsets, matches, pick, under
from .figure import compose, cube
from .shape import Shape

GRID = 0.5
CUBES = 32
FLOOR = 8.0
REACH = 4.0
BOX_GRID = 2
EPS = 1e-6
FORCE_KEYS = ("portFace", "portNetwork", "behaviors", "allowAttach")
HOST_KEYS = ("portFace", "behaviors", "allowAttach")
FILL = 0.6
THIN = 2
PAD = 2
MAX_BOXES = 4
OVERHANG_MAX = 8
MAX_BOXES_DOOR = 8
MAX_BOXES_DOOR_WIDE = 16
ONE_MAX_BOXES = 24
ONE_FILL = 0.7
ONE_BASE_BOXES = 6
ONE_CUBES = 1
ONE_GRID = 1
ONE_GRID_THIN = 0.25
ONE_HIDDEN = 0.5
CONTROL_BOXES = 8
TRACK_TOL = 0.25
SEAM = 0.25
FINE = 4
FINE_NEED = 4
NEAR = 2
FULL_SHARE = 0.9
UNCOVERED_NAMES = 6
BAR = 0.25
CONTROL_WORDS = re.compile("handwheel|wheel|lever|leaver|handle|crank|valve|cock|damper|throttle|door|lid|hatch|cover|pull",
                           re.I)
INTERACT_WORDS = re.compile("thermometer|gauge|barometer|manometer|glass|dial|counter|indicator|anvil|die|blade|deck|bed"
                            "|chuck|vice|table|cutter|tool", re.I)
OVERLAY_BASE_TEX = "game:block/cloth/basic/purple"
OVERLAY_TEX = {"boxcollision": "game:block/cloth/basic/red", "boxselection": "game:block/cloth/basic/blue",
               "boxopen": "game:block/cloth/basic/green", "boxshut": "game:block/cloth/basic/yellow"}
RULES = {"grid": GRID, "floor": FLOOR, "reach": REACH, "shallow": None, "boxGrid": BOX_GRID,
         "maxBoxes": MAX_BOXES, "maxBoxesDoor": MAX_BOXES_DOOR, "maxBoxesDoorWide": MAX_BOXES_DOOR_WIDE, "fill": FILL, "thin": THIN, "pad": PAD}
OFF = 1 << 12
SPAN = 1 << 13


class SpecError(Exception):
    pass


def encode(c: np.ndarray) -> np.ndarray:
    return ((c[:, 0] + OFF) * SPAN + (c[:, 1] + OFF)) * SPAN + (c[:, 2] + OFF)


def decode(k: np.ndarray) -> np.ndarray:
    return np.stack([k // (SPAN * SPAN) - OFF, (k // SPAN) % SPAN - OFF, k % SPAN - OFF], axis=1)


def north(p: np.ndarray, turn: int, anchor) -> np.ndarray:
    """Points (voxels) turned by `turn` about (8, 8) and shifted so cell `anchor` is the origin."""
    x, z = p[:, 0] - 8, p[:, 2] - 8
    rx, rz = {0: (x, z), 90: (z, -x), 180: (-x, -z), 270: (-z, x)}[turn]
    return np.c_[rx + 8 - 16 * anchor[0], p[:, 1] - 16 * anchor[1], rz + 8 - 16 * anchor[2]]


def local_grid(size: np.ndarray, step: float = GRID) -> np.ndarray:
    ax = [(np.arange(n) + 0.5) * s / n for s in size for n in [max(1, math.ceil(s / step - 1e-9))]]
    return np.stack(np.meshgrid(*ax, indexing="ij"), -1).reshape(-1, 3)


def drawn(sh: Shape, exclude, wanted=None) -> list:
    """The elements the game draws: positive size in every axis and an enabled face, with or without children."""
    return [e for e in sh.walk() if e.faces and np.all(e.size > 0)
            and not any(matches(e.path, x) for x in exclude) and (wanted is None or e.path in wanted)]


def cubes_of(sh: Shape, leaves, pose, grids: dict, turn: int, anchor) -> dict:
    """Leaf path -> its sorted unique 0.5-voxel cube codes, in the north frame, at `pose`."""
    wm = geom.world_matrices(sh, pose)
    out = {}
    for e in leaves:
        g = grids[e.path]
        p = (wm[e.path] @ np.c_[g, np.ones(len(g))].T).T[:, :3]
        out[e.path] = np.unique(encode(np.floor(north(p, turn, anchor) * 2).astype(int)))
    return out


def moves(e, names: set) -> bool:
    while e is not None:
        if e.name in names:
            return True
        e = e.parent
    return False


def sweep_cubes(sh: Shape, exclude, runs, turn: int, anchor) -> tuple[dict, dict]:
    """(rest, swept): leaf path -> cube codes at rest, and over rest and every pose of `runs`. Static leaves are
    sampled once; only the leaves a run's clips key (or lie under) are posed."""
    leaves = drawn(sh, exclude)
    grids = {e.path: local_grid(e.size) for e in leaves}
    rest = cubes_of(sh, leaves, None, grids, turn, anchor)
    names: set = set()
    for r in runs:
        names |= poses.moving(sh, r)
    mov = [e for e in leaves if moves(e, names)]
    acc = {e.path: [rest[e.path]] for e in mov}
    for r in runs:
        if r == "rest":
            continue
        for _, p in poses.run(sh, r):
            for path, c in cubes_of(sh, mov, p, grids, turn, anchor).items():
                acc[path].append(c)
    swept = dict(rest)
    for path, lst in acc.items():
        swept[path] = np.unique(np.concatenate(lst))
    return rest, swept


def union(by_leaf: dict) -> np.ndarray:
    return np.unique(np.concatenate(list(by_leaf.values()))) if by_leaf else np.zeros(0, np.int64)


def volumes(codes: np.ndarray) -> dict:
    """Cell -> cubic voxels of the union of `codes`."""
    if not len(codes):
        return {}
    cells, n = np.unique(decode(codes) // CUBES, axis=0, return_counts=True)
    return {tuple(int(v) for v in c): k / 8 for c, k in zip(cells, n)}


def cell_gap(v: np.ndarray, cell) -> np.ndarray:
    lo = np.array(cell, float) * 16
    return np.maximum(np.maximum(lo - v, v - lo - 16), 0).max(axis=1)


def yzx(c) -> tuple:
    return (c[1], c[2], c[0])


def classify(swept: dict, rest_vol: dict, forced: set, one: bool = False, entries: list = ()) -> tuple:
    """(info, declared cells, state): info maps every drawn or forced cell to its band, swept and rest volume and
    reach, by the bands and fixpoint of the design; state is what `accept_reach` reads. A voxel of an element an entry
    of `entries` names for its cell counts neither toward the solid test nor toward the reach the fixpoint
    judges, so such an element never declares its cell; the reported volume and reach keep every voxel. With `one`
    only the principal and `forced` are declared, and no other cell is conflict."""
    codes = union(swept)
    xyz = decode(codes)
    cube_cell = xyz // CUBES
    ucells, inv = (np.unique(cube_cell, axis=0, return_inverse=True) if len(codes)
                   else (np.zeros((0, 3), int), np.zeros(0, int)))
    inv = inv.reshape(-1)
    cells = [tuple(int(v) for v in c) for c in ucells]
    vol = np.bincount(inv, minlength=len(cells)) / 8
    v = xyz / 2 + 0.25
    local = v - cube_cell * 16
    named = np.zeros(len(codes), bool)
    for ent in entries:
        if tuple(ent["cell"]) in cells:
            owned = union({p: k for p, k in swept.items() if under(p, ent["element"])})
            named |= np.isin(codes, owned) & (inv == cells.index(tuple(ent["cell"])))
    deep = (np.minimum(local, 16 - local).min(axis=1) > REACH) & ~named
    cored = np.bincount(inv, weights=deep, minlength=len(cells)) > 0
    volume = dict(zip(cells, vol.tolist()))
    info = {c: {"band": "overhang", "volume": volume[c], "reach": 0.0} for c in cells}
    decl = {(0, 0, 0)} | forced
    for c, ok, vv in zip(cells, cored, vol):
        if ok and vv >= FLOOR and not one:
            decl.add(c)
            info[c]["band"] = "solid"
    best = np.full(len(codes), np.inf)
    for c in decl:
        best = np.minimum(best, cell_gap(v, c))

    def reaches(free: bool = False) -> dict:
        r = np.zeros(len(cells))
        np.maximum.at(r, inv[~named] if free else inv, best[~named] if free else best)
        return dict(zip(cells, r.tolist()))

    def declare(c, band, reach):
        nonlocal best
        decl.add(c)
        if c in info:
            info[c]["band"], info[c]["reach"] = band, reach
        best = np.minimum(best, cell_gap(v, c))

    r = reaches(True)
    while not one:
        cand = [c for c in cells if c not in decl and volume[c] >= FLOOR and r[c] > REACH + EPS]
        if not cand:
            break
        c = min(cand, key=lambda c: (-round(r[c], 6),) + yzx(c))
        declare(c, "reach", r[c])
        r = reaches(True)
    r = reaches()
    for c in cells:
        if c not in decl:
            info[c]["reach"] = r[c]
            info[c]["band"] = "conflict" if r[c] > REACH + EPS and not one else "overhang"
    for c in decl:
        info.setdefault(c, {"band": "principal" if c == (0, 0, 0) else "forced", "volume": 0.0, "reach": 0.0})
    if (0, 0, 0) in info:
        info[(0, 0, 0)]["band"] = "principal"
    for c in forced:
        if info[c]["band"] == "overhang":
            info[c]["band"] = "forced"
    for c, d in info.items():
        d["rest"] = rest_vol.get(c, 0.0)
        d["declared"] = c in decl
    return info, decl, (codes, v, inv, cells, best)


def accept_reach(info: dict, state, swept: dict, entries: list) -> set:
    """Marks the conflict cells every over-limit cube of which an entry of `entries` covers within its max; returns
    the indices of entries that covered one."""
    codes, v, inv, cells, best = state
    used = set()
    index = {c: i for i, c in enumerate(cells)}
    for c, d in info.items():
        if d["band"] != "conflict":
            continue
        sel = np.flatnonzero(inv == index[c])
        over = best[sel] > REACH + EPS
        covered = np.zeros(len(sel), bool)
        reasons = []
        for i, ent in enumerate(entries):
            if tuple(ent["cell"]) != c:
                continue
            owned = union({p: k for p, k in swept.items() if under(p, ent["element"])})
            hit = np.isin(codes[sel], owned) & (best[sel] <= ent["max"] + EPS) & over
            if hit.any():
                used.add(i)
                reasons.append(ent["reason"])
            covered |= hit
        if over.any() and covered[over].all():
            d["band"], d["accepted"] = "overhang", "; ".join(reasons)
    return used


def parts_of(swept: dict, info: dict) -> None:
    by_cell: dict = {}
    for path, codes in swept.items():
        top = bare(path).split("/")[0]
        for c, n in volumes(codes).items():
            by_cell.setdefault(c, {}).setdefault(top, 0.0)
            by_cell[c][top] += n
    for c, d in info.items():
        got = by_cell.get(c, {})
        d["parts"] = [t for t, n in sorted(got.items(), key=lambda kv: (-kv[1], kv[0])) if n >= 1]


def golden_entries(path, attr) -> dict:
    """Cell -> raw fillerOffsets entry of a golden, less the principal's."""
    return {(o["x"], o["y"], o["z"]): o for o in filler_offsets(path, attr) if (o["x"], o["y"], o["z"]) != (0, 0, 0)}


def faces_of(v) -> list:
    """A port entry's `portFace` as a list: one face string, or several."""
    return [] if v is None else [v] if isinstance(v, str) else list(v)


def forced_of(gold: dict, ports: list | None) -> dict:
    """Cell -> (attribute dict, letter) of the cells declared for their code-facing attributes."""
    if ports is not None:
        out: dict = {}
        for p in ports:
            c = tuple(p["cell"])
            old, letter = out.get(c, ({}, None))
            attrs = {**old, **{k: v for k, v in p.items() if k not in ("cell", "letter")}}
            faces = []
            for f in [*faces_of(old.get("portFace")), *faces_of(p.get("portFace"))]:
                if f not in faces:
                    faces.append(f)
            if faces:
                attrs["portFace"] = faces[0] if len(faces) == 1 else faces
            out[c] = (attrs, p.get("letter") or letter)
        return out
    return {c: ({k: o[k] for k in FORCE_KEYS if k in o}, None) for c, o in gold.items() if any(k in o for k in HOST_KEYS)}


def glyph(c, d: dict, forced: dict, sunk: bool, boxed: bool = False) -> str:
    if c == (0, 0, 0):
        return "O"
    if d["band"] == "conflict":
        return "!"
    if d["band"] == "host":
        return "h"
    if not d["declared"]:
        return ","
    if c in forced:
        attrs, letter = forced[c]
        if letter:
            return letter
        if "portFace" in attrs or "behaviors" in attrs or not attrs:
            return "P"
        return "+"
    if boxed:
        return "_"
    return "s" if sunk else "#"


def grid_layers(glyphs: dict, overhang: str) -> dict:
    shown = {c: (overhang if g == "," else g) for c, g in glyphs.items()}
    keep = [c for c, g in shown.items() if g != "."]
    if not keep:
        return {}
    x0, x1 = min(c[0] for c in keep), max(c[0] for c in keep)
    z0, z1 = min(c[2] for c in keep), max(c[2] for c in keep)
    out = {}
    for y in sorted({c[1] for c in keep}):
        out[str(y)] = "\n".join(" ".join(shown.get((x, y, z), ".") for x in range(x0, x1 + 1)) for z in range(z0, z1 + 1))
    return out


def boxes_of_entry(o: dict) -> list:
    if "collisionBoxes" in o:
        raw = o["collisionBoxes"]
    else:
        raw = [o["collisionBox"]] if o.get("collisionBox") else [dict(zip(("x1", "y1", "z1", "x2", "y2", "z2"), (0, 0, 0, 1, 1, 1)))]
    return sorted(tuple(float(b[k]) for k in ("x1", "y1", "z1", "x2", "y2", "z2")) for b in raw)


def same_boxes(a: list, b: list) -> bool:
    step = BOX_GRID / 16
    return len(a) == len(b) and all(abs(p - q) <= step + EPS for x, y in zip(a, b) for p, q in zip(x, y))


def compare(plan: dict, gold: dict, cells: dict, proposed: list | None, fitted: bool = False) -> dict:
    """The design's diff rows of a plan's fillerOffsets entries (cell -> entry) against a golden's. Collision boxes
    are compared on cells whose plan entry carries `collisionBoxes`, and on every cell of a `fitted` plan, where an
    entry without them is the full cube."""
    rows = {"kept": 0, "box": [], "added": [], "dropped": [], "ports": [], "page": []}
    for c in sorted(set(plan) | set(gold), key=yzx):
        if c in plan and c in gold:
            if (fitted or "collisionBoxes" in plan[c]) and not same_boxes(boxes_of_entry(plan[c]), boxes_of_entry(gold[c])):
                rows["box"].append({"at": list(c), "old": boxes_of_entry(gold[c]), "new": boxes_of_entry(plan[c])})
            else:
                rows["kept"] += 1
        elif c in plan:
            d = cells.get(c, {})
            rows["added"].append({"at": list(c), "band": d.get("band"), "volume": d.get("volume"),
                                  "reach": d.get("reach"), "parts": d.get("parts")})
        else:
            rows["dropped"].append({"at": list(c), "volume": cells.get(c, {}).get("volume", 0.0)})
    for c, o in sorted(gold.items(), key=lambda kv: yzx(kv[0])):
        if any(k in o for k in HOST_KEYS):
            want = {k: o[k] for k in FORCE_KEYS if k in o}
            got = {k: plan[c][k] for k in FORCE_KEYS if k in plan[c]} if c in plan else None
            if got != want:
                rows["ports"].append({"at": list(c), "golden": want, "planned": got})
    if proposed is not None:
        page = {tuple(c) for c in proposed} - {(0, 0, 0)}
        for c in sorted(page ^ set(plan), key=yzx):
            rows["page"].append({"at": list(c), "plan": c in plan, "page": c in page})
    return rows


def plan_entries(plan: dict) -> dict:
    return {(o["x"], o["y"], o["z"]): o for o in plan["attributes"]["fillerOffsets"]}


def held_cells(codes: np.ndarray, floor: float = FLOOR) -> set:
    return {c for c, v in volumes(codes).items() if v >= floor}


def frame_report(spec: dict, root: Path, golden, sh: Shape, copy_path: Path) -> dict:
    """The four turns of the runtime shape against the golden at rest, the one-cell shifts of the stated frame, and
    the copy's overlap with the runtime shape; `warning` is None when the stated frame is the best of them."""
    turn = int(spec.get("frame", {}).get("turn", 0))
    anchor = [int(v) for v in spec.get("frame", {}).get("anchor", [0, 0, 0])]
    exclude = spec.get("exclude", ["Items"])
    run_path = root / spec["runtime"] if spec.get("runtime") else copy_path
    rt = sh if run_path == copy_path else Shape.load(run_path)
    leaves = drawn(rt, exclude)
    grids = {e.path: local_grid(e.size) for e in leaves}
    out = {"turn": turn, "anchor": anchor, "evidence": spec.get("frame", {}).get("evidence"),
           "turns": {}, "copyOverlap": None, "warning": None}
    warns = []

    def held(t, a):
        return held_cells(union(cubes_of(rt, leaves, None, grids, t, a)))

    if golden is not None:
        decl = {(0, 0, 0)} | set(golden)
        counts = {t: len(held(t, anchor) & decl) for t in (0, 90, 180, 270)}
        out["turns"] = {str(t): n for t, n in counts.items()}
        out["declared"] = len(decl)
        top = max(counts.values())
        if counts[turn] < top:
            warns.append(f"turn {turn} matches {counts[turn]} of {len(decl)}, turn {max(counts, key=counts.get)} matches {top}")
        for ax in range(3):
            for s in (-1, 1):
                a = list(anchor)
                a[ax] += s
                n = len(held(turn, a) & decl)
                if n > counts[turn]:
                    warns.append(f"anchor {a} matches {n} of {len(decl)}, the stated {anchor} matches {counts[turn]}")
    if run_path != copy_path:
        cl = drawn(sh, exclude)
        cg = {e.path: local_grid(e.size) for e in cl}
        base = set(union(cubes_of(rt, leaves, None, grids, 0, [0, 0, 0])).tolist())
        scores = {}
        for t in (0, 90, 180, 270):
            mine = set(union(cubes_of(sh, cl, None, cg, t, [0, 0, 0])).tolist())
            scores[t] = len(mine & base) / max(1, len(mine | base))
        out["copyOverlap"] = round(scores[0], 4)
        if max(scores.values()) > scores[0] + EPS:
            warns.append(f"the copy overlaps the runtime shape best at turn {max(scores, key=scores.get)}")
    else:
        out["copyOverlap"] = 1.0
    out["warning"] = "; ".join(warns) or None
    return out


def box_dict(lo, hi) -> dict:
    return {k: v / 16 for k, v in zip(("x1", "y1", "z1", "x2", "y2", "z2"), (*lo, *hi))}


def bbox_of(m: np.ndarray):
    idx = np.argwhere(m)
    return (idx.min(axis=0), idx.max(axis=0) + 1) if len(idx) else None


def box_volume(bb) -> int:
    return int(np.prod(bb[1] - bb[0])) if bb is not None else 0


def drawn_voxels(codes: np.ndarray, need: int = 4) -> np.ndarray:
    """N x 3 voxels drawn by `codes`: a voxel is drawn when at least `need` of its 8 half-voxel cubes are in `codes`."""
    if not len(codes):
        return np.zeros((0, 3), int)
    vox, n = np.unique(decode(codes) // 2, axis=0, return_counts=True)
    return vox[n >= need]


def kept_masks(codes: np.ndarray) -> dict:
    """Cell -> 16 x 16 x 16 bool mask of the voxels drawn in it (see `drawn_voxels`)."""
    vox = drawn_voxels(codes)
    if not len(vox):
        return {}
    cell = vox // 16
    out: dict = {}
    for c in np.unique(cell, axis=0):
        sel = vox[(cell == c).all(axis=1)] - c * 16
        m = np.zeros((16, 16, 16), bool)
        m[sel[:, 0], sel[:, 1], sel[:, 2]] = True
        out[tuple(int(v) for v in c)] = m
    return out


def control_gaps(ctl: dict, masks: dict, shape=(16, 16, 16), origin=(0, 0, 0), whole: bool = False) -> dict:
    """Cell -> voxel mask of the control selection boxes in it less the voxels the collision draws; no base box covers
    these, so a click on a control never lands on collision. The masks are `shape` voxels from `origin`, which the
    pieces are moved by. With `whole` the voxels the collision draws stay, the boxes outward to whole voxels."""
    out: dict = {}
    for it in ctl["items"]:
        if it["kind"] == "door" or it.get("track"):
            continue
        for c, boxes in item_boxes(it).items():
            for b in boxes:
                gap = np.zeros(shape, bool)
                gap[slices(voxels_of(b, origin) if whole else less(b, origin))] = True
                if c in masks and not whole:
                    gap &= ~masks[c]
                out.setdefault(c, np.zeros(shape, bool))[:] |= gap
    return out


def voxels_of(box, origin) -> tuple:
    """`box` moved by -`origin` and grown outward to whole voxels, as int tuples."""
    lo, hi = (np.array(p, float) - origin for p in box)
    return tuple(int(v) for v in np.floor(lo + EPS)), tuple(int(v) for v in np.ceil(hi - EPS))


def less(box, origin) -> tuple:
    """`box` moved by -`origin`, as int tuples."""
    return tuple(tuple(int(v) for v in np.subtract(p, origin)) for p in box)


def shifted(boxes, origin):
    """`boxes` moved by `origin` voxels; None (the full cube) stays None."""
    if boxes is None:
        return None
    return [(tuple(int(v) for v in np.add(lo, origin)), tuple(int(v) for v in np.add(hi, origin))) for lo, hi in boxes]


def place(codes: np.ndarray, space, thin: np.ndarray | None = None) -> dict:
    """Cell -> voxel mask of `codes` (`kept_masks`). For a oneCell block `space` is (origin, shape) of its voxel box:
    the one mask under (0, 0, 0) holds every voxel, local to the origin, and also every voxel any half-voxel cube of
    which is in `thin` (the codes of the thin elements)."""
    if space is None:
        return kept_masks(codes)
    m = np.zeros(space[1], bool)
    vox = np.concatenate([drawn_voxels(codes), drawn_voxels(thin if thin is not None else codes[:0], ONE_CUBES)])
    if len(vox):
        m[tuple((vox - np.array(space[0])).T)] = True
    return {(0, 0, 0): m}


def thin_leaves(sh: Shape, exclude) -> set:
    """Paths of the drawn elements whose two smaller sizes are at most THIN voxels: rods and plates."""
    return {e.path for e in drawn(sh, exclude) if sorted(e.size)[1] <= THIN}


def one_space(codes: np.ndarray, thin: np.ndarray, ctl: dict) -> tuple:
    """(origin, shape) in voxels of a oneCell block's box: the drawing (`codes`, and every voxel a half-voxel cube of
    which is in `thin`) and every control piece, with the cell's 0..16 in it, snapped to the box grid."""
    vox = np.concatenate([drawn_voxels(codes), drawn_voxels(thin, ONE_CUBES)])
    lows = [np.zeros(3)] + ([vox.min(axis=0)] if len(vox) else [])
    highs = [np.full(3, 16.0)] + ([vox.max(axis=0) + 1] if len(vox) else [])
    for it in ctl["items"]:
        lows += [np.array(b[0], float) for b in it["pieces"].values()]
        highs += [np.array(b[1], float) for b in it["pieces"].values()]
    origin = np.floor(np.min(lows, axis=0) / BOX_GRID) * BOX_GRID
    top = np.ceil(np.max(highs, axis=0) / BOX_GRID) * BOX_GRID
    return tuple(int(v) for v in origin), tuple(int(v) for v in top - origin)


def fit(mask: np.ndarray, forb: np.ndarray, cap: int | None = None, fill: float = FILL) -> tuple[list, bool]:
    """([(lo, hi)], overflow): the boxes covering the drawn voxels of `mask`, in voxels of the cell with hi exclusive.
    A box is accepted when it covers no voxel of `forb` and is at least `fill` drawn; otherwise it is split along the
    axis and plane that minimise the two halves' summed bounding volumes, a tie going to a plane where the drawing
    changes, then to the lowest. A box another holds is dropped. The cap is `cap` when given, else MAX_BOXES_DOOR when `forb` holds any voxel (a door opening), else MAX_BOXES. Past the cap the pair
    whose joined bounding box leaves the fewest undrawn voxels, and covers no voxel of `forb`, is joined until the cap
    remains, and overflow is True; when every join would cover `forb`, the box holding the fewest drawn voxels is
    dropped instead."""
    cap = cap or (MAX_BOXES_DOOR if forb.any() else MAX_BOXES)
    found: list = []

    def go(m):
        bb = bbox_of(m)
        if bb is None:
            return
        lo, hi = bb
        sl = tuple(slice(a, b) for a, b in zip(lo, hi))
        n = int(m[sl].sum())
        if not forb[sl].any() and n >= fill * box_volume(bb) - EPS:
            found.append((tuple(int(v) for v in lo), tuple(int(v) for v in hi)))
            return
        best = None
        for ax in range(3):
            for p in range(int(lo[ax]) + 1, int(hi[ax])):
                a, b = m.copy(), m.copy()
                a[(slice(None),) * ax + (slice(p, None),)] = False
                b[(slice(None),) * ax + (slice(None, p),)] = False
                cost = (box_volume(bbox_of(a)) + box_volume(bbox_of(b)), bool((m.take(p - 1, ax) == m.take(p, ax)).all()))
                if best is None or cost < best[0]:
                    best = (cost, a, b)
        if best is not None:
            go(best[1])
            go(best[2])

    go(mask)
    frags = nested_out(found)
    over = len(frags) > cap
    while len(frags) > cap:
        best = None
        for i, j in itertools.combinations(range(len(frags)), 2):
            lo = tuple(min(p, q) for p, q in zip(frags[i][0], frags[j][0]))
            hi = tuple(max(p, q) for p, q in zip(frags[i][1], frags[j][1]))
            if forb[slices((lo, hi))].any():
                continue
            cost = (int(np.prod(np.array(hi) - lo)) - int(mask[slices((lo, hi))].sum()), lo, hi)
            if best is None or cost < best[0]:
                best = (cost, i, j, (lo, hi))
        if best is not None:
            frags = nested_out([f for k, f in enumerate(frags) if k not in best[1:3]] + [best[3]])
        else:
            gone = min(frags, key=lambda f: (int(mask[slices(f)].sum()), f))
            frags = [f for f in frags if f != gone]
    return sorted(frags), over


def guillotine(mask: np.ndarray, forb: np.ndarray, sizes: tuple | None = None) -> list:
    """Disjoint boxes, hi exclusive, covering every True voxel of `mask` and no True voxel of `forb`, within the bounds
    of `mask`; `mask` and `forb` do not meet. The bounds are split by guillotine cuts at the faces of the `forb` voxels
    so that the fewest boxes remain, the least volume among equals; a region without `forb` is one box, trimmed to
    `mask`. With `sizes` (an extent array per axis) the volume is measured in those extents, not in voxels."""
    memo: dict = {}

    def volume(lo, hi) -> float:
        if sizes is None:
            return box_volume(np.array([lo, hi]))
        return float(np.prod([sizes[k][lo[k]:hi[k]].sum() for k in range(3)]))

    def trim(lo, hi):
        sub = mask[slices((lo, hi))]
        bb = bbox_of(sub)
        if bb is None:
            return None
        return tuple(int(v) + o for v, o in zip(bb[0], lo)), tuple(int(v) + o for v, o in zip(bb[1], lo))

    def best(lo, hi):
        t = trim(lo, hi)
        if t is None:
            return (0, 0, [])
        lo, hi = t
        if (lo, hi) in memo:
            return memo[lo, hi]
        if not forb[slices((lo, hi))].any():
            memo[lo, hi] = (1, volume(lo, hi), [(lo, hi)])
            return memo[lo, hi]
        found = None
        for ax in range(3):
            for p in range(lo[ax] + 1, hi[ax]):
                if (forb[slices((lo, hi))].take(p - 1 - lo[ax], ax) == forb[slices((lo, hi))].take(p - lo[ax], ax)).all():
                    continue
                cut_hi = tuple(p if k == ax else h for k, h in enumerate(hi))
                cut_lo = tuple(p if k == ax else v for k, v in enumerate(lo))
                a, c = best(lo, cut_hi), best(cut_lo, hi)
                cand = (a[0] + c[0], a[1] + c[1], a[2] + c[2])
                if found is None or cand[:2] < found[:2]:
                    found = cand
        memo[lo, hi] = found
        return found

    return best((0, 0, 0), tuple(int(v) for v in mask.shape))[2]


def base_boxes(mask: np.ndarray, forb: np.ndarray) -> tuple:
    """Disjoint voxel boxes, hi exclusive, covering every drawn voxel of `mask` and no voxel of `forb`, within the
    bounds of `mask`; air is allowed (see `guillotine`). When more than ONE_BASE_BOXES remain, the ones holding the
    fewest drawn voxels are left out. Returns (boxes, drawn voxels of `mask` left uncovered)."""
    boxes = guillotine(mask, forb)
    boxes = sorted(sorted(boxes, key=lambda b: (-int(mask[slices(b)].sum()), b))[:ONE_BASE_BOXES])
    cover = np.zeros(mask.shape, bool)
    for b in boxes:
        cover[slices(b)] = True
    return boxes, int((mask & ~cover).sum())


def carve(box, cutters: list) -> list:
    """Disjoint boxes, float voxels, covering `box` less every box of `cutters`, split by guillotine cuts so that the
    fewest remain, the least volume among equals; `box` itself when no cutter meets it, nothing when one holds it."""
    lo, hi = np.array(box[0], float), np.array(box[1], float)
    near = [(np.maximum(np.array(a, float), lo), np.minimum(np.array(b, float), hi)) for a, b in cutters if overlap((lo, hi), (a, b))]
    if not near:
        return [(lo, hi)]
    axes = [np.unique([lo[k], hi[k]] + [v for c in near for v in (c[0][k], c[1][k])]) for k in range(3)]
    shape = tuple(len(a) - 1 for a in axes)
    forb = np.zeros(shape, bool)
    for a, b in near:
        forb[tuple(slice(int(np.searchsorted(axes[k], a[k])), int(np.searchsorted(axes[k], b[k]))) for k in range(3))] = True
    sizes = tuple(np.diff(a) for a in axes)
    return [(np.array([axes[k][b[0][k]] for k in range(3)]), np.array([axes[k][b[1][k]] for k in range(3)]))
            for b in guillotine(~forb, forb, sizes)]


def cover_boxes(mask: np.ndarray, fill: float) -> list:
    """Overlapping boxes, hi exclusive, in voxels of `mask`: each at least `fill` drawn, together covering every drawn
    voxel. Each is the box grown from an undrawn-free seed voxel, axis by axis in any order, that covers the most voxels
    not yet covered; the voxel's own box when nothing larger holds `fill`."""
    done = np.zeros(mask.shape, bool)
    table = np.zeros(tuple(n + 1 for n in mask.shape), int)
    table[1:, 1:, 1:] = mask.cumsum(0).cumsum(1).cumsum(2)

    def drawn_in(lo, hi) -> int:
        x0, y0, z0 = lo
        x1, y1, z1 = hi
        t = table
        return int(t[x1, y1, z1] - t[x0, y1, z1] - t[x1, y0, z1] - t[x1, y1, z0]
                   + t[x0, y0, z1] + t[x0, y1, z0] + t[x1, y0, z0] - t[x0, y0, z0])

    def holds(lo, hi) -> bool:
        return drawn_in(lo, hi) >= fill * int(np.prod(np.subtract(hi, lo))) - EPS

    found = []
    while (mask & ~done).any():
        best = None
        for seed in np.argwhere(mask & ~done):
            for order in itertools.permutations(range(3)):
                lo, hi = [int(v) for v in seed], [int(v) + 1 for v in seed]
                grown = True
                while grown:
                    grown = False
                    for ax in order:
                        for side in (0, 1):
                            while True:
                                nlo, nhi = list(lo), list(hi)
                                if side:
                                    nhi[ax] += 1
                                    if nhi[ax] > mask.shape[ax]:
                                        break
                                else:
                                    nlo[ax] -= 1
                                    if nlo[ax] < 0:
                                        break
                                if not holds(nlo, nhi):
                                    break
                                lo, hi, grown = nlo, nhi, True
                gain = int((mask & ~done)[slices((lo, hi))].sum())
                key = (gain, -int(np.prod(np.subtract(hi, lo))), tuple(lo), tuple(hi))
                if best is None or key > best[0]:
                    best = (key, (tuple(lo), tuple(hi)))
        found.append(best[1])
        done[slices(best[1])] = True
    return sorted(nested_out(found))


def contains(a, b) -> bool:
    """True when box `a` holds box `b`."""
    return all(p <= q for p, q in zip(a[0], b[0])) and all(p >= q for p, q in zip(a[1], b[1]))


def nested_out(boxes: list) -> list:
    """The boxes less any another holds; of equal boxes the first stays."""
    return [b for i, b in enumerate(boxes)
            if not any(j != i and contains(o, b) and (o != b or j < i) for j, o in enumerate(boxes))]


def slices(box) -> tuple:
    return tuple(slice(a, b) for a, b in zip(*box))


def snap(box, forb: np.ndarray, top=(16, 16, 16)):
    """The box snapped outward to the box grid, a face within one grid step of the cell face going to it (the far face
    at `top`); the box itself when the snapped one would cover a voxel of `forb`."""
    lo = tuple(0 if v // BOX_GRID * BOX_GRID <= BOX_GRID else v // BOX_GRID * BOX_GRID for v in box[0])
    hi = tuple(h if -(-v // BOX_GRID) * BOX_GRID >= h - BOX_GRID else -(-v // BOX_GRID) * BOX_GRID for v, h in zip(box[1], top))
    return box if forb[slices((lo, hi))].any() else (lo, hi)


def cell_boxes(mask: np.ndarray, forb: np.ndarray, cap: int | None = None, fill: float = FILL, grid: bool = True) -> tuple:
    """(boxes, overflow) of one declared cell; boxes is [] for a walk-through cell and None for the full cube. A cell
    whose `forb` holds a voxel takes up to MAX_BOXES_DOOR boxes, every other cell MAX_BOXES, unless `cap` gives it; `cell_fit`
    raises a door cell to MAX_BOXES_DOOR_WIDE. A `mask` other than the 16 cube (a oneCell block's box) is never the full cube.
    The boxes are fitted at `fill` and, with `grid` False, left voxel-exact."""
    if not mask.any():
        return [], False
    boxes, over = fit(mask, forb, cap=cap, fill=fill)
    if grid:
        boxes = nested_out(sorted({snap(b, forb, mask.shape) for b in boxes}))
    boxes = sorted(boxes)
    cover = np.zeros(mask.shape, bool)
    for b in boxes:
        cover[slices(b)] = True
    if not forb.any() and mask.shape == (16, 16, 16) and cover.sum() >= FULL_SHARE * 4096:
        return None, over
    return boxes, over


def cell_fit(mask: np.ndarray, forb: np.ndarray) -> tuple:
    """(boxes, overflow, cap) of one declared cell: `cell_boxes` at the cell's cap, which for a cell whose `forb`
    holds a voxel is MAX_BOXES_DOOR, raised to MAX_BOXES_DOOR_WIDE when that many boxes leave a voxel of `mask`
    uncovered."""
    cap = MAX_BOXES_DOOR if forb.any() else MAX_BOXES
    boxes, over = cell_boxes(mask, forb, cap)
    if forb.any() and boxes:
        cover = np.zeros((16, 16, 16), bool)
        for b in boxes:
            cover[slices(b)] = True
        if (mask & ~cover).any():
            cap = MAX_BOXES_DOOR_WIDE
            boxes, over = cell_boxes(mask, forb, cap)
    return boxes, over, cap


def span(lo: np.ndarray, hi: np.ndarray):
    """The cells a box (voxels) overlaps."""
    a = np.floor(lo / 16 + EPS).astype(int)
    b = np.maximum(a, np.ceil(hi / 16 - EPS).astype(int) - 1)
    return [tuple(c) for c in itertools.product(*[range(int(a[i]), int(b[i]) + 1) for i in range(3)])]


def pad_snap(lo, hi, cell: bool = True) -> tuple:
    """A cell-local box grown about its centre to PAD voxels on each axis, kept in the cell, snapped outward to the
    box grid; ((x1, y1, z1), (x2, y2, z2)) in whole voxels. With `cell` False the box is kept as it is, past the cell."""
    lo, hi = np.array(lo, float), np.array(hi, float)
    for i in range(3):
        if hi[i] - lo[i] < PAD:
            mid = (lo[i] + hi[i]) / 2
            lo[i], hi[i] = mid - PAD / 2, mid + PAD / 2
            if cell and lo[i] < 0:
                hi[i], lo[i] = hi[i] - lo[i], 0
            if cell and hi[i] > 16:
                lo[i], hi[i] = lo[i] - (hi[i] - 16), 16
    lo = np.floor(lo / BOX_GRID + EPS) * BOX_GRID
    hi = np.ceil(hi / BOX_GRID - EPS) * BOX_GRID
    if cell:
        lo, hi = np.clip(lo, 0, 16), np.clip(hi, 0, 16)
    return tuple(int(v) for v in lo), tuple(int(v) for v in hi)


def one_snap(lo, hi, grid: float = ONE_GRID) -> tuple:
    """A oneCell control's part bounds snapped outward to `grid` voxels; ((x1, y1, z1), (x2, y2, z2)) in voxels, past
    the cell on any side."""
    lo, hi = np.array(lo, float), np.array(hi, float)
    lo, hi = np.floor(lo / grid + EPS) * grid, np.ceil(hi / grid - EPS) * grid
    num = lambda v: int(v) if float(v).is_integer() else float(v)
    return tuple(num(v) for v in lo), tuple(num(v) for v in hi)


def overlap(a, b) -> bool:
    """True when boxes `a` and `b` share volume."""
    return all(min(a[1][k], b[1][k]) - max(a[0][k], b[0][k]) > EPS for k in range(3))


def structure_box(pieces: dict) -> tuple:
    """The box of a control's `pieces` (cell -> box, cell-local voxels) joined in structure voxels."""
    los = [np.array(b[0], float) + 16 * np.array(c) for c, b in pieces.items()]
    his = [np.array(b[1], float) + 16 * np.array(c) for c, b in pieces.items()]
    return np.min(los, axis=0), np.max(his, axis=0)


def apart(a: dict, b: dict) -> bool:
    """True when controls or instruments `a` and `b` are never shown together (`exclusiveWith`, symmetric in
    `prepare_controls`): no box of one is compared with the other's."""
    return b["id"] in a.get("exclusive", ())


def fine_snap(items: list) -> None:
    """Re-snaps to ONE_GRID_THIN the pieces of each pair of controls and instruments whose ONE_GRID boxes overlap in
    structure voxels though their part bounds (`raw`) do not. A pair that is `apart` is left alone."""
    near = [it for it in items if it["kind"] not in ("door", "part")]
    for a, b in itertools.combinations(near, 2):
        if overlap(structure_box(a["pieces"]), structure_box(b["pieces"])) and not overlap(a["raw"], b["raw"]) and not apart(a, b):
            for it in (a, b):
                it["pieces"] = {c: one_snap(*p, grid=ONE_GRID_THIN) for c, p in it["parts"].items()}
                it["grid"] = ONE_GRID_THIN


def by_class(items: list) -> list:
    """The non-door `items` as lists by class: the static ones, then the tracked ones; an empty class is left out.
    Fitting, snapping and failures never mix the two."""
    near = [it for it in items if it["kind"] != "door"]
    return [g for g in ([it for it in near if not it.get("track")], [it for it in near if it.get("track")]) if g]


def limited(it: dict) -> None:
    """Clips the `pieces` of `it` to its `limit`, the structure-voxel (lo, hi) its `cutBy` set; a piece left empty is dropped."""
    if "limit" not in it:
        return
    lo, hi = it["limit"]
    pieces = {}
    for c, (a, b) in it["pieces"].items():
        shift = 16 * np.array(c)
        a, b = np.maximum(np.array(a, float) + shift, lo) - shift, np.minimum(np.array(b, float) + shift, hi) - shift
        if (b - a > EPS).all():
            pieces[c] = (tuple(plain(v) for v in a), tuple(plain(v) for v in b))
    it["pieces"] = pieces


def thin_keys(keys: list, tol: float = TRACK_TOL) -> list:
    """The `keys` ((frame, lo, hi), ascending frames, bounds in voxels) with every frame dropped whose box the linear
    interpolation between the kept neighbours holds within `tol` voxels on every face. The first and last are kept;
    the frame that strays furthest from a span is kept and the two halves thinned again."""
    if len(keys) < 3:
        return list(keys)
    (f0, l0, h0), (f1, l1, h1) = keys[0], keys[-1]
    worst, at = 0.0, 0
    for i in range(1, len(keys) - 1):
        f, lo, hi = keys[i]
        t = (f - f0) / (f1 - f0)
        off = max(float(np.max(np.abs(lo - (l0 + (l1 - l0) * t)))), float(np.max(np.abs(hi - (h0 + (h1 - h0) * t)))))
        if off > worst:
            worst, at = off, i
    if worst <= tol + EPS:
        return [keys[0], keys[-1]]
    return thin_keys(keys[:at + 1], tol)[:-1] + thin_keys(keys[at:], tol)


def track_keys(sh: Shape, els, clip: str, turn: int, anchor) -> list:
    """[(frame, lo, hi)] of the voxel bounds in the north frame of `els` at every frame of `clip`, thinned by `thin_keys`."""
    try:
        frames = poses.clip_frames(sh, clip)
        sampled = poses.run(sh, clip)
    except (KeyError, ValueError) as ex:
        raise SpecError(f"track: clip {clip!r}: {ex}")
    keys = []
    for f, (_, pose) in zip(frames, sampled):
        lo, hi = bounds(sh, els, [pose], turn, anchor)
        keys.append((float(f), np.array(lo, float), np.array(hi, float)))
    return thin_keys(keys)


def cut_by(items: list) -> None:
    """Gives each item naming ids in `cutBy` its `limit`: its snapped box cut at the facing plane of each named item's
    snapped box, on the one axis and side that lose the least volume (the lowest axis, the low side, among equals);
    an item whose box the named one does not overlap is not cut. Raises SpecError for an id that is no control or part of
    the plan, a tracked control, or a box the named one encloses."""
    by_id = {it["id"]: it for it in items if it["kind"] != "door"}
    for it in items:
        for name in it.get("cutBy", []):
            other = by_id.get(name)
            if other is None:
                raise SpecError(f"control {it['id']}: cutBy {name!r} names no control or part of the plan")
            if it.get("track"):
                raise SpecError(f"control {it['id']}: cutBy on a tracked control, whose box moves")
            if other.get("track"):
                raise SpecError(f"control {it['id']}: cutBy {name!r} is tracked, and a moving box has no facing plane")
            box, near = structure_box(it["pieces"]), structure_box(other["pieces"])
            if not overlap(box, near):
                continue
            best = None
            for axis, side in itertools.product(range(3), range(2)):
                lo, hi = box[0].copy(), box[1].copy()
                if side == 0 and near[0][axis] > lo[axis] + EPS:
                    hi[axis] = near[0][axis]
                elif side == 1 and near[1][axis] < hi[axis] - EPS:
                    lo[axis] = near[1][axis]
                else:
                    continue
                kept = float(np.prod(hi - lo))
                if best is None or kept > best[0] + EPS:
                    best = (kept, lo, hi)
            if best is None:
                raise SpecError(f"control {it['id']}: cutBy {name!r} encloses its whole box")
            lo, hi = it.get("limit", (np.full(3, -np.inf), np.full(3, np.inf)))
            it["limit"] = (np.maximum(lo, best[1]), np.minimum(hi, best[2]))
            limited(it)


def plain(v: float):
    return int(v) if float(v).is_integer() else float(v)


def item_boxes(it: dict) -> dict:
    """Cell -> the cell-local selection boxes of a control or instrument: its cut boxes when the plan cut it around
    smaller controls, else its one box per cell."""
    return it["cut"] if it.get("cut") is not None else {c: [b] for c, b in it["pieces"].items()}


def split_cells(boxes: list) -> dict:
    """Cell -> cell-local boxes of structure-voxel `boxes` cut at the cell edges, in `plain` numbers."""
    out: dict = {}
    for lo, hi in boxes:
        for c in span(lo, hi):
            a = np.maximum(lo, 16 * np.array(c)) - 16 * np.array(c)
            b = np.minimum(hi, 16 * np.array(c) + 16) - 16 * np.array(c)
            if (b - a > EPS).all():
                out.setdefault(c, []).append((tuple(plain(v) for v in a), tuple(plain(v) for v in b)))
    return {c: sorted(v) for c, v in out.items()}


def centres(cells: dict) -> np.ndarray:
    """N x 3 centres, structure voxels, of the 0.25-voxel cells of `cells` (`own_cells`)."""
    return (decode(np.concatenate(list(cells.values()))) + 0.5) / FINE if cells else np.zeros((0, 3))


def inside(points: np.ndarray, box) -> np.ndarray:
    return ((points >= np.array(box[0], float)) & (points <= np.array(box[1], float))).all(axis=1)


def group_boxes(it: dict) -> list:
    """The structure-voxel boxes of a `fit` "elements" control's groups, each snapped to the item's grid."""
    grid = it.get("grid", ONE_GRID)
    return [structure_box({c: one_snap(*b, grid=grid) for c, b in parts.items()}) for parts, _ in it["groups"]]


def snapped_boxes(it: dict) -> list:
    """The boxes a control, instrument or part is cut from: its group boxes, else its one snapped box."""
    return group_boxes(it) if "groups" in it else hull_boxes(it)


def hull_boxes(it: dict) -> list:
    """The one box of an item in structure voxels, or one per cell when it is a part kept to what it draws in each."""
    if it.get("drawn"):
        return [structure_box({c: b}) for c, b in sorted(it["pieces"].items())]
    return [structure_box(it["pieces"])]


def cut_controls(items: list, parts_only: bool = False) -> None:
    """Gives each control, instrument and part its `struct` boxes, structure voxels: every control placed before every
    part, each group ordered by the volume of its snapped box, smallest first (the spec's order among equals), each box
    cut by guillotine cuts around the boxes already placed, and only the pieces holding a cell the item draws kept, at
    most CONTROL_BOXES, the ones holding the most cells first (a part keeps at most that many in each cell, `cap_cells`).
    An item no placed box meets keeps its one box; a cut one also gets `cut`, the boxes by cell. A control's cutters
    are also the drawn elements of every control not yet placed, each element's bounds snapped outward to the control's grid, except elements the control draws or shares a
    cell with. A part is cut around every box placed before it, a control's or a part's, and is never a cutter of a
    control. An item that draws no 0.25-voxel cell keeps the pieces that meet its part bounds. A control whose snapped
    box takes in a cell of a later control is first re-snapped to ONE_GRID_THIN (`grid`); a part is never re-snapped.
    Controls that are `apart` never cut, re-snap or take in one another. With `parts_only` (a oneCell block) controls
    keep their snapped box whole, are never re-snapped and cut nothing, and only the parts are cut. An item with `groups`
    (`fit` "elements") is cut from each group's box alike, its boxes at most CONTROL_BOXES in all, and always gets `cut`."""
    near = [it for it in items if it["kind"] != "door"]
    is_part = lambda it: it["kind"] == "part"
    volume = lambda it: float(np.prod(np.subtract(*structure_box(it["pieces"])[::-1])))
    order = sorted(range(len(near)), key=lambda i: (is_part(near[i]), volume(near[i]), i))
    for n, i in enumerate(order):
        if is_part(near[i]) or parts_only:
            continue
        later = centres({(j, p): k for j in order[n + 1:] if not is_part(near[j]) and not apart(near[i], near[j])
                        for p, k in near[j]["cells"].items()})
        if any(inside(later, b).any() for b in snapped_boxes(near[i])):
            near[i]["pieces"] = {c: one_snap(*p, grid=ONE_GRID_THIN) for c, p in near[i]["parts"].items()}
            near[i]["grid"] = ONE_GRID_THIN
        limited(near[i])
    placed: list = []
    for n, i in enumerate(order):
        it = near[i]
        it["rank"] = n
        boxes = snapped_boxes(it)
        grouped = "groups" in it
        if parts_only and not is_part(it):
            it["struct"] = boxes
            if grouped:
                it["cut"] = split_cells(boxes)
            placed += [(i, b) for b in boxes]
            continue
        cutters = [b for k, b in placed if any(overlap(x, b) for x in boxes) and not apart(it, near[k])]
        for j in order[n + 1:]:
            other = near[j]
            if is_part(it) or is_part(other) or apart(it, other):
                continue
            for p, (lo, hi) in other.get("extent", {}).items():
                if p in it["cells"] or shared_cells(it["cells"], {p: other["cells"][p]})[0]:
                    continue
                snap = one_snap(lo, hi, grid=it.get("grid", ONE_GRID))
                if any(overlap(x, snap) for x in boxes):
                    cutters.append(snap)
        if not cutters:
            it["struct"] = boxes
            if grouped:
                it["cut"] = split_cells(boxes)
            placed += [(i, b) for b in boxes]
            continue
        pts = centres(it["cells"])
        raws = [r for _, r in it["groups"]] if grouped else [it["raw"]] * len(boxes)
        held = [(int(inside(pts, b).sum()), b, r) for x, r in zip(boxes, raws) for b in carve(x, cutters)]
        if len(pts):
            held = [h for h in held if h[0]]
        else:
            held = [h for h in held if overlap(h[1], h[2])]
        if is_part(it):
            it["struct"], it["cut"] = cap_cells(held)
        else:
            keep = sorted(sorted(held, key=lambda h: (-h[0], tuple(h[1][0]), tuple(h[1][1])))[:CONTROL_BOXES], key=lambda h: (tuple(h[1][0]), tuple(h[1][1])))
            it["struct"] = [h[1] for h in keep]
            it["cut"] = split_cells(it["struct"])
        placed += [(i, b) for b in it["struct"]]


def cap_cells(held: list) -> tuple:
    """(struct, cut) of the pieces `held` ((cells drawn, box, raw) per piece) of a part: the pieces holding the most
    drawn cells first, each kept for the cells that hold fewer than CONTROL_BOXES of the pieces kept so far and dropped
    when none does. `struct` is the kept pieces sorted, `cut` the cell-local boxes by cell as `split_cells` writes them."""
    cut: dict = {}
    struct = []
    for h in sorted(held, key=lambda h: (-h[0], tuple(h[1][0]), tuple(h[1][1]))):
        room = {c: v for c, v in split_cells([h[1]]).items() if len(cut.get(c, [])) < CONTROL_BOXES}
        if room:
            struct.append(h[1])
            for c, v in room.items():
                cut.setdefault(c, []).extend(v)
    return sorted(struct, key=lambda b: (tuple(b[0]), tuple(b[1]))), {c: sorted(v) for c, v in cut.items()}


def ref_paths(sh: Shape, refs) -> set:
    """Paths of every element (groups included) that the element refs name."""
    plus = [r for r in refs if not r.startswith("-")]
    minus = [r[1:] for r in refs if r.startswith("-")]
    return {bare(e.path) for e in sh.walk() if any(matches(e.path, r) for r in plus)
            and not any(matches(e.path, m) for m in minus)}


def pose_list(sh: Shape, runs, what: str) -> list:
    out = []
    for r in runs:
        try:
            out += [p for _, p in poses.run(sh, r)]
        except (KeyError, ValueError) as ex:
            raise SpecError(f"{what}: run {r!r}: {ex}")
    return out


def bounds(sh: Shape, els, pose_dicts, turn: int, anchor) -> tuple:
    """(lo, hi) voxel bounds in the north frame of the corners of `els` over `pose_dicts`."""
    pts = []
    for p in pose_dicts:
        wm = geom.world_matrices(sh, p)
        pts.append(np.vstack([geom.corners(wm[e.path], e.size) for e in els]))
    return geom.aabb(north(np.vstack(pts), turn, anchor))


def extents_of(sh: Shape, els, pose_dicts, turn: int, anchor) -> dict:
    """Element path -> (lo, hi) voxel bounds in the north frame of each of `els` over `pose_dicts`."""
    lo: dict = {}
    hi: dict = {}
    for p in pose_dicts:
        wm = geom.world_matrices(sh, p)
        for e in els:
            a, b = geom.aabb(north(geom.corners(wm[e.path], e.size), turn, anchor))
            lo[e.path] = np.minimum(lo.get(e.path, a), a)
            hi[e.path] = np.maximum(hi.get(e.path, b), b)
    return {p: (lo[p], hi[p]) for p in lo}


def own_cells(sh: Shape, els, runs, pose_dicts, turn: int, anchor) -> dict:
    """Element path -> sorted unique `encode` keys of the 0.25-voxel cells each of `els` draws over `pose_dicts` (the
    poses of `runs`), in the north frame: a cell is drawn when at least FINE_NEED of its 8 eighth-voxel cubes are in
    the element. Elements that draw nothing are absent; elements no run moves are sampled once, at rest."""
    els = [e for e in els if e.faces]
    names: set = set()
    for r in runs:
        names |= poses.moving(sh, r)
    grids = {e.path: local_grid(e.size, 1 / (2 * FINE)) for e in els}

    def drawn_by(e, wm) -> np.ndarray:
        g = grids[e.path]
        pts = (wm[e.path] @ np.c_[g, np.ones(len(g))].T).T[:, :3]
        sub = decode(np.unique(encode(np.floor(north(pts, turn, anchor) * 2 * FINE).astype(int))))
        cell, n = np.unique(sub // 2, axis=0, return_counts=True)
        return encode(cell[n >= FINE_NEED])

    found: dict = {}
    rest = geom.world_matrices(sh, None)
    for e in els:
        if not moves(e, names):
            found[e.path] = [drawn_by(e, rest)]
    mov = [e for e in els if moves(e, names)]
    for p in pose_dicts if mov else []:
        wm = geom.world_matrices(sh, p)
        for e in mov:
            found.setdefault(e.path, []).append(drawn_by(e, wm))
    return {k: np.unique(np.concatenate(v)) for k, v in found.items()}


def pieces_of(lo: np.ndarray, hi: np.ndarray) -> dict:
    """Cell -> (lo, hi) cell-local float bounds of a box's part in each cell it overlaps."""
    return {c: (np.maximum(lo, 16 * np.array(c)) - 16 * np.array(c), np.minimum(hi, 16 * np.array(c) + 16) - 16 * np.array(c))
            for c in span(lo, hi)}


def drawn_pieces(sh: Shape, els, pose_dicts, turn: int, anchor) -> dict:
    """Cell -> (lo, hi) cell-local bounds of the 0.5-voxel cubes the drawn elements of `els` fill in that cell over
    `pose_dicts`, in the north frame; empty when they draw none."""
    leaves = drawn(sh, (), {e.path for e in els})
    grids = {e.path: local_grid(e.size) for e in leaves}
    codes = np.unique(np.concatenate([union(cubes_of(sh, leaves, p, grids, turn, anchor)) for p in pose_dicts] or [union({})]))
    if not len(codes):
        return {}
    v = decode(codes)
    out = {}
    for c in np.unique(v // CUBES, axis=0):
        m = v[np.all(v // CUBES == c, axis=1)] - CUBES * c
        out[tuple(int(i) for i in c)] = (m.min(axis=0) / 2.0, (m.max(axis=0) + 1) / 2.0)
    return out


def home_of(pieces: dict) -> tuple:
    return max(sorted(pieces, key=yzx), key=lambda c: float(np.prod(np.maximum(pieces[c][1] - pieces[c][0], 1.0))))


def cell_of(v, what: str) -> tuple:
    if not isinstance(v, (list, tuple)) or len(v) != 3 or not all(isinstance(i, int) for i in v):
        raise SpecError(f"{what}: {v!r} is not a cell [x, y, z]")
    return tuple(v)


def home_key(raw: dict, cid: str):
    """The cell the spec's `home` key names for a control or door, None when it has none."""
    return cell_of(raw["home"], f"control {cid} home") if "home" in raw else None


def given_box(raw: dict, cid: str, kind: str):
    """The control row's `box` as a (lo, hi) pair of float arrays in principal voxels, None without one. Raises SpecError
    for a door's box, a box that is not two corners of three numbers, or one with x1 >= x2 on any axis."""
    if "box" not in raw:
        return None
    b = raw["box"]
    ok = (isinstance(b, list) and len(b) == 2 and all(isinstance(c, list) and len(c) == 3 for c in b)
          and all(isinstance(v, (int, float)) and not isinstance(v, bool) for c in b for v in c))
    if kind == "door" or not ok or any(lo >= hi for lo, hi in zip(*b)):
        raise SpecError(f"control {cid}: box {b!r} is not [[x1, y1, z1], [x2, y2, z2]] with each x1 below x2, or the row is a door")
    return np.array(b[0], float), np.array(b[1], float)


def merge_pieces(groups: list) -> dict:
    """Cell -> (lo, hi) bounds of the parts of `groups` (each a cell -> (lo, hi) dict) that lie in the cell."""
    out: dict = {}
    for parts in groups:
        for c, (lo, hi) in parts.items():
            a, b = out.get(c, (lo, hi))
            out[c] = (np.minimum(a, lo), np.maximum(b, hi))
    return out


def reached_cells(it: dict) -> set:
    """The cells the boxes of a control, instrument, part or door meet: a `fit` "elements" row's group boxes, not its hull."""
    return set(it["reach"]) if "reach" in it else set(it["pieces"])


def handle_claims(it: dict, c: tuple) -> bool:
    """Whether the control, instrument or door `it` claims the cell `c` it reaches. Its home cell is always claimed. A
    handle claims a neighbour only where its reach into it, measured from the home cell, passes REACH with FLOOR
    volume of its box; a lesser reach is overhang, written in the home cell. A door claims a cell its shut leaf enters
    BOX_GRID or more on every axis."""
    if c == it["home"]:
        return True
    if it["kind"] == "door":
        return it["depth"][c] >= BOX_GRID
    lo, hi = (np.array(v, float) for v in it["pieces"][c])
    step = np.array(c) - np.array(it["home"])
    into = np.where(step > 0, 16 * (step - 1) + hi, np.where(step < 0, 16 * (-step - 1) + 16 - lo, 0.0))
    return float(into.max()) > REACH + EPS and float(np.prod(hi - lo)) >= FLOOR


def prepare_controls(sh: Shape, spec: dict, turn: int, anchor, exclude=()) -> dict:
    """The spec's controls and doors resolved on the shape: each one's id, glyph, kind, home cell and per-cell
    boxes (a door also its `leaf`, the shut leaf's voxel boxes by cell, one per fit group, and its thinnest `axis`); `forb` maps cells to
    the voxel masks of door openings, empty until `door_openings` fills it; `kept_out` the leaf paths that never
    collide; `claimed` every element path a control names (decorative ones included)."""
    out = {"items": [], "forb": {}, "kept_out": set(), "claimed": set(), "decorative": []}
    seen: set = set()
    kinds: dict = {}
    wants: dict = {}
    around: dict = {}
    inside: dict = {}
    drawn: list = []
    one = bool(spec.get("oneCell"))
    clips = poses.all_clips(sh)
    for raw in spec.get("controls", []):
        for k in ("id", "elements"):
            if k not in raw:
                raise SpecError(f"control {raw.get('id', raw)}: no {k}")
        cid, kind = raw["id"], raw.get("kind", "control")
        if kind not in ("control", "door", "instrument", "part") or cid in seen:
            raise SpecError(f"control {cid}: kind {kind!r} or a repeated id")
        if one and kind == "door":
            raise SpecError(f"control {cid}: a door in a oneCell block")
        if one and home_key(raw, cid) not in (None, (0, 0, 0)):
            raise SpecError(f"control {cid}: the home of a oneCell block is (0, 0, 0)")
        also = raw.get("alsoIds", [])
        if not isinstance(also, list) or not all(isinstance(a, str) for a in also) or len({cid, *also}) != len(also) + 1 or seen & set(also):
            raise SpecError(f"control {cid}: alsoIds {also!r} is not a list of other ids")
        seen |= {cid, *also}
        kinds[cid] = kind
        wants[cid] = raw.get("exclusiveWith", [])
        around[cid] = raw.get("cutAround", [])
        if "within" in raw:
            inside[cid] = raw["within"]
        refs = list(raw["elements"])
        fitting = raw.get("fit", "hull")
        if fitting not in ("hull", "elements"):
            raise SpecError(f"control {cid}: fit {fitting!r} is not \"hull\" or \"elements\"")
        plus = [r for r in refs if not r.startswith("-")]
        if fitting == "elements" and ("box" in raw or len(plus) < 2):
            raise SpecError(f"control {cid}: fit \"elements\" needs two or more element refs and no box")
        out["claimed"] |= ref_paths(sh, refs)
        stage = 0 if kind == "door" else int(raw.get("stage", 0))
        if stage < 0:
            raise SpecError(f"control {cid}: stage {stage} is below 0")
        if not raw.get("verb") and kind != "part":
            out["decorative"].append(cid)
            continue
        given = given_box(raw, cid, kind)
        try:
            els = pick(sh, refs)
            gels = [pick(sh, [r] + [m for m in refs if m.startswith("-")]) for r in plus] if fitting == "elements" else []
        except KeyError as ex:
            raise SpecError(f"control {cid}: {ex}")
        if not els and given is None:
            raise SpecError(f"control {cid}: no element in {refs}")
        for r, g in zip(plus, gels):
            if not g:
                raise SpecError(f"control {cid}: no element in {[r]}")
        if not raw.get("collides", kind in ("instrument", "part")):
            out["kept_out"] |= {bare(e.path) for e in els}
        track, cut = raw.get("track", False), raw.get("cutBy", [])
        if not isinstance(track, bool) or not isinstance(cut, list) or not all(isinstance(c, str) for c in cut):
            raise SpecError(f"control {cid}: track is true or false and cutBy a list of ids")
        reading = raw.get("reading", False)
        if not isinstance(reading, bool) or reading and kind != "part":
            raise SpecError(f"control {cid}: reading is true or false and only on a part row")
        if (track or cut) and (one or kind == "door"):
            raise SpecError(f"control {cid}: track and cutBy do not apply to a door or a oneCell block")
        if (track or cut) and fitting == "elements" or track and given is not None:
            raise SpecError(f"control {cid}: track and cutBy do not apply to a fit \"elements\" row, nor track to a given box")
        item = {"id": cid, "glyph": raw.get("glyph", "C"), "kind": kind, "elements": refs, "verb": raw.get("verb"),
                "also": list(raw.get("alsoIds", [])), "exclusive": set(), "stage": stage, "track": track}
        if cut:
            item["cutBy"] = cut
        if kind != "door":
            runs = raw.get("runs") or (["rest"] if kind == "part" else ["rest"] + [c for c in clips if any(moves(e, poses.moving(sh, c)) for e in els)])
            item["runs"] = runs
            pose_dicts = pose_list(sh, ["rest"] if track else runs, f"control {cid}")
            if track:
                item["tracked"] = {"els": els, "clips": [r for r in runs if r != "rest"]}
            lo, hi = bounds(sh, els, pose_dicts, turn, anchor) if given is None else given
            split = (lambda b: {(0, 0, 0): b}) if one else (lambda b: pieces_of(*b))
            parts = split((lo, hi))
            if kind == "part" and not reading and not gels and given is None and not one:
                dp = drawn_pieces(sh, els, pose_dicts, turn, anchor)
                item["drawn"] = bool(dp)
                parts = dp or parts
            if gels:
                item["groups"] = [(split(b), b) for b in (bounds(sh, g, pose_dicts, turn, anchor) for g in gels)]
                reach = merge_pieces([g[0] for g in item["groups"]])
                item["reach"] = set(reach)
                item["home"] = home_key(raw, cid) or home_of(reach)
            else:
                item["home"] = home_key(raw, cid) or home_of(parts)
            item["parts"], item["raw"] = parts, (lo, hi)
            item["pieces"] = {c: one_snap(*b) for c, b in parts.items()}
            item["cells"] = {}
            drawn.append((item, els, runs, pose_dicts))
        else:
            for k in ("open", "shut"):
                if k not in raw:
                    raise SpecError(f"door {cid}: no {k}")
            item["runs"] = [raw["shut"], raw["open"]]
            shut = pose_list(sh, [raw["shut"]], f"door {cid}")
            opened = pose_list(sh, [raw["open"]], f"door {cid}")
            slo, shi = bounds(sh, els, shut, turn, anchor)
            item["open_bounds"] = bounds(sh, els, opened, turn, anchor)
            item["open_groups"] = [bounds(sh, g, opened, turn, anchor) for g in gels] or [item["open_bounds"]]
            axis = int(np.argmin(shi - slo))
            shuts = [bounds(sh, g, shut, turn, anchor) for g in gels] or [(slo, shi)]
            gparts = [pieces_of(*b) for b in shuts]
            parts = merge_pieces(gparts)
            item["home"] = home_key(raw, cid) or home_of(parts)
            item["pieces"] = {c: pad_snap(*b) for c, b in parts.items()}
            item["shut"] = {c: [pad_snap(*g[c]) for g in gparts if c in g] for c in parts}
            item["depth"] = {c: min(float(np.min(g[c][1] - g[c][0])) for g in gparts if c in g) for c in parts}
            item["axis"] = axis
            item["leaf"] = {}
            for c in parts:
                item["leaf"][c] = []
                for g in gparts:
                    if c in g:
                        l, h = g[c]
                        ol = np.clip(np.floor(l + EPS).astype(int), 0, 16)
                        oh = np.clip(np.maximum(np.ceil(h - EPS).astype(int), ol + 1), 0, 16)
                        item["leaf"][c].append((ol, oh))
        out["items"].append(item)
    for cid, ids in wants.items():
        if not isinstance(ids, list) or not all(isinstance(i, str) and kinds.get(i) is not None and i != cid for i in ids):
            raise SpecError(f"control {cid}: exclusiveWith {ids!r} is not a list of other control ids")
        if ids and any(kinds[k] in ("part", "door") for k in (cid, *ids)):
            raise SpecError(f"control {cid}: exclusiveWith {ids!r} pairs a part or a door")
    for cid, door in inside.items():
        if not isinstance(door, str) or kinds[cid] != "door" or kinds.get(door) != "door" or door == cid:
            raise SpecError(f"control {cid}: within {door!r} is not a door set in another door")
    for cid, ids in around.items():
        if not isinstance(ids, list) or not all(isinstance(i, str) and kinds.get(i) is not None and i != cid and kinds[i] != "part" for i in ids):
            raise SpecError(f"control {cid}: cutAround {ids!r} is not a list of other control, instrument or door ids")
    by_id = {it["id"]: it for it in out["items"]}
    for cid, door in inside.items():
        if cid in by_id:
            by_id[cid]["within"] = door
    for cid, ids in around.items():
        if ids and cid in by_id:
            by_id[cid]["cut_around"] = list(ids)
    for cid, ids in wants.items():
        for i in ids:
            if cid in by_id and i in by_id:
                by_id[cid]["exclusive"].add(i)
                by_id[i]["exclusive"].add(cid)
    for item, els, runs, pose_dicts in drawn:
        if any(overlap((item["raw"][0] - NEAR, item["raw"][1] + NEAR), o["raw"]) for o in out["items"]
               if o is not item and o["kind"] != "door" and o.get("track") == item.get("track")):
            item["cells"] = own_cells(sh, els, runs, pose_dicts, turn, anchor)
            item["extent"] = extents_of(sh, [e for e in els if e.path in item["cells"]], pose_dicts, turn, anchor)
    for group in by_class(out["items"]):
        fine_snap(group)
    cut_by(out["items"])
    for group in by_class(out["items"]):
        cut_controls(group, parts_only=one)
    for it in out["items"]:
        if it["kind"] != "door" and it.get("track"):
            t = it.pop("tracked")
            order = poses.all_clips(sh)
            it["keys"] = {c: track_keys(sh, t["els"], c, turn, anchor)
                          for c in sorted(t["clips"], key=lambda c: order.index(c) if c in order else len(order))}
    return out


def door_openings(ctl: dict, masks: dict) -> None:
    """Fills each door's `opening` (cell -> voxel box) and `ctl["forb"]`. In each voxel column across the shut leaf's
    face the opening runs along the leaf's thinnest axis from the leaf outward on both sides to the first voxel of
    `masks` or the cell face; the leaf's own voxels are in it. A cell with several leaf boxes (a `fit` "elements" door)
    takes the union of their regions. The box is the bounding box of that region, and the forbidden mask is the region
    less the voxels of `masks`."""
    none = np.zeros((16, 16, 16), bool)
    for it in ctl["items"]:
        if it["kind"] != "door":
            continue
        it["opening"] = {}
        axis = it["axis"]
        for c, leaves in it["leaf"].items():
            kept = masks.get(c, none)
            region = np.zeros((16, 16, 16), bool)
            across = [i for i in range(3) if i != axis]
            for ol, oh in leaves:
                lo, hi = int(ol[axis]), int(oh[axis])
                for a in range(ol[across[0]], oh[across[0]]):
                    for b in range(ol[across[1]], oh[across[1]]):
                        idx = [slice(None)] * 3
                        idx[across[0]], idx[across[1]] = a, b
                        line = kept[tuple(idx)]
                        column = np.zeros(16, bool)
                        column[lo:hi] = True
                        t = lo - 1
                        while t >= 0 and not line[t]:
                            column[t] = True
                            t -= 1
                        t = hi
                        while t < 16 and not line[t]:
                            column[t] = True
                            t += 1
                        region[tuple(idx)] |= column
            blo, bhi = bbox_of(region)
            it["opening"][c] = (tuple(int(v) for v in blo), tuple(int(v) for v in bhi))
            ctl["forb"].setdefault(c, np.zeros((16, 16, 16), bool))[:] |= region & ~kept


def open_boxes(lo: np.ndarray, hi: np.ndarray, forb: dict, decl: set) -> tuple:
    """Cell -> boxes of a door leaf's open pose, fitted to the voxels it covers less the openings."""
    out = {}
    for c, (l, h) in pieces_of(lo, hi).items():
        if c not in decl:
            continue
        ol = np.clip(np.floor(l + EPS).astype(int), 0, 16)
        oh = np.clip(np.maximum(np.ceil(h - EPS).astype(int), ol + 1), 0, 16)
        mask = np.zeros((16, 16, 16), bool)
        mask[slices((ol, oh))] = True
        f = forb.get(c, np.zeros((16, 16, 16), bool))
        mask &= ~f
        boxes, _ = fit(mask, np.zeros((16, 16, 16), bool))
        out[c] = sorted({snap(b, f) for b in boxes})
    return out


def struct_cells(cells: dict) -> list:
    """The structure-voxel boxes of cell-local `cells` (cell -> boxes)."""
    return [(np.array(lo, float) + 16 * np.array(c), np.array(hi, float) + 16 * np.array(c)) for c, boxes in cells.items() for lo, hi in boxes]


def cut_around(ctl: dict, opens: dict) -> None:
    """Carves the boxes of each row with `cut_around` around the named rows' boxes as they were made: a door's `shut`
    and its open boxes in `opens` (id -> cell -> boxes), a control's, instrument's or part's `struct` and `cut`. A named
    row is never cut by this one, and a control's piece that holds no cell it draws is dropped as in `cut_controls`."""
    by_id = {it["id"]: it for it in ctl["items"]}
    shut = {i: struct_cells(it["shut"]) for i, it in by_id.items() if it["kind"] == "door"}
    ajar = {i: struct_cells(opens[i]) for i in shut}
    solid = {i: struct_boxes(it) for i, it in by_id.items() if it["kind"] != "door"}
    done = {}
    for it in ctl["items"]:
        names = [n for n in it.get("cut_around", []) if n in by_id]
        if not names:
            continue
        if it["kind"] == "door":
            done[it["id"]] = (split_cells([b for x in shut[it["id"]] for b in carve(x, [c for n in names for c in shut.get(n, solid.get(n))])]),
                              split_cells([b for x in ajar[it["id"]] for b in carve(x, [c for n in names for c in ajar.get(n, solid.get(n))])]))
            continue
        cutters = [c for n in names for c in (solid[n] if n in solid else shut[n] + ajar[n])]
        pts = centres(it["cells"])
        raws = [r for _, r in it["groups"]] if "groups" in it else [it["raw"]]
        boxes = struct_boxes(it)
        held = [(int(inside(pts, b).sum()), b, r) for x, r in zip(boxes if "groups" in it else boxes * len(raws), raws) for b in carve(x, cutters)]
        held = [h for h in held if h[0]] if len(pts) else [h for h in held if overlap(h[1], h[2])]
        keep = sorted(sorted(held, key=lambda h: (-h[0], tuple(h[1][0]), tuple(h[1][1])))[:CONTROL_BOXES], key=lambda h: (tuple(h[1][0]), tuple(h[1][1])))
        done[it["id"]] = [h[1] for h in keep]
    for i, got in done.items():
        if by_id[i]["kind"] == "door":
            by_id[i]["shut"], opens[i] = got
        else:
            by_id[i]["struct"] = got
            by_id[i]["cut"] = split_cells(got)


def unclaimed_controls(sh: Shape, claimed: set, ignore: list) -> list:
    """Paths of elements some clip moves, named like a control, that no control or ignoreControls entry claims."""
    keyed: set = set()
    for c in poses.all_clips(sh):
        keyed |= poses.moving(sh, c)
    return [bare(e.path) for e in sh.walk() if e.name in keyed and CONTROL_WORDS.search(e.name)
            and bare(e.path) not in claimed and not any(matches(e.path, i["element"]) for i in ignore)]


def undeclared_interactables(sh: Shape, exclude, claimed: set, ignore: list) -> list:
    """Paths of the elements the game draws (or whose subtree it draws) named like an instrument or a work place that
    no control, door or instrument names and no ignoreControls entry excuses, less any whose ancestor is listed."""
    shown = [bare(e.path) for e in drawn(sh, exclude)]
    found = sorted(bare(e.path) for e in sh.walk() if INTERACT_WORDS.search(e.name) and bare(e.path) not in claimed
                   and not any(matches(e.path, i["element"]) for i in ignore)
                   and any(p == bare(e.path) or p.startswith(bare(e.path) + "/") for p in shown))
    return [p for p in found if not any(p.startswith(q + "/") for q in found)]


def cap_base(boxes: list, cap: int, clear: list, disjoint: bool = False) -> list:
    """`boxes` (voxel (lo, hi) pairs, the selection boxes with no id of one cell) joined down to `cap`: while more
    remain, the pair whose joined bounding box adds the least volume and overlaps no box of `clear` (with `disjoint`,
    nor another of `boxes`) is joined, a box the join holds dropped; when no pair may join, the box of least volume is
    dropped. Returns them sorted; `boxes` itself, sorted, when `cap` or fewer."""
    out = sorted(boxes)
    size = lambda b: float(np.prod(np.subtract(b[1], b[0])))
    while len(out) > cap:
        best = None
        for i, j in itertools.combinations(range(len(out)), 2):
            lo = tuple(plain(min(p, q)) for p, q in zip(out[i][0], out[j][0]))
            hi = tuple(plain(max(p, q)) for p, q in zip(out[i][1], out[j][1]))
            if any(overlap((lo, hi), c) for c in clear):
                continue
            if disjoint and any(overlap((lo, hi), out[k]) for k in range(len(out)) if k not in (i, j)):
                continue
            key = (size((lo, hi)) - size(out[i]) - size(out[j]), lo, hi)
            if best is None or key < best[0]:
                best = (key, i, j)
        if best is None:
            gone = min(out, key=lambda b: (size(b), b))
            out = [b for b in out if b != gone]
            continue
        joined = best[0][1:]
        out = sorted(nested_out([b for k, b in enumerate(out) if k not in best[1:]] + [joined]))
    return out


def reach_clear(box: tuple, control: tuple) -> tuple:
    """The voxel `control` box extended through the side of `box` it stands nearest, so that what is cut away leaves
    the control's outward face open; the lower axis, then the lower side, on a tie. A side the control already
    touches is passed over; `control` itself when it touches all six or shares no volume with `box`."""
    if not overlap(box, control):
        return control
    best = None
    for k in range(3):
        for hi_side in (False, True):
            gap = box[1][k] - control[1][k] if hi_side else control[0][k] - box[0][k]
            if gap > EPS and (best is None or (gap, k, hi_side) < best[0]):
                best = ((gap, k, hi_side), k, hi_side)
    if best is None:
        return control
    _, k, hi_side = best
    lo, hi = list(control[0]), list(control[1])
    if hi_side:
        hi[k] = max(hi[k], box[1][k])
    else:
        lo[k] = min(lo[k], box[0][k])
    return (tuple(lo), tuple(hi))


def clip_clear(box: tuple, clear: list) -> list:
    """The voxel `box` cut into pieces that overlap no box of `clear`: each box of `clear` it overlaps leaves the
    fewest slabs around it (of those, the order of axes keeping the largest slab), the cut running through that box
    only. Returns the pieces sorted; `[box]` when none overlaps."""
    size = lambda b: float(np.prod(np.subtract(b[1], b[0])))
    pieces = [box]
    for c in clear:
        out = []
        for p in pieces:
            if not overlap(p, c):
                out.append(p)
                continue
            best = None
            for order in itertools.permutations(range(3)):
                rest, slabs = p, []
                for k in order:
                    lo, hi = rest
                    if c[0][k] > lo[k]:
                        slabs.append((lo, tuple(c[0][k] if i == k else v for i, v in enumerate(hi))))
                        lo = tuple(c[0][k] if i == k else v for i, v in enumerate(lo))
                    if c[1][k] < hi[k]:
                        slabs.append((tuple(c[1][k] if i == k else v for i, v in enumerate(lo)), hi))
                        hi = tuple(c[1][k] if i == k else v for i, v in enumerate(hi))
                    rest = (lo, hi)
                key = (len(slabs), -max(map(size, slabs), default=0.0), sorted(slabs))
                if best is None or key < best:
                    best = key
            out += best[2]
        pieces = out
    return sorted(pieces)


def apply_controls(ctl: dict, fitted: dict, decl: set, owner: dict | None = None, collision: dict | None = None,
                   disjoint: bool = False, cell_box: bool = False) -> tuple:
    """(extra, touches, bars): per declared cell the keys the controls add to its entry (selectionBoxes, controls,
    doors), each control's undeclared touched cells, and the open and shut boxes by cell for the overlay. `fitted` maps
    cells to the boxes fitted with the control boxes forbidden, None for the full cube; a cell holding a control box
    writes them followed by the control boxes. A control box or a door's shut, open and opening boxes in a cell of
    `owner` (overhang cell -> owning cell) are written in the owner's frame, past 0..16. A part's boxes in a cell, its
    own and the overhang pieces hanging into it, are joined into one box over their bounds, which is cut into pieces
    clear of the cell's other control boxes it overlaps and of the way out from each to the joined box's face (`reach_clear`,
    `clip_clear`) and written after them. When any item is a part,
    every declared cell writes selectionBoxes as its control and part boxes only (none when it holds none) and the
    base boxes are left out. `collision` maps cells to their collision boxes (None the full cube): a cell whose
    collision is [] and that holds no control box writes `selectionBoxes: []`. A cell writes at most MAX_BOXES
    selection boxes with no id, a cell holding a door's boxes as many as its collision boxes when that is more; past
    that its base boxes are joined clear of its control boxes and door openings (`cap_base`, `disjoint` for a oneCell
    block, whose base boxes never overlap) and written, `fitted` changed in place. With `cell_box` a cell's one base box
    is cut into pieces clear of its control boxes and of the way out from each to the cell box's face
    (`reach_clear`, `clip_clear`), `fitted` changed in place, and written as
    its selection when the cell has several collision boxes and no control box."""
    owner = owner or {}
    collision = collision or {}
    extra = {c: {} for c in decl}
    touches: dict = {}
    bars = {"selection": [], "open": [], "shut": []}
    opens: dict = {}
    for it in ctl["items"]:
        if it["kind"] == "door":
            opens[it["id"]] = {}
            for olo, ohi in it["open_groups"]:
                for c, found in open_boxes(olo, ohi, ctl["forb"], decl | set(owner)).items():
                    opens[it["id"]][c] = sorted(set(opens[it["id"]].get(c, [])) | set(found))
    if any("cut_around" in it for it in ctl["items"]):
        cut_around(ctl, opens)
    pieces: dict = {}
    for it in ctl["items"]:
        near = reached_cells(it)
        if it["kind"] == "door":
            for b in it["open_groups"]:
                near |= set(span(*b))
        touches[it["id"]] = sorted(near - decl, key=yzx)
        if it["kind"] != "door":
            for c, boxes in item_boxes(it).items() if not it.get("track") else ():
                home = c if c in decl else owner.get(c, it["home"] if it["kind"] != "part" else None)
                if home not in decl:
                    continue
                shift = 16 * (np.array(c) - np.array(home))
                for b in boxes:
                    b = tuple(tuple(plain(v + s) for v, s in zip(corner, shift)) for corner in b)
                    if it["kind"] == "part":
                        pieces.setdefault((it["id"], home), []).append(b)
                        continue
                    extra[home].setdefault("controls", []).append({"id": it["id"], "box": box_dict(*b)})
                    extra[home].setdefault("_sel", []).append(b)
            continue
        opened = opens[it["id"]]
        thin = sorted(it["open_bounds"][1] - it["open_bounds"][0])[1] <= THIN
        doors: dict = {}
        for c in sorted(set(it["pieces"]) | set(opened), key=yzx):
            home = c if c in decl else owner.get(c)
            if home not in decl:
                continue
            shift = 16 * (np.array(c) - np.array(home))

            def moved(b):
                return tuple(tuple(plain(v + s) for v, s in zip(corner, shift)) for corner in b)

            shut = [moved(b) for b in it["shut"].get(c, [])]
            opening = [moved(it["opening"][c])] if c in it["opening"] else []
            ajar = [moved(b) for b in opened.get(c, [])]
            door = doors.setdefault(home, {"control": it["id"], "opening": [], "open": [], "shut": [],
                                           "openCollides": not thin})
            if it.get("within"):
                door["within"] = it["within"]
            door["opening"] += [box_dict(*b) for b in opening]
            door["open"] += [box_dict(*b) for b in ajar]
            door["shut"] += [box_dict(*b) for b in shut]
            bars["shut"] += [(home, b) for b in shut]
            bars["open"] += [(home, b) for b in ajar]
        for home, door in doors.items():
            extra[home].setdefault("doors", []).append(door)
    rank = {it["id"]: it.get("rank", 0) for it in ctl["items"]}
    for (pid, home), found in sorted(pieces.items(), key=lambda kv: rank[kv[0][0]]):
        whole = (tuple(min(b[0][k] for b in found) for k in range(3)), tuple(max(b[1][k] for b in found) for k in range(3)))
        for b in clip_clear(whole, [reach_clear(whole, o) for o in extra[home].get("_sel", []) + extra[home].get("_part", []) if overlap(whole, o)]):
            extra[home].setdefault("controls", []).append({"id": pid, "box": box_dict(*b)})
            extra[home].setdefault("_part", []).append(b)
    named_only = any(it["kind"] == "part" for it in ctl["items"])
    full = [((0, 0, 0), (16, 16, 16))]
    for c, e in extra.items():
        sel = e.pop("_sel", []) + e.pop("_part", [])
        coll = full if collision.get(c) is None else collision[c]
        cap = base_cap(e, coll)
        base = fitted[c] if fitted.get(c) is not None else full
        if cell_box and len(base) == 1 and not named_only:
            base = fitted[c] = clip_clear(base[0], [reach_clear(base[0], b) for b in sel])
            if not sel and len(coll) > 1:
                e["selectionBoxes"] = [box_dict(*b) for b in base]
        if not named_only and len(base if sel else coll) > cap:
            base = fitted[c] = cap_base(base, cap, kept_clear(e, sel), disjoint)
            if not sel:
                e["selectionBoxes"] = [box_dict(*b) for b in base]
        if named_only:
            e["selectionBoxes"] = [box_dict(*b) for b in sel]
            bars["selection"] += [(c, b) for b in sel]
        elif sel:
            e["selectionBoxes"] = [box_dict(*b) for b in base + sel]
            bars["selection"] += [(c, b) for b in sel]
        elif coll == []:
            e["selectionBoxes"] = []
    return extra, touches, bars


def base_cap(entry: dict, collision: list) -> int:
    """The most selection boxes with no id a cell's `entry` may write: MAX_BOXES, or for a cell holding a door's boxes
    the count of its `collision` boxes when that is more."""
    return max(MAX_BOXES, len(collision)) if entry.get("doors") else MAX_BOXES


def kept_clear(entry: dict, sel: list) -> list:
    """The voxel boxes a join of a cell's base boxes stays clear of: its control boxes `sel` and the openings of the
    doors its `entry` holds."""
    return sel + [voxel_box(b) for d in entry.get("doors", []) for b in d["opening"]]


def voxel_box(b: dict) -> tuple:
    """A plan box (cell fractions) as a (lo, hi) pair of voxels."""
    return (tuple(plain(b[k] * 16) for k in ("x1", "y1", "z1")), tuple(plain(b[k] * 16) for k in ("x2", "y2", "z2")))


def unselected_boxes(entries: dict, collision: dict) -> dict:
    """Cell -> the collision boxes (voxels, None the full cube) of a declared cell that no selection box meets: neither
    one of its own nor one written past 0..16 in another cell. `entries` maps the declared cells to the keys they
    write; a cell without `selectionBoxes` is selected by its collision boxes. Cells with none are absent."""
    full = [((0, 0, 0), (16, 16, 16))]
    shift = lambda c, b: (np.add(b[0], 16 * np.array(c)), np.add(b[1], 16 * np.array(c)))
    boxes = lambda c: full if collision.get(c) is None else collision[c]
    picked = [shift(c, voxel_box(b) if "selectionBoxes" in e else b) for c, e in entries.items()
              for b in (e["selectionBoxes"] if "selectionBoxes" in e else boxes(c))]
    out = {}
    for c in entries:
        missed = [b for b in boxes(c) if not any(overlap(shift(c, b), s) for s in picked)]
        if missed:
            out[c] = missed
    return out


def track_plan(it: dict) -> dict:
    """The plan's `track` of a tracked control: its `box` at rest, the control's snapped box in voxels of the north frame
    from the min corner of cell (0, 0, 0), and its `keys` by clip, each {frame, box}: the drawn bounds at that frame
    padded by the rest box's margin on each face."""
    one = lambda lo, hi: dict(zip(("x1", "y1", "z1", "x2", "y2", "z2"), (round(float(v), 4) for v in (*lo, *hi))))
    boxes = struct_boxes(it)
    flo, fhi = np.min([b[0] for b in boxes], axis=0), np.max([b[1] for b in boxes], axis=0)
    plo, phi = flo - np.array(it["raw"][0], float), fhi - np.array(it["raw"][1], float)
    return {"box": one(flo, fhi),
            "keys": {c: [{"frame": f, "box": one(np.array(lo, float) + plo, np.array(hi, float) + phi)} for f, lo, hi in keys]
                     for c, keys in it["keys"].items()}}


def box_name(box) -> str:
    return "(" + ", ".join(f"{v:g}" for v in box[0]) + ")-(" + ", ".join(f"{v:g}" for v in box[1]) + ")"


def hidden_share(box, others, axis: int, sign: int) -> float:
    """Share of the area of `box`'s face on `axis` (sign +1 the high face, -1 the low one) that boxes of `others` lying
    wholly beyond that face cover in projection, on the 0.25 voxel grid."""
    lo, hi = np.array(box[0], float), np.array(box[1], float)
    a, b = (i for i in range(3) if i != axis)
    na, nb = int(round((hi[a] - lo[a]) * 4)), int(round((hi[b] - lo[b]) * 4))
    cover = np.zeros((na, nb), bool)
    for o_lo, o_hi in others:
        o_lo, o_hi = np.array(o_lo, float), np.array(o_hi, float)
        if (o_lo[axis] < hi[axis] - EPS) if sign > 0 else (o_hi[axis] > lo[axis] + EPS):
            continue
        ra = np.clip(np.round((np.array([o_lo[a], o_hi[a]]) - lo[a]) * 4), 0, na).astype(int)
        rb = np.clip(np.round((np.array([o_lo[b], o_hi[b]]) - lo[b]) * 4), 0, nb).astype(int)
        cover[ra[0]:ra[1], rb[0]:rb[1]] = True
    return float(cover.sum()) / (na * nb)


def thickness(a, b) -> float:
    """The least overlap of bounds `a` and `b` over the axes; zero or less when they do not meet."""
    return float(np.min(np.minimum(a[1], b[1]) - np.maximum(a[0], b[0])))


def shared_cells(a: dict, b: dict, ext_a: dict | None = None, ext_b: dict | None = None) -> tuple[int, list, list]:
    """(count, a paths, b paths): the 0.25-voxel cells two controls draw in common, given each one's `cells` (`own_cells`),
    and the elements of each side that draw them. With each side's `extents_of` bounds, two elements overlapping by
    less than SEAM on some axis meet at a seam and share no cell."""
    if not a or not b:
        return 0, [], []
    seam = lambda p, q: bool(ext_a and ext_b and p in ext_a and q in ext_b and thickness(ext_a[p], ext_b[q]) < SEAM)
    found = [(p, q, np.intersect1d(ka, kb)) for p, ka in a.items() for q, kb in b.items() if not seam(p, q)]
    found = [f for f in found if len(f[2])]
    if not found:
        return 0, [], []
    both = np.unique(np.concatenate([f[2] for f in found]))
    return len(both), [p for p in a if any(f[0] == p for f in found)], [q for q in b if any(f[1] == q for f in found)]


def cells_in(cells: dict, box) -> list:
    """Paths of the elements in `cells` (`own_cells`) that draw a 0.25-voxel cell whose centre lies in `box`, in
    structure voxels."""
    lo, hi = np.array(box[0], float), np.array(box[1], float)
    out = []
    for p, k in cells.items():
        c = (decode(k) + 0.5) / FINE
        if ((c >= lo) & (c <= hi)).all(axis=1).any():
            out.append(p)
    return out


FACES = (("top", 1, 1), ("+x", 0, 1), ("-x", 0, -1), ("+z", 2, 1), ("-z", 2, -1))


def hidden_faces(box, others) -> dict:
    """Face name (top, +x, -x, +z, -z) -> the share of `box`'s face that boxes of `others` wholly beyond it hide
    (`hidden_share`)."""
    return {name: hidden_share(box, others, axis, sign) for name, axis, sign in FACES}


def reached(shares: dict) -> bool:
    """True when the top or a side face has less than ONE_HIDDEN of its area hidden."""
    return min(shares.values()) < ONE_HIDDEN


def reach_failures(controls: dict, base, cells: dict | None = None, names: dict | None = None,
                   pairs: bool = True, reach: bool = True, parts: frozenset = frozenset(),
                   apart: frozenset = frozenset()) -> tuple[dict, list]:
    """(selection, failures) of a plan's selection boxes: `controls` maps control ids to their boxes, `base` lists the
    base boxes (named base0, base1, ...) or maps their names to them, `cells` maps control ids to their drawn cells
    (`own_cells`, empty for a control no other control's box comes near) and `names` maps them to their element refs.
    A failure names the boxes of two that overlap (with `pairs` False only those of which one is a control), with the
    elements of the control among them. Two controls whose boxes overlap while their drawn cells share some are nested
    by design, named with the elements on each side; two whose boxes overlap with no drawn cell in common fail when one
    box takes in the other's parts, naming them. A control whose top face and every horizontal side face have
    ONE_HIDDEN or more of their area hidden by the boxes in front of it fails, naming its elements; with `reach` False
    that check is left out. The ids in `parts` are boxes that only count in the plain overlap check: never nested,
    taken in or unreached. `apart` holds the frozenset pairs of ids that are never shown together: no overlap,
    nesting or hiding is reported between them."""
    named = {**controls, **(base if isinstance(base, dict) else {f"base{i}": b for i, b in enumerate(base)})}
    cells, names = cells or {}, names or {}
    fails = []
    keys = list(named)
    for i, j in itertools.combinations(range(len(keys)), 2):
        ka, kb = keys[i], keys[j]
        a, b = named[ka], named[kb]
        if not (pairs or ka in controls or kb in controls) or not overlap(a, b) or frozenset((ka, kb)) in apart:
            continue
        if ka in controls and kb in controls and ka not in parts and kb not in parts:
            n, in_a, in_b = shared_cells(cells.get(ka, {}), cells.get(kb, {}))
            if n:
                fails.append(f"{ka} and {kb} are nested by design: their drawn voxels share {n / FINE ** 3:g} voxels, "
                             f"{ka} by {', '.join(in_a)} and {kb} by {', '.join(in_b)}")
                continue
            takes = [(x, y, cells_in(cells.get(y, {}), named[x])) for x, y in ((ka, kb), (kb, ka))]
            takes = [(x, y, inside) for x, y, inside in takes if inside]
            fails += [f"{x}'s box takes in {y}'s parts: {', '.join(inside)}" for x, y, inside in takes]
            if takes:
                continue
        fails.append(f"selection boxes overlap: {ka} {box_name(a)} and {kb} {box_name(b)}"
                     + "".join(f"; {k} elements {', '.join(names[k])}" for k in (ka, kb) if k in controls and k in names))
    for cid, box in controls.items():
        if reach and cid not in parts:
            fails += unreached(cid, box, hidden_faces(box, [named[k] for k in keys if k != cid and frozenset((cid, k)) not in apart]), names.get(cid, []))
    return named, fails


def unreached(cid: str, box, shares: dict, elements: list) -> list:
    """The one failure line of a control whose faces `shares` (`hidden_faces`) leave it out of reach, else none."""
    if reached(shares):
        return []
    return [f"{cid} {box_name(box)} cannot be reached from above or a side: top {shares['top']:.2f}, "
            + ", ".join(f"{k} {v:.2f}" for k, v in shares.items() if k != "top") + " of the face hidden"
            + f"; elements {', '.join(elements)}"]


def struct_boxes(it: dict) -> list:
    """The selection boxes of a control or instrument in structure voxels."""
    return it["struct"] if "struct" in it else hull_boxes(it)


def base_structure(fitted: dict) -> list:
    """[(cell, structure-voxel box)] of every base selection box, `fitted` the base boxes by cell (None the full cube)."""
    return [(c, (np.array(lo, float) + 16 * np.array(c), np.array(hi, float) + 16 * np.array(c)))
            for c, boxes in fitted.items() for lo, hi in (boxes if boxes is not None else [((0, 0, 0), (16, 16, 16))])]


def lost_parts(it: dict, items: list, parts: list = ()) -> dict:
    """Other control id -> sorted paths of the elements of `it` with a drawn cell that no box of `it` holds while a box
    of that other control does (the first in `items` order); a cell inside the box of an item of `items` or a part of `parts`
    that `it` names in `cutBy` is ceded to it and never lost; a cell `it` shares only at a seam (SEAM) with an element
    of the other, or within a quarter voxel of the other's bounds, is not lost. Under the id None the elements whose cells lie in no other box (cut off by
    CONTROL_BOXES)."""
    out: dict = {}
    ext = it.get("extent", {})
    for p, k in it["cells"].items():
        pts = centres({p: k})
        free = ~np.any([inside(pts, b) for b in struct_boxes(it)] or [np.zeros(len(pts), bool)], axis=0)
        ceded = [b for o in [*items, *parts] if o["id"] in it.get("cutBy", []) for b in struct_boxes(o)]
        free &= ~np.any([inside(pts, b) for b in ceded] or [np.zeros(len(pts), bool)], axis=0)
        for o in items:
            if o is it or not free.any() or apart(it, o):
                continue
            held = free & np.any([inside(pts, b) for b in struct_boxes(o)] or [np.zeros(len(pts), bool)], axis=0)
            oext = o.get("extent", {})
            for q in o["cells"]:
                if p in ext and q in oext and thickness(ext[p], oext[q]) < SEAM:
                    slack = inside(pts, (oext[q][0] - 1 / FINE, oext[q][1] + 1 / FINE))
                    held &= ~slack
                    free &= ~slack
            if held.any():
                out.setdefault(o["id"], set()).add(p)
            free &= ~held
        if free.any():
            out.setdefault(None, set()).add(p)
    return {k: sorted(v) for k, v in out.items()}


def structure_failures(ctl: dict, fitted: dict) -> list:
    """The failures of a multi-cell plan's selection boxes, measured in structure voxels: every control's and
    instrument's boxes (`struct_boxes`) joined across its cells, `fitted` the base boxes by cell (None the full cube).
    Two base boxes may overlap; doors are not counted. A control's boxes that overlap any other box fail, as do a
    control's parts that none of its boxes holds, named by element: lying in another control's box, they are nested by
    design when the two share drawn cells (`shared_cells`) and taken in otherwise. A control fails when every box of it
    has its top and each side ONE_HIDDEN or more hidden by other boxes (a box of its own does not hide it). Parts are
    only checked for plain overlap: a control on a part is no failure, a part never hides a control, and a part is never
    unreached. Controls that are `apart` are never compared, nor are the boxes of one `fit` "elements" row."""
    base = base_structure(fitted)
    return [f for group in by_class(ctl["items"]) for f in class_failures(group, [] if group[0].get("track") else base)]


def class_failures(items: list, base: list) -> list:
    """`structure_failures` of one class of controls (`by_class`), `base` the (cell, structure-voxel box) base boxes it is
    fitted against: none for the tracked class."""
    handles = [it for it in items if it["kind"] != "part"]
    pieces = {}
    for it in items:
        boxes = struct_boxes(it)
        for i, b in enumerate(boxes):
            pieces[it["id"] if len(boxes) == 1 else f"{it['id']}.{i}"] = (it, b)
    split = frozenset(frozenset((k, m)) for (k, (it, _)), (m, (o, _)) in itertools.combinations(pieces.items(), 2) if apart(it, o) or (it is o and "groups" in it))
    _, fails = reach_failures({k: b for k, (_, b) in pieces.items()}, {f"base{i}": b for i, (_, b) in enumerate(base)}, {k: it["cells"] for k, (it, _) in pieces.items()},
                              {k: it["elements"] for k, (it, _) in pieces.items()}, pairs=False, reach=False,
                              parts=frozenset(k for k, (it, _) in pieces.items() if it["kind"] == "part"), apart=split)
    for it in handles:
        for other, paths in lost_parts(it, handles, [o for o in items if o["kind"] == "part"]).items():
            if other is None:
                fails.append(f"{it['id']}'s boxes leave its parts uncovered: {', '.join(paths)}")
                continue
            o = next(o for o in handles if o["id"] == other)
            n, in_a, in_b = shared_cells(it["cells"], o["cells"], it.get("extent"), o.get("extent"))
            if n:
                fails.append(f"{other} and {it['id']} are nested by design: their drawn voxels share {n / FINE ** 3:g} voxels, "
                             f"{other} by {', '.join(in_b)} and {it['id']} by {', '.join(in_a)}")
            else:
                fails.append(f"{other}'s box takes in {it['id']}'s parts: {', '.join(paths)}")
    for it in handles:
        theirs = [b for o, b in pieces.values() if o is not it and o["kind"] != "part" and not apart(it, o)] + [b for _, b in base]
        mine = [b for o, b in pieces.values() if o is it]
        shares = [(b, hidden_faces(b, theirs)) for b in mine]
        if shares and not any(reached(sh) for _, sh in shares):
            box, sh = min(shares, key=lambda t: min(t[1].values()))
            fails += unreached(it["id"], box, sh, it["elements"])
    return fails


def carve_control(it: dict, prism) -> list | None:
    """The boxes of control `it` (structure voxels) cut around `prism`, only the pieces holding a cell the control draws
    kept (those meeting its part bounds when it draws none); None when no box meets the prism or when the cut leaves a
    cell that a box of `it` held in none."""
    boxes = struct_boxes(it)
    if not any(overlap(b, prism) for b in boxes):
        return None
    pts = centres(it["cells"])
    cut = [piece for b in boxes for piece in (carve(b, [prism]) if overlap(b, prism) else [b])]
    if len(pts):
        cut = [b for b in cut if inside(pts, b).any()]
        had = np.any([inside(pts, b) for b in boxes], axis=0)
        if (had & ~np.any([inside(pts, b) for b in cut] or [np.zeros(len(pts), bool)], axis=0)).any():
            return None
    else:
        cut = [b for b in cut if overlap(b, it["raw"])]
    return cut


def trim_base(ctl: dict, fitted: dict) -> list:
    """Cuts the base selection boxes `fitted` (cell -> cell-local boxes, None the full cube; changed in place) so that
    each control the boxes leave out of reach (`structure_failures`) is reached. The faces of its boxes are tried, the
    one that other controls' boxes hide least first: the base boxes wholly beyond the face are cut by guillotine cuts to
    stop at its plane over the face's area (the base cover may lose those voxels), and where the control is still
    hidden the boxes of larger controls (placed later by `cut_controls`) wholly beyond the face are cut the same way
    where `carve_control` loses none of their drawn cells; their `struct` and `cut` are replaced in place. The first
    face that leaves the control reached is kept; when none does, the base cut of the first face stands. A smaller
    control's boxes are never cut. Returns one line per control trimmed, naming the face and the base boxes and larger
    controls' boxes cut. Parts are left out: none is trimmed for, cut, or counted as hiding a control. A control
    `apart` from another neither counts it as hiding nor cuts its boxes."""
    items = [it for it in ctl["items"] if it["kind"] not in ("door", "part") and not it.get("track")]
    base = base_structure(fitted)
    done, changed = [], set()
    for n, it in enumerate(items):
        mine = struct_boxes(it)
        theirs = [b for o in items if o is not it and not apart(it, o) for b in struct_boxes(o)]
        if not mine or any(reached(hidden_faces(b, theirs + [x for _, x in base])) for b in mine):
            continue
        faces = sorted(((share, k, b, name) for b in mine for k, (name, share) in enumerate(hidden_faces(b, theirs).items())),
                       key=lambda t: (t[0], t[1]))
        tried = []
        for _, _, box, name in faces:
            axis, sign = next((a, s) for n_, a, s in FACES if n_ == name)
            lo, hi = np.array(box[0], float), np.array(box[1], float)
            plane = hi[axis] if sign > 0 else lo[axis]
            prism = (lo.copy(), hi.copy())
            prism[0][axis], prism[1][axis] = (plane, plane + 1e4) if sign > 0 else (plane - 1e4, plane)
            beyond = lambda blo, bhi: (blo[axis] >= plane - EPS) if sign > 0 else (bhi[axis] <= plane + EPS)
            cut, kept, touched = 0, [], set()
            for c, (blo, bhi) in base:
                if beyond(blo, bhi) and overlap((blo, bhi), prism):
                    kept += [(c, piece) for piece in carve((blo, bhi), [prism])]
                    touched.add(c)
                    cut += 1
                else:
                    kept.append((c, (blo, bhi)))
            line = [f"{it['id']}: {cut} base boxes cut back to the {name} face {box_name(box)}"] if cut else []
            tried.append((kept, touched, line, {}))
            if any(reached(hidden_faces(b, theirs + [x for _, x in kept])) for b in mine):
                break
            swaps = {}
            for o_n, o in enumerate(items):
                if o is it or apart(it, o) or o.get("rank", o_n) <= it.get("rank", n):
                    continue
                wholly = [b for b in struct_boxes(o) if beyond(*b)]
                pieces = carve_control({**o, "struct": wholly}, prism) if wholly else None
                if pieces is not None:
                    boxes = sorted([b for b in struct_boxes(o) if not beyond(*b)] + pieces, key=lambda b: (tuple(b[0]), tuple(b[1])))
                    if 0 < len(boxes) <= CONTROL_BOXES:
                        swaps[o["id"]] = boxes
            if not swaps:
                continue
            now = [b for o in items if o is not it and not apart(it, o) for b in swaps.get(o["id"], struct_boxes(o))]
            if any(reached(hidden_faces(b, now + [x for _, x in kept])) for b in mine):
                tried[-1] = (kept, touched, line + [f"{it['id']}: boxes of {i} cut back to the {name} face {box_name(box)}" for i in swaps], swaps)
                break
        else:
            tried = tried[:1]
        base, touched, line, swaps = tried[-1]
        changed |= touched
        done += line
        for o in items:
            if o["id"] in swaps:
                o["struct"] = swaps[o["id"]]
                o["cut"] = split_cells(o["struct"])
    for c in changed:
        fitted[c] = sorted((tuple(plain(v) for v in lo - 16 * np.array(c)), tuple(plain(v) for v in hi - 16 * np.array(c)))
                           for k, (lo, hi) in base if k == c)
    return done


def uncovered_by(collidable: dict, bare_vox: dict, space, thin_paths: set = frozenset()) -> dict:
    """Cell -> sorted bare paths of the colliding elements that have a voxel in the cell's `bare_vox` mask; cells
    whose mask is empty are absent. `space` is as for `place`."""
    out = {c: set() for c, m in bare_vox.items() if m.any()}
    if not out:
        return {}
    for p, k in collidable.items():
        for c, m in place(k, space, k if p in thin_paths else None).items():
            if c in out and (m & bare_vox[c]).any():
                out[c].add(bare(p))
    return {c: sorted(v) for c, v in out.items()}


def box_keys(boxes, extra: dict) -> dict:
    """The entry keys a cell's boxes and controls write: collisionBoxes (absent for the full cube), then the control
    keys."""
    out = {} if boxes is None else {"collisionBoxes": [box_dict(*b) for b in boxes]}
    out.update({k: extra[k] for k in ("selectionBoxes", "controls", "doors", "particleCollisionBoxes") if k in extra})
    return out


def unnorth(p: np.ndarray, turn: int, anchor) -> np.ndarray:
    return north(p + 16 * np.array(anchor), (360 - turn) % 360, [0, 0, 0])


def overlay_elements(groups: dict, turn: int, anchor) -> list:
    """Edge-bar elements, in the copy's own frame, for boxes given as {texture key: [(cell, (lo, hi))]}."""
    els = []
    for key, items in groups.items():
        for n, (c, (lo, hi)) in enumerate(items):
            o = 16 * np.array(c)
            corners = np.array([[x, y, z] for x in (lo[0], hi[0]) for y in (lo[1], hi[1]) for z in (lo[2], hi[2])]) + o
            a, b = geom.aabb(unnorth(corners.astype(float), turn, anchor))
            bars = []
            for ax in range(3):
                i, j = [k for k in range(3) if k != ax]
                for ci in (a[i], b[i] - BAR):
                    for cj in (a[j], b[j] - BAR):
                        f, t = a.copy(), b.copy()
                        f[i], t[i], f[j], t[j] = ci, ci + BAR, cj, cj + BAR
                        bars.append(cube(f"{key}{n}x{len(bars)}", [float(v) for v in f], [float(v) for v in t], key))
            els += bars
    return els


def write_overlay(path, copy_path: Path, groups: dict, turn: int, anchor) -> None:
    d = json.loads(copy_path.read_text(encoding="utf-8"))
    d.setdefault("textures", {}).update(OVERLAY_TEX)
    if "boxbase" in groups:
        d["textures"]["boxbase"] = OVERLAY_BASE_TEX
    out = compose(d, extra=overlay_elements(groups, turn, anchor))
    Path(path).parent.mkdir(parents=True, exist_ok=True)
    Path(path).write_text(json.dumps(out, indent=1), encoding="utf-8")


def exmods_root(arg: str | None) -> Path:
    """The tree root: `arg`, else VSSHAPE_EXMODS, else the nearest folder holding exmod.json, from the working
    directory up. Raises SpecError when none of them names one."""
    named = arg or os.environ.get("VSSHAPE_EXMODS")
    if named:
        return Path(named)
    here = Path.cwd()
    for d in (here, *here.parents):
        if (d / "exmod.json").is_file():
            return d
    raise SpecError(f"no exmod.json in or above {here}: pass --exmods DIR")


def named_path(root: Path, rel: str) -> str:
    """`rel` as a plan names it: an absolute path under the tree root `root` is relative to it, and any other path is
    returned unchanged."""
    path = Path(rel)
    top = Path(root).absolute()
    return path.relative_to(top).as_posix() if path.is_absolute() and path.is_relative_to(top) else rel


def load_spec(path) -> dict:
    try:
        spec = json.loads(Path(path).read_text(encoding="utf-8"))
    except (OSError, ValueError) as ex:
        raise SpecError(f"spec {path}: {ex}")
    if "copy" not in spec:
        raise SpecError(f"spec {path}: no copy")
    return spec


def default_out(spec: dict, root: Path) -> Path | None:
    return root / spec["out"] if spec.get("out") else None


def tool_sha() -> str:
    try:
        r = subprocess.run(["git", "-C", str(Path(__file__).parent), "rev-parse", "--short", "HEAD"],
                           capture_output=True, text=True, timeout=10)
        return r.stdout.strip() or "unknown"
    except (OSError, subprocess.SubprocessError):
        return "unknown"


def overhang_of(spec: dict) -> tuple[dict, dict]:
    """(owner, cells): the spec's `overhang` entries as overhang cell -> owning cell, and owning cell -> its overhang
    cells. Raises SpecError for a malformed entry or a cell given twice."""
    owner: dict = {}
    for o in spec.get("overhang", []):
        into = cell_of(o.get("into"), "overhang into")
        if not o.get("cells"):
            raise SpecError(f"overhang: an entry needs cells and into: {o}")
        for raw in o["cells"]:
            c = cell_of(raw, "overhang cell")
            if c == into or c in owner:
                raise SpecError(f"overhang: cell {c} is the owner or given twice")
            owner[c] = into
    return owner, {into: sorted([c for c, i in owner.items() if i == into], key=yzx) for into in set(owner.values())}


def fold_overhang(codes: dict, owner: dict) -> dict:
    """`codes` (leaf path -> cube codes) without the cubes lying in an overhang cell of `owner`."""
    out = {}
    for path, k in codes.items():
        if len(k) and owner:
            cell, drop = decode(k) // CUBES, np.zeros(len(k), bool)
            for c in owner:
                drop |= (cell == c).all(axis=1)
            k = k[~drop]
        out[path] = k
    return out


def overhang_boxes(codes: np.ndarray, owner: dict, into: tuple, gaps: dict | None = None) -> list:
    """The collision boxes, in voxels of the cell `into`, of the voxels of `codes` lying in the overhang cells that
    `into` owns. With `gaps` (cell -> mask of control gaps or door openings), the boxes keep clear of the masked
    voxels of the owned cells. Raises SpecError when a voxel is more than OVERHANG_MAX past the cell's face."""
    vox = drawn_voxels(codes)
    if not len(vox):
        return []
    vox = vox[[owner.get(tuple(int(v) for v in c)) == into for c in vox // 16]] - 16 * np.array(into)
    if not len(vox):
        return []
    depth = int(np.maximum(np.maximum(-vox, vox - 15), 0).max())
    if depth > OVERHANG_MAX:
        raise SpecError(f"overhang into {list(into)}: a voxel is {depth} past the cell face, the most is {OVERHANG_MAX}")
    lo = np.floor(np.minimum(vox.min(axis=0), 0) / BOX_GRID) * BOX_GRID
    top = np.ceil(np.maximum(vox.max(axis=0) + 1, 16) / BOX_GRID) * BOX_GRID
    origin = tuple(int(v) for v in lo)
    mask = np.zeros(tuple(int(v) for v in top - lo), bool)
    mask[tuple((vox - lo.astype(int)).T)] = True
    forb = np.zeros_like(mask)
    for oc, g in (gaps or {}).items():
        if owner.get(oc) != into:
            continue
        at = 16 * (np.array(oc) - np.array(into)) - lo.astype(int)
        a0 = np.maximum(at, 0)
        a1 = np.minimum(at + 16, forb.shape)
        if (a1 <= a0).any():
            continue
        g0, g1 = a0 - at, a1 - at
        forb[a0[0]:a1[0], a0[1]:a1[1], a0[2]:a1[2]] |= g[g0[0]:g1[0], g0[1]:g1[1], g0[2]:g1[2]]
    boxes = cell_boxes(mask & ~forb, forb, MAX_BOXES)[0]
    return shifted(boxes, origin)


def row_box(b: dict) -> tuple:
    """The (lo, hi) corners of a row's box dict, in cell fractions."""
    return (b["x1"], b["y1"], b["z1"]), (b["x2"], b["y2"], b["z2"])


def row_dict(lo, hi) -> dict:
    return dict(zip(("x1", "y1", "z1", "x2", "y2", "z2"), (float(v) for v in (*lo, *hi))))


def reach_split(c: tuple, lo, hi, decl: set) -> list:
    """[(cell, lo, hi)] the box (lo, hi), in cell fractions of the declared cell `c`, written one piece per declared cell
    whose face it crosses: the part past a face whose neighbour is in `decl` moves to that neighbour, in its frame, and
    is cut again at its own faces. A part past a face with no declared neighbour stays in the piece it hangs from. The
    first piece is in `c`."""
    out, todo = [], [(c, list(lo), list(hi))]
    while todo:
        cell, a, b = todo.pop(0)
        for k in range(3):
            for side, edge in ((-1, 0), (1, 1)):
                if not a[k] < edge < b[k]:
                    continue
                n = tuple(v + side if i == k else v for i, v in enumerate(cell))
                if n not in decl:
                    continue
                beyond_a, beyond_b = list(a), list(b)
                if side < 0:
                    beyond_a[k], beyond_b[k], a[k] = a[k] + 1, 1, 0
                else:
                    beyond_a[k], beyond_b[k], b[k] = 0, b[k] - 1, 1
                todo.append((n, beyond_a, beyond_b))
        out.append((cell, tuple(a), tuple(b)))
    return out


def past_axes(lo, hi) -> int:
    """How many axes a box in cell fractions lies past 0..1 on."""
    return sum(1 for a, b in zip(lo, hi) if a < 0 or b > 1)


def reach_pieces(extra: dict, decl: set, base: dict) -> list:
    """Writes each selection, control and door box of the rows `extra` (cell -> row keys) that crosses a face of its
    cell into every declared neighbour it crosses into, same id, the box cut at the face on every axis it crosses; the
    row keeps the part inside its cell and the part past a face with no declared neighbour. A neighbour row without
    selectionBoxes starts them from `base` (cell -> the box dicts it selects as). Returns one failure per box left past
    0..1 on two axes, which a ray crossing only the cells that hold it cannot reach."""
    pending: dict = {}

    def split(c, b):
        pieces = reach_split(c, *row_box(b), decl)
        for n, lo, hi in pieces[1:]:
            yield n, row_dict(lo, hi)
        yield pieces[0][0], row_dict(pieces[0][1], pieces[0][2])

    for c in sorted(extra, key=yzx):
        row = extra[c]
        if "selectionBoxes" in row:
            kept = []
            for b in row["selectionBoxes"]:
                for n, piece in split(c, b):
                    (kept if n == c else pending.setdefault((n, "sel"), [])).append(piece)
            row["selectionBoxes"] = kept
        if "controls" in row:
            kept = []
            for k in row["controls"]:
                for n, piece in split(c, k["box"]):
                    (kept if n == c else pending.setdefault((n, "ctl"), [])).append({"id": k["id"], "box": piece})
            row["controls"] = kept
        for d in row.get("doors", []):
            for leaf in ("opening", "open", "shut"):
                kept = []
                for b in d[leaf]:
                    for n, piece in split(c, b):
                        if n == c:
                            kept.append(piece)
                        else:
                            pending.setdefault((n, "door"), []).append((d, leaf, piece))
                d[leaf] = kept
    for (n, what), found in sorted(pending.items(), key=lambda kv: (yzx(kv[0][0]), kv[0][1])):
        row = extra[n]
        if what == "sel":
            row.setdefault("selectionBoxes", list(base[n]))
            row["selectionBoxes"] += [b for b in found if b not in row["selectionBoxes"]]
        elif what == "ctl":
            row["controls"] = row.get("controls", []) + [k for k in found if k not in row.get("controls", [])]
        else:
            for d, leaf, piece in found:
                door = next((x for x in row.setdefault("doors", []) if x["control"] == d["control"]), None)
                if door is None:
                    door = {"control": d["control"], "opening": [], "open": [], "shut": [], "openCollides": d["openCollides"]}
                    row["doors"].append(door)
                if piece not in door[leaf]:
                    door[leaf].append(piece)
    out = []
    for c in sorted(extra, key=yzx):
        row = extra[c]
        held = [("selection box", None, b) for b in row.get("selectionBoxes", [])]
        held += [("control box", k["id"], k["box"]) for k in row.get("controls", [])]
        held += [(f"door {leaf}", d["control"], b) for d in row.get("doors", []) for leaf in ("opening", "open", "shut") for b in d[leaf]]
        for what, cid, b in held:
            if past_axes(*row_box(b)) > 1:
                out.append(f"{what}{' of ' + cid if cid else ''} in {list(c)} lies past the cell on two axes: {[round(v * 16, 3) for v in (*row_box(b)[0], *row_box(b)[1])]} voxels")
    return list(dict.fromkeys(out))


def build(spec: dict, root: Path) -> dict:
    copy_path = root / spec["copy"]
    try:
        sh = Shape.load(copy_path)
    except (OSError, ValueError) as ex:
        raise SpecError(f"copy {copy_path}: {ex}")
    frame = spec.get("frame", {})
    turn, anchor = int(frame.get("turn", 0)), [int(v) for v in frame.get("anchor", [0, 0, 0])]
    if turn not in (0, 90, 180, 270):
        raise SpecError(f"frame turn {turn} is not a quarter turn")
    exclude = spec.get("exclude", ["Items"])
    reach = spec.get("reach", [])
    paths = {bare(e.path) for e in sh.walk()}
    for r in reach:
        if bare(r["element"]) not in paths:
            raise SpecError(f"reach: no element {r['element']}")
    runs = spec.get("sweep") or ["rest"] + poses.all_clips(sh)
    try:
        rest, swept = sweep_cubes(sh, exclude, runs, turn, anchor)
    except KeyError as ex:
        raise SpecError(f"sweep: {ex}")
    owner, owned = overhang_of(spec)
    collide_whole = {}
    whole = swept
    swept, rest = fold_overhang(swept, owner), fold_overhang(rest, owner)
    gold = None
    if spec.get("golden"):
        try:
            gold = golden_entries(root / spec["golden"], spec.get("attr"))
        except (OSError, ValueError, KeyError) as ex:
            raise SpecError(f"golden {spec['golden']}: {ex!r}")
    forced = forced_of(gold or {}, spec.get("ports"))
    hosted = {cell_of(c, "host") for c in spec.get("host", [])}
    reserved = {}
    for r in spec.get("reserved", []):
        if not r.get("glyph"):
            raise SpecError(f"reserved: an entry needs a cell and a glyph: {r}")
        reserved[cell_of(r.get("cell"), "reserved cell")] = r["glyph"]
    forced.update({c: ({}, g) for c, g in reserved.items() if c not in forced})
    ignore = spec.get("ignoreControls", [])
    for i in ignore:
        if not i.get("element") or not i.get("reason"):
            raise SpecError(f"ignoreControls: an entry needs element and reason: {i}")
    one = bool(spec.get("oneCell"))
    if one and any(spec.get(k) for k in ("golden", "ports", "claim", "feet", "host", "reserved")):
        raise SpecError("oneCell: a one-cell block declares no other cell, so golden, ports, claim, feet, host and reserved do not apply")
    ctl = prepare_controls(sh, spec, turn, anchor, exclude)
    for it in ctl["items"]:
        it["home"] = owner.get(it["home"], it["home"])
        if it["kind"] != "part":
            forced.setdefault(it["home"], ({}, it["glyph"]))
    if one and owner:
        raise SpecError("oneCell: a one-cell block has no cell to overhang, so overhang does not apply")
    stray = set(owner) & (set(forced) | hosted | {cell_of(c, "claim") for c in spec.get("claim", []) + spec.get("feet", [])})
    if stray:
        raise SpecError(f"overhang: cells {sorted(stray, key=yzx)} are a port, host, reserved, claim, feet or home cell")
    claimed = {c for it in ctl["items"] if it["kind"] != "part" for c in reached_cells(it) if handle_claims(it, c)} - set(owner)
    wanted = {cell_of(c, "claim") for c in spec.get("claim", [])} | {cell_of(c, "feet") for c in spec.get("feet", [])}
    empty = {c for c in wanted if c not in volumes(union(swept))}
    if empty:
        raise SpecError(f"claim or feet: cells {sorted(empty, key=yzx)} hold no drawn voxel")
    claimed |= wanted
    collidable = {p: k for p, k in swept.items() if bare(p) not in ctl["kept_out"]
                  and not any(matches(p, r) for r in spec.get("noCollide", []))}
    thin_paths = thin_leaves(sh, exclude) if one else set()
    thin = union({p: k for p, k in collidable.items() if p in thin_paths})
    space = one_space(union(collidable), thin, ctl) if one else None
    origin = np.array(space[0] if one else (0, 0, 0))
    shape = space[1] if one else (16, 16, 16)
    masks, none = place(union(collidable), space, thin), np.zeros(shape, bool)
    solid = volumes(union(swept))
    held = {c for c in masks if c not in hosted and c not in reserved and solid.get(c, 0.0) >= FLOOR}
    clash = hosted & (set(forced) | {(0, 0, 0)})
    if hosted & wanted:
        raise SpecError(f"claim or feet: cells {sorted(hosted & wanted, key=yzx)} are also host cells")
    if clash:
        raise SpecError(f"host: cells {sorted(clash, key=yzx)} are the principal, a port, a reserved cell or a control's home")
    info, decl, state = classify(swept, volumes(union(rest)), set(forced) | hosted | claimed | held, one, reach)
    for c in hosted:
        info[c]["band"], info[c]["declared"] = "host", False
    decl -= hosted
    used = accept_reach(info, state, swept, reach)
    parts_of(swept, info)
    floor = int(spec.get("floor", 0))
    for c, d in info.items():
        d["sunk"] = c[1] < floor
        d["sweptOnly"] = bool(d["declared"] and c != (0, 0, 0) and c not in forced and c not in claimed and d["rest"] < FLOOR)
        d["forced"] = sorted(forced[c][0]) if c in forced else None
        d.setdefault("accepted", None)
    door_openings(ctl, masks)
    gaps = control_gaps(ctl, masks, shape, origin, whole=True)
    boxes, overflow, uncovered, bare_vox, fitted, caps, left = {}, {}, {}, {}, {}, {}, {}
    for c in sorted(decl | hosted, key=yzx):
        mask, forb = masks.get(c, none), ctl["forb"].get(c, none)
        if one:
            caps[c], overflow[c] = ONE_MAX_BOXES, False
            boxes[c] = cover_boxes(mask, ONE_FILL)
            fitted[c], left[c] = base_boxes(mask & ~gaps[c], gaps[c]) if c in gaps else (boxes[c], 0)
        else:
            boxes[c], overflow[c], caps[c] = cell_fit(mask, forb)
            fitted[c] = cell_boxes(mask & ~gaps[c], forb | gaps[c], caps[c])[0] if c in gaps else boxes[c]
        cover = np.zeros(mask.shape, bool)
        for b in boxes[c] if boxes[c] is not None else [((0, 0, 0), mask.shape)]:
            cover[slices(b)] = True
        bare_vox[c] = mask & ~cover
    for c in boxes:
        boxes[c], fitted[c] = shifted(boxes[c], origin), shifted(fitted[c], origin)
    if owner:
        collide_whole = {p: k for p, k in whole.items() if bare(p) not in ctl["kept_out"]
                         and not any(matches(p, r) for r in spec.get("noCollide", []))}
        collide_all = union(collide_whole)
        openings = {c: m for c, m in ctl["forb"].items() if c in owner}
        none = np.zeros((16, 16, 16), bool)
        for into in owned:
            if into not in boxes:
                raise SpecError(f"overhang: into {list(into)} is not a declared cell")
            hung = overhang_boxes(collide_all, owner, into, openings)
            clear = overhang_boxes(collide_all, owner, into, {c: gaps.get(c, none) | openings.get(c, none)
                                                              for c in set(gaps) | set(openings)})
            for table, add in ((boxes, hung), (fitted, clear)):
                table[into] = (table[into] if table[into] is not None else [((0, 0, 0), (16, 16, 16))]) + add
    if spec.get("cellBox"):
        for c, fit_c in fitted.items():
            if fit_c:
                fitted[c] = [(tuple(min(b[0][k] for b in fit_c) for k in range(3)), tuple(max(b[1][k] for b in fit_c) for k in range(3)))]
    for c in reserved:
        boxes[c], overflow[c], fitted[c] = [], False, []
        bare_vox.pop(c, None)
    bare_vox.update({c: m for c, m in masks.items() if c not in boxes and c not in reserved})
    uncovered = {c: int(m.sum()) for c, m in bare_vox.items()}
    held_by = uncovered_by(collidable, bare_vox, space, thin_paths)
    trimmed = [] if one else trim_base(ctl, fitted)
    extra, touches, bars = apply_controls(ctl, fitted, decl, owner, boxes, one, bool(spec.get("cellBox")))
    one_plan, failures = None, []
    if not one:
        failures = structure_failures(ctl, fitted)
        failures += [f"{it['id']}: a tracked control cut into {len(it['struct'])} boxes by another tracked one"
                     for it in ctl["items"] if it["kind"] != "door" and it.get("track") and len(it.get("struct", [])) > 1]
        failures += reach_pieces(extra, decl, {c: [box_dict(*b) for b in (fitted[c] if fitted.get(c) is not None else [((0, 0, 0), (16, 16, 16))])] for c in decl})
    if one:
        home = (0, 0, 0)
        if not any(it["kind"] != "door" for it in ctl["items"]):
            vox = np.argwhere(masks[home]) if home in masks else []
            fitted[home] = [(tuple(int(v) for v in vox.min(0) + origin), tuple(int(v) for v in vox.max(0) + 1 + origin))] if len(vox) else []
            extra[home]["selectionBoxes"] = [box_dict(*b) for b in fitted[home]]
        one_plan = one_report(ctl, boxes[home], [] if any(it["kind"] == "part" for it in ctl["items"]) else fitted[home], masks[home] if home in masks else none, origin, left.get(home, 0))
        bars["base"] = [((0, 0, 0), b) for b in one_plan.pop("_base")]
    unselected = unselected_boxes({c: extra[c] for c in decl}, boxes)
    regions = {}
    for c, missed in unselected.items():
        regions[c] = np.zeros(shape, bool)
        for b in missed:
            lo, hi = (np.clip(v, 0, shape) for v in voxels_of(b, origin))
            regions[c][slices((lo, hi))] = True
    unselected_by = uncovered_by(collidable, regions, space, thin_paths)
    entries = []
    for c in sorted(decl - {(0, 0, 0)}, key=yzx):
        e = {"x": c[0], "y": c[1], "z": c[2]}
        if c in forced:
            e.update(forced[c][0])
        e.update(box_keys(boxes[c], extra[c]))
        entries.append(e)
    glyphs = {c: glyph(c, d, forced, d["sunk"], boxes.get(c) is not None) for c, d in info.items()}
    cells = [{"at": list(c), "glyph": glyphs[c], "band": d["band"],
              "volume": {"rest": round(d["rest"], 3), "swept": round(d["volume"], 3)},
              "reach": round(d["reach"], 3), "sunk": d["sunk"], "sweptOnly": d["sweptOnly"],
              "forced": d["forced"], "accepted": d["accepted"], "parts": d["parts"],
              "boxes": ("full" if boxes[c] is None else [box_dict(*b) for b in boxes[c]]) if c in boxes else None,
              "overflow": overflow.get(c, False), "maxBoxes": caps.get(c, MAX_BOXES),
              "uncovered": uncovered.get(c, 0), **({"uncoveredBy": held_by[c]} if held_by.get(c) else {}),
              **({"unselected": len(unselected[c]), "unselectedBy": unselected_by.get(c, [])} if c in unselected else {}), "hosted": c in hosted, "reserved": c in reserved}
             for c, d in sorted(info.items(), key=lambda kv: yzx(kv[0]))]
    plan_by = {(e["x"], e["y"], e["z"]): e for e in entries}
    diff = compare(plan_by, gold, info, spec.get("proposed"), True) if gold is not None else None
    full = ((0, 0, 0), (16, 16, 16))
    overlay = {"boxcollision": [(c, b) for c in boxes for b in (boxes[c] if boxes[c] is not None else [full])],
               "boxselection": bars["selection"], "boxopen": bars["open"], "boxshut": bars["shut"]}
    if one:
        overlay["boxbase"] = bars["base"]
    if diff is not None:
        kind = {tuple(r["at"]): "added" for r in diff["added"]}
        kind.update({tuple(r["at"]): "box" for r in diff["box"]})
        for cell in cells:
            cell["diff"] = kind.get(tuple(cell["at"]), "kept" if tuple(cell["at"]) in gold else None)
    fr = frame_report(spec, root, gold, sh, copy_path)
    return {
        "schema": "layout-recap/1",
        "code": Path(spec["copy"]).stem,
        "attributes": {"fillerOffsets": entries},
        "planned": {
            "machine": spec.get("machine"), "page": spec.get("page"),
            "copy": {"path": named_path(root, spec["copy"]), "sha256": hashlib.sha256(copy_path.read_bytes()).hexdigest()},
            "shipped": {"golden": spec.get("golden"), "attr": spec.get("attr") or "attributes",
                        "runtime": spec.get("runtime")},
            "measured": datetime.date.today().isoformat(), "tool": tool_sha(),
            "frame": fr, "rules": RULES, "fitted": True,
            "runs": {"sweep": runs, "controls": {it["id"]: it["runs"] for it in ctl["items"]}},
            "cells": cells, "principal": box_keys(boxes[(0, 0, 0)], extra[(0, 0, 0)]),
            "controls": [{"id": it["id"], "glyph": it["glyph"], "kind": it["kind"], "elements": it["elements"],
                          "home": list(it["home"]), "verb": it["verb"], "touches": [list(c) for c in touches[it["id"]]],
                          **({"stage": it["stage"]} if it.get("stage") else {}),
                          **({"alsoIds": it["also"]} if it["also"] else {}),
                          **({"exclusiveWith": sorted(it["exclusive"])} if it["exclusive"] else {}),
                          **({"cutBy": it["cutBy"]} if it.get("cutBy") else {}),
                          **({"track": track_plan(it)} if it.get("track") else {})}
                         for it in ctl["items"]],
            "decorative": ctl["decorative"],
            **({"oneCell": one_plan} if one else {"failures": failures}),
            **({"trimmed": trimmed} if trimmed else {}),
            "unclaimed": unclaimed_controls(sh, ctl["claimed"], ignore),
            "undeclared": undeclared_interactables(sh, exclude, ctl["claimed"], ignore), "diff": diff,
            "unused": [r for i, r in enumerate(reach) if i not in used],
            "grid": {"origin": _origin(glyphs), "layers": grid_layers(glyphs, ".")},
            "_print": grid_layers(glyphs, ","), "_overlay": overlay,
        },
    }


def one_report(ctl: dict, collision, base, mask: np.ndarray, origin, base_left: int = 0) -> dict:
    """The `oneCell` section of a plan: the collision boxes with their air share, the selection boxes by id and kind,
    the drawn voxels no base box covers (`base_left`) and the failures (`_base` the base boxes, taken out before the
    plan is written). `collision` and `base` are in voxels of the block, `mask` the collision voxels from `origin`."""
    collision, base = collision or [], base or []
    air = []
    for lo, hi in collision:
        inside = mask[slices(voxels_of((lo, hi), origin))]
        air.append(round(1 - int(inside.sum()) / inside.size, 3))
    fails = [f"collision needs {len(collision)} boxes, over {ONE_MAX_BOXES}"] if len(collision) > ONE_MAX_BOXES else []
    items = [it for it in ctl["items"] if it["kind"] != "door"]
    owner, controls = {}, {}
    for it in items:
        boxes = struct_boxes(it)
        for i, b in enumerate(boxes):
            key = it["id"] if len(boxes) == 1 else f"{it['id']}.{i}"
            owner[key], controls[key] = it, b
    split = frozenset(frozenset((a, b)) for (a, x), (b, y) in itertools.combinations(owner.items(), 2) if apart(x, y))
    named, reach = reach_failures(controls, base, {k: it["cells"] for k, it in owner.items()}, {k: it["elements"] for k, it in owner.items()},
                                  apart=split, parts=frozenset(k for k, it in owner.items() if it["kind"] == "part"))
    return {
        "rules": {"maxBoxes": ONE_MAX_BOXES, "fill": ONE_FILL, "baseBoxes": ONE_BASE_BOXES, "cubes": ONE_CUBES, "grid": ONE_GRID, "gridThin": ONE_GRID_THIN, "hidden": ONE_HIDDEN},
        "collision": [{"box": box_dict(*b), "air": a} for b, a in zip(collision, air)],
        "selection": [{"id": owner[k]["id"] if k in owner else k, "kind": owner[k]["kind"] if k in owner else "base", "box": box_dict(*b)} for k, b in named.items()],
        "baseUncovered": base_left, "failures": fails + reach, "_base": base,
    }


def _origin(glyphs: dict) -> list:
    keep = [c for c, g in glyphs.items() if g not in (".", ",")]
    return [min(c[0] for c in keep), min(c[2] for c in keep)] if keep else [0, 0]


def report(plan: dict) -> list[str]:
    p = plan["planned"]
    fr = p["frame"]
    lines = []
    turns = " ".join(f"{t}:{n}" for t, n in fr["turns"].items())
    lines.append(f"frame: turn {fr['turn']} anchor {fr['anchor']}; matches of {fr.get('declared', '-')} at {turns or '-'}; "
                 f"copy overlap {fr['copyOverlap']}; warning: {fr['warning'] or 'none'}")
    count: dict = {}
    for c in p["cells"]:
        count[c["band"]] = count.get(c["band"], 0) + 1
    lines.append("bands: " + " ".join(f"{b} {n}" for b, n in sorted(count.items())))
    for y, layer in p["_print"].items():
        lines.append(f"layer y={y}")
        lines += ["  " + row for row in layer.split("\n")]
    d = p["diff"]
    if d is None:
        lines.append("diff: no golden")
    else:
        lines += diff_lines(d)
    for c in p["cells"]:
        if c["band"] == "conflict":
            lines.append(f"conflict {tuple(c['at'])} reach {c['reach']} volume {c['volume']['swept']} parts {c['parts']}")
        elif c["accepted"]:
            lines.append(f"accepted {tuple(c['at'])} reach {c['reach']}: {c['accepted']}")
    for r in p["unused"]:
        lines.append(f"reach: {r['element']} {r['cell']} unused")
    for c in p["cells"]:
        if c["overflow"]:
            lines.append(f"overflow {tuple(c['at'])}: more than {c['maxBoxes']} boxes fit, joined down to {c['maxBoxes']}")
    for c in p["cells"]:
        if c["uncovered"]:
            names = c.get("uncoveredBy", [])
            more = f" and {len(names) - UNCOVERED_NAMES} more" if len(names) > UNCOVERED_NAMES else ""
            lines.append(f"uncovered {tuple(c['at'])}: {c['uncovered']} colliding voxels no box holds: "
                         f"{', '.join(names[:UNCOVERED_NAMES])}{more}")
    for c in p["cells"]:
        if c.get("unselected"):
            names = c["unselectedBy"]
            more = f" and {len(names) - UNCOVERED_NAMES} more" if len(names) > UNCOVERED_NAMES else ""
            lines.append(f"unselected {tuple(c['at'])}: {c['unselected']} collision boxes no selection box meets: "
                         f"{', '.join(names[:UNCOVERED_NAMES])}{more}")
    for f in p.get("oneCell", {}).get("failures", []):
        lines.append(f"oneCell: {f}")
    for f in p.get("failures", []):
        lines.append(f"selection: {f}")
    for f in p.get("trimmed", []):
        lines.append(f"trimmed: {f}")
    for c in p["cells"]:
        if c["hosted"]:
            lines.append(f"host {tuple(c['at'])}: owned by another block, measured and not declared")
    for k in p["controls"]:
        lines.append(f"{k['kind']} {k['id']} {k['glyph']} home {tuple(k['home'])} touches {[tuple(c) for c in k['touches']]}"
                     f": {k['verb']}")
    for k in p["decorative"]:
        lines.append(f"decorative {k}: no verb, remove it from the drawing")
    for k in p["unclaimed"]:
        lines.append(f"unclaimed {k}: moved, named like a control, and no control or ignoreControls entry names it")
    for k in p["undeclared"]:
        lines.append(f"interactable {k}: named like an instrument or work place, and no control, door, instrument or "
                     "ignoreControls entry names it")
    return lines


def diff_lines(d: dict) -> list[str]:
    lines = []
    for r in d["ports"]:
        lines.append(f"ports {tuple(r['at'])} golden {r['golden']} planned {r['planned']}")
    lines.append(f"diff: kept {d['kept']} box {len(d['box'])} added {len(d['added'])} dropped {len(d['dropped'])} "
                 f"ports {len(d['ports'])} page {len(d['page'])}")
    for r in d["box"]:
        lines.append(f"box {tuple(r['at'])} old {r['old']} new {r['new']}")
    for r in d["added"]:
        lines.append(f"added {tuple(r['at'])} {r['band']} volume {r['volume']:.1f} reach {r['reach']:.1f} parts {r['parts']}")
    for r in d["dropped"]:
        lines.append(f"dropped {tuple(r['at'])} volume {r['volume']:.1f}")
    for r in d["page"]:
        lines.append(f"page {tuple(r['at'])} plan {r['plan']} page {r['page']}")
    return lines


def measure(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape layout measure")
    ap.add_argument("spec")
    ap.add_argument("--out", help="plan file to write (default the spec's out)")
    ap.add_argument("--overlay", help="shape file to write: the copy with every box drawn as edge bars")
    ap.add_argument("--check", action="store_true", help="compare the spec's layout file, writing nothing")
    ap.add_argument("--exmods")
    a = ap.parse_args(argv)
    try:
        root = exmods_root(a.exmods)
        spec = load_spec(a.spec)
        if a.check and not spec.get("layout"):
            raise SpecError("--check needs a spec with a layout")
        plan = build(spec, root)
    except SpecError as ex:
        print(ex)
        return 2
    for line in report(plan):
        print(line)
    out = Path(a.out) if a.out else default_out(spec, root)
    del plan["planned"]["_print"]
    groups = plan["planned"].pop("_overlay")
    failed = bool(plan["planned"]["undeclared"] or any(c["uncovered"] or c.get("unselected") for c in plan["planned"]["cells"])
                  or plan["planned"].get("oneCell", {}).get("failures") or plan["planned"].get("failures"))
    if a.check:
        code = shipped_layout(root / spec["layout"], plan, write=False)
        return code or int(failed)
    if a.overlay:
        fr = spec.get("frame", {})
        write_overlay(a.overlay, root / spec["copy"], groups, int(fr.get("turn", 0)), [int(v) for v in fr.get("anchor", [0, 0, 0])])
        print(f"wrote {a.overlay}")
    if out is not None:
        out.parent.mkdir(parents=True, exist_ok=True)
        out.write_text(json.dumps(plan, indent=2) + "\n", encoding="utf-8")
        print(f"wrote {out}")
    if spec.get("layout"):
        if failed:
            print(f"{spec['layout']}: left as it is, the measure failed")
            return 1
        return shipped_layout(root / spec["layout"], plan, write=True)
    return 1 if failed else 0


def shipped_layout(path: Path, plan: dict, write: bool) -> int:
    """Prints how the layout file at `path` differs from `plan` and, when `write`, rewrites it. Returns 2 for a file
    or a plan no layout holds, 1 for a difference left unwritten, else 0."""
    from vsshape import asset

    try:
        held = json.loads(path.read_text(encoding="utf-8"))
        layout, changed = asset.remeasured(held, asset.plan_attributes(plan))
    except (OSError, ValueError, KeyError, asset.SourceError) as ex:
        print(f"{path}: {ex}")
        return 2
    for line in changed:
        print(f"layout: {line}")
    if not changed:
        print(f"{path}: as measured")
        return 0
    if not write:
        return 1
    path.write_text(asset.text_of(layout) + "\n", encoding="utf-8")
    print(f"wrote {path}")
    return 0


def read_plan(a, spec: dict, root: Path) -> dict:
    path = Path(a.plan) if a.plan else default_out(spec, root)
    if path is None:
        raise SpecError("no plan file: pass --plan, or give the spec an out")
    try:
        return json.loads(path.read_text(encoding="utf-8"))
    except (OSError, ValueError) as ex:
        raise SpecError(f"plan {path}: {ex}")


def diff(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape layout diff")
    ap.add_argument("spec")
    ap.add_argument("--plan")
    ap.add_argument("--exmods")
    a = ap.parse_args(argv)
    try:
        root = exmods_root(a.exmods)
        spec = load_spec(a.spec)
        plan = read_plan(a, spec, root)
        if not spec.get("golden"):
            raise SpecError("spec has no golden")
        gold = golden_entries(root / spec["golden"], spec.get("attr"))
    except (SpecError, OSError, ValueError, KeyError) as ex:
        print(ex)
        return 2
    info = {tuple(c["at"]): {"band": c["band"], "volume": c["volume"]["swept"], "reach": c["reach"], "parts": c["parts"]}
            for c in plan["planned"]["cells"]}
    rows = compare(plan_entries(plan), gold, info, spec.get("proposed"), plan["planned"].get("fitted", False))
    for line in diff_lines(rows):
        print(line)
    return 0 if not any(rows[k] for k in ("box", "added", "dropped", "ports", "page")) else 1


def stale(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape layout stale")
    ap.add_argument("spec")
    ap.add_argument("--plan")
    ap.add_argument("--exmods")
    a = ap.parse_args(argv)
    try:
        root = exmods_root(a.exmods)
        spec = load_spec(a.spec)
        plan = read_plan(a, spec, root)
        now = hashlib.sha256((root / spec["copy"]).read_bytes()).hexdigest()
    except (SpecError, OSError) as ex:
        print(ex)
        return 2
    then = plan["planned"]["copy"]["sha256"]
    if now != then:
        print(f"stale: {spec['copy']} is {now[:7]}, the plan measured {then[:7]}")
        return 1
    print(f"current: {spec['copy']} {now[:7]}")
    return 0


def staged_controls(row: dict, stages: dict) -> dict:
    """Control id -> stage for the controls of `row` built after stage 0 whose box is also one of its collision boxes: a
    control's own collision, standing only with the control."""
    coll = row.get("collisionBoxes") or []
    return {c["id"]: stages[c["id"]] for c in row.get("controls", []) if stages.get(c["id"], 0) > 0 and c["box"] in coll}


def to_asset(argv: list[str]) -> int:
    from vsshape import asset

    return asset.run(argv)


def cli(argv: list[str]) -> int:
    commands = {"measure": measure, "diff": diff, "stale": stale, "to-asset": to_asset}
    if not argv or argv[0] not in commands:
        print("usage: vsshape layout {" + ",".join(commands) + "} SPEC [options]")
        return 2
    return commands[argv[0]](argv[1:])


if __name__ == "__main__":
    sys.exit(cli(sys.argv[1:]))
