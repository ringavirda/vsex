"""Command line entry: vsshape <command> FILE [options].

Commands live next to the code they drive: `tree`, `measure` and `mass` here, `lint` in lints/__init__.py,
`anim` in anim.py, `cost` in cost.py, `check` in checks/__init__.py, `gate` in gate.py,
`layout` in layout.py; each of those modules exposes `cli(argv: list[str]) -> int`. Rendering and schematics are extools' `exmod render` and `exmod schematic`.
"""
from __future__ import annotations

import argparse
import importlib
import sys


def tree_cmd(argv: list[str]) -> int:
    from .shape import Shape

    ap = argparse.ArgumentParser(prog="vsshape tree")
    ap.add_argument("file")
    ap.add_argument("--group", help="only this top-level group (prefix match on the path)")
    a = ap.parse_args(argv)
    shape = Shape.load(a.file)
    print("textures:", ", ".join(f"{k}={v}" for k, v in shape.textures.items()))
    for el in shape.walk():
        if a.group and not el.path.startswith(a.group):
            continue
        depth = el.path.count("/")
        rot = "" if not el.is_rotated() else f" rot{el.rot.tolist()} org{el.origin.tolist()}"
        tex = ",".join(sorted({str(f.get("texture", "")) for f in el.faces.values()}))
        print(f"{'  ' * depth}{el.name} {el.frm.tolist()}->{el.to.tolist()}{rot} {tex}")
    for anim in shape.animations:
        print(f"anim {anim.get('code') or anim.get('name')}: {anim.get('quantityframes')}f {anim.get('onAnimationEnd')} keyframes={len(anim.get('keyframes', []))}")
    return 0


def measure_cmd(argv: list[str]) -> int:
    import numpy as np

    from . import geom
    from .shape import Shape

    ap = argparse.ArgumentParser(prog="vsshape measure")
    ap.add_argument("file")
    ap.add_argument("--group", help="restrict to the element at this path and its subtree (Helve/Lifter takes "
                                    "Helve/Lifter/DovetailNeck, never the sibling Helve/LifterBoss)")
    ap.add_argument("--cells", help="footprint cells as x,y,z;x,y,z (16-unit cells, principal at 0,0,0)")
    a = ap.parse_args(argv)
    shape = Shape.load(a.file)
    boxes = {p: b for p, b in geom.element_boxes(shape).items() if not a.group or p.startswith(a.group)}
    if not boxes:
        print("no elements")
        return 1
    lo = np.min([b[0] for b in boxes.values()], axis=0)
    hi = np.max([b[1] for b in boxes.values()], axis=0)
    print(f"leaf cubes: {len(boxes)}")
    print(f"extents x {lo[0]:.2f}..{hi[0]:.2f}  y {lo[1]:.2f}..{hi[1]:.2f}  z {lo[2]:.2f}..{hi[2]:.2f}  "
          f"cells {(hi[0]-lo[0])/16:.2f} x {(hi[1]-lo[1])/16:.2f} x {(hi[2]-lo[2])/16:.2f}")
    groups: dict[str, int] = {}
    for p in boxes:
        groups[p.split("/")[0]] = groups.get(p.split("/")[0], 0) + 1
    print("per top-level group:", ", ".join(f"{g}={n}" for g, n in groups.items()))
    if a.cells:
        cells = [tuple(int(v) for v in c.split(",")) for c in a.cells.split(";") if c]
        for cx, cy, cz in cells:
            clo = np.array([cx, cy, cz], float) * 16
            chi = clo + 16
            vol = sum(geom.overlap_volume(b, (clo, chi)) for b in boxes.values())
            print(f"cell ({cx},{cy},{cz}): {100 * vol / 4096:.1f}% of volume covered by element boxes")
    return 0


U_PER_VX3 = 2.5  # family density rule: one cubic voxel of solid metal weighs 2.5 u
U_PER_INGOT = 100  # 100 u is one ingot


START_STEP = 0.25
FLOOR_STEP = 0.02
CONVERGED_VX3 = 0.2  # successive readings closer than this (0.5 u) count as settled


def converged_volume(shape: Shape, keep) -> tuple[float, float, str]:
    """Union volume at a step halved from START_STEP until two successive readings differ by under CONVERGED_VX3.

    Returns (vx3, step it settled at, note): the note is empty when converged, else says why it stopped (floor or
    memory cap).
    """
    from . import geom

    step = START_STEP
    vol = geom.union_volume(shape, keep, step)
    while True:
        nxt = max(step / 2, FLOOR_STEP)
        if nxt == step:
            return vol, step, f"stopped at the {FLOOR_STEP:g} floor, not converged"
        if geom.grid_cells(shape, keep, nxt) > geom.MAX_GRID_CELLS:
            return vol, step, f"stopped at the memory cap ({geom.MAX_GRID_CELLS:,} cells), not converged"
        nv = geom.union_volume(shape, keep, nxt)
        if abs(nv - vol) < CONVERGED_VX3:
            return nv, nxt, ""
        vol, step = nv, nxt


def mass_cmd(argv: list[str]) -> int:
    from . import geom
    from .shape import Shape

    ap = argparse.ArgumentParser(prog="vsshape mass", description="Union volume of the element boxes and its mass by the density rule.")
    ap.add_argument("file")
    ap.add_argument("--group", help="restrict to the element at this path and its subtree (Helve/Lifter takes "
                                    "Helve/Lifter/DovetailNeck, never the sibling Helve/LifterBoss)")
    ap.add_argument("--by-group", action="store_true", help="one line per top-level group, then the total")
    ap.add_argument("--step", type=float, default=None,
                    help="force one sample spacing in voxels (default: halve from 0.25 until the reading settles)")
    a = ap.parse_args(argv)
    shape = Shape.load(a.file)

    group = a.group.rstrip("/") if a.group else None
    paths = {e.path for e in shape.walk() if not group or e.path == group or e.path.startswith(group + "/")}

    def read(keep) -> tuple[float, str]:
        if a.step is not None:
            return geom.union_volume(shape, keep, a.step), f"step {a.step:g} (forced)"
        vol, step, note = converged_volume(shape, keep)
        return vol, f"step {step:g}" + (f", {note}" if note else "")

    def line(label: str, vol: float, how: str) -> None:
        print(f"{label}{vol:.1f} vx3")
        print(f"{label}{vol * U_PER_VX3:.0f} u")
        print(f"{label}{vol * U_PER_VX3 / U_PER_INGOT:.2f} ingots")
        print(f"{label}{how}")

    if a.by_group:
        tops = sorted({p.split("/")[0] for p in paths})
        for top in tops:
            line(f"{top} ", *read(lambda p, t=top: p in paths and p.split("/")[0] == t))
        line("total ", *read(paths.__contains__))
        return 0
    if not paths:
        print("no elements")
        return 1
    line("", *read(paths.__contains__))
    return 0


def dump_cmd(argv: list[str]) -> int:
    import numpy as np

    from . import anim, geom
    from .shape import Shape

    ap = argparse.ArgumentParser(prog="vsshape dump", description="World boxes of elements at rest or at a frame.")
    ap.add_argument("file")
    ap.add_argument("--clip")
    ap.add_argument("--frame", type=float, default=0.0)
    ap.add_argument("--prefix", nargs="*", default=[], help="only elements under these paths")
    ap.add_argument("--depth", type=int, default=99, help="levels below the prefix")
    a = ap.parse_args(argv)
    shape = Shape.load(a.file)
    wm = geom.world_matrices(shape, anim.pose_at(shape, a.clip, a.frame) if a.clip else None)
    for el in shape.walk():
        if a.prefix and not any(el.path == p or el.path.startswith(p + "/") for p in a.prefix):
            continue
        base = min((p for p in a.prefix if el.path == p or el.path.startswith(p + "/")), key=len, default="")
        if el.path[len(base):].count("/") > a.depth:
            continue
        lo, hi = geom.aabb(geom.corners(wm[el.path], el.size))
        pm = wm[el.parent.path] if el.parent is not None else np.eye(4)
        ow = (pm @ np.r_[el.origin, 1.0])[:3]
        tex = ",".join(sorted({str(f.get("texture", "")) for f in el.faces.values()}))
        line = (f"{el.path:60s} [{lo[0]:7.2f} {lo[1]:6.2f} {lo[2]:6.2f}]..[{hi[0]:7.2f} {hi[1]:6.2f} {hi[2]:6.2f}] "
                f"org {np.round(ow, 2)} {tex}")
        sub = [geom.aabb(geom.corners(wm[d.path], d.size)) for d in shape.walk()
               if (d.path == el.path or d.path.startswith(el.path + "/")) and np.any(d.size > 0)]
        if sub and el.children:
            slo, shi = np.min([s[0] for s in sub], axis=0), np.max([s[1] for s in sub], axis=0)
            line += f"  tree [{slo[0]:.2f} {slo[1]:.2f} {slo[2]:.2f}]..[{shi[0]:.2f} {shi[1]:.2f} {shi[2]:.2f}]"
        print(line)
    return 0


COMMANDS = {
    "tree": lambda argv: tree_cmd(argv),
    "measure": lambda argv: measure_cmd(argv),
    "lint": lambda argv: importlib.import_module("vsshape.lints").cli(argv),
    "anim": lambda argv: importlib.import_module("vsshape.anim").cli(argv),
    "check": lambda argv: importlib.import_module("vsshape.checks").cli(argv),
    "mass": lambda argv: mass_cmd(argv),
    "cost": lambda argv: importlib.import_module("vsshape.cost").cli(argv),
    "dump": lambda argv: dump_cmd(argv),
    "figure": lambda argv: importlib.import_module("vsshape.figure").cli(argv),
    "eyeview": lambda argv: importlib.import_module("vsshape.views").eyeview_cli(argv),
    "sheet": lambda argv: importlib.import_module("vsshape.views").sheet_cli(argv),
    "gate": lambda argv: importlib.import_module("vsshape.gate").cli(argv),
    "uvunroll": lambda argv: importlib.import_module("vsshape.uvunroll").cli(argv),
    "layout": lambda argv: importlib.import_module("vsshape.layout").cli(argv),
}


def main(argv: list[str] | None = None) -> int:
    argv = list(sys.argv[1:] if argv is None else argv)
    if not argv or argv[0] not in COMMANDS:
        print("usage: vsshape {" + ",".join(COMMANDS) + "} FILE [options]")
        return 2
    return int(COMMANDS[argv[0]](argv[1:]) or 0)


if __name__ == "__main__":
    sys.exit(main())
