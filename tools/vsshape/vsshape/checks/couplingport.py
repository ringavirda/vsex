"""Whether a half-lap coupling stands at every face where the Block class takes an axle, and nowhere else.

The spec's "ports" object names the Block class source (`cs`), the blocktype's code as passed to ExBlockDef.Create
(`code`: the last string literal before the closing parenthesis of the `Create` call, which in a three-argument
call is the asset name, as the twin-tub's 'furnace/twintubblower'), the cell that hosts the mpenergy port
(`cell`, [x, y, z] in 16-voxel cells, principal 0, 0, 0), the port's faces (`faces`, a list of north, south, west, east), and optionally the footprint glyph that hosts the port
(`host`) and the faces no axle can reach (`skip`, face to reason). With `host`, the declared faces are those of the
`BEBehaviorMPFillerPort` specs the blocktype's footprint (its `.FillerOffsets(NAME)` layout, or the layout given inline) passes to
`.Host('<host>', ...)`; the layout's cells showing the glyph are printed and the spec's `cell` must be one of them. Without it they are read from
`.NetworkOriented()` with the orientation group's first value, `ns` giving the north and south faces and `we` the
west and east. `faces` must equal the declared faces, and every skipped face must be one of them with a reason.

When the glyph hosts no such port but `BEBehaviorNetworkMember` memberships of an mpenergy network (a field
`= FillerBehaviorSpec.Of<BEBehaviorNetworkMember>("<face>", new { networkType = "mpenergy" or "mpshaft"[, passThrough = true] })`),
the declared faces are their union, each passThrough spec adding the opposite face. The cells are every cell of the
footprint's grids (`.Origin(a, b)`, `.Layer(y, \"\"\"grid\"\"\")`, `.Slice(x, ...)` and `.Face(z, ...)`, placed as
exlib's CellGrid places them; the principal `O` or `0` at 0, 0, 0, `.` empty) that
shows the glyph, not `cell`, and a face is a port only when the cell beside it is not a footprint cell. The layout
is read as authored, unrotated. A coupling standing beyond a skipped face's plane, centred across it, is counted
as that face's own and printed with the reason.

A coupling is an element named Coupling<something> with no ancestor so named (`recipes.couplings.half_lap` builds
one); its box is its descendant named <coupling>Box and that element's subtree. Each declared face that is not
skipped needs one coupling whose box's world box at rest is centred on the face centre across the face (within TOL)
and stands wholly outside the cell, its inner end within GAP of the face, and which turns under a keyed ancestor (or
is keyed itself). A coupling at no such face, or with no box, is a fault; a skipped face is printed with its reason.

Prints each face and each coupling with its verdict. Exits 1 on a fault, 2 when the source does not declare the
blocktype's port, the host form's `cell` is not a cell showing the glyph, `faces` differs from what it declares, a
skip names an undeclared face or no reason, or the spec has no "ports".
"""
from __future__ import annotations

import argparse
import re

import numpy as np

from .. import anim, geom
from ..shape import Shape
from .common import load_spec

TOL = 0.05  # voxels
GAP = 0.1  # voxels
FACES = {"ns": (("north", 2, -1), ("south", 2, 1)), "we": (("west", 0, -1), ("east", 0, 1))}
AXES = {"north": (2, -1), "south": (2, 1), "west": (0, -1), "east": (0, 1)}
OPPOSITE = {"north": "south", "south": "north", "west": "east", "east": "west"}


def _definition(cs: str, code: str):
    """The text of the blocktype `code`'s ExBlockDef chain in `cs`, or None when `cs` does not create it."""
    m = re.search(r'\.Create\([^)]*"%s"\s*\)(.*?)(?:ExBlockDef\s*\.Create|\];)' % re.escape(code), cs, re.S)
    return m.group(1) if m else None


def _layout(cs: str, body: str):
    """The footprint layout text of the definition `body`: the field a `.FillerOffsets(NAME)` names in `cs`, or
    the inline `.FillerOffsets(` argument to the end of `body`. None when `body` has no `.FillerOffsets(`."""
    f = re.search(r"\.FillerOffsets\(\s*(\w+)\s*\)", body or "")
    if f:
        lay = re.search(r"\b%s\s*=(.*?);" % re.escape(f.group(1)), cs, re.S)
        return lay.group(1) if lay else ""
    i = (body or "").find(".FillerOffsets(")
    return body[i:] if i >= 0 else None


def connectors(cs: str, code: str):
    """The connector faces ((name, axis, sign), ...) the blocktype `code` declares in the C# source text `cs`, or
    None when it declares no oriented network node or no orientation group."""
    body = _definition(cs, code)
    if body is None or ".NetworkOriented()" not in body:
        return None
    o = re.search(r'\.VariantGroup\("orientation",\s*"(\w+)"', body)
    return FACES.get(o.group(1)) if o else None


def host_faces(cs: str, code: str, host: str):
    """The faces ((name, axis, sign), ...) of the BEBehaviorMPFillerPort specs the blocktype `code` in the C#
    source text `cs` hosts on the footprint glyph `host`: its `.FillerOffsets(NAME)` layout's `.Host('<host>',
    SPEC, ...)`, each SPEC a field `= FillerBehaviorSpec.Of<BEBehaviorMPFillerPort>("<face>")`. None when the
    blocktype, its footprint or that glyph's host is not declared, or the glyph hosts no such port."""
    body = _definition(cs, code)
    lay = _layout(cs, body)
    if lay is None:
        return None
    h = re.search(r"\.Host\(\s*'%s'\s*,([^)]*)\)" % re.escape(host), lay)
    if not h:
        return None
    out = []
    for arg in (a.strip() for a in h.group(1).split(",")):
        spec = re.search(r'\b%s\s*=\s*FillerBehaviorSpec\.Of<BEBehaviorMPFillerPort>\(\s*"(\w+)"\s*\)'
                         % re.escape(arg), cs)
        if spec and spec.group(1) in AXES:
            out.append((spec.group(1), *AXES[spec.group(1)]))
    return tuple(out) or None


def layout_cells(lay: str):
    """The cells ({(x, y, z): glyph}, in cells from the principal) of the footprint layout text `lay`: its
    `.Origin(a, b)` and each `.Layer(y, grid)` (cell (a + col, y, b + row)), `.Slice(x, grid)` (cell (x, b - row,
    a + col)) or `.Face(z, grid)` (cell (a + col, b - row, z)), `.` empty."""
    origin = re.search(r"\.Origin\(\s*(-?\d+)\s*,\s*(-?\d+)\s*\)", lay)
    a, b = (int(origin.group(1)), int(origin.group(2))) if origin else (0, 0)
    cells = {}
    for plane, d, grid in re.findall(r'\.(Layer|Slice|Face)\(\s*(-?\d+)\s*,\s*"+(.*?)"+\s*\)', lay, re.S):
        d = int(d)
        for row, line in enumerate(l for l in grid.splitlines() if l.strip()):
            for col, glyph in enumerate(line.split()):
                if glyph != ".":
                    cells[{"Layer": (a + col, d, b + row), "Slice": (d, b - row, a + col),
                           "Face": (a + col, b - row, d)}[plane]] = glyph
    return cells


def member_ports(cs: str, code: str, host: str):
    """The ports ((face, axis, sign, cell), ...; cell an (x, y, z) tuple in cells from the principal) of the
    mpenergy `BEBehaviorNetworkMember` specs the blocktype `code` in the C# source text `cs` hosts on the footprint
    glyph `host`, each passThrough spec adding the opposite face, on every cell showing the glyph whose neighbour
    across the face is not a footprint cell. None when the blocktype, its footprint, its layers, that glyph's host
    or an mpenergy membership is not declared."""
    body = _definition(cs, code)
    lay = _layout(cs, body)
    if lay is None:
        return None
    h = re.search(r"\.Host\(\s*'%s'\s*,([^)]*)\)" % re.escape(host), lay)
    if not h:
        return None
    names = set()
    for arg in (a.strip() for a in h.group(1).split(",")):
        spec = re.search(r'\b%s\s*=\s*FillerBehaviorSpec\.Of<BEBehaviorNetworkMember>\(\s*"(\w+)"\s*,'
                         r'\s*new\s*\{([^}]*)\}' % re.escape(arg), cs)
        if not spec or spec.group(1) not in AXES or not re.search(r'networkType\s*=\s*"mp(?:energy|shaft)"', spec.group(2)):
            continue
        names.add(spec.group(1))
        if re.search(r"passThrough\s*=\s*true", spec.group(2)):
            names.add(OPPOSITE[spec.group(1)])
    cells = layout_cells(lay)
    out = []
    for cell, glyph in sorted(cells.items()):
        if glyph != host:
            continue
        for name in sorted(names):
            axis, sign = AXES[name]
            beside = list(cell)
            beside[axis] += sign
            if tuple(beside) not in cells:
                out.append((name, axis, sign, cell))
    return tuple(out) or None


def ancestors(e):
    while e.parent is not None:
        e = e.parent
        yield e


def couplings(sh: Shape):
    """The shape's couplings: every element named Coupling<something> with no ancestor so named."""
    return [e for e in sh.walk() if e.name.startswith("Coupling")
            and not any(p.name.startswith("Coupling") for p in ancestors(e))]


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape check couplingport")
    ap.add_argument("shape")
    ap.add_argument("--spec", required=True,
                    help="checks JSON with a \"ports\" object: cs, code, cell, faces[, host][, skip]")
    a = ap.parse_args(argv)
    spec = load_spec(a.spec, "ports")
    if spec is None:
        print("%s has no \"ports\"" % a.spec)
        return 2
    with open(spec["cs"], encoding="utf-8") as fh:
        text = fh.read()
    host = spec.get("host")
    faces = host_faces(text, spec["code"], host) if host else connectors(text, spec["code"])
    members = host and faces is None and member_ports(text, spec["code"], host)
    if members:
        faces = tuple((n, ax, sg) for n, ax, sg, _ in members)
    if faces is None:
        print("%s declares no %s for %s" % (spec["cs"], "mpenergy port hosted on '%s'" % host if host
                                            else "oriented mpenergy node", spec["code"]))
        return 2
    declared = sorted({f[0] for f in faces}) if members else [f[0] for f in faces]
    if sorted(spec.get("faces") or []) != sorted(declared):
        print("the spec's faces %s differ from the faces %s declares: %s" % (
            spec.get("faces"), spec["code"], declared))
        return 2
    skip = spec.get("skip") or {}
    for face, reason in skip.items():
        if face not in declared or not isinstance(reason, str) or not reason.strip():
            print("skip %s: %s" % (face, "no reason" if face in declared else "not a declared face"))
            return 2
    if host and not members:
        shown = sorted(c for c, g in layout_cells(_layout(text, _definition(text, spec["code"])) or "").items()
                       if g == host)
        print("host '%s' stands in cell%s %s" % (host, "s" if len(shown) != 1 else "",
                                                 ", ".join("(%d, %d, %d)" % c for c in shown) or "none"))
        if tuple(spec["cell"]) not in shown:
            print("the spec's cell %s is not a cell showing '%s' in the footprint" % (spec["cell"], host))
            return 2
    sh = Shape.load(a.shape)
    wm = geom.world_matrices(sh, None)
    keyed = set()
    for clip in sh.animations:
        keyed |= set(anim.keyframed_names(sh, clip.get("code") or clip.get("name")))
    found = {}
    faults = 0
    for e in couplings(sh):
        box = next((d for d in sh.walk() if d.name == e.name + "Box" and d.path.startswith(e.path + "/")), None)
        pts = [geom.corners(wm[d.path], d.size) for d in sh.walk()
               if box is not None and d.is_leaf() and (d.path == box.path or d.path.startswith(box.path + "/"))]
        if not pts:
            faults += 1
            print("%s has no box %sBox  FAULT" % (e.path, e.name))
            continue
        pts = np.vstack(pts)
        found[e.path] = (pts.min(0), pts.max(0), e.name in keyed or any(p.name in keyed for p in ancestors(e)))
    if members:
        ports = [("%s (%d, %d, %d)" % (n, *c), n, ax, sg, np.array(c, float) * 16.0) for n, ax, sg, c in members]
    else:
        ports = [(n, n, ax, sg, np.array(spec["cell"], float) * 16.0) for n, ax, sg in faces]
    used = set()
    for label, name, axis, sign, cell in ports:
        centre = cell + 8.0
        plane = cell[axis] + (16.0 if sign > 0 else 0.0)
        centre[axis] = plane
        across = [i for i in range(3) if i != axis]
        if name in skip:
            print("%-5s skipped: %s" % (label, skip[name]))
            if members:
                for path, (lo, hi, _) in found.items():
                    mid = (lo + hi) / 2
                    inner = lo[axis] if sign > 0 else hi[axis]
                    if all(abs(mid[i] - centre[i]) <= TOL for i in across) and sign * (inner - plane) >= 0.0:
                        used.add(path)
                        print("      %s stands beyond it, box's inner end %.2f" % (path, inner))
            continue
        hits = []
        for path, (lo, hi, turns) in found.items():
            mid = (lo + hi) / 2
            inner = lo[axis] if sign > 0 else hi[axis]
            if all(abs(mid[i] - centre[i]) <= TOL for i in across) and 0.0 <= sign * (inner - plane) <= GAP:
                hits.append((path, inner, turns))
        ok = len(hits) == 1 and hits[0][2]
        faults += not ok
        used |= {h[0] for h in hits}
        print("%-5s face centre (%g, %g, %g): %s  %s" % (
            label, *centre, "; ".join("%s box's inner end %.2f%s" % (h[0], h[1], "" if h[2] else ", does not turn")
                                      for h in hits) or "no coupling", "ok" if ok else "FAULT"))
    for path in sorted(set(found) - used):
        faults += 1
        print("%s stands at no connector face  FAULT" % path)
    print("%d connector faces, %d skipped, %d couplings; %d at fault" % (
        len(ports), sum(p[1] in skip for p in ports), len(found), faults))
    return 1 if faults else 0
