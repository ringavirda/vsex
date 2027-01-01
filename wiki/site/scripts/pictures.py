#!/usr/bin/env python3
"""Makes every wiki picture of the machines again from the tree's sources.

    pictures.py [TREE] [--only NAME ...] [--ppu N]

TREE is a tree checkout (default: the one holding this script). Pictures are written as webp with a transparent ground
into the iiex wiki's images folder (a machine of OTHERS into its own mod's): a finished machine as <page slug>.webp (about 900 px wide), a page's kinds as
<slug>-<kind>.webp (the names its frontmatter `pictures:` lists), a build stage as <last segment of the family code>-<stage index>.webp
(about 440 px wide, one camera through a machine's stages), the furnaces' tops as cupolatop-*.webp. A name in --only is a picture's internal name (the keys of SCENES, SETS, MACHINES and ITEMS, or stages:NAME for the build stages of a machine).
Needs `scripts/exmod.sh shapes-build` to have been run once (EXMOD_SHAPES_NO_BUILD=1 is set here); takes no lock. Stops before drawing when a machine
or station page of the wiki has no entry for its picture.
"""
import argparse
import json
import math
import os
import re
import shutil
import subprocess
import sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

import numpy as np
from PIL import Image, ImageChops

HERE = Path(__file__).resolve().parent


def workspace() -> Path:
    """The tree root: EXWIKI_WORKSPACE, else the nearest ancestor holding vsex.slnx."""
    if os.environ.get("EXWIKI_WORKSPACE"):
        return Path(os.environ["EXWIKI_WORKSPACE"])
    for up in HERE.parents:
        if (up / "vsex.slnx").exists():
            return up
    sys.exit("no tree root: set EXWIKI_WORKSPACE")


R = workspace()
DEFAULT_TREE = R
WORK = Path(os.environ.get("PICS_WORK") or R / ".exmod/exwiki-pictures")
OUT = R / "wiki/pages/iiex/images"
EXMOD = R / "scripts/exmod.sh"

# Pictures whose file carries the name of their page, not the name they are made under.
FILE = {"bf": "coldblastfurnace", "tubblower": "twintubblower", "puddling": "puddlingfurnace"}

WIDTH = 900  # px of the finished picture
STAGE_WIDTH = 440  # px of a build stage's picture
STAGE_QUALITY = 80
MAX_BYTES = 120_000  # of a finished picture
MIN_QUALITY = 10
MARGIN = 0.04  # of the picture's width, each side
BACKGROUND = {(240, 240, 236), (215, 215, 215), (170, 170, 170)}  # scene ground, grid, major grid


def env():
    e = dict(os.environ)
    e["EXMOD_SHAPES_NO_BUILD"] = "1"
    return e


# ---------------------------------------------------------------------------------------------------------------
# Shape copies with the state-only groups dropped, so a block draws as the finished machine.

def drop(shape: dict, patterns: list[str]) -> dict:
    """Removes elements whose path (names joined by '/') equals or lies under a pattern."""
    def keep(path):
        return not any(path == p or path.startswith(p + "/") for p in patterns)

    def walk(elements, prefix):
        out = []
        for e in elements:
            path = prefix + e["name"]
            if not keep(path):
                continue
            if "children" in e:
                e = dict(e, children=walk(e["children"], path + "/"))
            out.append(e)
        return out

    return dict(shape, elements=walk(shape["elements"], ""))


def flatten(shape: dict, path=("Stage0",)) -> dict:
    """Wraps every top-level group in one Stage0 group. A blocktype's selective list draws Stage0 and the groups its
    construction stages add; a scene has no construction state, so the finished shape goes in under the one name
    always drawn."""
    node = shape["elements"]
    for name in reversed(path):
        node = [{"name": name, "from": [0, 0, 0], "to": [0, 0, 0], "faces": {}, "children": node}]
    return dict(shape, elements=node, animations=[])


# Blocks whose selectiveElements are not Stage0/*: the group path the finished shape goes under.
FLAT_PATH = {n: ("Masonry", "Plinth") for n in ("hollowfire", "hollowfireplain")}


# The common brick of the finished shapes of these subjects: red, which no lining is.
COMMON_BRICK = "iiex:block/pic-commonbrick"
COMMON_BRICKED = ("cupola", "puddling", "coldblast")


def chained(tree: Path, top: dict) -> dict:
    """The chimney top with its damper chain: pairs of links from the lever down to the pull, a shackle at the end."""
    chain = source_shape(tree, "furnace/puddlingchain")
    parts = {e["name"]: e["children"] for e in chain["elements"]}

    def link(name, run, children):
        # run: shape units along the chain; 144.8 of them span its two ends
        k = run / 144.8
        at = [6 + 2 * k, -131.54 + 144.8 * k, 35 + 1.41 * k]
        return {"name": name, "from": at, "to": at, "faces": {}, "children": children}

    links = [link(f"Chain{i}", 3 + i * 139.9 / 45, parts["Pair"]) for i in range(45)]
    links.append(link("ChainEnd", 142.9 - 4.65, parts["Shackle"]))
    top["textures"].update(chain["textures"])
    top["elements"][0]["children"] += links
    return top


TREE = DEFAULT_TREE  # set by main; the scene builders read the layouts from it


def common_brick(root: Path):
    """Writes COMMON_BRICK as the game paints a red brick: red1 over cream1, from the install the renderer uses."""
    games = [Path(os.environ["VINTAGE_STORY"])] if os.environ.get("VINTAGE_STORY") else []
    games += [up / ".game" / slug for up in (R, *R.parents) for slug in ("1.22-server", "1.22")]
    folders = (g / "assets/survival/textures/block/clay/brick/four/running" for g in games)
    bricks = next((f for f in folders if (f / "cream1.png").exists()), None)
    if bricks is None:
        sys.exit("no game textures: set VINTAGE_STORY")
    path = root / "mods/pics/assets/iiex/textures/block/pic-commonbrick.png"
    path.parent.mkdir(parents=True, exist_ok=True)
    cream, red = (Image.open(bricks / f"{n}.png").convert("RGBA") for n in ("cream1", "red1"))
    Image.alpha_composite(cream, red).save(path)


def finished_shapes(tree: Path, specs: dict[str, tuple]) -> Path:
    """Writes pic-<name> shape copies under a scratch asset root; returns the root for --roots."""
    root = WORK / "root"
    shutil.rmtree(root, ignore_errors=True)
    dest = root / "mods/pics/assets/iiex/shapes/furnace"
    dest.mkdir(parents=True)
    common_brick(root)
    for name, (source, patterns) in specs.items():
        src = tree / f"mods/iiex/assets/iiex/shapes/{source}.json"
        shape = flatten(drop(json.loads(src.read_text()), patterns), FLAT_PATH.get(name, ("Stage0",)))
        if name.startswith(COMMON_BRICKED) and "common" in shape.get("textures", {}):
            shape["textures"]["common"] = COMMON_BRICK
        if name == "puddlingtop":
            shape = chained(tree, shape)
        (dest / f"pic-{name}.json").write_text(json.dumps(shape))
    for src in (tree / "mods/iiex/assets/iiex/shapes/furnace").glob("casing*.json"):
        (dest / f"pic-cs-{src.stem}.json").write_text(json.dumps(flatten(drop(json.loads(src.read_text()), ["Brick"]))))
    return root


# ---------------------------------------------------------------------------------------------------------------
# Scenes: the cells of a finished furnace, as the layouts and construction stages place them.

FACE = {(0, -1): "n", (0, 1): "s", (1, 0): "e", (-1, 0): "w"}
CORNER = {(-1, -1): "w", (-1, 1): "s", (1, -1): "n", (1, 1): "e"}


def ring(cx, cz, half, y, face_code, corner_code, cells, skip=()):
    """A square ring of laid bricks of half-width `half` about (cx, cz), one course at height y."""
    for dx in range(-half, half + 1):
        for dz in range(-half, half + 1):
            if max(abs(dx), abs(dz)) != half or (dx, dz) in skip:
                continue
            if abs(dx) == half and abs(dz) == half:
                side = CORNER[(dx // half, dz // half)]
                code = corner_code.format(side=side)
            else:
                nx = dx // half if abs(dx) == half else 0
                nz = dz // half if abs(dz) == half else 0
                code = face_code.format(side=FACE[(nx, nz)])
            cells.append({"at": [cx + dx, y, cz + dz], "code": code, "role": "block"})


def cupola_scene():
    cells = []
    x, y, z = 6, 1, 6
    # the hearth block draws no shape given to a scene, so its finished shape goes on a brick block's cell of the same turn
    cells.append({"at": [x, y, z], "code": "iiex:bandedbrick-face-red-s", "role": "core", "shape": "iiex:furnace/pic-cupolahearth"})
    for layer in (3, 4):
        ring(x, z, 1, y + layer, "iiex:hoopedbrick-face-red-{side}", "iiex:hoopedbrick-corner-red-{side}", cells)
    cells.append({"at": [x, y + 5, z + 1], "code": "iiex:furnace-cupolatop-e", "role": "core", "shape": "iiex:furnace/pic-cupolatop"})
    return cells


LEAN = 0.2  # voxels in for each voxel up, LeaningBrickMesh.Slope of the mod
LEAN_COURSES = 5
LEAN_FOOT = 56  # voxels from the furnace's middle to the wall's face at the lowest leaning course
LEAN_ROW = 4  # voxels, a row of the brick texture


def leaning_wall(face: dict, corner: dict) -> dict:
    """The leaning courses of the cold blast furnace as one shape about the middle of a cell, the lowest course on the
    cell's floor. `face` and `corner` are the banded brick's own shapes, whose bands and bars it takes; the brick is laid
    in rows tilted as the game leans the laid blocks."""
    tilt = round(math.degrees(math.atan(LEAN)), 3)
    banded = {e["name"]: e for shape in (face, corner) for e in shape["elements"]}

    def group(name, at, children, **turn):
        return {"name": name, "from": at, "to": at, "rotationOrigin": at, **turn, "faces": {}, "children": children}

    def moved(name, new, x0=None, x1=None, dx=0.0):
        e = banded[name]
        lo, hi = [e["from"][0] + dx, *e["from"][1:]], [e["to"][0] + dx, *e["to"][1:]]
        if x0 is not None:
            lo[0], hi[0] = x0, x1
        return {"name": new, "from": lo, "to": hi, "faces": e["faces"]}

    side = []
    for row in range(LEAN_COURSES * 16 // LEAN_ROW):
        y = row * LEAN_ROW
        depth = LEAN_FOOT - LEAN * y
        half = depth - LEAN * LEAN_ROW / 2
        v = 16 - y % 16
        edges = [-half, *(x for x in range(-56, 57, 16) if abs(x) < half), half]
        bricks = []
        for i, (x0, x1) in enumerate(zip(edges, edges[1:])):
            u = 16 - (x1 + 56) % 16 if (x1 + 56) % 16 else 0
            uv = [u, v - LEAN_ROW, min(16, u + x1 - x0), v]
            thin = [0, v - LEAN_ROW, 3, v]
            faces = {f: {"texture": "#front1", "uv": uv if f == "north" else thin} for f in ("north", "east", "west")}
            faces["up"] = {"texture": "#front1", "uv": [0, 0, uv[2] - u, 3]}
            bricks.append({"name": f"Row{row}_{i}", "from": [x0, 0, 0], "to": [x1, LEAN_ROW * math.hypot(1, LEAN), 3], "faces": faces})
        side.append(group(f"Row{row}", [0, y, -depth], bricks, rotationX=tilt))
    for course in range(LEAN_COURSES):
        y = course * 16
        depth = LEAN_FOOT - LEAN * y
        half = depth - LEAN * 12
        inner = 40 if course < 2 else 24
        cells = range(-inner, inner, 16)
        bands = [moved("BandNorth", f"Band{course}", -half, half)]
        bands += [moved(n, f"{n}{course}_{x}", dx=x) for x in cells for n in ("EyeNorth", "KeyNorth")]
        side.append(group(f"Course{course}", [0, y, -depth], bands, rotationX=tilt))
        bar = [moved(n, f"{n}{course}", dx=-16) for n in ("CornerBarNorth", "CornerEyeNorth")]
        side.append(group(f"Corner{course}", [depth, y, -depth], bar, rotationX=tilt, rotationZ=tilt))
    sides = [group(f"Side{turn}", [8, 0, 8], side, rotationY=turn) for turn in (0, 90, 180, 270)]
    return {"textures": corner["textures"], "elements": sides}


def coldblast_scene():
    cells = []
    x, y, z = 8, 1, 8
    # the hearth block draws no shape given to a scene, so its finished shape goes on a brick block's cell of the same turn
    cells.append({"at": [x, y, z], "code": "iiex:bandedbrick-face-red-e", "role": "core", "shape": "iiex:furnace/pic-coldblasthearth"})
    # layers 0-2: the laid courses at z = +-3 between the hearth's own sides
    for layer in range(3):
        for dx in range(-3, 4):
            for dz, side in ((-3, "n"), (3, "s")):
                code = f"iiex:bandedbrick-face-red-{side}"
                if abs(dx) == 3:
                    code = f"iiex:bandedbrick-corner-red-{CORNER[(dx // 3, dz // 3)]}"
                if layer == 2 and dx == 0:
                    code = f"iiex:pipe-riveted-passthroughbanded-red-ns-{side}"
                cells.append({"at": [x + dx, y + layer, z + dz], "code": code, "role": "block"})
    write_shape("coldblastwall", leaning_wall(source_shape(TREE, "furnace/bandedbrick"), source_shape(TREE, "furnace/bandedbrickcorner")))
    face = "iiex:bandedbrick-face-red-{side}"
    corner = "iiex:bandedbrick-corner-red-{side}"
    ring(x, z, 3, y + 3, face, corner, cells)
    cells.append({"at": [x, y + 4, z], "code": "iiex:bandedbrick-plain-red", "role": "block", "shape": "iiex:furnace/pic-coldblastwall"})
    ring(x, z, 2, y + 9, face, corner, cells)
    cells.append({"at": [x - 1, y + 10, z], "code": "iiex:furnace-coldblasttop-n", "role": "core", "shape": "iiex:furnace/pic-coldblasttop"})
    return cells


def smokestack_scene():
    """The least smoke stack, four wide banded courses under four small-banded ones, with one hollow fire on its intake."""
    cells = []
    x, y, z = 9, 1, 3
    brick = "game:claybricks-good-fire"
    cells += [{"at": [x + dx, y, z + dz], "code": brick, "role": "block"} for dx in (-1, 0, 1) for dz in (-1, 0, 1)]
    for level in (1, 2, 3):
        ring(x, z, 1, y + level, brick, brick, cells, skip=[(-1, 0)] if level == 1 else ())
    cells.append({"at": [x - 1, y + 1, z], "code": "iiex:smokestack-intake-fire-w", "role": "core"})
    for course, kind in enumerate(["face"] * 4 + ["step"] + ["thin"] * 2 + ["head"]):
        corner = "corner" if kind == "face" else f"{kind}corner"
        ring(x, z, 1, y + 4 + course, f"iiex:bandedbrick-{kind}-fire-{{side}}", f"iiex:bandedbrick-{corner}-fire-{{side}}", cells)
    # the forge's hood opens at its back, two cells above its foot, and the run drops one cell to the intake
    fire = x - 6
    cells.append({"at": [fire, y, z + 1], "code": "iiex:furnace-hollowfire-n", "role": "core", "shape": "iiex:furnace/pic-hollowfire"})
    cells.append({"at": [fire, y + 2, z], "code": "iiex:flue-junction-fire-es", "role": "block"})
    cells += [{"at": [i, y + 2, z], "code": "iiex:flue-straight-fire-we", "role": "block"} for i in range(fire + 1, x - 2)]
    cells.append({"at": [x - 2, y + 2, z], "code": "iiex:flue-junction-fire-wd", "role": "block"})
    cells.append({"at": [x - 2, y + 1, z], "code": "iiex:flue-junction-fire-eu", "role": "block"})
    return cells


# ---------------------------------------------------------------------------------------------------------------
# Construction stages: the shape with the groups a stage has not built yet left blank.

def keeps(patterns: list[str], path: str) -> bool:
    """The game's selectiveElements rule: a pattern names an element by its path, `X/*` takes X and everything under it."""
    parts = path.split("/")
    for pattern in patterns:
        segs = pattern.split("/")
        depth = min(len(parts), len(segs))
        if all(re.fullmatch(".*".join(re.escape(t) for t in segs[i].split("*")), parts[i]) for i in range(depth)):
            if len(parts) <= len(segs) or segs[-1] == "*":
                return True
    return False


def only(shape: dict, patterns: list[str]) -> dict:
    """Removes every element the patterns do not name."""
    def walk(elements, prefix):
        out = []
        for e in elements:
            path = prefix + e["name"]
            if not keeps(patterns, path):
                continue
            if "children" in e:
                e = dict(e, children=walk(e["children"], path + "/"))
            out.append(e)
        return out

    return dict(shape, elements=walk(shape["elements"], ""))


def marked(shape: dict, lo: list[float], hi: list[float]) -> dict:
    """Adds two specks at the corners lo and hi of a box about the whole subject. The renderer frames a scene by
    what it draws, so pictures of one subject with the same specks have the same frame; finish_set clears them."""
    def speck(name, at):
        faces = {f: {"texture": "#void", "uv": [0, 0, 1, 1]} for f in ("north", "east", "south", "west", "up", "down")}
        return {"name": name, "from": at, "to": [c + 0.05 for c in at], "faces": faces}

    textures = {**shape.get("textures", {}), "void": "iiex:block/void"}
    return dict(shape, textures=textures, elements=shape["elements"] + [speck("MarkLo", lo), speck("MarkHi", hi)])


def write_shape(name: str, shape: dict):
    void = WORK / "root/mods/pics/assets/iiex/textures/block/void.png"
    void.parent.mkdir(parents=True, exist_ok=True)
    Image.new("RGBA", (16, 16), (0, 0, 0, 0)).save(void)
    dest = WORK / "root/mods/pics/assets/iiex/shapes/furnace"
    dest.mkdir(parents=True, exist_ok=True)
    (dest / f"pic-{name}.json").write_text(json.dumps(shape))


def source_shape(tree: Path, source: str) -> dict:
    return json.loads((tree / f"mods/iiex/assets/iiex/shapes/{source}.json").read_text())


SHAPES = {
    "cupolahearth": ("furnace/cupolahearth", ["IronClayPlug", "Stage6/TuyereWRiveted", "Stage6/TuyereERiveted", "PlateSquare",
                                              "SquareY0", "SquareY1", "SquareY2", "BandY0", "BandY1", "BandY2",
                                              "BareCourse1", "BareCourse2", "BareIronTap", "BareTuyeres"]),
    "cupolatop": ("furnace/cupolatop", ["SquareY5", "SquareY6", "SquareY7", "SquareY8", "SquareHead", "SquareCourse",
                                        "RoundCourse", "StepsY7", "HeadY9", "BandY5", "BandY6", "BandY7", "BandY8", "BareY5"]),
    "coldblasthearth": ("furnace/coldblasthearth", ["IronClayPlug", "SlagClayPlug", "Stage3/TuyereWRiveted", "Stage3/TuyereERiveted",
                                                    "Stage4/NozzleWRiveted", "Stage4/NozzleERiveted", "BareFloor", "BareCourse1", "BareCourse2",
                                                    "BareBackStone", "BareSlagTap", "BareTimpstone", "BareIronTap"]),
    "coldblasttop": ("furnace/coldblasttop", ["OldY12Brick", "OldY12Band"]),
    "hollowfire": ("furnace/hollowfire", ["Coke", "Bed", "Flame", "Leak", "Bellows"]),
    "hollowfireplain": ("furnace/hollowfire", ["Coke", "Bed", "Flame", "Leak", "Bellows", "Masonry/Flue", "Frame/FlueIrons"]),
    "puddlinghearth": ("furnace/puddlinghearth", ["Fettle", "Pigs", "Chunks", "Balls", "Bath", "Boil", "Skin", "Nature", "Tools", "ClayPlug",
                                                  "BareBackHigh", "BareBackMid", "BareDoorHead", "BareFlueBridge", "BareJambs", "BareTapFront"]),
    "puddlingfirebox": ("furnace/puddlingfirebox", ["Coke", "BareBridge", "BareChamber", "BareChamberHigh", "BareFireLintel", "BareFireplace", "BareSill"]),
    "puddlingroof": ("furnace/puddlingroof", ["Centring"]),
    "puddlingtop": ("furnace/puddlingtop", []),
    "puddlingpull": ("furnace/puddlingpull", []),
}

HEARTH_BOX = ([-40, -20, -40], [56, 70, 56])  # shape units about the hearth part and its taps
TOP_BOX = ([-40, -20, -40], [56, 130, 56])


def specks_scene(name: str, hearth_like: str, box, x, y, z, code):
    """The scene of one subject's specks alone, and the shape that holds them."""
    write_shape(f"{name}-specks", flatten(marked({"elements": [], "textures": {}}, *box)))
    return [{"at": [x, y, z], "code": code, "role": "core", "shape": f"iiex:furnace/pic-{name}-specks"}]


def cupola_stage_sets(tree: Path) -> dict[str, dict]:
    """The cupola's build stages as sets: the hearth part and the top part, each stage by stage under its index.
    Each set is {"pics": {name: cells}, "specks": cells}."""
    x, y, z = 6, 1, 6
    sets = {}
    # the hearth goes on a brick block's cell, as in cupola_scene
    for name, code, box in (("cupolahearth", "iiex:bandedbrick-face-red-s", HEARTH_BOX), ("cupolatop", "iiex:furnace-cupolatop-e", TOP_BOX)):
        shape = source_shape(tree, f"furnace/{name}")
        shape["textures"]["common"] = COMMON_BRICK
        pics = {}
        for n, parts in stage_parts(definition(tree, "blocktypes", f"furnace/{name}")).items():
            if name == "cupolahearth":
                parts = parts + ["Stage6/TuyereWCast/*"] * (n >= 7) + ["Stage6/TuyereECast/*"] * (n >= 8)  # both paid cast
            write_shape(f"{name}-{n}", flatten(marked(only(shape, parts), *box)))
            pics[f"{name}-{n}"] = [{"at": [x, y, z], "code": code, "role": "core", "shape": f"iiex:furnace/pic-{name}-{n}"}]
        sets[name] = {"pics": pics, "specks": specks_scene(name, code, box, x, y, z, code)}
    return sets


SETS = {"cupolahearth": cupola_stage_sets, "cupolatop": cupola_stage_sets}
SET_VIEWS = {"cupolahearth": "ne", "cupolatop": "sw"}  # ne shows the hearth's tap face


def hollowfire_scene():
    return [{"at": [4, 1, 4], "code": "iiex:furnace-hollowfire-n", "role": "core", "shape": "iiex:furnace/pic-hollowfireplain"}]


# The hearth block does not draw a shape given to a scene; its finished shape goes on a firebox block's cell.
CARRIER = {"hearth": "firebox"}


def puddling_scene(tree_for_scene=None):
    """The cells the puddling setup ends with: parts at their placed cells, the stack foot of red brick with its
    lining, the seven hooped thin courses of the chimney, the chimney top and the damper pull."""
    cells = []
    for part, at in (("hearth", (5, 1, 5)), ("firebox", (3, 1, 5)), ("roof", (4, 3, 4)), ("top", (8, 11, 4)), ("pull", (8, 2, 6))):
        cells.append({"at": list(at), "code": f"iiex:furnace-puddling{CARRIER.get(part, part)}-n", "role": "core", "shape": f"iiex:furnace/pic-puddling{part}"})
    src = tree_for_scene / "mods/iiex/src/Structures/Furnaces"
    row = re.compile(r'new\(new\((-?\d+), (-?\d+), (-?\d+)\), "(\w+)", "(\w)"')
    foot = re.compile(row.pattern + r"(, true)?(, Floor: true)?\)")
    for x, y, z, kind, side, wall, floor in foot.findall((src / "Brickwork/StackFoot.cs").read_text()):
        # the last fit of a foot kind: the buckstay for a column, the plates for the rest
        fit = "stay" if kind.startswith("stackfootcolumn") else "plates"
        code = f"iiex:furnace-{kind}{'lined' if wall else ''}-{side}-{fit}-red"
        if floor:
            code = f"iiex:bandedbrick-linedtop-red-{side}"
        elif kind == "stackfoot":  # a cell without iron stays the brick it is laid in, lined or not
            code = f"iiex:bandedbrick-lined-red-{side}" if wall else "game:brickcourse-four-running-red"
        cells.append({"at": [5 + int(x), 1 + int(y), 5 + int(z)], "code": code, "role": "block"})
    for x, y, z, kind, side in row.findall((src / "Puddling/Casing/PuddlingCasingLayout.cs").read_text()):
        cells.append({"at": [5 + int(x), 1 + int(y), 5 + int(z)], "code": f"iiex:furnace-puddlingfirebox-{side}", "role": "core", "shape": f"iiex:furnace/pic-cs-{kind}"})
    for y in range(4, 11):
        ring(8, 4, 1, y, "iiex:hoopedbrick-thin-red-{side}", "iiex:hoopedbrick-thincorner-red-{side}", cells)
    return cells


def pipe_scene(tier):
    return lambda: [{"at": [4, 1, 3 + i], "code": f"iiex:pipe-{tier}-straight-ns", "role": "block"} for i in range(3)]


# ---------------------------------------------------------------------------------------------------------------
# Holders with their contents: a flask rammed with green sand round a pattern (the filling shape of the pattern's
# station, laid in the flask's own frame as the block entity tesselates it), and the same mould full of iron.

MOLTEN = (255, 138, 28)  # a hot iron surface; the renderer's own glow is a shader and a scene has none


def glow_texture():
    """Writes the metal's texture under the scratch root: speckled hot iron, brighter toward white."""
    import random
    rnd = random.Random(7)
    im = Image.new("RGBA", (16, 16))
    for x in range(16):
        for y in range(16):
            k = rnd.random()
            im.putpixel((x, y), (255, int(MOLTEN[1] + 70 * k), int(MOLTEN[2] + 80 * k * k), 255))
    path = WORK / "root/mods/pics/assets/iiex/textures/block/pic-metal.png"
    path.parent.mkdir(parents=True, exist_ok=True)
    im.save(path)


def definition(tree: Path, kind: str, name: str) -> Path:
    """The `kind` ("blocktypes" or "itemtypes") file `name` of iiex."""
    return tree / "mods/iiex/assets/iiex" / kind / f"{name}.json"


def bedded(shape: dict) -> dict:
    """The filling with every piece pressed: each Piece<k> group keeps its Bedded child and drops its Level child."""
    out = []
    for e in shape["elements"]:
        if re.fullmatch(r"Piece\d+", e["name"]) and e.get("children"):
            e = dict(e, children=[c for c in e["children"] if c["name"] == "Bedded"])
        out.append(e)
    return dict(shape, elements=out)


def cavity_boxes(fill: dict) -> tuple[list[list[float]], list[list[float]]]:
    """The boxes of a filling's `Metal` group: the pieces', then the runners' and gates'."""
    metal = next(e for e in fill["elements"] if e["name"] == "Metal")["children"]
    boxes = lambda *names: [e["from"] + e["to"] for e in metal if e["name"].startswith(names)]
    return boxes("Piece"), boxes("Runner", "Gate")


def metal_box(name: str, b: list[float], lift: float = 0.3) -> dict:
    faces = {f: {"texture": "#metal", "uv": [0, 0, 16, 16]} for f in ("north", "east", "south", "west", "up", "down")}
    return {"name": name, "from": b[:3], "to": [b[3], max(b[1] + 0.1, b[4] - lift), b[5]], "faces": faces}


# name -> (flask shape under shapes/casting, groups dropped, pattern, station, block code)
FILLED = {
    "smallflask": ("sandcastingsmallflask", [], "castgearblankpinion", "smallflask", "iiex:casting-smallflask-n"),
    "floorflask": ("sandcastingfloorflask", [], "castgearblankspur", "floorflask", "iiex:casting-floorflask-floor-n"),
    "pitflask": ("sandcastingpitflask", [], "castpipestraight", "pitflask", "iiex:casting-floorflask-pit-n"),
    "longflask": ("sandcastinglongflask", ["Cope", "CopeGear"], "castflywheelspoke", "longflask", "iiex:casting-longflask-fire-n"),
}


def filled_shapes(tree: Path):
    """Writes pic-<name>-sand and pic-<name>-cast under the scratch root for each holder in FILLED."""
    glow_texture()
    dest = WORK / "root/mods/pics/assets/iiex/shapes/furnace"
    dest.mkdir(parents=True, exist_ok=True)
    for name, (flask, dropped, pattern, station, _) in FILLED.items():
        shell = drop(source_shape(tree, f"casting/{flask}"), dropped)
        fill = bedded(source_shape(tree, f"casting/{station}-filling-{pattern}"))
        textures = {**shell.get("textures", {}), **fill.get("textures", {}), "andesite": "game:block/stone/sand/basalt",
                    "sand": "game:block/stone/sand/basalt", "metal": "iiex:block/pic-metal"}
        elements = shell["elements"] + fill["elements"]
        boxes, feed = cavity_boxes(fill)
        top = max([e["to"][1] for e in fill["elements"] if e["name"].startswith("Sand")] or [99])
        boxes = [b[:4] + [min(b[4], top), b[5]] for b in boxes]
        metal = [metal_box(f"Iron{i}", b) for i, b in enumerate(boxes)] + [metal_box(f"Feed{i}", b, 0.5) for i, b in enumerate(feed)]
        for suffix, extra in (("sand", []), ("cast", metal)):
            shape = dict(shell, textures=textures, elements=elements + extra)
            (dest / f"pic-{name}-{suffix}.json").write_text(json.dumps(flatten(shape, FLAT_PATH.get(name, ("Bed",)))))


# Holders dug into the ground, by the number of rows of soil on the two sides of their 2 x 2 footprint at (4,3,4) away
# from the camera, top row flush with the rim; the near sides stay open so the picture keeps the holder's size.
SUNK = {"floorflask": 1, "pitflask": 3}


def filled_scene(name: str, suffix: str):
    code = FILLED[name][4]

    def build():
        cells = [{"at": [4, 3, 4], "code": code, "role": "core", "shape": f"iiex:furnace/pic-{name}-{suffix}"}]
        for y in range(3, 3 - SUNK.get(name, 0), -1):
            for x in range(4, 7):
                for z in range(2, 5):
                    if (x, z) not in {(4, 3), (4, 4), (5, 3), (5, 4)}:
                        cells.append({"at": [x, y, z], "code": "game:soil-medium-none", "role": "block"})
        return cells
    return build


# Sand bed with its runner and pig moulds, the ladle holding iron and the bedding floor laid with a burden: shapes of
# the finished block with the carved channels left, a pour or a bed added as boxes.

def drop_named(shape: dict, tail: str) -> tuple[dict, list[list[float]]]:
    """The shape without the elements whose name ends in `tail`, and their boxes [x0, y0, z0, x1, y1, z1]."""
    found = []

    def walk(elements):
        out = []
        for e in elements:
            if e["name"].endswith(tail):
                assert not e.get("rotationY") and not e.get("rotationX") and not e.get("rotationZ"), e["name"]
                found.append(e["from"] + e["to"])
                continue
            out.append(dict(e, children=walk(e["children"])) if "children" in e else e)
        return out

    return dict(shape, elements=walk(shape["elements"])), found


def retextured(shape: dict, group: str, old: str, new: str) -> dict:
    """The shape with every face of the named group that takes texture #old taking #new."""
    def swap(e):
        faces = {k: dict(f, texture="#" + new) if f.get("texture") == "#" + old else f for k, f in e["faces"].items()}
        return dict(e, faces=faces, children=[swap(c) for c in e.get("children", [])]) if "children" in e else dict(e, faces=faces)

    return dict(shape, elements=[swap(e) if e["name"] == group else e for e in shape["elements"]])


def pour_shapes(tree: Path):
    """Writes pic-sandbed-sand, pic-ladle and pic-beddingfloor under the scratch root."""
    glow_texture()
    dest = WORK / "root/mods/pics/assets/iiex/shapes/furnace"
    dest.mkdir(parents=True, exist_ok=True)
    base = source_shape(tree, "casting/sandcastingbed")
    dry, _ = drop_named(base, "Full")
    textures = {**dry["textures"], "andesite": "game:block/stone/sand/basalt"}
    shape = dict(dry, textures=textures)
    (dest / "pic-sandbed-sand.json").write_text(json.dumps(flatten(shape, ("Base",))))

    ladle = source_shape(tree, "molten/ladle")
    keep = ["Stand/*", *(f"Vessel/{n}/*" for n in ("ShellBottomIn", "ShellBottomOut", "Shell1", "Shell2", "Shell3", "Band1",
                                                   "Band2", "RimBand", "LugN", "LugS", "Nozzle")),
            *(f"VesselLining/{n}/*" for n in ("FloorIn", "FloorOut", "Well", "Lining1", "Lining2", "Bath")),
            *(f"Fittings/{n}/*" for n in ("GuideLow", "GuideHigh", "LeverBracket")), "Stopper/*", "Lever/*"]
    ladle = drop(only(ladle, keep), ["VesselLining/Bath/CoverCharcoal", "VesselLining/Bath/CoverCoke"])
    ladle = retextured(ladle, "VesselLining", "ironingot", "metal")
    ladle = dict(ladle, textures={**ladle["textures"], "metal": "iiex:block/pic-metal"})
    (dest / "pic-ladle.json").write_text(json.dumps(flatten(ladle, ("Stand",))))

    for suffix, golden in (("", "ore/beddingfloor"), ("timber", "ore/beddingfloortimber")):
        floor = source_shape(tree, golden)
        (dest / f"pic-beddingfloor{suffix}.json").write_text(json.dumps(flatten(burden_bed(floor), ("Floor",))))


# The courses laid, bottom first: (texture, items). A course is items / 112.5 voxels thick.
BURDEN = [("ore", 225), ("lime", 225), ("ore", 225), ("lime", 225), ("ore", 225)]


def burden_bed(shape: dict) -> dict:
    """The bedding floor shape with the laid bed added, as BeddingGeometry draws it: a one-voxel row per voxel of
    height, each row's front at the slope's run from the toe at z 31, its texture the course that row falls in."""
    thick = [n / 112.5 for _, n in BURDEN]
    scale = min(1, 10 / sum(thick))
    edges, top = [], 0.0
    for (tex, _), th in zip(BURDEN, thick):
        edges.append((top, top + th * scale, tex))
        top += th * scale
    rows = []
    for r in range(int(top + 0.999)):
        mid = (r + min(r + 1, top)) / 2
        z1 = 31 - mid * 4 / 3
        tex = next(t for lo, hi, t in edges if lo <= (r + min(r + 1, top)) / 2 <= hi + 1e-9)
        y0, y1 = 2 + r, 2 + min(r + 1, top)
        # 16 vx tiles, so the texture keeps one texel to the voxel as the game's lump bed does
        xs = [-12, 4, 20, 28]
        zs = [-28, -12, 4, 20, z1]
        for i, (xa, xb) in enumerate(zip(xs, xs[1:])):
            for k, (za, zb) in enumerate(zip(zs, zs[1:])):
                if zb <= za or za >= z1:
                    continue
                zb = min(zb, z1)
                dx, dy, dz = xb - xa, y1 - y0, zb - za
                uv = {"north": [0, 0, dx, dy], "south": [0, 0, dx, dy], "east": [0, 0, dz, dy], "west": [0, 0, dz, dy],
                      "up": [0, 0, dx, dz], "down": [0, 0, dx, dz]}
                faces = {f: {"texture": "#" + tex, "uv": u} for f, u in uv.items()}
                rows.append({"name": f"Row{r}_{i}_{k}", "from": [xa, y0, za], "to": [xb, y1, zb], "faces": faces})
    textures = {**shape["textures"], "fire1": "game:block/clay/brick/four/running/black1",
                "ore": "game:item/resource/crushed/hematite", "lime": "game:item/resource/crushed/quartz"}
    bed = {"name": "Bed", "from": [0, 0, 0], "to": [0, 0, 0], "faces": {}, "children": rows}
    return dict(shape, textures=textures, elements=shape["elements"] + [bed])


def one_block(code: str, shape: str):
    return lambda: [{"at": [4, 1, 4], "code": code, "role": "core", "shape": f"iiex:furnace/pic-{shape}"}]


def breastwheel_hands_scene():
    return [
        {"at": [4, 0, z], "code": f"iiex:mpenergy-{hand}-normal-red-n", "role": "core"}
        for hand, z in (("breastwheel", 2), ("breastwheelmirror", 7))
    ]


SCENES = {
    "breastwheel-hands": (breastwheel_hands_scene, "sw"),
    "sandbed": (one_block("iiex:casting-sandbed-n", "sandbed-sand"), "sw"),
    "ladle": (one_block("iiex:molten-ladle-n", "ladle"), "sw"),
    "beddingfloor": (one_block("iiex:ore-beddingfloor-black-n", "beddingfloor"), "sw"),
    "beddingfloor-brick": (one_block("iiex:ore-beddingfloor-black-n", "beddingfloor"), "sw"),
    "beddingfloor-timber": (one_block("iiex:ore-beddingfloor-oak-n", "beddingfloortimber"), "sw"),
    "puddling": (lambda: puddling_scene(TREE), "sw"),
    "rivetedpipe": (pipe_scene("riveted"), "sw"),
    "castpipe": (pipe_scene("cast"), "sw"),
    **{n: (filled_scene(n, "sand"), "sw") for n in FILLED},
    "cupola": (cupola_scene, "sw"),
    "bf": (coldblast_scene, "sw"),
    "smokestack": (smokestack_scene, "sw"),
    "hollowfire": (hollowfire_scene, "sw"),
}


# Machines and stations: name -> (blocktype file under blocktypes, extra `exmod block` arguments).
# The finished machine is the golden's default variant unless `--variant` names another; the shape of a machine
# carries no stage or work groups.
MACHINES = {
    "tubblower": ("furnace/twintubblower", []),
    "breastwheel": ("mpenergy/breastwheel", []),
    "flywheel": ("mpenergy/flywheel", []),
    "bellyhelve": ("forming/bellyhelve", []),
    "lathe": ("forming/lathe", []),
    "rollingmill": ("forming/rollingmill", []),
    "shear": ("forming/shear", []),
    "nailcutter": ("forming/nailcutter", []),
    "riveter": ("forming/riveter", []),
    "boltcutter": ("forming/boltcutter", []),
    "shaper": ("forming/shaper", []),
    "drillingpress": ("forming/drillingpress", []),
    "officetable": ("crafting/ledger", []),
    "designtable": ("crafting/designtable", []),
    "workbench": ("crafting/workbench", []),
    "ledger": ("crafting/ledger", []),
    "beddingfloor-empty": ("ore/beddingfloor", []),
    "sandbed-empty": ("casting/sandbed", []),
    "smallflask-empty": ("casting/smallflask", []),
    "longflask-empty": ("casting/longflask", []),
    "castanvil": ("casting/castanvil", ["--variant=castanvil-iron"]),
    "ladle-empty": ("molten/ladle", []),
    "takeoff": ("mpenergy/takeoff", []),
    "ladlesupport": ("molten/ladlesupport", []),
    "shankladle": ("molten/shankladle", ["--variant=molten-shankladle-riveted-dried-n"]),
    "shankladle-riveted": ("molten/shankladle", ["--variant=molten-shankladle-riveted-dried-n"]),
    "shankladle-cast": ("molten/shankladle", ["--variant=molten-shankladle-cast-dried-n"]),
}

# Items a station page shows as its picture: name -> itemtype file under itemtypes.
ITEMS = {
    "chargingbox": "charging/chargingbox",
}


LIP_HALF = re.compile(r"((End|Port|Coupling)([NESW]))Lip([NS])")


def shows_lip_n(kind: str, letter: str, turn: float) -> bool:
    """Whether the game gives this end LipN: the rule of the site's packages/content/src/fittedKeys.ts."""
    quarter = "SENW".index(letter) + (2 if kind == "End" and letter in "NS" else 0)
    return (quarter + round(turn / 90)) % 4 in (0, 1)


def one_lip(shape: dict, turn: float = 0) -> tuple[dict, list[str]]:
    """The shape with the one lip half the game draws on each shaft end, and the names of the halves it empties (a
    layout may name them, so the group stays); an end that has a single half keeps it. `turn` is the shape's rotateY in degrees."""
    out = []

    def walk(elements):
        names = {e["name"] for e in elements}
        kept = []
        for e in elements:
            lip = LIP_HALF.fullmatch(e["name"])
            if lip and {f"{lip[1]}LipN", f"{lip[1]}LipS"} <= names and (lip[4] == "N") != shows_lip_n(lip[2], lip[3], turn):
                out.append(e["name"])
                kept.append({"name": e["name"], "from": e["from"], "to": e["from"], "faces": {}})
                continue
            kept.append(dict(e, children=walk(e["children"])) if "children" in e else e)
        return kept

    return dict(shape, elements=walk(shape["elements"])), out


def lipped(tree: Path, src: Path) -> tuple[Path, list[str]]:
    """The blocktype to draw a machine from and the arguments it needs: a copy, under another code, whose shape has one
    lip half on each shaft end, or the blocktype itself where its shape has none to leave out. The copy is read as the
    first of its variants stands."""
    data = json.loads(src.read_text())
    by_type = data.get("shapebytype") or data.get("shapeByType")
    entry = next(iter(by_type.values())) if by_type else data["shape"]
    base = entry.get("base", "")
    if not base.startswith("iiex:"):
        return src, []
    turn = entry.get("rotateY", next(iter(entry.get("rotateYByType", {}).values()), 0))
    shape, left_out = one_lip(source_shape(tree, base.removeprefix("iiex:")), turn)
    if not left_out:
        return src, []
    write_shape(f"lipped-{src.stem}", shape)
    drawn = f"iiex:furnace/pic-lipped-{src.stem}"
    for one in [*(by_type or {}).values(), data["shape"]]:
        if one.get("base") == base:
            one["base"] = drawn
    data["code"] = "pic-" + data["code"]
    out = WORK / "root/mods/pics/assets/iiex/blocktypes/furnace" / f"pic-lipped-{src.name}"
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_text(json.dumps(data))
    if layout := data.get("attributes", {}).get("layout"):
        beside = f"mods/iiex/assets/iiex/layouts/{layout.split(':')[-1]}.json"
        copy = WORK / "root/mods/pics" / beside.removeprefix("mods/iiex/")
        copy.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy(tree / beside, copy)
    return out, [f"--roots={WORK / 'root'}"]


def run_machine(tree: Path, name: str, ppu: int = 16):
    golden, extra = MACHINES[name]
    d = WORK / "machines" / name
    shutil.rmtree(d, ignore_errors=True)
    d.mkdir(parents=True)
    src, root = lipped(tree, definition(tree, "blocktypes", golden))
    cmd = [str(EXMOD), "block", str(src), f"--out={d}", "--views=iso", f"--ppu={ppu}", "--transparent", f"--roots={tree}", *extra, *root]
    subprocess.run(cmd, cwd=R, env=env(), check=True, stdout=subprocess.DEVNULL)
    pngs = sorted(d.glob("*-iso.png"))
    if len(pngs) != 1:
        sys.exit(f"{name}: expected one iso view, got {[p.name for p in pngs]}")
    finish(pngs[0], name, OUT)


# Machines of a mod other than iiex, by page slug: the mod's asset folder, its blocktype file and its wiki folder. The
# finished picture draws the parts of every stage.
OTHERS = {
    "blower": ("mods/bbm/assets/bbm", "blower", "wiki/pages/bbm"),
}


def other_blocktype(tree: Path, name: str) -> Path:
    assets, blocktype, _ = OTHERS[name]
    return tree / assets / "blocktypes" / f"{blocktype}.json"


def run_other(tree: Path, name: str, ppu: int = 16):
    src = other_blocktype(tree, name)
    parts = stage_parts(src)
    d = WORK / "machines" / name
    shutil.rmtree(d, ignore_errors=True)
    finish(stage_png(tree, src, [], parts[max(parts)], d, ppu), name, R / OTHERS[name][2] / "images")


def run_item(tree: Path, name: str, ppu: int = 16):
    d = WORK / "items" / name
    shutil.rmtree(d, ignore_errors=True)
    d.mkdir(parents=True)
    src = definition(tree, "itemtypes", ITEMS[name])
    cmd = [str(EXMOD), "item", str(src), f"--out={d}", "--views=iso", f"--ppu={ppu}", f"--roots={tree}"]
    subprocess.run(cmd, cwd=R, env=env(), check=True, stdout=subprocess.DEVNULL)
    pngs = sorted(d.glob("*-iso.png"))
    if len(pngs) != 1:
        sys.exit(f"{name}: expected one iso view, got {[p.name for p in pngs]}")
    finish(pngs[0], name, OUT)


# ---------------------------------------------------------------------------------------------------------------
# Build stages of machines and stations: the block drawn with the shape parts its construction stages have added so
# far, the golden's own selectiveElements first.

# Blocks with stages of their own that no MACHINES entry draws: the parts of the furnaces, whose finished pictures are
# scenes with their laid walls (the cupola's own stages are the SETS).
STAGED_EXTRA = {
    "floorflask": ("casting/floorflask", []),
    "coldblasthearth": ("furnace/coldblasthearth", []),
    "coldblasttop": ("furnace/coldblasttop", []),
    "hollowfire": ("furnace/hollowfire", []),
    "puddlinghearth": ("furnace/puddlinghearth", []),
    "puddlingfirebox": ("furnace/puddlingfirebox", []),
    "puddlingroof": ("furnace/puddlingroof", []),
    "puddlingtop": ("furnace/puddlingtop", []),
    "puddlingpull": ("furnace/puddlingpull", []),
}


# Groups a layout stage lists that the block hides until a band or an older world calls for them.
HIDDEN = {"coldblasttop": ["Band0", "Band1", "Band2", "Band3", "Band4", "OldY12Brick", "OldY12Band"]}


def layout_parts(golden: Path) -> dict[str, tuple[list[str], list[str]]]:
    """The element groups each stage of the blocktype's layout adds and those it takes away, by stage name; empty where
    it names no layout or the file is not beside it."""
    name = json.loads(golden.read_text()).get("attributes", {}).get("layout")
    if not name:
        return {}
    assets = next((p for p in golden.parents if p.name == "blocktypes"), golden.parent).parent
    layout = assets / "layouts" / f"{name.split(':')[-1]}.json"
    if not layout.exists():
        return {}
    hidden = HIDDEN.get(golden.stem, [])
    return {
        stage["name"]: ([e for e in stage.get("elements", []) if e not in hidden], stage.get("removes", []))
        for stage in json.loads(layout.read_text()).get("stages", [])
    }


def stage_parts(golden: Path) -> dict[int, list[str]]:
    """The part patterns of every built stage of a blocktype golden, by the stage's index: its selectiveElements and
    the groups of the stages up to it (a stage with no `addElements` adds what its layout stage of that name lists, and
    one with no `removeElements` takes away what that lists); a
    golden whose shape is per type has none of its own. A stage is built when it takes a stack or a tool."""
    data = json.loads(golden.read_text())
    parts = list(data.get("shape", {}).get("selectiveElements", []))
    stages = []
    for behavior in data.get("entityBehaviors", []):
        if "RightClickConstructable" in behavior.get("name", ""):
            stages = behavior["properties"]["stages"]
    drawn = layout_parts(golden)
    out = {}
    for index, stage in enumerate(stages):
        adds, removes = drawn.get(stage.get("name"), ([], []))
        for removed in stage.get("removeElements", removes):
            parts = [p for p in parts if p not in (removed, removed + "/*")]
        for added in stage.get("addElements", adds):
            parts.append(added if "*" in added else added + "/*")
        if stage.get("requireStacks") or stage.get("tool"):
            out[index] = list(dict.fromkeys(parts))
    return out


def stage_png(tree: Path, src: Path, extra: list[str], parts: list[str], d: Path, ppu: int) -> Path:
    d.mkdir(parents=True, exist_ok=True)
    cmd = [str(EXMOD), "block", str(src), f"--out={d}", "--views=iso", f"--ppu={ppu}", "--transparent",
           f"--roots={tree}", f"--selective={','.join(parts)}", *extra]
    subprocess.run(cmd, cwd=R, env=env(), check=True, stdout=subprocess.DEVNULL)
    return next(d.glob("*-iso.png"))


def aligned(im: Image.Image, ref: Image.Image) -> Image.Image:
    """The picture on a canvas of ref's size, moved to where its pixels lie inside ref's. The renderer frames each
    model by its own bounds, so a stage with fewer parts is drawn on a smaller canvas; every part it shows is also in
    the later stage, which pins the shift."""
    a = np.array(ref.getchannel("A")) > 0
    b = np.zeros_like(a)
    mask = np.array(im.getchannel("A")) > 0
    h, w = min(mask.shape[0], a.shape[0]), min(mask.shape[1], a.shape[1])
    b[:h, :w] = mask[:h, :w]
    shape = (a.shape[0] * 2, a.shape[1] * 2)
    score = np.fft.irfft2(np.conj(np.fft.rfft2(b, shape)) * np.fft.rfft2(a, shape), shape)
    dy, dx = np.unravel_index(int(np.argmax(score)), shape)
    dy, dx = (dy if dy < shape[0] // 2 else dy - shape[0]), (dx if dx < shape[1] // 2 else dx - shape[1])
    canvas = Image.new("RGBA", ref.size, (0, 0, 0, 0))
    canvas.paste(im, (dx, dy))
    return canvas


def distinct(keyed: dict[int, Image.Image]) -> list[int]:
    """The stage indices, in order, whose picture differs from the one of the stage before it; a stage whose parts stand
    inside the walls looks like its predecessor and has no picture of its own."""
    kept, previous = [], None
    for index in sorted(keyed):
        data = keyed[index].tobytes()
        if data != previous:
            kept.append(index)
        previous = data
    return kept


# The build stages drawn in the common brick of COMMON_BRICK, not their shape's.
STAGED_BRICKED = ("coldblast", "puddling")


def bricked(src: Path) -> Path:
    """A copy of a blocktype, under another code, painted with COMMON_BRICK; written into the root
    finished_shapes made, which the renderer indexes through --roots."""
    data = json.loads(src.read_text())
    data["code"] = "pic-" + data["code"]
    data["textures"]["common"] = {"base": COMMON_BRICK}
    out = WORK / "root/mods/pics/assets/iiex/blocktypes/furnace" / f"pic-{src.name}"
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_text(json.dumps(data))
    return out


def run_stages(tree: Path, name: str, ppu: int = 16):
    """Every built stage of one machine, one crop through all of them."""
    if name in OTHERS:
        src, extra, out = other_blocktype(tree, name), [], R / OTHERS[name][2] / "images"
    else:
        golden, extra = {**MACHINES, **STAGED_EXTRA}[name]
        src, out = definition(tree, "blocktypes", golden), OUT
    stem = FILE.get(name, name.removesuffix("-empty"))
    sets = stage_parts(src)
    if not sets:
        print(f"{name}: no built stages")
        return
    d = WORK / "stages" / stem
    shutil.rmtree(d, ignore_errors=True)
    if name.startswith(STAGED_BRICKED):
        src, extra = bricked(src), [*extra, f"--roots={WORK / 'root'}"]
    elif name not in OTHERS:
        src, root = lipped(tree, src)
        extra = [*extra, *root]
    with ThreadPoolExecutor(4) as pool:
        pngs = {i: pool.submit(stage_png, tree, src, extra, parts, d / str(i), ppu) for i, parts in sets.items()}
        keyed = {i: key(f.result()) for i, f in pngs.items()}
    last = keyed[max(keyed)]
    keyed = {i: aligned(im, last) for i, im in keyed.items()}
    boxes = [im.getbbox() for im in keyed.values() if im.getbbox()]
    box = (min(b[0] for b in boxes), min(b[1] for b in boxes), max(b[2] for b in boxes), max(b[3] for b in boxes))
    framed = {index: frame(im, box, STAGE_WIDTH) for index, im in keyed.items()}
    kept = distinct(framed)
    for index, im in framed.items():
        picture = out / f"{stem}-{index}.webp"
        if index in kept:
            save(im, f"{stem}-{index}", out, STAGE_QUALITY)
        else:
            picture.unlink(missing_ok=True)


STAGES = {n.removesuffix("-empty"): n for n in MACHINES} | {n: n for n in [*STAGED_EXTRA, *OTHERS]}



# ---------------------------------------------------------------------------------------------------------------
# Picture finishing.

def key(png: Path) -> Image.Image:
    """The scene PNG with its ground and grid made transparent."""
    im = Image.open(png).convert("RGBA")
    px = im.load()
    w, h = im.size
    for y in range(h):
        for x in range(w):
            if px[x, y][:3] in BACKGROUND:
                px[x, y] = (0, 0, 0, 0)
    return im


def frame(im: Image.Image, box, width: int = WIDTH) -> Image.Image:
    """Crops to box, adds the margin and scales to width."""
    im = im.crop(box)
    pad = int(im.width * MARGIN)
    canvas = Image.new("RGBA", (im.width + 2 * pad, im.height + 2 * pad), (0, 0, 0, 0))
    canvas.alpha_composite(im, (pad, pad))
    scale = width / canvas.width
    return canvas.resize((width, round(canvas.height * scale)), Image.LANCZOS)


GROUND = (95, 96, 93)  # the renderer's own ground, which its transparent mode leaves inside closed outlines


def clear_ground(im: Image.Image) -> Image.Image:
    """The picture with every ground-coloured pixel made transparent, closed gaps included."""
    r, g, b, a = im.convert("RGBA").split()
    hit = None
    for band, want in zip((r, g, b), GROUND):
        near = band.point(lambda v, want=want: 255 if abs(v - want) <= 1 else 0)
        hit = near if hit is None else ImageChops.darker(hit, near)
    return Image.merge("RGBA", (r, g, b, ImageChops.darker(a, ImageChops.invert(hit))))


def save(im: Image.Image, name: str, out: Path, quality: int = 92):
    """Writes the picture as webp at `quality`, lowered in steps of 6 until the file is at most MAX_BYTES or MIN_QUALITY is reached."""
    im = clear_ground(im)
    out.mkdir(parents=True, exist_ok=True)
    path = out / f"{FILE.get(name, name)}.webp"
    while True:
        im.save(path, "WEBP", quality=quality, method=6)
        if path.stat().st_size <= MAX_BYTES or quality - 6 < MIN_QUALITY:
            return
        quality -= 6


def finish(png: Path, name: str, out: Path):
    """Keys the scene ground out, crops to the model, adds the margin and scales to WIDTH."""
    im = key(png)
    save(frame(im, im.getbbox()), name, out)


def finish_set(pngs: dict[str, Path], specks: Path, out: Path):
    """Finishes a set of pictures of one subject with one crop, the union of their models, so the camera and scale
    stay the same from picture to picture. The scenes of a set must be framed alike by the renderer (see marked);
    `specks` is the scene of the specks alone, whose pixels are cleared from every picture. A picture that looks like
    the one before it is not kept (see distinct)."""
    clear = key(specks).getchannel("A").point(lambda a: 255 if a else 0)
    keyed = {n: key(p) for n, p in pngs.items()}
    for im in keyed.values():
        im.paste((0, 0, 0, 0), mask=clear.resize(im.size) if clear.size != im.size else clear)
    sizes = {im.size for im in keyed.values()}
    if len(sizes) != 1:
        sys.exit(f"set frames differ: {sizes}")
    boxes = [im.getbbox() for im in keyed.values() if im.getbbox()]
    box = (min(b[0] for b in boxes), min(b[1] for b in boxes), max(b[2] for b in boxes), max(b[3] for b in boxes))
    framed = {n: frame(im, box) for n, im in keyed.items()}
    kept = distinct(dict(enumerate(framed.values())))
    for index, (n, im) in enumerate(framed.items()):
        if index in kept:
            save(im, n, out)
        else:
            (out / f"{n}.webp").unlink(missing_ok=True)


def scene_png(tree: Path, name: str, cells: list, view: str, ppu: int) -> Path:
    """Renders one scene to its PNG; stops when a cell does not resolve."""
    d = WORK / "scenes" / name
    shutil.rmtree(d, ignore_errors=True)
    d.mkdir(parents=True)
    scene = d / f"{name}.scene.json"
    scene.write_text(json.dumps({"format": "setup-scene/1", "setup": name, "variant": None, "game": "1.22.7", "cells": cells}))
    cmd = [str(EXMOD), "scene", str(scene), f"--out={d}", f"--views={view}", f"--ppu={ppu}", f"--roots={tree}", f"--roots={WORK / 'root'}"]
    subprocess.run(cmd, cwd=R, env=env(), check=True, stdout=subprocess.DEVNULL)
    info = json.loads((d / f"{name}.json").read_text())
    if info["unresolved"]:
        sys.exit(f"{name}: unresolved {info['unresolved']}")
    return d / f"{name}-plain-{view}.png"


def run_scene(tree: Path, name: str, ppu: int):
    build, view = SCENES[name]
    finish(scene_png(tree, name, build(), view, ppu), name, OUT)


# ---------------------------------------------------------------------------------------------------------------
# Pages and their pictures.

def picture_files() -> set[str]:
    """The names of the finished pictures this script writes, `.webp` included."""
    return {f"{FILE.get(n, n)}.webp" for n in [*SCENES, *SETS, *MACHINES, *ITEMS, *OTHERS]}


def whole_run() -> list[str]:
    """The names a run with no --only draws."""
    return [*SCENES, *SETS, *MACHINES, *ITEMS, *OTHERS, *(f"stages:{n}" for n in STAGES)]


def station_slugs(wiki: Path) -> list[str]:
    """The slugs of the machine and station pages in the wiki's `_pages.md`."""
    kinds = (wiki / "_pages.md").read_text()
    out, kind = [], None
    for line in kinds.splitlines():
        head = re.match(r"  (\w+):$", line)
        if head:
            kind = head.group(1)
        slug = re.match(r"\s+- slug: (\S+)", line)
        if slug and kind in ("machines", "stations"):
            out.append(slug.group(1))
    return out


def page_kinds(wiki: Path, slug: str) -> list[str]:
    """The picture names a page's frontmatter `pictures:` lists, in order; empty where it lists none or has no source."""
    for source in wiki.rglob(f"{slug}.md"):
        front = re.match(r"---\n(.*?)\n---\n", source.read_text(), re.S)
        block = re.search(r"^pictures:\n((?:[ ]+.*\n?)+)", front.group(1) + "\n", re.M) if front else None
        if block:
            return [n.strip() for line in block.group(1).splitlines() for n in re.search(r"\[(.*)\]", line).group(1).split(",")]
    return []


def pages_without_pictures(wiki: Path) -> list[str]:
    """The pictures a machine or station page of the wiki needs that no entry of this script writes: its own
    `<slug>.webp` and a `<slug>-<name>.webp` for each name its frontmatter `pictures:` lists."""
    have = picture_files()
    missing = []
    for slug in station_slugs(wiki):
        for need in [slug, *(f"{slug}-{n}" for n in page_kinds(wiki, slug))]:
            if f"{need}.webp" not in have:
                missing.append(need)
    return missing


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("tree", nargs="?", default=str(DEFAULT_TREE))
    ap.add_argument("--only", nargs="*")
    ap.add_argument("--ppu", type=int, default=12)
    a = ap.parse_args()
    tree = Path(a.tree).resolve()
    global TREE
    TREE = tree
    WORK.mkdir(parents=True, exist_ok=True)
    finished_shapes(tree, SHAPES)
    filled_shapes(tree)
    pour_shapes(tree)
    wikis = [OUT.parent, *(R / wiki for _, _, wiki in OTHERS.values())]
    missing = [name for wiki in wikis for name in pages_without_pictures(wiki)]
    if missing:
        sys.exit("pages with no picture entry: " + ", ".join(missing))
    names = a.only or whole_run()
    built = {}
    for n in names:
        if n.startswith("stages:"):
            run_stages(tree, STAGES[n.removeprefix("stages:")])
        elif n in MACHINES:
            run_machine(tree, n)
        elif n in OTHERS:
            run_other(tree, n)
        elif n in ITEMS:
            run_item(tree, n)
        elif n in SCENES:
            run_scene(tree, n, a.ppu)
        elif n in SETS:
            built = built or SETS[n](tree)
            pngs = {pic: scene_png(tree, pic, cells, SET_VIEWS[n], a.ppu) for pic, cells in built[n]["pics"].items()}
            finish_set(pngs, scene_png(tree, n + "-specks", built[n]["specks"], SET_VIEWS[n], a.ppu), OUT)


if __name__ == "__main__":
    main()
