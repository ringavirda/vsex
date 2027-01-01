"""Writes break-hall.json: every machine finished in one hall, then broken one by one.

Usage: python3 -I break-hall.py <setups dir> [<out dir>]; the out dir defaults to the setups dir.
"""
import fnmatch, glob, json, os, re, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import steps as S

SET = sys.argv[1]
OUT = sys.argv[2] if len(sys.argv) > 2 else SET
TYPES = os.path.join(os.path.dirname(os.path.abspath(__file__)), "../../../../assets/iiex/blocktypes")

# The codes a break returns at the salvage ratio (IiexBreakReturns.Lost); every other ingredient returns whole.
LOST = ["game:burnedbrick-*", "game:refractorybrick-*", "game:mortar", "game:clay-*", "game:sand-*", "game:lime",
        "game:metalnailsandstrips-*", "iiex:rivet"]
TOOL = {"stack": "game:pickaxe-steel"}


def stages(node):
    if isinstance(node, dict):
        if isinstance(node.get("stages"), list):
            return node["stages"]
        node = list(node.values())
    if isinstance(node, list):
        for x in node:
            found = stages(x)
            if found:
                return found
    return None


def full(code):
    """Returns the code with its domain, a bare one being the game's."""
    return code if ":" in code or code.startswith("@") else "game:" + code


def single(blocktype):
    """Returns whether a stage pays one of a salvaged code: its break may return none of it, which `declared`, rolling
    the salvage on its own, can read as one."""
    return any(r.get("quantity", 1) == 1 and any(fnmatch.fnmatchcase(full(r["code"]), p) for p in LOST)
               for stage in stages(json.load(open(os.path.join(TYPES, blocktype + ".json"))))
               for r in stage.get("requireStacks", []))


# The code the hall pays for a wildcard ingredient, by machine id: the machines `single` holds for, and the ledger.
TUYERE = {"@(iiex:riveted-tuyere|iiex:cast-tuyere)": "iiex:cast-tuyere"}
PLANK = {"game:plank-*": "game:plank-aged"}
KEY = {"@(iiex:shaftkey|iiex:smallsquarehalf)": "iiex:shaftkey"}
PAID = {"coldhearth": TUYERE, "cupola": TUYERE, "puddling": PLANK, "office": PLANK, "lathe": KEY,
        "ledger": {"@(game:book-normal-.*)": "game:book-normal-brickred"}}


def whole(blocktype, paid):
    """Returns the ingredients of the construction in the blocktype file that a break returns whole: a list of
    {code, count}. paid maps a wildcard ingredient to the code paid for it; one it lacks is left out."""
    total = {}
    for stage in stages(json.load(open(os.path.join(TYPES, blocktype + ".json")))):
        for r in stage.get("requireStacks", []):
            code = paid.get(full(r["code"]), full(r["code"]))
            total[code] = total.get(code, 0) + r.get("quantity", 1)
    return [{"code": c, "count": n} for c, n in total.items()
            if not re.search(r"[*@{(]", c) and not any(fnmatch.fnmatchcase(c, p) for p in LOST)]


# id, code, the blocktype file of its construction or None, cell [x, y, z]; rows by size.
HALL = []


def row(z, step, entries, y=1):
    for i, (mid, code, built) in enumerate(entries):
        HALL.append((mid, code, built, [4 + i * step, y, z]))


row(6, 14, [
    ("breast", "iiex:mpenergy-breastwheel-normal-cream-e", "mpenergy/breastwheel"),
    ("mirror", "iiex:mpenergy-breastwheelmirror-normal-cream-n", "mpenergy/breastwheelmirror"),
], y=4)
row(22, 14, [
    ("coldhearth", "iiex:furnace-coldblasthearth-n", "furnace/coldblasthearth"),
    ("coldtop", "iiex:furnace-coldblasttop-n", "furnace/coldblasttop"),
    ("cupola", "iiex:furnace-cupolahearth-n", "furnace/cupolahearth"),
    ("cupolatop", "iiex:furnace-cupolatop-n", "furnace/cupolatop"),
    ("puddling", "iiex:furnace-puddlinghearth-n", "furnace/puddlinghearth"),
])
row(36, 9, [
    ("proof", "iiex:furnace-puddlingroof-n", "furnace/puddlingroof"),
    ("firebox", "iiex:furnace-puddlingfirebox-n", "furnace/puddlingfirebox"),
    ("puddlingtop", "iiex:furnace-puddlingtop-n", "furnace/puddlingtop"),
    ("hollowfire", "iiex:furnace-hollowfire-n", "furnace/hollowfire"),
    ("blower", "iiex:furnace-twintubblower-w", "furnace/twintubblower"),
    ("blowerm", "iiex:furnace-twintubblowermirror-w", "furnace/twintubblowermirror"),
    ("ladle", "iiex:molten-ladle-n", "molten/ladle"),
    ("charged", "iiex:molten-ladle-n", "molten/ladle"),
])
row(48, 9, [
    ("helve", "iiex:forming-bellyhelve-s", "forming/bellyhelve"),
    ("mill", "iiex:forming-rollingmill-w", "forming/rollingmill"),
    ("shear", "iiex:forming-shear-n", "forming/shear"),
    ("lathe", "iiex:forming-lathe-e", "forming/lathe"),
    ("shaper", "iiex:forming-shaper-n", "forming/shaper"),
    ("nails", "iiex:forming-nailcutter-e", "forming/nailcutter"),
    ("boltcutter", "iiex:forming-boltcutter-s", "forming/boltcutter"),
])
row(58, 7, [
    ("riveter", "iiex:forming-riveter-w", "forming/riveter"),
    ("support", "iiex:molten-ladlesupport-n", "molten/ladlesupport"),
    ("flywheel", "iiex:mpenergy-flywheel-normal-we", "mpenergy/flywheel"),
    ("takeoff", "iiex:mpenergy-takeoff-n", "mpenergy/takeoff"),
    ("floortimber", "iiex:ore-beddingfloor-oak-n", "ore/beddingfloortimber"),
    ("floorbrick", "iiex:ore-beddingfloor-cream-n", "ore/beddingfloor"),
    ("longflask", "iiex:casting-longflask-fire-n", "casting/longflask"),
    ("floorflask", "iiex:casting-floorflask-floor-n", "casting/floorflask"),
    ("pitflask", "iiex:casting-floorflask-pit-n", "casting/floorflask"),
    ("puddlingpull", "iiex:furnace-puddlingpull-n", "furnace/puddlingpull"),
])
row(68, 5, [
    ("table", "iiex:crafting-designtable-n", "crafting/designtable"),
    ("vice", "iiex:crafting-workbench-n", "crafting/workbench"),
    ("office", "iiex:crafting-officetable-n", "crafting/officetable"),
    ("ledger", "iiex:crafting-ledger-n", "crafting/ledger"),
    ("sandbed", "iiex:casting-sandbed-n", "casting/sandbed"),
    ("smallflask", "iiex:casting-smallflask-n", None),
    ("anvil", "iiex:castanvil-iron", None),
    ("shank", "iiex:molten-shankladle-riveted-dried-n", None),
    ("coupling", "iiex:mpenergy-disengagingcoupling-s-drawn", None),
    ("pulley", "iiex:mpenergy-shaft-pulley1-ns", None),
    ("linegear", "iiex:mpenergy-shaft-linegear16-ns", None),
    ("bevel", "iiex:mpenergy-bevel-ns", None),
    ("wallbox", "iiex:castiron-wallbox-red-n", None),
    ("wallboxmain", "iiex:castiron-wallboxmain-red-ns", None),
])
row(74, 4, [
    ("canal-start", "iiex:molten-canal-start-fire-e", None),
    ("canal-straight", "iiex:molten-canal-straight-fire-ns", None),
    ("canal-bend", "iiex:molten-canal-bend-fire-nw", None),
    ("canal-t", "iiex:molten-canal-tjunction-fire-wne", None),
    ("canal-cross", "iiex:molten-canal-xjunction-fire-nswe", None),
    ("canal-tap", "iiex:molten-canal-tap-fire-s", None),
    ("canal-slope", "iiex:molten-canal-slope-fire-s", None),
    ("cast-straight", "iiex:pipe-cast-straight-we", None),
    ("cast-bend", "iiex:pipe-cast-bend-nw", None),
    ("cast-corner", "iiex:pipe-cast-corner-unw", None),
    ("cast-t", "iiex:pipe-cast-tjunction-uns", None),
    ("cast-junction", "iiex:pipe-cast-junction-nsweud", None),
    ("cast-valve", "iiex:pipe-cast-pressurevalve-we-n", None),
    ("cast-pass", "iiex:pipe-cast-passthrough-fire-ns", None),
])
row(80, 4, [
    ("cast-passbend", "iiex:pipe-cast-passthroughbend-fire-ue", None),
    ("riveted-straight", "iiex:pipe-riveted-straight-ns", None),
    ("riveted-bend", "iiex:pipe-riveted-bend-un", None),
    ("riveted-t", "iiex:pipe-riveted-tjunction-wne", None),
    ("riveted-pass", "iiex:pipe-riveted-passthrough-fire-ns", None),
    ("beam", "iiex:castiron-beam-n", None),
    ("bracket", "iiex:castiron-bracket-n", None),
    ("column", "iiex:castiron-column-round-shaft", None),
    ("floor", "iiex:castiron-floor-fire", None),
    ("grating", "iiex:castiron-grating", None),
    ("stairs", "iiex:castiron-stairs-fire-up-north-free", None),
    ("gratestairs", "iiex:castiron-gratestairs-north", None),
    ("railing", "iiex:castiron-railing", None),
    ("chargingbox", "iiex:chargingbox-placed-empty-n", None),
    ("rakingrailing", "iiex:castiron-rakingrailing-both-north", None),
])


def lift(built):
    """Returns how many cells under its own the construction reaches, by its blocktype's fillers and its layouts."""
    def depths(node):
        if isinstance(node, dict):
            yield -node.get("y", 0) if "x" in node else 0
            if isinstance(node.get("at"), list):
                yield -node["at"][1]
            node = list(node.values())
        if isinstance(node, list):
            for x in node:
                yield from depths(x)

    attributes = json.load(open(os.path.join(TYPES, built + ".json"))).get("attributes", {})
    nodes = [v for k, v in attributes.items() if k.startswith("fillerOffsets")]
    layouts = os.path.join(TYPES, "../layouts", built)
    for path in glob.glob(layouts + ".json") + glob.glob(layouts + "-*.json"):
        nodes.append(json.load(open(path)).get("cells", []))
    return max([0, *depths(nodes)])


for _, _, built, cell in HALL:
    if built:
        cell[1] = max(cell[1], 1 + lift(built))


# The pieces fitted on a main shaft rather than placed: id to (axis, the items fitted, their hit points).
FITS = {"pulley": ("ns", [("iiex:pulley-1-main", None)]),
        "linegear": ("ns", [("iiex:linegear-16-main", None)]),
        "bevel": ("ns", [("iiex:bevelgear", None), ("iiex:bevelgear", [15, 8, 8])])}
for mid, _, _, cell in HALL:
    if mid in FITS:
        cell[1] = 2


def fitted(mid, cell):
    """The shaft cell beside one on a granite block, which carries it, then the shaft at cell with its gear fitted."""
    axis, items = FITS[mid]
    x, y, z = cell
    beside = [x - 1, y, z] if axis == "we" else [x, y, z - 1]
    shaft = "iiex:mpenergy-shaft-main-" + axis
    under = [beside[0], y - 1, beside[2]]
    out = [S.fill("game:rock-granite", under, under), S.place(mid + "-bearing", shaft, beside)]
    if mid == "bevel":
        branch = S.place(mid + "-branch", "iiex:mpenergy-shaft-main-we", [x + 1, y, z])
        branch["place"]["arms"] = "ew"
        out += [S.fill("game:rock-granite", [x + 1, y - 1, z], [x + 1, y - 1, z]), branch]
    out.append(S.place(mid, shaft, cell))
    for item, hit in items:
        out.append({"fit": {"at": S.at(mid), "stack": item, **({"hit": hit} if hit else {})}})
    return out


for mid, _, _, cell in HALL:
    if mid == "support":
        cell[1] = 3


for mid, _, _, cell in HALL:
    if mid == "canal-slope":
        cell[1], cell[2] = 2, 100


def run_ends(cell):
    """The start under the slope runner's drop and the level canal at its inlet, which the runner is laid against."""
    x, y, z = cell
    return [S.place("canal-slope-below", "iiex:molten-canal-start-fire-n", [x, y - 1, z - 9]),
            S.place("canal-slope-inlet", "iiex:molten-canal-straight-fire-ns", [x, y, z + 1]),
            {"stand": {"at": [x + 2, 1, z - 1]}}]


def holds(at, code):
    return {"expect": {"at": at, "block": code}}


def broken(mid, built, sneak=False, at=None):
    kw = {"sneak": True} if sneak else {}
    out = [{"break": {"at": at or S.at(mid), "with": TOOL, **kw}}, {"expect": {"drops": "declared"}}]
    back = whole(built, PAID.get(mid, {})) if built else []
    if back:
        out.append({"expect": {"drops": back}})
    return out


# A broken design table or ledger scatters the office table's top beside what `declared` reads: its planks whole, in the
# wood the table stores, or in oak when it was placed with none stored.
TOPPED = {"table": ("game:plank-aged", 5), "ledger": ("game:plank-oak", 4)}


def courses(mid):
    """The cold blast hearth paid stage by stage by hand: `complete` cannot finish it, its bands being wanted."""
    at = S.at(mid)

    def use(code, **kw):
        return {"interact": {"at": at, "with": {"stack": code}, **kw}}

    def paid(mats, tool):
        out = []
        for slot, (code, count) in enumerate(mats, 1):
            out += [{"select": {"slot": slot}},
                    {"interact": {"at": at, "with": {"stack": code, "count": count}, "keep": True}}]
        return out + [{"select": {"slot": 0}}, use(tool, returns=True, seconds=30)]

    plate, bolt, rod = "game:metalplate-iron", "iiex:bolt", "game:rod-iron"
    brick, clay, mortar = "game:burnedbrick-cream", "game:clay-fire", "game:mortar"
    hammer, trowel, wrench = "game:hammer-iron", "iiex:trowel-iron", "game:wrench-iron"
    out = []
    for bricks, mortars in ((48, 6), (57, 8)):
        out += paid([(brick, bricks), (mortar, mortars)], trowel)
    out += [use("iiex:cast-tuyere", returns=True), use("iiex:cast-tuyere", returns=True)]
    for mats, tool in (
        ([(plate, 1)], wrench), ([(plate, 1)], wrench),
        ([(brick, 2), (mortar, 1)], trowel), ([(brick, 2), (clay, 12), (bolt, 1)], trowel), ([(plate, 1)], wrench),
        ([(brick, 2), (mortar, 1)], trowel), ([(plate, 1), (rod, 1), (clay, 1)], hammer),
        ([(brick, 2), (clay, 12), (bolt, 1)], trowel), ([(plate, 1)], wrench),
    ):
        out += paid(mats, tool)
    return out + [{"expect": {"at": at, "member": "IsConstructed", "equals": True}}]


def plated(mid):
    """The ladle built stage by stage at its south standard: `complete` does not hold a stage's tool long enough."""
    plate, nail, rod, bolt = "game:metalplate-iron", "game:metalnailsandstrips-iron", "game:rod-iron", "iiex:bolt"
    brick = "game:refractorybrick-fired-tier1"
    mortar = "game:mortar"
    hammer, trowel, wrench = "game:hammer-iron", "iiex:trowel-iron", "game:wrench-iron"
    paid = [
        ([(plate, 3), (nail, 3)], hammer), ([(plate, 2), (nail, 2)], hammer), ([(plate, 2), (nail, 2)], hammer),
        ([(plate, 1), (nail, 1), (rod, 4), (bolt, 2)], hammer),
        ([(brick, 4), (mortar, 1)], trowel), ([(brick, 3), (mortar, 1)], trowel), ([(brick, 3), (mortar, 1)], trowel),
        ([("game:clay-fire", 4), (rod, 2), (bolt, 1)], wrench),
        ([(rod, 1), ("iiex:lever", 1), (plate, 1), (bolt, 1)], wrench),
    ]
    at = {"of": mid, "cell": [0, 0, 1]}
    out = []
    for mats, tool in paid:
        for slot, (code, count) in enumerate(mats, 1):
            out += [{"select": {"slot": slot}},
                    {"interact": {"at": at, "with": {"stack": code, "count": count}, "keep": True, "returns": True}}]
        out += [{"select": {"slot": 0}},
                {"interact": {"at": at, "with": {"stack": tool}, "seconds": 30, "returns": True}}]
    return out + [{"expect": {"at": S.at(mid), "member": "IsConstructed", "equals": True}}]


# The cell a ladle is struck at: the client selects no face of its principal.
STRUCK = [0, 0, 1]


# The pieces no place step can lay, set down by a use step on the floor below: id to (the item, which the break gives
# back, and the use's own fields).
SET_BY_USE = {"chargingbox": ("iiex:chargingbox", {"face": "u", "keys": ["sneak"]}),
              "railing": ("iiex:castiron-railing-straight", {"hit": [8, 16, 1]})}


def pour(mid):
    return {"call": {"at": S.at(mid), "method": "Receive", "args": [{"stack": "game:ingot-iron"}, 400, 1500]}}


def refused(mid, lang, **kw):
    return [{"break": {"at": {"of": mid, "cell": STRUCK}, "with": TOOL, **kw}},
            {"expect": {"refusal": {"lang": "game:ingameerror-" + lang}}},
            {"expect": {"at": S.at(mid), "member": "Units", "equals": 400}}]


width = max(c[0] for *_, c in HALL) + 8
depth = max(c[2] for *_, c in HALL) + 6
steps = [S.fill("game:rock-granite", [0, 0, 0], [width, 0, depth])]
for mid, code, built, cell in HALL:
    if mid in FITS:
        steps += fitted(mid, cell) + [holds(cell, code)]
        continue
    if mid in SET_BY_USE:
        item, fields = SET_BY_USE[mid]
        steps.append({"use": {"at": [cell[0], cell[1] - 1, cell[2]], "with": {"stack": item}, "seconds": 0, **fields}})
        continue
    if mid == "canal-slope":
        steps += run_ends(cell)
    if mid == "bracket":
        wall = [cell[0], cell[1], cell[2] - 1]
        steps.append(S.fill("game:rock-granite", wall, wall))
    step = S.place(mid, code, cell)
    if built and mid != "coldhearth" and built != "molten/ladle":
        step["place"]["complete"] = "all"
    steps.append(step)
    if mid == "coldhearth":
        steps += courses(mid)
    if built == "molten/ladle":
        steps += plated(mid)
# The player stands by the first machine, whose chunk the client holds only from near it.
steps.append({"stand": {"at": [2, 1, 2]}})
for mid, code, built, cell in HALL:
    if mid == "charged":
        continue
    # No place step names a piece set down by a use step.
    struck = {"of": mid, "cell": STRUCK} if mid == "ladle" else None
    taken = broken(mid, built, at=cell if mid in SET_BY_USE else struck)
    if built and single(built):
        taken[1:] = [{"expect": {"drops": whole(built, PAID.get(mid, {}))}}]
    if mid in TOPPED:
        taken[1] = {"expect": {"drops": [{"code": "iiex:crafting-officetable-n", "count": 1},
                                         {"code": TOPPED[mid][0], "count": TOPPED[mid][1]},
                                         {"code": "game:candle", "count": 3}]}}
    if mid in FITS:
        # The fitted gear is scattered beside what `declared` reads, and the shaft comes back bare.
        axis, items = FITS[mid]
        gear = [item for item, _ in items]
        taken[1] = {"expect": {"drops": [{"code": "iiex:mpenergy-shaft-main-" + axis, "count": 1}]
                               + [{"code": c, "count": gear.count(c)} for c in dict.fromkeys(gear)]}}
    steps += taken
    if mid in SET_BY_USE:
        steps.append({"expect": {"drops": [{"code": SET_BY_USE[mid][0], "count": 1}]}})
    steps.append(holds(cell, "game:air"))

steps += [pour("charged"), *refused("charged", "iiex-ladleliquid", sneak=True)]

setup = S.head("break-hall", "Every machine stands finished in one hall and is broken by the player one by one: each "
               "drops what it declares and every ingredient of its construction that a break does not salvage, "
               "whole. At the end a second stationary ladle holding iron refuses the break.",
               live="player break")
# Half-extents about the plot's origin: every chunk the hall reaches is loaded and held.
setup.update({"plot": [width + 2, 16, depth + 2], "seconds": 6, "record": {}})
setup["steps"] = steps
with open(os.path.join(OUT, "break-hall.json"), "w") as f:
    json.dump(setup, f, indent=2)
    f.write("\n")
