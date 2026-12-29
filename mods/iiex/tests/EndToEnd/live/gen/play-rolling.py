"""Writes play-rolling.json.

Reads play-puddling.json from the setups dir for the gathered kit and the puddling blocks it pays again,
play-power-foundry-small.json for the casing plates it hands play-puddling, and casting-plant-blast.json for the cupola plant's wheel, laid as plant.py's layout at (0, 0, 21).

Usage: python3 -I play-rolling.py <setups dir> [<out dir>]; the out dir defaults to the setups dir.
"""
import json, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import steps as S
import plant as PLANT

SET = sys.argv[1]
OUT = sys.argv[2] if len(sys.argv) > 2 else SET
PP = json.load(open(os.path.join(SET, "play-puddling.json")))
BS = json.load(open(os.path.join(SET, "casting-plant-blast.json")))["steps"]
BS_WHEEL = next(i for i, s in enumerate(BS) if s.get("place", {}).get("id") == "wheel")
RACE = [s for s in BS[:BS_WHEEL] if "fill" in s and s["fill"]["from"][1] > 0]
WATER = [s for s in BS if s.get("fill", {}).get("code", "").startswith("game:rapidwater-")]
FLOW = [s for s in BS if s.get("expect", {}).get("at") == {"of": "wheel"}]
PFS = json.load(open(os.path.join(SET, "play-power-foundry-small.json")))["pack"]["ends"]["stacks"]

# Every cell of the plot but the puddling furnace's, which its re-lay names. Cells are [x, y, z].
CELLS = {
    "table": [0, 0, 6],
    "bench": [3, 0, 6],
    "wheel": [12, 0, 18],
    "s1": [13, 2, 16],
    "coupling": [13, 2, 15],
    "flywheel": [13, 1, 14],
    "s2": [13, 2, 13],
    "s3": [13, 2, 12],
    "takeoff": [14, 1, 11],
    "s6": [13, 2, 10],
    "helve": [15, 1, 9],
    "anvil": [6, 0, 6],
    "input": [16, 2, 9],
    "far": [16, 2, 10],
    "lathe": [16, 2, 7],
    "mill": [13, 2, 6],
    "s8": [13, 2, 3],
    "shear": [13, 2, 2],
    "nfar": [18, 2, 13],
    "nail": [19, 1, 12],
    "bfar": [8, 2, 12],
    "bolter": [8, 2, 11],
    "rfar": [8, 2, 3],
    "riveter": [8, 1, 2],
    "forge": [3, 0, 9],
    "fbellows": [2, 0, 9],
    "fire": [5, 0, 2],
    "bellows": [7, 0, 3],
}

P = S.Plan()
add = P.add
def place(i, code, **kw): add(S.place(i, code, CELLS[i], **kw))
def craft(out, times=None, **kw): add(S.craft(out, times, **kw))
def thread(blanks):
    for step in S.threads(blanks):
        add(step)
def beside(i):
    """The stand two cells south of cell i, from which the hand fixes a shaft or fits a pulley there once a stand ran."""
    return {"stand": {"at": [CELLS[i][0], CELLS[i][1], CELLS[i][2] + 2]}}

SHEAR_BOLTS = 3 + 1 + 1
BOLTS = 19
LATHE_BOLTS = 18
MILL_BOLTS = 20
HOLLOW_BOLTS = 54
NAIL_BOLTS = 1 + 6
CUTTER_BOLTS = 2 + 1 + 1
RIVETER_BOLTS = 2 + 1 + 2 * 6
FASTENER_BUSHES = 2 + 7 + 8 + 2 + 4

# The stations
place("table", "iiex:crafting-designtable-n")
add({"complete": {"of": "table"}})
place("bench", "iiex:crafting-workbench-n")
thread(BOLTS)
craft("iiex:legvice")
add({"complete": {"of": "bench"}})

# The plant of play-puddling re-laid from its standing blocks
place("wheel", "iiex:mpenergy-breastwheel-normal-cream-n")
add({"complete": {"of": "wheel"}})
place("s1", "iiex:mpenergy-shaft-main-ns")
place("coupling", "iiex:mpenergy-disengagingcoupling-s-drawn")
place("flywheel", "iiex:mpenergy-flywheel-normal-ns")
add({"complete": {"of": "flywheel"}})
place("s2", "iiex:mpenergy-shaft-main-ns")
place("s3", "iiex:mpenergy-shaft-main-ns")
place("takeoff", "iiex:mpenergy-takeoff-n")
add({"complete": {"of": "takeoff"}})
place("s6", "iiex:mpenergy-shaft-main-ns")
place("helve", "iiex:forming-bellyhelve-w")
add({"complete": {"of": "helve"}})
add({"expect": {"at": {"of": "helve"}, "member": "IsConstructed", "equals": True}})
# The puddling furnace as play-puddling builds it: the hearth stands from it, the firebox, roof, chimney top and damper
# pull are crafted from the hearth's diagram, and the courses, chimney and casing are laid and paid as there
PPS = PP["steps"]
add(dict(next(st for st in PPS if st.get("craft", {}).get("output") == "iiex:diagram-furnace-puddlinghearth")))
for st in PPS:
    if st.get("craft", {}).get("output", "").startswith(("iiex:furnace-puddling", "iiex:flue-")) and "hearth" not in st["craft"]["output"]:
        add(dict(st))
RELAY_FROM = next(n for n, st in enumerate(PPS) if st.get("place", {}).get("id") == "hearth")
RELAY_TO = next(n for n, st in enumerate(PPS) if n > RELAY_FROM and st.get("fill", {}).get("code") == "game:rock-granite")
IRONS = ("iiex:castplate-casing", "iiex:castbuckstay", "iiex:band")
def casing_use(at, stack, count, **kw):
    return {"use": dict({"at": at, "with": {"stack": stack, "count": count}, "offHand": {"stack": "game:wrench-iron"}, "seconds": 0}, **kw)}
# The bolts the casing draws are fetched into slot 1 alone. The stack foot's casing is paid by side and column the same way. The hearth part's and the fire end's casing: plates a course, then a buckstay length a column and a band a rod pair, each
# click paying every cell of its set, so each count is the set's (a stay fits a whole column, a band the cells of one
# height and file)
CASING = (
    [casing_use(at, "iiex:castplate-casing", n) for at, n in (
        ([18, 0, 3], 8), ([18, 1, 3], 8), ([18, 2, 3], 8), ([18, 0, 5], 8), ([18, 1, 5], 6), ([18, 2, 5], 8),
        ([21, 0, 3], 4), ([21, 1, 3], 4), ([21, 2, 3], 4))]
    + [casing_use(at, "iiex:castplate-casing", 2, face="w") for at in ([18, 1, 4], [18, 2, 4])]
    + [casing_use(at, "iiex:castbuckstay", n) for at, n in (
        ([18, 2, 3], 3), ([19, 2, 3], 3), ([20, 2, 3], 3), ([18, 2, 5], 3), ([19, 2, 5], 2), ([20, 2, 5], 3),
        ([21, 2, 3], 3), ([22, 2, 3], 3))]
    + [casing_use([18, 2, 4], "iiex:castbuckstay", 2, face="w")]
    + [casing_use(at, "iiex:band", n) for at, n in (([18, 2, 3], 3), ([19, 2, 3], 2), ([20, 2, 3], 2), ([22, 2, 3], 2))]
)
FOOT = (
    [casing_use(at, "iiex:castplate-casing", n) for at, n in (([23, 0, 3], 4), ([23, 0, 5], 4), ([25, 1, 4], 1))]
    + [casing_use(at, "iiex:castbuckstay", 3) for at in ([23, 2, 3], [25, 2, 3], [23, 2, 5], [25, 2, 5])]
)
CASING_BOLTS = 17
casing_done = foot_done = bolts_fetched = False
for n, st in enumerate(PPS[RELAY_FROM:RELAY_TO], RELAY_FROM):
    if st.get("select", {}).get("slot") in (2, 3, 4) and "iiex:bolt" in json.dumps(PPS[n + 1]):
        continue
    if st.get("expect", {}).get("slot") in (2, 3, 4) and st["expect"].get("code", "") is None:
        continue
    if st.get("interact", {}).get("with", {}).get("stack") == "iiex:bolt":
        if bolts_fetched:
            continue
        bolts_fetched = True
        st = {"interact": dict(st["interact"], **{"with": {"stack": "iiex:bolt", "count": CASING_BOLTS}})}
    if st.get("use", {}).get("with", {}).get("stack") in IRONS and not st["use"].get("keep"):
        if st["use"]["at"][0] >= 23:
            if not foot_done:
                for c in FOOT:
                    add(c)
                foot_done = True
        elif not casing_done:
            for c in CASING:
                add(c)
            casing_done = True
        continue
    if "place" in st:
        i = {"fire": "firebox"}.get(st["place"]["id"], st["place"]["id"])
        CELLS[i] = st["place"]["at"]
        st = {"place": dict(st["place"], id=i)}
    add(st)

PLT = PLANT.Plant(P, origin=(0, 0, 21), placed=True)
# The plant's ground with the small pit's hole, the ladle's pit, the outlet's trench and the three pits open; each
# pit's three courses sunk so its top course takes the outlet at y -1. It is laid before the water is let in, and
# keeps the first wheel's tailwater off the plant's cells
OPEN = {(x, z) for x in range(18, 20) for z in range(36, 38)}
OPEN |= {(x, z) for x in range(16, 19) for z in range(21, 24)} | {(17, 20)}
OPEN |= {(x, 22) for x in range(6, 16)} | {(x, z) for x in (12, 9, 6) for z in (23, 24)}
OPEN |= {(x, z) for x in (12, 13, 9, 10, 6, 7) for z in range(25, 27)}
for z in range(48):
    x = 0
    while x < 36:
        if (x, z) in OPEN:
            x += 1
            continue
        x1 = x
        while x1 + 1 < 36 and (x1 + 1, z) not in OPEN:
            x1 += 1
        add(S.fill(PLANT.GRANITE, PLT.c((x, 0, z)), PLT.c((x1, 0, z))))
        x = x1 + 1

# The water that turns the wheel, as play-puddling lets it in
add({"fill": {"code": "game:rock-granite", "from": [16, 2, 17], "to": [23, 2, 19]}})
add({"fill": {"code": "game:rock-granite", "from": [16, 3, 17], "to": [22, 3, 17]}})
add({"fill": {"code": "game:rock-granite", "from": [16, 3, 19], "to": [22, 3, 19]}})
add({"repeat": {"times": 4, "steps": [{"interact": {"at": {"of": "wheel", "cell": [3, 3, 0]}, "control": "sluice", "returns": True}}]}})
for x, code in zip(range(16, 23), ("w-2", "w-3", "w-4", "w-5", "w-6", "w-7", "still-7")):
    add({"fill": {"code": "game:rapidwater-" + code, "from": [x, 3, 18], "to": [x, 3, 18]}})
add({"wait": {"seconds": 2}})
S6 = {"at": {"of": "s6"}, "network": "mpshaft", "member": "Speed"}
add({"wait": {"until": dict(S6, max=-2.0), "max": 200}})

# The anvil, which smiths the cupola's pieces and the lathe's
place("anvil", "game:anvil-iron")

# The roller blanks, poured from cupola iron through the stationary ladle into three pit flasks: the cupola plant of
# casting-plant-blast laid south of the shop at (0, 0, 21), the ladle and its support as play-kiln-foundry builds them
ILT, LADLE_STAND, TAP_STAND = (PLT.cell(n) for n in ("ladle", "ladle-stand", "tap-stand"))
P.door = "door-cu"
P.floor = [4, 0, 46]
door_lever, charge, light = P.door_lever, P.charge, P.light
def soak(until, half=3, rounds=8): P.soak(until, half, rounds)
SL = P.sl
SL["tool"], SL["rest"] = 9, 8
LS = 0

MINPOUR = 1300
LADLE = "iiex:molten-shankladle-riveted-dried-n"
TAP = PLT.cell("iron-tap")
POOL = {"at": {"of": "cupola"}, "member": "Pool.LiquidIronUnits"}
BIT, BITBOX = "iiex:metalbit-castiron", 150
P.pool, P.tap_at, P.tap_stand, P.minpour = POOL, TAP, TAP_STAND, MINPOUR
P.bit, P.bitbox, P.bit_slots = BIT, BITBOX, 3
UNLAID = [PLT.c(x) for x in ((22, 1, 39), (18, 1, 39), (18, 1, 38), (19, 1, 41), (19, 1, 42),
                                         (21, 1, 41), (21, 1, 42), (21, 1, 43))]
CHIP = [c for c in PLT.small_chip() if c not in UNLAID]
CHIPSTAND = PLT.small_chip_stands()
P.chip_cells, P.chip_stands, P.drop = CHIP, CHIPSTAND, PLT.c((17, 1, 35))

CF = PLANT.CF
CELL = "BEBehaviorMoltenCell."
STAGE = "ExRightClickConstructable.CurrentCompletedStage"

PLATES = ((12, 1, 33), (13, 1, 33))
CUT_STAND = PLT.c((22, 1, 41))
GATHER_TEE = PLT.c((21, 1, 40))
LADLE_ST = {"of": "pour-ladle"}
STEEL_STAND, STOPPER, SUPPORT = PLT.c((19, 1, 22)), PLT.c((18, 0, 22)), PLT.c((17, 1, 20))
UNITS = {"at": LADLE_ST, "member": "Units"}
TEMP = {"at": LADLE_ST, "member": "Temperature"}
BLANK, BLANK_UNITS = "iiex:castrollerblank", 7360
TAPS = (9000, 14000, 18500)
LIFT = 3 * BLANK_UNITS + 1100
# Per pit: id, the cell its diagram is used on (its east face), the stand and the press cell
PITS = (
    ("pit-a", (11, -1, 25), (11, 1, 25), (13, -1, 26)),
    ("pit-b", (8, -1, 25), (8, 1, 25), (10, -1, 26)),
    ("pit-c", (5, -1, 25), (5, 1, 25), (7, -1, 26)),
)
PATTERNS = ("castcanalplate", "castrollerblanks")
POUR_BOLTS = 68
def plant_place(i, code, at): add(S.place(i, code, at))

# The diagrams, the cupola's rivet and hoops, the patterns, the ladle and its support, its bolts and the canal pieces
for dg in ("molten-smallflask", "molten-sandbed", "pipe-riveted", "furnace-cupola", "item-plate", "molten-ladle",
           "item-stock"):
    craft("iiex:diagram-" + dg, at=S.at("table"), with_={"medium": "game:charcoal", "parchment": "game:paper-parchment"})
for made in ["iiex:rivet"] * 5 + ["iiex:hoop"] * 6 + ["iiex:hoop-thin"] * 3:
    add({"interact": {"at": {"of": "anvil"}, "with": {"stack": "game:ingot-iron", "temperature": 1100}, "keys": ["sneak"], "returns": True}})
    add({"call": {"at": {"of": "anvil"}, "method": "Smith", "args": [made]}})
craft("iiex:pipe-riveted-bend-nw", 2, at=S.at("bench"))
craft("iiex:pipe-riveted-tjunction-uns", 1, at=S.at("bench"))
craft("iiex:cupolahat", at=S.at("bench"))
craft("iiex:patternboard", (len(PATTERNS) * 2 + 3) // 4)
for pat in PATTERNS:
    craft("iiex:pattern-" + pat, at=S.at("bench"))
craft("iiex:casting-smallflask-n", len(PLATES), at=S.at("bench"))
thread(POUR_BOLTS)
craft("iiex:molten-ladle-n", at=S.at("bench"))
craft("iiex:molten-ladlesupport-n", at=S.at("bench"))
for code, times in (("start-fire-s", 1), ("straight-fire-ns", 18), ("bend-fire-nw", 2), ("tjunction-fire-esw", 2)):
    craft(CF + code, times, at=S.at("bench"))

for a, b in (((18, -1, 36), (19, -1, 37)), ((17, -1, 20), (17, -1, 23)), ((6, -1, 22), (16, -1, 22)),
             ((12, -1, 23), (12, -1, 24)), ((9, -1, 23), (9, -1, 24)), ((6, -1, 23), (6, -1, 24)),
             ((12, -3, 25), (13, -1, 26)), ((9, -3, 25), (10, -1, 26)), ((6, -3, 25), (7, -1, 26))):
    add({"dig": {"from": PLT.c(a), "to": PLT.c(b)}})

# The plant laid: the wheel under its own id, the cupola with its drive, the canal with the gather tee in the second
# coupling's place
PLANT.LAYOUT["cupola-wheel"] = [(row[0], "waterwheel") + tuple(row[2:]) for row in PLANT.LAYOUT["wheel"]]
PLT.raw(RACE)
PLT.lay("cupola-wheel")
PLT.raw(WATER)
add({"wait": {"seconds": 3}})
PLT.raw([{"expect": dict(s["expect"], at={"of": "waterwheel"})} for s in FLOW])
PLT.lay("axle-line")
PLT.lay("cupola-drive")
PLT.lay("main-twin", "second-set", "cupola")
PLT.lay("iron-start")
PLANT.LAYOUT["kiln-canal"] = [row for row in PLANT.LAYOUT["small-canal"]
                              if row[1] not in ("tee-stub-c", "coupling-feed", "pit-feed") and row[1] != (21, 1, 40)]
PLT.lay("kiln-canal")
plant_place("gather-tee", CF + "tjunction-fire-wne", GATHER_TEE)
for n, cell in enumerate(PLATES):
    plant_place("plate-%d" % (n + 1), "iiex:casting-smallflask-n", PLT.c(cell))
add(S.fill(PLANT.GRANITE, P.drop, P.drop))


def pay(at, mats, tool=None):
    """Pays one construction stage of the block at: each (code, count) of mats from its own hotbar slot from 1 up, then
    the tool used 30 s from slot 0 when given."""
    for slot, (code, n) in enumerate(mats, 1):
        add({"select": {"slot": slot}})
        add({"interact": {"at": at, "with": {"stack": code, "count": n}, "keep": True, "returns": True}})
    add({"select": {"slot": 0}})
    if tool:
        add({"interact": {"at": at, "with": {"stack": tool}, "seconds": 30, "returns": True}})


# The ladle built by stages at its pit, then the support hung on its north side and paid
PLATE_I, NAIL, ROD, BOLT = "game:metalplate-iron", "game:metalnailsandstrips-iron", "game:rod-iron", "iiex:bolt"
BRICK = "game:refractorybrick-fired-tier1"
HAMMER, TROWEL, WRENCH = "game:hammer-iron", "iiex:trowel-iron", "game:wrench-iron"
LSTAGES = [
    ([(PLATE_I, 3), (NAIL, 3)], HAMMER), ([(PLATE_I, 2), (NAIL, 2)], HAMMER), ([(PLATE_I, 2), (NAIL, 2)], HAMMER),
    ([(PLATE_I, 1), (NAIL, 1), (ROD, 4), (BOLT, 2)], HAMMER),
    ([(BRICK, 4)], TROWEL), ([(BRICK, 3)], TROWEL), ([(BRICK, 3)], TROWEL),
    ([("game:clay-fire", 4), (ROD, 2), (BOLT, 1)], WRENCH), ([(ROD, 1), ("iiex:lever", 1), (PLATE_I, 1), (BOLT, 1)], WRENCH),
]
add({"stand": {"at": STEEL_STAND}})
plant_place("pour-ladle", "iiex:molten-ladle-n", PLT.c((17, 0, 22)))
for n, (mats, tool) in enumerate(LSTAGES, 1):
    pay(LADLE_ST, mats, tool)
    add({"expect": {"at": LADLE_ST, "member": STAGE, "equals": n}})
add({"expect": {"at": LADLE_ST, "member": "IsConstructed", "equals": True}})
add({"expect": {"at": LADLE_ST, "member": "LeverSide.Code", "equals": "east"}})
add({"select": {"slot": 1}})
add({"interact": {"at": PLT.c((17, 1, 21)), "face": "n", "with": {"stack": "iiex:molten-ladlesupport-n"}, "aim": "ray"}})
add({"expect": {"at": SUPPORT, "block": "iiex:molten-ladlesupport-s"}})
pay(SUPPORT, [("iiex:cast-ladlesupport-launder", 1)])
add({"expect": {"at": SUPPORT, "member": STAGE, "equals": 1}})
pay(SUPPORT, [("game:clay-fire", 2)])
add({"expect": {"at": SUPPORT, "member": STAGE, "equals": 2}})


def run(i, code, a, b, f1, f2):
    """Lays a straight canal run from cell a to cell b with face f1 open at a and f2 at b."""
    a, b = PLT.c(a), PLT.c(b)
    add({"run": {"id": i, "code": CF + code, "from": a, "to": b, "family": PLANT.CFAM,
                 "open": [{"at": a, "face": f1}, {"at": b, "face": f2}]}})



# The outlet canal on the trench floor from the nozzle west through two tees, each feeding a pit south of it, to a
# bend south into the third pit
plant_place("outlet", CF + "start-fire-w", PLT.c((17, -1, 22)))
run("outlet-w", "straight-fire-we", (13, -1, 22), (16, -1, 22), "w", "e")
plant_place("outlet-tee", CF + "tjunction-fire-esw", PLT.c((12, -1, 22)))
run("outlet-a", "straight-fire-ns", (12, -1, 23), (12, -1, 24), "n", "s")
run("outlet-bw", "straight-fire-we", (10, -1, 22), (11, -1, 22), "w", "e")
plant_place("outlet-tee-b", CF + "tjunction-fire-esw", PLT.c((9, -1, 22)))
run("outlet-b", "straight-fire-ns", (9, -1, 23), (9, -1, 24), "n", "s")
run("outlet-cw", "straight-fire-we", (7, -1, 22), (8, -1, 22), "w", "e")
plant_place("outlet-bend", CF + "bend-fire-se", PLT.c((6, -1, 22)))
run("outlet-c", "straight-fire-ns", (6, -1, 23), (6, -1, 24), "n", "s")
for pid, cell, stand, _ in PITS:
    add({"stand": {"at": PLT.c(stand)}})
    add({"use": {"id": pid, "at": PLT.c(cell), "face": "e", "with": {"stack": PLANT.DIAGRAM_FLASK},
                 "offHand": {"stack": PLANT.SAND, "count": 4}, "seconds": 0}})
    add({"complete": {"of": pid}})

RAMMED = set()


def ram(F, stand, pattern, press=None, times=1, at=None):
    """Rams the flask F with greensand at the cell at (F when None) from stand, once (a shaken-out flask stands full),
    and presses the pattern times: on the flask, or at the cell press for a pit's or the long flask's."""
    add({"stand": {"at": stand}})
    if json.dumps(F) not in RAMMED:
        RAMMED.add(json.dumps(F))
        craft("iiex:greensand", with_={"S": "game:sand-granite", "C": "game:clay-blue"})
        add({"interact": {"at": at or F, "with": {"stack": "iiex:greensand"}, "returns": True}})
    add({"expect": {"at": F, "member": "Sand", "equals": "Full"}})
    for _ in range(times):
        add({"interact": {"at": press or F, "with": {"stack": "iiex:pattern-" + pattern}, "returns": True}})
    if press:
        add({"expect": {"at": F, "member": "Pressed", "equals": times}})
    else:
        add({"expect": {"at": F, "member": "HasImpression", "equals": True}})


def trip(F, fstand, units, slack=0, into=None, more=()):
    """One shank-ladle trip from the pack: the ladle takes units at the tap and pours flask F. slack: the units the
    ladle may hold above units when the plug lands. into: the units F holds when it is poured, units when None. more:
    (flask, units) pairs poured from the same ladle after F."""
    add({"stand": {"at": LADLE_STAND}})
    add({"select": {"slot": LS}})
    add({"interact": {"at": ILT, "with": {"stack": LADLE}, "returns": True}})
    add({"expect": {"at": ILT, "member": "IsLadle", "equals": True}})
    add({"select": {"slot": SL["tool"]}})
    add({"interact": {"at": TAP, "returns": True, "with": {"stack": "iiex:tool-rabble"}}})
    add({"select": {"slot": LS}})
    add({"wait": {"until": {"at": ILT, "member": "LadleCurrentUnits", "min": units}, "max": 400}})
    add({"select": {"slot": SL["tool"]}})
    add({"interact": {"at": TAP, "with": {"stack": "game:clay-fire", "count": 4}, "returns": True}})
    add({"expect": {"at": {"of": "cupola"}, "member": "IronHole.IsPlugged", "equals": True}})
    add({"select": {"slot": LS}})
    add({"expect": {"at": ILT, "member": "LadleCurrentUnits", "min": units, "max": units + slack}})
    add({"expect": dict(POOL, min=0, max=5119)})
    add({"interact": {"at": ILT, "keys": ["sneak"], "keep": True, "returns": True}})
    add({"expect": {"at": ILT, "member": "IsLadle", "equals": False}})
    add({"expect": {"slot": LS, "code": LADLE}})
    add({"stand": {"at": fstand}})
    for V, u in [(F, units if into is None else into)] + list(more):
        add({"use": {"at": V, "hit": [10.0, 13.5, 11.0], "face": "u", "seconds": 16, "keep": True}})
        add({"expect": {"at": V, "member": CELL + "CellAmount", "equals": u}})
        add({"expect": {"at": V, "member": CELL + "CellTemperature", "min": MINPOUR}})
    add({"stand": {"at": LADLE_STAND}})
    add({"interact": {"at": ILT, "returns": True}})
    add({"expect": {"at": ILT, "member": "LadleCurrentUnits", "min": 0, "max": slack}})


CANALPLATE = "iiex:canalplate"


def cut(tee, face, stand=CUT_STAND):
    """Puts a canal plate on the tee's face from stand."""
    add({"stand": {"at": stand}})
    add({"select": {"code": CANALPLATE}})
    add(S.plate_fit(tee, face))
    add({"expect": {"at": tee, "member": "HasPlate", "equals": True}})


def canal_plates():
    """Two small flasks pressed with the canal plate pattern and poured 120 u each from one 240 u shank ladle with the
    trunk to the casting bed open, shaken out into slots 1 and 6 and the canal chipped."""
    F, F2, fstand = {"of": "plate-1"}, {"of": "plate-2"}, PLT.c((PLATES[0][0], 1, 31))
    ram(F, fstand, "castcanalplate")
    ram(F2, fstand, "castcanalplate")
    trip(F, fstand, 240, 20, 120, [(F2, 120)])
    add({"select": {"slot": SL["rest"]}})
    soak({"all": [{"at": V, "member": CELL + "IsHardened", "equals": True} for V in (F, F2)]})
    add({"stand": {"at": LADLE_STAND}})
    add({"select": {"slot": LS}})
    add({"interact": {"at": ILT, "keys": ["sneak"], "keep": True, "returns": True}, "gives": {LADLE: 1}})
    add({"expect": {"at": ILT, "member": "IsLadle", "equals": False}})
    add({"stand": {"at": fstand}})
    add({"select": {"slot": 1}})
    add({"interact": {"at": F, "keep": True, "returns": True}})
    add({"select": {"slot": 6}})
    add({"interact": {"at": F2, "keep": True, "returns": True}})
    add({"expect": {"slot": 1, "code": CANALPLATE, "count": 2}})
    soak({"all": [{"at": c, "member": "IsHardened", "equals": True} for c in CHIP]})
    P.chip(CHIP, stow=[2, 3, 4, 5])


def ladle_tap(least):
    """One tap of the cupola into the stationary ladle down the gather canal: opened until the ladle holds least units,
    plugged, the canal drained into the ladle for 45 s."""
    add({"stand": {"at": TAP_STAND}})
    add({"select": {"slot": SL["tool"]}})
    add({"interact": {"at": TAP, "returns": True, "with": {"stack": "iiex:tool-rabble"}}})
    add({"wait": {"until": dict(UNITS, min=least), "max": 300}})
    add({"interact": {"at": TAP, "with": {"stack": "game:clay-fire", "count": 4}, "returns": True}})
    add({"expect": {"at": {"of": "cupola"}, "member": "IronHole.IsPlugged", "equals": True}})
    add({"select": {"slot": SL["rest"]}})
    add({"wait": {"seconds": 45}})
    add({"expect": dict(UNITS, min=least)})


def live_top(boxes, lo=4900):
    """Boxes of pigs alone tipped onto the burning coke of the plugged cupola, the pool waited for until it holds lo
    over at most 600 s with no time advanced, so the gather canal stays hot."""
    add({"select": {"slot": SL["tool"]}})
    door_lever(True)
    charge([("iiex:pig", 10)] * boxes)
    door_lever(False)
    add({"select": {"slot": SL["rest"]}})
    add({"wait": {"until": dict(POOL, min=lo), "max": 600}})
    add({"expect": dict(POOL, min=lo, max=5119)})


# The first heat: a cold start of 7 boxes, the canal plates poured from its first pool
add({"select": {"slot": SL["tool"]}})
door_lever(True)
charge([("game:coke", 12)] + [("iiex:pig", 10)] * 7)
door_lever(False)
light()
add({"select": {"slot": SL["rest"]}})
add({"wait": {"until": dict(POOL, min=4900), "max": 600}})
add({"expect": dict(POOL, min=4900, max=5119)})
canal_plates()

# The gather canal from the gather tee's north face to the support's pull cell, the tee's west face plated
run("g-north", "straight-fire-ns", (21, 1, 20), (21, 1, 39), "n", "s")
plant_place("g-bend", CF + "bend-fire-ws", PLT.c((21, 1, 19)))
run("g-west", "straight-fire-we", (18, 1, 19), (20, 1, 19), "w", "e")
plant_place("g-pull", CF + "bend-fire-se", PLT.c((17, 1, 19)))
cut(GATHER_TEE, "w")
add({"select": {"slot": SL["rest"]}})

# Heat 1's four ladle taps, the ladle covered after the first; pits A and B rammed and pressed before the fourth, and
# filled together in one lift of the stopper as soon as the ladle holds LIFT
P.top(3, 4700, 5119, 0, 40)
ladle_tap(4500)
add({"stand": {"at": STEEL_STAND}})
add({"select": {"slot": 7}})
add({"interact": {"at": {"of": "pour-ladle", "cell": [-1, 1, 0]}, "with": {"stack": "game:charcoal", "count": 2}, "returns": True}})
add({"expect": {"at": LADLE_ST, "member": "Cover", "equals": "charcoal"}})
add({"select": {"slot": SL["rest"]}})
for least in TAPS:
    live_top(7)
    ladle_tap(least)
for pid, _, stand, press in PITS:
    ram({"of": pid}, PLT.c(stand), "castrollerblanks", PLT.c(press), 2)
    add({"expect": {"at": {"of": pid}, "member": CELL + "CellAmount", "equals": 0}})
add({"select": {"slot": SL["rest"]}})
live_top(7)
ladle_tap(LIFT)
add({"stand": {"at": STEEL_STAND}})
add({"expect": dict(UNITS, min=LIFT)})
add({"expect": dict(TEMP, min=MINPOUR)})
add({"interact": {"at": STOPPER, "control": "stopper", "returns": True}})
add({"expect": {"at": LADLE_ST, "member": "StopperOpen", "equals": True}})
for pid, *_ in PITS:
    add({"wait": {"until": {"at": {"of": pid}, "member": CELL + "CellAmount", "min": BLANK_UNITS}, "max": 600}})
add({"interact": {"at": STOPPER, "control": "stopper", "returns": True}})
add({"expect": {"at": LADLE_ST, "member": "StopperOpen", "equals": False}})
add({"expect": dict(TEMP, min=MINPOUR)})
for pid, *_ in PITS:
    add({"expect": {"at": {"of": pid}, "member": CELL + "CellAmount", "equals": BLANK_UNITS}})
    add({"expect": {"at": {"of": pid}, "member": "_coldBatches", "equals": 0}})
    add({"expect": {"at": {"of": pid}, "member": "_fillTemperature", "min": MINPOUR}})

# The blanks set and shaken out hot with tongs, two a pit, each pair put down at the drop
soak({"at": {"of": PITS[-1][0]}, "member": CELL + "IsHardened", "equals": True})
for pid, *_ in PITS:
    add({"repeat": {"until": {"at": {"of": pid}, "member": CELL + "IsHardened", "equals": True}, "max": 24,
                    "steps": [{"advance": {"hours": 1}}]}})
for pid, _, stand, _ in PITS:
    add({"stand": {"at": PLT.c(stand)}})
    add({"select": {"slot": 2}})
    add({"interact": {"at": {"of": pid}, "offHand": {"stack": "game:tongs"}, "keep": True, "returns": True}})
    add({"expect": {"slot": 2, "code": BLANK, "count": 2}})
    add({"expect": {"at": {"of": pid}, "member": CELL + "CellAmount", "equals": 0}})
    add({"select": {"slot": 2, "offHand": {"stack": "game:tongs"}}})
    add({"interact": {"at": P.drop, "offHand": {"stack": "game:tongs"}}})
add({"select": {"slot": SL["rest"]}})

# The main's set iron chipped out to the gather tee, whose plate is moved from its west face to its north face; the
# blanks taken back up from the drop with tongs, one pair a slot
soak({"all": [{"at": c, "member": "IsHardened", "equals": True} for c in CHIP[:3]]})
P.chip(CHIP[:3], stow=[2, 3, 4])
add({"stand": {"at": CUT_STAND}})
add({"select": {"slot": SL["tool"]}})
add({"interact": {"at": GATHER_TEE, "control": "plate-w", "with": {"stack": "game:tongs"}, "returns": True}})
add({"expect": {"at": GATHER_TEE, "member": "PlateFace", "equals": ""}})
cut(GATHER_TEE, "n")
add({"select": {"slot": 0}})
POUR_END = len(P.steps)

# The lathe: its diagrams, the anvil's three smithed pieces, the parts at the vice and the frame
SMITHED = (
    ("game:ingot-steel", "iiex:machinecutter-steel"), ("game:ingot-iron", "iiex:scraperbit-iron"),
    ("game:ingot-iron", "iiex:rollingmill-screwblank"), ("game:ingot-iron", "iiex:rollingmill-screwblank"),
    ("game:ingot-brass", "iiex:rollingmill-screwboxblank"), ("game:ingot-brass", "iiex:rollingmill-screwboxblank"),
)
for ingot, made in SMITHED:
    add({"interact": {"at": {"of": "anvil"}, "with": {"stack": ingot, "temperature": 1100}, "keys": ["sneak"], "returns": True}})
    add({"call": {"at": {"of": "anvil"}, "method": "Smith", "args": [made]}})
    if made == "iiex:scraperbit-iron":
        add(S.craft("iiex:scraper-iron"))
DIAGRAMS = (
    "iiex:diagram-lathe", "iiex:diagram-item-rollersflat-top", "iiex:diagram-item-rollersflat-bottom",
    "iiex:diagram-item-rollersgrooved-top", "iiex:diagram-item-rollersgrooved-bottom",
    "iiex:diagram-item-rollersflatwide", "iiex:diagram-item-rollersflatwide", "iiex:diagram-rollingmill",
    "iiex:diagram-shear", "iiex:diagram-furnace-hollowfire", "iiex:diagram-nailcutter",
    "iiex:diagram-boltcutter", "iiex:diagram-riveter",
)
for d in DIAGRAMS:
    craft(d, at=S.at("table"), with_={"medium": "game:charcoal", "parchment": "game:paper-parchment"})
thread(LATHE_BOLTS)
for out, n in (
    ("iiex:turnedrod-iron", 9), ("iiex:feedscrew", 7), ("iiex:bush-brass", 2), ("iiex:gearblanksmall-drilled", 8), ("iiex:pinion", 8),
    ("iiex:gearblankspur-drilled", 1), ("iiex:spurgear", 1),
    ("iiex:lathe-crossslide", 1), ("iiex:shaped-rollingmill-chock", 4), ("iiex:lathe-bedsection", 5),
    ("iiex:lathe-headstock", 1),
    ("iiex:lathe-brackets", 1), ("iiex:lathe-saddle", 1), ("iiex:lathe-poppet", 1), ("iiex:lathe-faceplate", 1),
    ("iiex:assembly-lathespindle", 1), ("iiex:forming-lathe-n", 1),
):
    craft(out, n, at=S.at("bench"))

# The far shaft, two size 2 pulleys and the belt
craft("iiex:castpulley-2", 2, at=S.at("bench"))
craft("iiex:pulley-2-main", 2, at=S.at("bench"))
craft("iiex:belt", at=S.at("bench"))
add(beside("far"))
place("lathe", "iiex:forming-lathe-e")
add({"complete": {"of": "lathe"}})
place("input", "iiex:mpenergy-shaft-main-ns")
place("far", "iiex:mpenergy-shaft-main-ns")
add(beside("s6"))
add({"fit": {"at": S.at("s6"), "stack": "iiex:pulley-2-main"}})
add(beside("far"))
add({"fit": {"at": S.at("far"), "stack": "iiex:pulley-2-main"}})
add({"use": {"at": S.at("s6"), "with": {"stack": "iiex:belt"}, "seconds": 0, "keep": True}})
add({"use": {"at": S.at("far"), "seconds": 0, "keep": False}})
add({"expect": {"at": S.at("s6"), "member": "BEBehaviorPulley.Belted", "equals": True}})
add({"expect": {"at": S.at("far"), "member": "BEBehaviorPulley.Belted", "equals": True}})
add({"expect": {"at": S.at("lathe"), "member": "IsConstructed", "equals": True}})
LATHE_DRIVE = [16, 2, 9]
LATHE_SPEED = {"at": LATHE_DRIVE, "network": "mpshaft", "member": "Speed"}
add({"wait": {"until": dict(LATHE_SPEED, member="NodeSpeedRadS()", max=-2.0), "max": 60}})

# Turning: the cutter fitted, then each piece into the chuck, a held turret with a roll's diagram in the off hand, the piece out of the chuck and the chips off the bed
LATHE = S.at("lathe")
def chuck(stack=None, **kw):
    d = {"at": {"of": "lathe", "cell": [0, 1, 0]}, "control": "chuck", "returns": True}
    if stack:
        d["with"] = {"stack": stack}
    d.update(kw)
    add({"interact": d})
FACEPLATE = ("iiex:bushblank-brass", "iiex:shaped-rollingmill-chock", "iiex:rollingmill-screwboxblank")
# The blank the tailstock stands set for, "" when home, the cell its handwheel stands in and whether
# the turret rests at the far end: a roll blank winds the tailstock out along the bed, and each roll's cut ends where the next begins
TAIL = {"set": "", "cell": [-1, 0, 0], "far": False}
def tailstock(blank):
    if blank in FACEPLATE:
        TAIL.update(set="", cell=[-1, 0, 0], far=False)
    elif blank != TAIL["set"]:
        add({"interact": {"at": {"of": "lathe", "cell": TAIL["cell"]}, "control": "tailstock", "with": {"stack": blank}, "returns": True}})
        TAIL.update(set=blank, cell=[-3 if blank == BLANK else -1, 0, 0], far=False)
def piece(blank, product, seconds, chips, count, diagram):
    tailstock(blank)
    chuck(blank)
    add({"expect": {"at": LATHE, "member": "_piece", "equals": blank}})
    hold = {"at": {"of": "lathe", "cell": [-2, 0, 0]} if TAIL["far"] else LATHE, "control": "turret", "seconds": seconds * 3, "returns": True}
    if diagram:
        hold["offHand"] = {"stack": diagram}
        TAIL["far"] = not TAIL["far"]
    add({"interact": hold})
    add({"expect": {"at": LATHE, "member": "_piece", "equals": product}})
    add({"expect": {"at": LATHE, "member": "Progress", "equals": 0}})
    chuck()
    add({"expect": {"at": LATHE, "member": "_piece", "equals": ""}})
    if chips:
        add({"interact": {"at": {"of": "lathe", "cell": [0, 0, 0]}, "control": "bed", "returns": True, "keep": True}})
        add({"expect": {"code": chips, "count": count}})
def turn(blank, product, seconds, chips, count, diagram=None):
    piece(blank, product, seconds, chips, count, diagram)
add({"interact": {"at": {"of": "lathe", "cell": [1, 1, -1]}, "control": "cutter", "with": {"stack": "iiex:machinecutter-steel"}, "returns": True}})
for _ in range(6):
    turn("iiex:bushblank-brass", "iiex:bush-brass", 11, "iiex:cuttings-brass", 7)
for _ in range(4):
    turn("iiex:shaped-rollingmill-chock", "iiex:rollingmill-chock", 5, "iiex:cuttings-castiron", 1)
for _ in range(2):
    turn("iiex:rollingmill-screwblank", "iiex:rollingmill-screw", 5, "iiex:millscale", 1)
for _ in range(2):
    turn("iiex:rollingmill-screwboxblank", "iiex:rollingmill-screwboxblank-threaded", 5, None, 0)
for diagram, roll, chips in (
    ("iiex:diagram-item-rollersflat-top", "iiex:roll-flat-top", 41),
    ("iiex:diagram-item-rollersflat-bottom", "iiex:roll-flat-bottom", 28),
    ("iiex:diagram-item-rollersgrooved-top", "iiex:roll-grooved-top", 49),
    ("iiex:diagram-item-rollersgrooved-bottom", "iiex:roll-grooved-bottom", 36),
    ("iiex:diagram-item-rollersflatwide", "iiex:roll-flatwide", 44),
    ("iiex:diagram-item-rollersflatwide", "iiex:roll-flatwide", 44),
):
    turn(BLANK, roll, 21, "iiex:cuttings-castiron", chips, diagram)
def rollsets():
    for sets in ("flat", "grooved", "flatwide"):
        craft("iiex:rollset-" + sets, at=S.at("bench"))
rollsets()

# The mill: the frame laid at the bench and stood on the helve's main with its smithed and benched parts, then the
# turned parts joined and the ten stages paid in order
for made in ("iiex:rollingmill-nutplateblank", "iiex:rollingmill-nutplateblank", "iiex:rollingmill-screwkey", "iiex:rollingmill-screwkey"):
    add({"interact": {"at": {"of": "anvil"}, "with": {"stack": "game:ingot-iron", "temperature": 1100}, "keys": ["sneak"], "returns": True}})
    add({"call": {"at": {"of": "anvil"}, "method": "Smith", "args": [made]}})
thread(MILL_BOLTS)
for out, n in (
    ("iiex:shaped-rollingmill-standard", 2), ("iiex:rollingmill-standard", 2), ("iiex:rollingmill-pinionstand", 1),
    ("iiex:rollingmill-nutplate", 2), ("iiex:forming-rollingmill-n", 1),
):
    craft(out, n, at=S.at("bench"))
place("mill", "iiex:forming-rollingmill-w")
MILL = S.at("mill")
def block_member(block, member, value):
    add({"expect": {"at": block, "member": member, "equals": value}})
def mill_member(member, value):
    block_member(MILL, member, value)
mill_member("IsConstructed", False)
mill_member("_construction.CurrentCompletedStage", 0)
def turned_parts():
    craft("iiex:rollingmill-screwbox", 2, at=S.at("bench"))
    craft("iiex:rollingmill-safetycap", 2, at=S.at("bench"))
def stage(n, items, elements):
    for slot, (code, count) in enumerate(items, 1):
        add({"select": {"slot": slot}})
        add({"interact": {"at": MILL, "with": {"stack": code, "count": count}, "keep": True, "returns": True}})
    add({"select": {"slot": 0}})
    add({"interact": {"at": MILL, "with": {"stack": "game:wrench-iron"}, "seconds": 4, "returns": True}})
    mill_member("_construction.CurrentCompletedStage", n)
    mill_member("_construction.shape.SelectiveElements.Length", elements)
    mill_member("IsConstructed", n == 10)
def stages():
    turned_parts()
    for n, items, elements in (
        (1, (("iiex:rollingmill-standard", 1), ("iiex:rollingmill-screwbox", 1), ("iiex:bolt", 1)), 3),
        (2, (("iiex:rollingmill-standard", 1), ("iiex:rollingmill-screwbox", 1), ("iiex:bolt", 1)), 5),
        (3, (("iiex:rollingmill-chock", 2), ("iiex:bush-brass", 2)), 7),
        (4, (("iiex:rollingmill-pinionstand", 1), ("iiex:bearing-plain", 1)), 8),
        (5, (("iiex:mpenergy-shaft-main-ns", 2), ("iiex:pinion", 2)), 47),
        (6, (("iiex:mpenergy-shaft-main-ns", 1),), 49),
        (7, (("iiex:rollingmill-safetycap", 2), ("iiex:bush-brass", 2), ("iiex:bolt", 1)), 55),
        (8, (("iiex:rollingmill-screw", 2), ("iiex:rollingmill-nutplate", 2), ("iiex:rollingmill-screwkey", 2)), 59),
        (9, (("iiex:cast-rollingmill-apron", 1),), 60),
        (10, (("iiex:cast-rollingmill-apron", 1),), 61),
    ):
        stage(n, items, elements)
    add({"select": {"slot": 0}})
    add({"interact": {"at": MILL, "control": "rolls", "with": {"stack": "iiex:rollset-flatwide"}, "returns": True}})
    mill_member("RollSet.Family", "flatwide")
    add({"wait": {"until": {"at": MILL_DRIVE, "network": "mpshaft", "member": "Speed", "max": -2.0}, "max": 60}})
MILL_DRIVE = [13, 2, 8]
stages()

# The shear: the frame laid at the bench, its main shaft and shaft stage paid by wrench after the mill
for _ in range(3):
    turn("game:rod-iron", "iiex:turnedrod-iron", 5, "iiex:cuttings-iron", 1)
thread(SHEAR_BOLTS)
for out, n in (
    ("iiex:gearblanksmall-drilled", 1), ("iiex:pinion", 1), ("iiex:gearblankspur-drilled", 1), ("iiex:spurgear", 1),
    ("iiex:forming-shear-n", 1),
):
    craft(out, n, at=S.at("bench"))
add(beside("s8"))
place("s8", "iiex:mpenergy-shaft-main-ns")
place("shear", "iiex:forming-shear-n")
SHEAR = S.at("shear")
block_member(SHEAR, "IsConstructed", False)
block_member(SHEAR, "ExRightClickConstructable.CurrentCompletedStage", 0)
def shear_stages():
    for n, items in (
        (1, (("iiex:bearing-plain", 4), ("iiex:mpenergy-shaft-main-ns", 1), ("iiex:turnedrod-iron", 1),
             ("iiex:spurgear", 1), ("iiex:pinion", 1), ("iiex:bolt", 1), ("iiex:shaftkey", 1))),
        (2, (("game:rod-iron", 2), ("iiex:bolt", 1))),
    ):
        for slot, (code, count) in enumerate(items, 1):
            add({"select": {"slot": slot}})
            add({"interact": {"at": SHEAR, "with": {"stack": code, "count": count}, "keep": True, "returns": True}})
        add({"select": {"slot": 0}})
        add({"interact": {"at": SHEAR, "with": {"stack": "game:wrench-iron"}, "seconds": 4, "returns": True}})
        block_member(SHEAR, "ExRightClickConstructable.CurrentCompletedStage", n)
    block_member(SHEAR, "IsConstructed", True)
    add({"wait": {"until": dict(SHEAR_SPEED, max=-2.0), "max": 60}})
    add({"expect": dict(SHEAR_SPEED, max=-2.0)})
SHEAR_SPEED = {"at": SHEAR, "network": "mpshaft", "member": "Speed"}
shear_stages()


# The hollow fire at the workshop's west wall, the forge and the two bellows
thread(HOLLOW_BOLTS)
craft("iiex:furnace-hollowfire-n", at=S.at("bench"))
place("fire", "iiex:furnace-hollowfire-n")
add({"complete": {"of": "fire"}})
add({"wait": {"seconds": 1}})
add({"expect": {"at": {"of": "fire"}, "member": "IsConstructed", "equals": True}})
add({"expect": {"at": {"of": "fire"}, "member": "Stage", "equals": 8}})
place("bellows", "game:bellows-small-west")
place("forge", "game:forge")
place("fbellows", "game:bellows-small-east")

# Heat 1 as play-puddling's, its six blooms then given up on a granite cell: the forge's take merges a bloom into any
# stack of blooms the hotbar holds
TONGS = {"stack": "game:tongs"}
def pp(a, b):
    return [dict(st) for st in PP["steps"][a:b]]
HEAT1_FROM = next(n for n, st in enumerate(PP["steps"]) if st.get("craft", {}).get("output") == "iiex:puddlingfettle")
HEAT1_TO = next(n for n, st in enumerate(PP["steps"]) if n > HEAT1_FROM and st.get("interact", {}).get("control") == "propout"
                and PP["steps"][n - 1].get("expect", {}).get("count") == 6) + 1
def add_heat(steps):
    """Adds a heat's steps, the last propout keeping the hand: the bloom in it stays in its slot."""
    steps[-1] = {"interact": dict(steps[-1]["interact"], keep=True)}
    for st in steps:
        add(st)
add_heat(pp(HEAT1_FROM, HEAT1_TO))

def hand_back(*slots, hot=False):
    for s in slots:
        add({"select": dict(slot=s, offHand=TONGS) if hot else {"slot": s}})
        add({"interact": dict(at=[16, 2, 11], offHand=TONGS) if hot else {"at": [16, 2, 11]}})

def stow_blooms():
    add({"expect": {"code": "iiex:stock-bloom", "count": 6}})
    for _ in range(6):
        add({"select": {"code": "iiex:stock-bloom", "offHand": TONGS}})
        add({"interact": {"at": [16, 2, 11], "offHand": TONGS}})
stow_blooms()

# The shear's blades
FIRE = {"of": "fire"}
FUEL = [5, 1, 3]
MOUTH = [6, 1, 3]
LEVER_E = [6, 1, 3]
LEVER_W = [4, 1, 3]
craft("iiex:shearblade-steel")
add({"select": {"slot": 6}})
add({"interact": {"at": SHEAR, "with": {"stack": "iiex:shearblade-steel"}, "returns": True}})
add({"expect": {"at": SHEAR, "member": "HasBlades", "equals": True}})
add({"interact": {"at": MILL, "control": "rolls", "with": {"stack": "iiex:rollset-flat"}, "returns": True}})
mill_member("RollSet.Family", "flat")
add({"expect": {"slot": 0, "code": "iiex:rollset-flatwide"}})
hand_back(0)

def pumps(of, times):
    add({"repeat": {"times": times, "steps": [{"interact": {"at": {"of": of}, "face": "u", "returns": True}}, {"wait": {"seconds": 2}}]}})
def lever(at, hot=False):
    d = {"at": at, "control": "leverE" if at == LEVER_E else "leverW"}
    if hot:
        d.update(offHand=TONGS, keep=True)
    add({"interact": d})
    add({"wait": {"seconds": 1}})
DECK = {"at": {"of": "mill", "cell": [0, 0, -1]}, "control": "decknorth", "offHand": TONGS, "keep": True}
def mill_feed():
    add({"interact": dict(DECK)})
    add({"expect": {"at": MILL, "member": "IsRolling", "equals": True}})
    add({"wait": {"until": {"at": MILL, "member": "IsRolling", "equals": False}, "max": 60}})
    add({"pickup": {"at": {"of": "mill", "cell": [0, 0, 1]}, "offHand": TONGS}})

def forge_heat(first):
    if first:
        add({"wait": {"until": {"at": {"of": "forge"}, "member": "IsBurning", "equals": False}, "max": 900}})
    add({"select": {"slot": 6}})
    add({"interact": {"at": {"of": "forge"}, "with": {"stack": "game:coke", "count": 2}, "face": "u", "keys": ["sneak"], "returns": True}})
    if first:
        add({"ignite": {"at": {"of": "forge"}}})
        add({"wait": {"seconds": 1}})
    add({"expect": {"at": {"of": "forge"}, "member": "IsBurning", "equals": True}})
    add({"select": {"slot": 0, "offHand": TONGS}})
    add({"interact": {"at": {"of": "forge"}, "face": "u", "keys": ["sneak"], "with": {"stack": "iiex:stock-bloom", "count": 1}, "offHand": TONGS, "keep": True, "returns": True}})
    add({"expect": {"at": {"of": "forge"}, "member": "WorkItemSlot.Empty", "equals": False}})
    pumps("fbellows", 30)
    add({"interact": {"at": {"of": "forge"}, "face": "u", "offHand": TONGS, "keep": True}})
    add({"expect": {"slot": 0, "code": "iiex:stock-bloom"}})

def reheat_in_fire(hit, lever_at):
    add({"interact": {"at": MOUTH, "control": "mouth", "hit": hit, "offHand": TONGS}})
    add({"wait": {"seconds": 1}})
    lever(lever_at)
    pumps("bellows", 20)
    add({"expect": {"at": FIRE, "info": {"lang": "iiex:hollowfire-piece"}}})
    lever(lever_at)
    add({"interact": {"at": MOUTH, "control": "mouth", "hit": hit, "offHand": TONGS, "keep": True}})
    add({"wait": {"seconds": 1}})

def roll_bar(first, reheat_hit, reheat_lever):
    forge_heat(first)
    for _ in range(5):
        mill_feed()
    add({"expect": {"slot": 0, "attribute": {"key": "stockThickness", "equals": 0.75}}})
    reheat_in_fire(reheat_hit, reheat_lever)
    mill_feed()
    add({"expect": {"slot": 0, "code": "iiex:merchantbar", "count": 1}})

# The fire is lit with the east leaf lifted for the front row's reheats
EAST = [0.25, 0.25, -0.25]
lever(LEVER_E)
add({"repeat": {"times": 4, "steps": [{"interact": {"at": FUEL, "control": "fuel", "with": {"stack": "game:coke", "count": 1}}}]}})
add({"wait": {"seconds": 1}})
add({"ignite": {"at": FUEL, "control": "fuel"}})
add({"wait": {"seconds": 1}})
add({"expect": {"at": FIRE, "member": "Lit", "equals": True}})
pumps("bellows", 5)

# Four bars, each rolled and given up on a granite cell, then joined into the pile of four in the hand grid
for k in range(4):
    roll_bar(k == 0, EAST, LEVER_E)
    hand_back(0, hot=True)
craft("iiex:stock-pile4")

SHEAR_NEST = {"of": "shear", "cell": [-1, 0, 0]}
SHEAR_OUT = {"of": "shear", "cell": [0, 1, 0]}
def shear_feed(slot, takes, joules=None, rad_s=3.0):
    """Feeds the piece in slot to the shear at 3 rad/s or over and picks up takes, (slot, code) pairs, after the stroke.
    joules: the most the cut may ask, None for any. rad_s: the speed the click waits for."""
    add({"select": {"slot": slot, "offHand": TONGS}})
    add({"expect": {"at": SHEAR, "member": "Speed", "min": 0.1}})
    add({"wait": {"until": {"at": SHEAR, "member": "Speed", "min": rad_s}, "max": 60}})
    add({"interact": {"at": SHEAR_NEST, "offHand": TONGS, "face": "u", "returns": True}})
    if joules:
        add({"expect": {"at": SHEAR, "member": "CutEnergyJ", "min": 1, "max": joules}})
    add({"wait": {"until": {"at": SHEAR, "member": "IsStroking", "equals": False}, "max": 60}})
    for to, code in takes:
        add({"select": {"slot": to}})
        add({"pickup": {"at": SHEAR_OUT, "code": code, "offHand": TONGS}})
# Four products in three cuts, the last cut giving two and no remainder
def shear_four(slot, to, product, stock):
    for s in to[:2]:
        shear_feed(slot, ((s, product), (slot, stock)))
    shear_feed(slot, ((to[2], product), (to[3], product)))

# The pile is fired at the back of the hollow with both leaves lifted, taken out and rolled on the grooved set through
# three passes, parted at the shear in two strokes, each half fired again, rolled through its last pass and cut hot to
# two square bars; one square bar is rolled and cut to small squares, one of
# those rolled and cut to heading rods
def swap(new, old, back):
    add({"select": {"slot": 6}})
    add({"interact": {"at": MILL, "control": "rolls", "with": {"stack": "iiex:rollset-" + new}, "returns": True}})
    mill_member("RollSet.Family", new)
    add({"expect": {"slot": back, "code": "iiex:rollset-" + old}})
    hand_back(back)
def take(slot, at, hit=None):
    add({"select": {"slot": slot, "offHand": TONGS}})
    d = {"at": at, "control": "mouth", "offHand": TONGS, "keep": True}
    if hit:
        d["hit"] = hit
    add({"interact": d})
    add({"wait": {"seconds": 1}})
def screw(hot=False):
    d = {"at": {"of": "mill", "cell": [-2, 1, 0]}, "control": "screwwest", "returns": True}
    if hot:
        d.update(offHand=TONGS, keep=True)
    add({"interact": d})
def feeds(slot, times):
    add({"select": {"slot": slot, "offHand": TONGS}})
    for _ in range(times):
        mill_feed()
def fire_ready():
    pumps("bellows", 20)
    add({"expect": {"at": FIRE, "info": {"lang": "iiex:hollowfire-piece"}}})
    pumps("bellows", 28)
def fire_long():
    """Heats the piece laid across the joint behind both shut leaves and takes it into the first free slot, slot 0."""
    add({"wait": {"seconds": 1}})
    add({"expect": {"at": FIRE, "member": "HasStock", "equals": True}})
    lever(LEVER_E)
    lever(LEVER_W)
    fire_ready()
    lever(LEVER_E)
    lever(LEVER_W)
    add({"expect": {"at": FIRE, "member": "EastLifted", "equals": True}})
    add({"expect": {"at": FIRE, "member": "WestLifted", "equals": True}})
    take(0, MOUTH, EAST)
# The pile's two strokes at the shear, each clicked at 3.2 rad/s: the pile comes at about 865 C, a cold cut that stops
# the line when fed at 3.0
def shear_halves(slot, to, product):
    shear_feed(slot, (), rad_s=3.2)
    add({"expect": {"at": SHEAR, "member": "IsWaiting", "equals": True}})
    add({"wait": {"until": {"at": SHEAR, "member": "Speed", "min": 3.2}, "max": 60}})
    add({"interact": {"at": SHEAR_NEST, "offHand": TONGS, "face": "u", "returns": True}})
    add({"wait": {"until": {"at": SHEAR, "member": "IsStroking", "equals": False}, "max": 60}})
    add({"expect": {"at": SHEAR, "member": "IsWaiting", "equals": False}})
    for s in to:
        add({"select": {"slot": s}})
        add({"pickup": {"at": SHEAR_OUT, "code": product, "offHand": TONGS}})
swap("grooved", "flat", 0)
add({"repeat": {"times": 4, "steps": [{"interact": {"at": FUEL, "control": "fuel", "with": {"stack": "game:coke", "count": 1}}}]}})
add({"wait": {"seconds": 1}})
add({"expect": {"at": FIRE, "member": "Coke", "min": 4}})
add({"expect": {"at": FIRE, "member": "Lit", "equals": True}})
lever(LEVER_W)
add({"interact": {"at": MOUTH, "control": "mouth", "with": {"stack": "iiex:stock-pile4", "count": 1}, "hit": EAST}})
fire_long()
add({"expect": {"slot": 0, "code": "iiex:stock-pile4", "count": 1}})
feeds(0, 3)
add({"expect": {"slot": 0, "attribute": {"key": "stockThickness", "equals": 1.25}}})
shear_halves(0, (4, 5), "iiex:stock-pile2")
# Both halves lie in the hollow before the first is taken: a half left in the hotbar would take the other into its stack
for half in (4, 5):
    add({"select": {"slot": half, "offHand": TONGS}})
    add({"interact": {"at": MOUTH, "control": "mouth", "hit": EAST, "offHand": TONGS}})
for bars in ((2, 3), (0, 3)):
    fire_long()
    add({"expect": {"slot": 0, "code": "iiex:stock-pile2", "count": 1}})
    feeds(0, 1)
    add({"expect": {"slot": 0, "attribute": {"key": "stockThickness", "equals": 1.0}}})
    shear_feed(0, tuple((b, "iiex:squarebar") for b in bars), 40100)
    hand_back(*(b for b in bars if b), hot=True)

feeds(0, 2)
add({"expect": {"slot": 0, "attribute": {"key": "stockThickness", "equals": 0.5}}})
shear_four(0, (2, 3, 4, 5), "iiex:smallsquare", "iiex:stock-squarebar")
hand_back(3, 4, 5, hot=True)
feeds(2, 2)
add({"expect": {"slot": 2, "attribute": {"key": "stockThickness", "equals": 0.25}}})
shear_four(2, (0, 3, 4, 5), "iiex:headingrod", "iiex:stock-smallsquare")
hand_back(0, 3, 4, 5, hot=True)
# Heat 2 as heat 1, the tap plugged again and the bed fettled again; the main door, the damper and the fire stand as
# heat 1 left them, and the small door heat 1 left open is shut before the charge melts
craft("iiex:puddlingfettle")
HEAT1 = PPS[HEAT1_FROM:HEAT1_TO]
LADLE_AT = next(st["place"]["at"] for st in HEAT1 if st.get("place", {}).get("id") == "ladle")
add({"stand": {"at": [LADLE_AT[0], LADLE_AT[1], LADLE_AT[2] + 1]}})
TAP_AT = next(st["interact"]["at"] for st, nx in zip(HEAT1, HEAT1[1:])
              if st.get("interact", {}).get("with", {}).get("stack") == "iiex:tool-rabble"
              and nx.get("expect", {}).get("member") == "IsPlugged")
add({"interact": {"at": TAP_AT, "with": {"stack": "game:clay-fire", "count": 4}, "returns": True, "control": "tap"}})
SNEAK = next(n for n, st in enumerate(HEAT1) if st.get("interact", {}).get("keys") == ["sneak"])
lit = False
heat2 = []
for st in pp(HEAT1_FROM + next(n for n, st in enumerate(HEAT1) if st.get("interact", {}).get("with", {}).get("stack") == "iiex:puddlingfettle"), HEAT1_TO):
    if (st.get("interact", {}).get("control") == "pull" and not lit) or "ignite" in st:
        lit = lit or "ignite" in st
        continue
    if "MeltProgress" in json.dumps(st.get("repeat", {}).get("until", {})):
        for door in HEAT1[SNEAK - 1:SNEAK + 3]:
            heat2.append({"expect": dict(door["expect"], equals=False)} if "expect" in door else door)
    if st.get("expect", {}).get("member") == "CurrentUnitAmount":
        st = {"expect": dict(st["expect"], equals=2 * st["expect"]["equals"])}
    heat2.append(st)
add_heat(heat2)
stow_blooms()

# The ends bar on the flat set, reheated at the hollow fire
swap("flat", "grooved", 0)
roll_bar(True, EAST, LEVER_E)
hand_back(0, hot=True)

# Two blooms on the wide set to plate bar, the second cut to nail plates
swap("flatwide", "flat", 0)
screw()
add({"expect": {"at": MILL, "member": "RollGap", "equals": 1.5}})

WIDE_GAPS = (1.5, 1.0, 0.75, 0.5, 0.25)

def plate_bar(reheat_after):
    forge_heat(False)
    n = 0
    for gi, gap in enumerate(WIDE_GAPS):
        if gi:
            screw(hot=True)
        add({"expect": {"at": MILL, "member": "RollGap", "equals": gap}})
        for half in (0, 1):
            mill_feed()
            n += 1
            if n == reheat_after:
                reheat_in_fire(EAST, LEVER_E)
        if gap > WIDE_GAPS[-1]:
            add({"expect": {"slot": 0, "attribute": {"key": "stockThickness", "equals": gap}}})
    add({"expect": {"slot": 0, "code": "iiex:platebar", "count": 1}})

plate_bar(5)
hand_back(0, hot=True)
add({"interact": {"at": {"of": "mill", "cell": [1, 1, 0]}, "control": "screweast", "keys": ["ctrl"], "returns": True}})
screw()
add({"expect": {"at": MILL, "member": "RollGap", "equals": 1.5}})
plate_bar(5)
shear_feed(0, ((1, "iiex:nailplate"),))
add({"expect": {"slot": 1, "code": "iiex:nailplate", "count": 2}})
hand_back(1, hot=True)

# The nail machine: its frame laid from the diagram at the bench, the die forged by hand, the pulleys and the belt for
# the step-up fitted later; the far shaft is placed and the wrench pays the shaft and cutter stages
thread(NAIL_BOLTS)
craft("iiex:forming-nailcutter-s", at=S.at("bench"))
craft("iiex:nailcutters")
craft("iiex:bush-brass", FASTENER_BUSHES, at=S.at("bench"))
craft("iiex:castpulley-2", at=S.at("bench"))
craft("iiex:pulley-2-main", at=S.at("bench"))
craft("iiex:pulley-1-main", at=S.at("bench"))
craft("iiex:belt", at=S.at("bench"))
add(beside("nfar"))
place("nail", "iiex:forming-nailcutter-e")
place("nfar", "iiex:mpenergy-shaft-main-ns")
NAIL = S.at("nail")
STAGE = "ExRightClickConstructable.CurrentCompletedStage"
def raise_stages(block, stages):
    block_member(block, "IsConstructed", False)
    block_member(block, STAGE, 0)
    for n, items in stages:
        for slot, (code, count) in enumerate(items, 1):
            add({"select": {"slot": slot}})
            add({"interact": {"at": block, "with": {"stack": code, "count": count}, "keep": True, "returns": True}})
        add({"select": {"slot": 0}})
        add({"interact": {"at": block, "with": {"stack": "game:wrench-iron"}, "seconds": 4, "returns": True}})
        block_member(block, STAGE, n)
    block_member(block, "IsConstructed", True)
raise_stages(NAIL, (
    (1, (("iiex:mpenergy-shaft-main-ns", 1), ("iiex:bush-brass", 2),
         ("iiex:cast-nailmachine-wheel", 1), ("iiex:shaftkey", 1))),
    (2, (("iiex:cast-nailmachine-cutter", 1), ("iiex:cast-nailmachine-ramlever", 1), ("iiex:cast-nailmachine-headingram", 1),
         ("iiex:lever", 2), ("iiex:link", 4), ("game:rod-iron", 2))),
))

# The bolt cutter and the riveter: each frame laid from its diagram at the bench, its pulleys and belt crafted for the
# step-up fitted later; the cutter stands on a far shaft west of the main at 8,2,12, the riveter against one at 8,2,3 past the shear
thread(CUTTER_BOLTS + RIVETER_BOLTS)
craft("iiex:gearblanksmall-drilled", 4, at=S.at("bench"))
craft("iiex:pinion", 4, at=S.at("bench"))
craft("iiex:gearblankspur-drilled", 3, at=S.at("bench"))
craft("iiex:spurgear", 3, at=S.at("bench"))
craft("iiex:forming-boltcutter-s", at=S.at("bench"))
craft("iiex:forming-riveter-w", at=S.at("bench"))
craft("iiex:castpulley-2", 2, at=S.at("bench"))
craft("iiex:pulley-2-main", 2, at=S.at("bench"))
craft("iiex:pulley-1-main", 2, at=S.at("bench"))
craft("iiex:belt", 2, at=S.at("bench"))
craft("iiex:die-bolt")
craft("iiex:die-rivet")
add(beside("bfar"))
place("bolter", "iiex:forming-boltcutter-s")
add(beside("rfar"))
place("riveter", "iiex:forming-riveter-w")
place("rfar", "iiex:mpenergy-shaft-main-ns")
raise_stages(S.at("bolter"), (
    (1, (("iiex:spurgear", 2), ("iiex:pinion", 1), ("iiex:mpenergy-shaft-main-ns", 1), ("iiex:bush-brass", 7), ("iiex:shaftkey", 1))),
    (2, (("iiex:pinion", 2), ("iiex:cast-boltcutter-diecarriage", 1), ("iiex:cast-boltcutter-tapcarriage", 1),
         ("iiex:bush-brass", 8), ("iiex:bolt", 1), ("iiex:rackbar", 2), ("game:rod-iron", 5))),
    (3, (("game:rod-iron", 1), ("iiex:lever", 6), ("iiex:bush-brass", 2), ("iiex:bolt", 1))),
))
add(beside("bfar"))
place("bfar", "iiex:mpenergy-shaft-main-ns")
add({"expect": {"at": S.at("bfar"), "block": "iiex:mpenergy-shaft-main-ns"}})
add(beside("rfar"))
raise_stages(S.at("riveter"), (
    (1, (("iiex:mpenergy-shaft-main-ns", 1), ("iiex:turnedrod-iron", 1), ("iiex:bush-brass", 4),
         ("iiex:spurgear", 1), ("iiex:pinion", 1), ("iiex:shaftkey", 1))),
    (2, (("iiex:cast-rivetmachine-rivetblock", 1), ("iiex:cast-rivetmachine-headgear", 1), ("iiex:bolt", 1),
         ("iiex:lever", 2), ("iiex:link", 3), ("game:rod-iron", 2))),
))

GATHERED = {k: v for k, v in PP["pack"]["gathered"].items() if k in (
    "game:charcoal", "game:paper-parchment", "game:rod-iron", "game:metalplate-iron", "game:metalnailsandstrips-iron",
    "game:hammer-iron", "game:chisel-iron", "game:wrench-iron", "game:tongs", "game:crushed-iron",
)}
GATHERED["game:crushed-iron"] = 12
GATHERED["game:rod-iron"] = 6 + 40 + 12 + 2 + 2 + 21 + 38 + 2 + 5 + 1 + 2
GATHERED["game:metalplate-iron"] = 1 + 4 + 5 + 4 + 2 + 2 + 4 - 5
GATHERED["game:metalplate-steel"] = 2 + 1 + 1 + 1
GATHERED["game:metalnailsandstrips-iron"] = 1 + 29
GATHERED["game:charcoal"] = 2 + len(DIAGRAMS)
GATHERED["game:paper-parchment"] = 2 + len(DIAGRAMS)
GATHERED["game:forge"] = 1
GATHERED["game:bellows-small-east"] = 1
GATHERED["game:bellows-small-west"] = 1
GATHERED["game:ingot-iron"] = 7
GATHERED["game:ingot-steel"] = 1
GATHERED["game:ingot-brass"] = 2
GATHERED["game:stick"] = 1
GATHERED["game:anvil-iron"] = 1
GATHERED["game:crowbar-iron"] = 1
GATHERED["game:saw-iron"] = 1
GATHERED["game:knife-generic-iron"] = 1
GATHERED["game:leather-normal-plain"] = 4 + 4
GATHERED["game:plank-*"] = 10
GATHERED["game:clay-fire"] = 1 + 4
# The hearth stands from play-puddling, so what its own stages drew there is not drawn here, nor the 2 casing plates
# play-puddling ends with
HEARTH_DRAWN = {
    "game:refractorybrick-fired-tier1": 20, "game:mortar": 7, "iiex:castplate-casing": 14 + 2, "iiex:castbuckstay": 3,
    "iiex:castsoleplate-full": 2,
}
GATHERED["game:refractorybrick-fired-tier1"] = 20 + 153 - HEARTH_DRAWN["game:refractorybrick-fired-tier1"]
GATHERED["game:burnedbrick-fire"] = 8
GATHERED["game:mortar"] = 26 - HEARTH_DRAWN["game:mortar"]
GATHERED["game:plank-aged"] = 3
POUR_GATHERED = {
    "game:charcoal": 7 + 2, "game:paper-parchment": 7, "game:plank-*": 36, "game:resin": 4, "game:torch-basic-lit-up": 1,
    "game:metalplate-iron": 30, "game:rod-iron": 16, "game:ingot-iron": 14, "game:refractorybricks-good-tier1": 1,
    "game:sand-granite": 84, "game:clay-blue": 8, "game:clay-fire": 404, "game:metalnailsandstrips-iron": 14,
    "game:refractorybrick-fired-tier1": 11, "game:burnedbrick-fire": 140, "game:mortar": 23,
}
for k, n in POUR_GATHERED.items():
    GATHERED[k] = GATHERED.get(k, 0) + n


def drawn(steps, code):
    """The count of code the steps hold in a hand, each repeat's body counted at its most rounds."""
    n = 0
    for st in steps:
        body = list(st.values())[0]
        if not isinstance(body, dict):
            continue
        if "repeat" in st:
            n += drawn(body["steps"], code) * body.get("max", body.get("times", 1))
            continue
        for hand in ("with", "offHand"):
            if isinstance(body.get(hand), dict) and body[hand].get("stack") == code:
                n += body[hand].get("count", 1)
    return n


# The pour's pigs on top of the one casting-plant-blast run (36 pigs) the rest of the stage takes
PIGS, COKE = drawn(P.steps[:POUR_END], "iiex:pig"), drawn(P.steps[:POUR_END], "game:coke")
K = 1 + -(-PIGS // 36)
# The pour's coke and 56 for the rest of the stage, in whole 28s
GATHERED["game:coke"] = 28 * (2 + -(-COKE // 28))
GRANTS = [
    {"code": "iiex:chargingbox", "count": 1, "until": "CBR"},
    {"code": "iiex:tool-rabble", "count": 1, "until": "IG32t"},
    {"code": "iiex:cast-ladle-standard", "count": 2, "until": "LADLECAST"},
    {"code": "iiex:cast-ladlesupport-standard", "count": 1, "until": "LADLECAST"},
    {"code": "iiex:cast-ladlesupport-launder", "count": 1, "until": "POUR-MACH"},
    {"code": "iiex:bolt", "count": 40, "until": "CC4b"},
]
LATHE_CASTS = (
    ("iiex:castsoleplate-half", 6), ("iiex:castbedsection", 5), ("iiex:cast-lathe-headstock", 1),
    ("iiex:castslide", 1),
    ("iiex:cast-lathe-saddle", 1), ("iiex:cast-lathe-poppet", 1), ("iiex:cast-lathe-faceplate", 1),
    ("iiex:cast-lathe-brackets", 1), ("iiex:castgearblankpinion", 9 + 4),
    ("iiex:castgearblankspur", 2 + 3), ("iiex:bushblank-brass", 8 + FASTENER_BUSHES), ("iiex:cast-rollingmill-chock", 4),
    ("iiex:cast-rollingmill-bed", 1), ("iiex:cast-rollingmill-apron", 2),
    ("iiex:cast-rollingmill-standard", 2), ("iiex:cast-rollingmill-pinionstand", 1),
    ("iiex:cast-shear-soleplates", 1), ("iiex:cast-shear-bladestandard", 1),
)
GRANTS += [{"code": c, "count": n, "until": "POUR-MACH"} for c, n in LATHE_CASTS]
GRANTS += [{"code": "iiex:castpulley-2-half", "count": 4 + 2 + 4, "until": "SH-PULF"}, {"code": "iiex:castpulley-1", "count": 1 + 2, "until": "SH-PULF"}]
GRANTS += [{"code": "iiex:cast-nailmachine-" + c, "count": 1, "until": "POUR-MACH"} for c in ("basewalls", "basedeck", "wheel", "cutter", "ramlever", "headingram")]
GRANTS += [{"code": "iiex:cast-boltcutter-" + c, "count": 1, "until": "POUR-MACH"} for c in (
    "bed", "head", "legs", "diecarriage", "tapcarriage")]
GRANTS += [{"code": "iiex:cast-rivetmachine-" + c, "count": 1, "until": "POUR-MACH"} for c in (
    "bed", "framen", "frames", "rivetblock", "headgear")]
GRANTS += [{"code": c, "count": n, "until": "CL1"} for c, n in (
    ("iiex:file-iron", 1), ("iiex:calipers-iron", 1), ("iiex:handdrill-iron", 1))]
HOLLOW_CASTS = (
    ("reducer", 1), ("cock", 1), ("nozzle", 1), ("tueiron", 1), ("hearthplates", 1),
    ("upright", 4), ("frame", 1), ("roofplate", 4), ("front", 1), ("doorpost", 2),
)
GRANTS += [{"code": "iiex:cast-hollowfire-" + c, "count": n, "until": "POUR-MACH"} for c, n in HOLLOW_CASTS]
for g in PP["pack"]["grants"]:
    if g["code"] in (
        "iiex:screwplate-iron", "iiex:viceleg-fixed", "iiex:viceleg-hinged", "iiex:vicejaw", "iiex:vicescrew",
        "iiex:vicespring", "iiex:trowel-iron",
    ):
        GRANTS.append(dict(g))
GRANTS.append({"code": "iiex:molten-shankladle-riveted-dried-n", "count": 1, "until": "PWR-POUR"})
GRANTS.append({"code": "iiex:castgratebar", "count": 4, "until": "GRATE-BARS"})
GRANTS.append({"code": "iiex:lever", "count": 2, "until": "HEARTH-9"})
GRANTS.append({"code": "iiex:lever", "count": 1 + 2 + 2 + 6 + 2, "until": "CL1"})
GRANTS.append({"code": "iiex:link", "count": 1, "until": "DAMPER"})
GRANTS.append({"code": "iiex:link", "count": 4 + 3, "until": "CL1"})
GRANTS.append({"code": "iiex:castplate-casing", "count": PFS["iiex:castplate-casing"], "until": "PWR-POUR"})
GRANTS.append({"code": "iiex:mpenergy-shaft-main-ns", "count": 12 + 5, "until": "SH1"})
GRANTS.append({"code": "iiex:shaftkey", "count": sum(st.get("place", {}).get("code") == "iiex:mpenergy-shaft-main-ns" or st.get("fit", {}).get("stack", "").startswith("iiex:pulley") for st in P.steps) + 6 + 5, "until": "SH1"})
GRANTS.append({"code": "iiex:boltblank", "count": BOLTS + LATHE_BOLTS + MILL_BOLTS + SHEAR_BOLTS + HOLLOW_BOLTS + NAIL_BOLTS + CUTTER_BOLTS + RIVETER_BOLTS + POUR_BOLTS, "until": "CL1"})
GRANTS.append({"code": "iiex:rackbar", "count": 5 + 2, "until": "CL1"})
GRANTS.append({"code": "iiex:crankhandle", "count": 2, "until": "CL1"})
GRANTS.append({"code": "iiex:bearing-plain", "count": 5, "until": "I4a"})
GRANTS.append({"code": "iiex:chain-iron", "count": 9, "until": "CL1"})
GRANTS.append({"code": "iiex:threaddie-steel", "count": 1, "until": "CL1"})
GRANTS += [dict(g, count=CASING_BOLTS if g["code"] == "iiex:bolt" else g["count"] - HEARTH_DRAWN.get(g["code"], 0)) for g in PP["pack"]["grants"] if g["code"] in (
    "iiex:castbuckstay", "iiex:castplate-casing", "iiex:band", "iiex:bolt", "iiex:hoop-thin", "iiex:cast-puddlingchimneytop",
)]

pack = S.pack(
    "all",
    GATHERED,
    after={"iiex/setups/play-puddling": 1, "iiex/setups/casting-plant": 1, "iiex/setups/casting-plant-blast": K},
    grants=GRANTS,
    ends={"stacks": {
        "iiex:merchantbar": 1, "iiex:platebar": 1, "iiex:squarebar": 1, "game:metalplate-iron": 4,
        "iiex:rollset-flat": 1, "iiex:rollset-grooved": 1,
    }, "standing": ["iiex:forming-lathe-*", "iiex:forming-rollingmill-*", "iiex:forming-shear-*"]},
)

TOTAL, UNTIL = {}, {}
for _g in GRANTS:
    TOTAL[_g["code"]] = TOTAL.get(_g["code"], 0) + _g["count"]
    UNTIL.setdefault(_g["code"], []).append((_g["until"], _g["count"]))
NAMED = []
_WORDS = "zero one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen twenty".split()


def num(code):
    NAMED.append(code)
    n = TOTAL[code]
    return _WORDS[n] if n < len(_WORDS) else str(n)


def fam(prefix, tails):
    return ", ".join(f"{num(prefix + t)} {prefix.split(':')[-1]}{t}" for t in tails)


GRANT_TEXT = (
    f"Grants, each code once with its total over the pack and the row it is left until: {num('iiex:chargingbox')} chargingbox (CBR), {num('iiex:tool-rabble')} tool-rabble (IG32t), "
    f"the ladle and support castings {num('iiex:cast-ladle-standard')} cast-ladle-standard (LADLECAST), {num('iiex:cast-ladlesupport-standard')} cast-ladlesupport-standard (LADLECAST) and {num('iiex:cast-ladlesupport-launder')} cast-ladlesupport-launder (POUR-MACH), "
    f"{num('iiex:bolt')} bolt, " + " and ".join(f"{n} until {u}" for u, n in UNTIL["iiex:bolt"]) + ", "
    f"the lathe castings ({fam('iiex:', ('castsoleplate-half', 'castbedsection', 'cast-lathe-headstock', 'castslide', 'cast-lathe-saddle', 'cast-lathe-poppet', 'cast-lathe-faceplate', 'cast-lathe-brackets'))}), "
    f"the mill castings ({fam('iiex:cast-rollingmill-', ('bed', 'apron', 'standard', 'chock', 'pinionstand'))}), "
    f"the shear castings ({fam('iiex:cast-shear-', ('soleplates', 'bladestandard'))}), "
    f"the nail machine castings ({fam('iiex:cast-nailmachine-', ('basewalls', 'basedeck', 'wheel', 'cutter', 'ramlever', 'headingram'))}), "
    f"the bolt cutter castings ({fam('iiex:cast-boltcutter-', ('bed', 'head', 'legs', 'diecarriage', 'tapcarriage'))}), "
    f"the riveter castings ({fam('iiex:cast-rivetmachine-', ('bed', 'framen', 'frames', 'rivetblock', 'headgear'))}), "
    f"{num('iiex:castgearblankpinion')} castgearblankpinion, {num('iiex:castgearblankspur')} castgearblankspur and {num('iiex:bushblank-brass')} bushblank-brass, "
    f"and the hollow fire's castings ({fam('iiex:cast-hollowfire-', ('reducer', 'cock', 'nozzle', 'tueiron', 'hearthplates', 'upright', 'frame', 'roofplate', 'front', 'doorpost'))}), all of them POUR-MACH; "
    f"{num('iiex:bearing-plain')} bearing-plain (I4a); "
    f"{num('iiex:castpulley-2-half')} castpulley-2-half and {num('iiex:castpulley-1')} castpulley-1 (SH-PULF); "
    f"{num('iiex:mpenergy-shaft-main-ns')} mpenergy-shaft-main-ns and {num('iiex:shaftkey')} shaftkey, a key for each shaft placed and pulley fitted (SH1); "
    f"{num('iiex:boltblank')} boltblank, {num('iiex:chain-iron')} chain-iron, {num('iiex:file-iron')} file-iron, {num('iiex:calipers-iron')} calipers-iron, {num('iiex:handdrill-iron')} handdrill-iron, "
    f"the vice parts ({fam('iiex:', ('screwplate-iron', 'viceleg-fixed', 'viceleg-hinged', 'vicejaw', 'vicescrew', 'vicespring'))}) "
    f"and {num('iiex:threaddie-steel')} threaddie-steel, whose recipe is not built yet (CL1); "
    f"{num('iiex:trowel-iron')} trowel-iron (IG32t); "
    f"the lathe's turret stage and the bolt cutter's carriages, {num('iiex:rackbar')} rackbar and {num('iiex:crankhandle')} crankhandle (CL1); "
    f"the puddling furnace's casing, {num('iiex:castplate-casing')} castplate-casing, {num('iiex:castbuckstay')} castbuckstay and {num('iiex:band')} band "
    "(POUR-PUD, as play-puddling grants them less what its hearth, standing here, took, with the bolts it takes, and the casing plates " + " and ".join(f"{n} until {u}" for u, n in UNTIL["iiex:castplate-casing"])
    + ", the PWR-POUR ones as play-power-foundry-small hands play-puddling them for the firebox, damper pull and their crafts); "
    f"{num('iiex:molten-shankladle-riveted-dried-n')} molten-shankladle-riveted-dried-n (PWR-POUR, as play-power-foundry-small hands play-puddling one; the dried shank ladle is set at the puddling tap and its pour is not played here yet; the pigs and the coke are paid by casting-plant-blast and play-coke, not granted); "
    f"{num('iiex:hoop-thin')} hoop-thin (BANDHORN: the chimney's ring is hooped as play-puddling hoops it, and the hoop is made at the anvil horn in row BANDHORN); "
    f"{num('iiex:cast-puddlingchimneytop')} cast-puddlingchimneytop for the chimney top (DAMPER); "
    f"{num('iiex:castgratebar')} castgratebar for the firebox the hearth's stage bill takes (GRATE-BARS, as puddling-firing grants them), {num('iiex:lever')} lever (" + " and ".join(f"{n} until {u}" for u, n in UNTIL["iiex:lever"]) + f") and {num('iiex:link')} link (" + " and ".join(f"{n} until {u}" for u, n in UNTIL["iiex:link"]) + ")."
)
assert sorted(NAMED) == sorted(TOTAL), set(TOTAL) ^ set(NAMED)


def _cell(i):
    return ",".join(map(str, CELLS[i]))


DESCRIPTION = (
    "The mill shop played through from the puddling shop. "
    f"The six roller blanks are poured first: casting-plant-blast's cupola plant is laid south of the shop at 0,0,21, "
    "the stationary ladle and its support built as play-kiln-foundry builds them and the bolts they take made from "
    f"{POUR_BOLTS} bolt blanks; the cupola, charged with {PIGS} pigs and {COKE} coke, is tapped into the ladle in rounds "
    f"until it holds at least {LIFT} units, the ladle pours the three pit flasks, {BLANK_UNITS} units and two blanks each, and "
    f"the blanks are shaken out with tongs. The pigs are paid by {K} casting-plant-blast "
    f"runs, {K - 1} of them for the pour. The plot is play-puddling's plant re-laid at its cells, each "
    "standing block placed free and completed free (the breast wheel at 12,0,18, the main along x 13 from z 16 to z 10, "
    "the take-off at 14,1,11, the belly helve and its ring at 13,2,9 and the puddling hearth at "
    f"{_cell('hearth')}); the design table and the workbench are built again, and the furnace is laid as play-puddling "
    "lays it: the firebox, roof, chimney top and damper pull crafted at the bench from the hearth's diagram and placed at "
    f"{_cell('firebox')}, {_cell('roof')}, {_cell('top')} and {_cell('pull')}, the chimney's ring laid and hooped, its flue blocks stood and its chain hung, the furnace completed, "
    "coke laid on the grate and the casing bolted on with the wrench. The lathe stands east-facing at "
    f"{_cell('lathe')} on a shaft at {_cell('input')} and a far shaft at {_cell('far')}, belted from the main at 13,2,10 by two size 2 main pulleys, the lathe placed before the shaft at its drive cell; the anvil smiths the "
    "steel cutter, scraper bit, screw blanks and screwbox blanks; at the bench a stick fits the scraper bit into the scraper, and the lathe and the three roll sets are drawn and "
    "crafted, and the lathe turns six bushes, four chocks, two screws, two screwboxes, two safety caps and six rolls (and, once it stands, the shear's two turned rods and the riveter's one), which pair into "
    "the flat, grooved and flatwide sets. The rolling mill (iiex:forming-rollingmill-w) is placed at 13,2,6 with its "
    "drive cell 13,2,8 against the helve ring, raised through its ten stages by the wrench from the bed, two standards, "
    "four chocks, the apron twice, the pinion stand, two screwboxes with their screws, nutplates and keys, four "
    "bushes, the plain bearing, two pinions, three shafts and twenty bolts, and the "
    "flatwide set is fitted; the drive cell then reads the main's speed. The shear's frame is laid at the bench from "
    "its two castings, three bolt bundles, twelve rods and a turned rod; it stands at 13,2,2 on a shaft at 13,2,3 past the "
    "mill's south port, and the wrench pays its shaft stage (four plain bearings, a main shaft, a "
    "turned rod, a spur gear, a pinion and a bolt bundle) and its cutter stage (two rods and a bolt bundle). "
    f"{GRANT_TEXT} "
    "The hollow fire is laid at the bench and stands at 5,0,2 with its bellows at 7,0,3, a forge and bellows at "
    "3,0,9; the six blooms of play-puddling's heat are given up on a granite cell, and four times one is taken from the pack, heated at the forge, rolled through the flat set "
    "to merchant bar with a reheat at the hollow fire between the passes, each bar given up on a granite cell and the four "
    "joined in the hand grid into one pile of four. The pile is laid at the back of "
    "the hollow with both leaves lifted, heated on four more coke in the fire still burning from the bars, taken from the "
    "mouth and rolled on the grooved set through three passes to 1.25, then parted at the shear in two strokes into two "
    "2-bar piles, the second stroke clicked once the line is back at 3 rad/s: a pile rolled on to 1.0 is 80 long, past the "
    "hollow fire's 40, and cools under rolling heat, where its 80 kJ cut stops the line. Both halves are laid in the hollow together and taken in turn, "
    "each fed once more to 1.0 and cut hot in one cut to two square bars, 40 kJ, three of the four bars given up. One square bar is rolled on the grooved set "
    "to 0.5 and cut at the shear to four small squares, one of those rolled to 0.25 and cut to four heading rods; the "
    "cold products are given up on the granite "
    "cell. The second heat is puddled as the first, the tap plugged again with 4 fire clay and the bed fettled again, its six blooms shingled at the helve and given up. One bloom from the pack is heated at the forge and rolled on the flat set through five feeds, reheated at the hollow fire and fed once more to a merchant bar; two more are rolled on the flatwide set, two feeds a gap at 1.5, 1.0, 0.75, 0.5 and 0.25 with a reheat at the hollow fire after the fifth feed, to two plate bars, one of which the shear cuts to two nail plates; the other three blooms are not used, and the set fitted in the mill at the end is the flatwide. The nail machine's frame is laid at the bench from its diagram, two castings and a bolt bundle; the nail cutters are forged, and a size 2 and a size 1 pulley and the belt crafted. The machine stands at 19,1,12 with its shaft port at 18,2,12 against a far shaft at 18,2,13, and the wrench pays its shaft and flywheel stage (a main shaft, two brass bushes, the flywheel) and its cutter stage (the cutter, ram lever and heading ram castings, two levers, four links and two rods). The bolt cutter's frame (three castings, two bolt bundles) and the riveter's (three castings, two bolt bundles) are laid at the bench from their diagrams, with four pinions and three spur gears from the gear blanks, a turned rod, two size 2 and two size 1 pulleys and two belts. The cutter stands at 8,2,11 on a far shaft at 8,2,12; the wrench pays its gear stage (two spur gears, a pinion, a main shaft and seven brass bushes), its rack stage (two pinions, the die and tap carriages, eight brass bushes, a bolt bundle, two rack bars and five rods) and its trip stage (a rod, six levers, two brass bushes and a bolt bundle). The riveter stands at 8,1,2 with its shaft port above it at 8,2,2 against a far shaft at 8,2,3; the wrench pays its shaft stage (a main shaft, the turned rod, four brass bushes, a spur gear and a pinion) and its lever stage (the rivet block and heading gear castings, a bolt bundle, two levers, three links and two rods). The dies are crafted at the bench, the bolt die and the rivet die from an iron plate, a steel plate and the hammer each, and the cutter's thread die is the granted one. The belts are strung by RMB: a size 2 pulley on each drive shaft of the main and a size 1 pulley on each far shaft, the belt strung at the drive and then at the far end, each end expected Belted. The fastener work runs while the belts turn: the two nail plates are fed to the nail machine; three small squares are headed to blank bundles at the riveter under the bolt die, three strokes each, and four heading rods to a rivet bundle under the rivet die, four strokes; the three blank bundles are carried to the cutter and threaded to bolts, four strokes each; the last thirty seconds idle. Every fed small square and heading rod is set at 1100 degrees by the feed, standing for a reheat at the forge that the shop does not make between the feeds (a deviation: a player carries each piece hot from the forge). The checks hold the lathe's and, over the steady window, the shear's speed to the main's within 2 percent, and the nail machine's, the bolt cutter's and the riveter's own speed to twice its drive shaft's speed within 2 percent over the idle tail. The speeds read negative, since the north "
    "wheel turns the main backward."
)

BOLTER = S.at("bolter")
RIVETER = S.at("riveter")
S2 = {"at": S.at("s2"), "network": "mpshaft", "member": "Speed"}
S3 = {"at": S.at("s3"), "network": "mpshaft", "member": "Speed"}
S8 = {"at": S.at("s8"), "network": "mpshaft", "member": "Speed"}
NAIL_SPEED = {"at": NAIL, "member": "Speed"}
BOLTER_SPEED = {"at": BOLTER, "member": "Speed"}
RIVETER_SPEED = {"at": RIVETER, "member": "Speed"}
NAIL_CELL = {"of": "nail", "cell": [0, 1, 0]}
BOLTER_DIE = {"of": "bolter", "cell": [0, 0, -1]}
BOLTER_HAND = {"of": "bolter", "cell": [0, 1, -1]}
BOLTER_BIN = {"of": "bolter", "cell": [0, 0, -2]}
RIVETER_CELL = {"of": "riveter", "cell": [-1, 0, 0]}
HOT = 1100

def fastener_during(sizes):
    """Returns the during list: each fastener machine's belt strung from a size-sizes[i] drive pulley on the main to a
    size 1 pulley on its far shaft, then the nails, blank bundles, rivet bundle and bolts, then an idle tail.

    sizes: the drive pulley size of the nail machine, the bolt cutter and the riveter."""
    nail_size, bolt_size, rivet_size = sizes
    belts = (("s2", "nfar", nail_size), ("s3", "bfar", bolt_size), ("s8", "rfar", rivet_size))
    d = []
    def do(t, *steps):
        draws = not any("select" in x for x in steps) and any("with" in list(x.values())[0] or "fit" in x for x in steps if "expect" not in x)
        d.append({"at": t, "steps": ([{"select": {"slot": 9}}] if draws else []) + list(steps)})
    def rod(code, **kw):
        return {"interact": {"at": RIVETER_CELL, "control": "bed", "with": dict(stack=code, temperature=HOT), "returns": True,
                             "seconds": 0, "offHand": TONGS}}
    for drive, far, size in belts:
        do(1, beside(drive), {"fit": {"at": S.at(drive), "stack": "iiex:pulley-%d-main" % size}},
           beside(far), {"fit": {"at": S.at(far), "stack": "iiex:pulley-1-main"}})
    for drive, far, size in belts:
        do(2, {"use": {"at": S.at(drive), "with": {"stack": "iiex:belt"}, "seconds": 0, "keep": True}},
           {"use": {"at": S.at(far), "seconds": 0, "keep": False}})
    for drive, far, size in belts:
        do(3, {"expect": {"at": S.at(drive), "member": "BEBehaviorPulley.Belted", "equals": True}},
           {"expect": {"at": S.at(far), "member": "BEBehaviorPulley.Belted", "equals": True}})
    do(4, S.interact(NAIL_CELL, "iiex:nailcutters"),
       S.interact(RIVETER_CELL, "iiex:die-bolt"),
       S.interact(BOLTER_DIE, "iiex:threaddie-steel"))
    do(6, S.interact(NAIL_CELL, "iiex:nailplate", seconds=8))
    do(16, S.interact(NAIL_CELL, "iiex:nailplate", seconds=8))
    do(26, {"select": {"slot": 1}}, {"interact": {"at": NAIL, "keep": True, "control": "bin", "returns": True}},
       {"expect": {"code": "game:metalnailsandstrips-iron", "count": 2}})
    for t in (5, 15, 25):
        do(t, rod("iiex:smallsquare"))
    do(40, {"select": {"slot": 1, "offHand": TONGS}}, {"interact": {"at": RIVETER_CELL, "keep": True, "control": "bin", "returns": True, "offHand": TONGS}},
       {"expect": {"slot": 1, "code": "iiex:boltblank", "count": 3}})
    do(41, S.interact(RIVETER_CELL, "iiex:die-rivet"))
    for t in (42, 43, 44, 45):
        do(t, rod("iiex:headingrod"))
    do(88, {"select": {"slot": 3, "offHand": TONGS}}, {"interact": {"at": RIVETER_CELL, "keep": True, "control": "bin", "returns": True, "offHand": TONGS}},
       {"expect": {"code": "iiex:rivet", "count": 1}})
    for t, held in ((46, 12), (60, 27)):
        do(t, {"select": {"code": "iiex:boltblank", "offHand": TONGS}},
           {"interact": {"at": BOLTER_HAND, "control": "operator", "keep": True, "returns": True, "seconds": held, "offHand": TONGS}})
    do(89, {"expect": {"at": BOLTER, "member": "Bin.StackSize", "equals": 3}})
    do(90, {"select": {"slot": 7}}, {"interact": {"at": BOLTER_BIN, "keep": True, "control": "bin", "returns": True}},
       {"expect": {"at": BOLTER, "member": "BinLevel", "equals": 0}},
       {"expect": {"code": "iiex:bolt", "count": 3}})
    return d

def turning(**at):
    return {"words": [dict(when=dict(at, network="mpshaft", member="Speed", max=-0.1), word="turning"), "idle"]}

CHECKS = [{
    "id": "lathe-keeps-the-main-speed",
    "says": "the belted lathe turns at the main's speed, the size 2 belt holding its load",
    "always": {
        "when": dict(S6, max=-0.1),
        "then": {"quotient": [LATHE_SPEED, S6]},
        "else": {"value": 1},
        "min": 0.98,
        "max": 1.02,
    },
}, {
    "id": "shear-keeps-the-main-speed",
    "says": "the shear at the main's end turns at the main's speed",
    "window": "steady",
    "always": {
        "when": dict(SHEAR_SPEED, max=-0.1),
        "then": {"quotient": [SHEAR_SPEED, S6]},
        "else": {"value": 1},
        "min": 0.98,
        "max": 1.02,
    },
}, *[{
    "id": "x2-" + name,
    "says": "the " + what + " turns at twice its drive shaft's speed over the idle tail, the size 2 to size 1 belt holding",
    "window": "steady",
    "always": {
        "when": dict(drive, max=-0.1),
        "then": {"quotient": [machine, drive]},
        "else": {"value": -2},
        "min": -2.04,
        "max": -1.96,
    },
} for name, what, machine, drive in (
    ("nail", "nail machine", NAIL_SPEED, S2), ("bolt", "bolt cutter", BOLTER_SPEED, S3),
    ("rivet", "riveter", RIVETER_SPEED, S8))],
]

out = S.head("play-rolling", DESCRIPTION, lead={"timeout": 9000, "plot": [36, 24, 70], "ground": 5}, between={"load": [
    "game:rapidwater-*", "game:water-*", "game:waterwheel-*", "game:woodenaxle-*", "game:angledgears-*",
    "game:torch-basic-lit-up", "game:clay-fire", "game:rock-granite", "game:plank-*", "game:charcoal",
    "game:paper-parchment", "game:resin", "game:hammer-iron", "game:wrench-iron", "game:chisel-iron", "game:knife-generic-iron", "game:tongs", "game:crowbar-iron",
    "game:sand-granite", "game:clay-blue", "game:anvil-*", "game:ingot-iron", "game:ingot-steel", "game:workitem-iron", "game:workitem-steel", "game:coke", "game:metalnailsandstrips-iron",
    "game:rod-iron", "game:refractorybrick-fired-tier1", "game:metalplate-iron", "game:metalplate-steel", "game:burnedbrick-fire", "game:mortar",
]}, live="playthrough")
out.update({
    "steps": P.steps,
    "seconds": 130,
    "steady": [100, 130],
    "during": fastener_during((2, 2, 2)),
    "record": {"machines": {
        "lathe": {"series": {"state": turning(at=LATHE_DRIVE), "speed": {"at": LATHE_DRIVE, "network": "mpshaft", "member": "Speed", "unit": "rad/s"}}},
        "s6": {"series": {"state": turning(), "speed": {"network": "mpshaft", "member": "Speed", "unit": "rad/s"}}},
        "s2": {"series": {"state": turning(at=S.at("s2")), "speed": {"at": S.at("s2"), "network": "mpshaft", "member": "Speed", "unit": "rad/s"}}},
        "nail": {"series": {"state": turning(at=S.at("nfar")), "speed": dict(NAIL_SPEED, unit="rad/s")}},
        "s3": {"series": {"state": turning(at=S.at("s3")), "speed": {"at": S.at("s3"), "network": "mpshaft", "member": "Speed", "unit": "rad/s"}}},
        "bolter": {"series": {"state": turning(at=BOLTER), "speed": dict(BOLTER_SPEED, unit="rad/s")}},
        "s8": {"series": {"state": turning(at=S.at("s8")), "speed": {"at": S.at("s8"), "network": "mpshaft", "member": "Speed", "unit": "rad/s"}}},
        "riveter": {"series": {"state": turning(at=S.at("rfar")), "speed": dict(RIVETER_SPEED, unit="rad/s")}},
    }},
    "checks": CHECKS,
    "pack": pack,
})
json.dump(out, open(os.path.join(OUT, "play-rolling.json"), "w"), indent=2)
