"""Writes play-kiln-foundry.json.

The plant's layout is plant.py's, laid at (0, 0, 20) with tees and one-cell canals placed, beside the stationary ladle
of stationary-ladle.py at its pit and two pit flasks sunk below the ladle's outlet canal. Reads casting-plant-blast.json
from the setups dir.

Usage: python3 -I play-kiln-foundry.py <setups dir> [<out dir>]; the out dir defaults to the setups dir.
"""
import json, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import steps as S
import plant as PLANT

SET = sys.argv[1]
OUT = sys.argv[2] if len(sys.argv) > 2 else SET
BS = json.load(open(os.path.join(SET, "casting-plant-blast.json")))["steps"]
BS_WHEEL = next(i for i, s in enumerate(BS) if s.get("place", {}).get("id") == "wheel")
RACE = [s for s in BS[:BS_WHEEL] if "fill" in s and s["fill"]["from"][1] > 0]
WATER = [s for s in BS if s.get("fill", {}).get("code", "").startswith("game:rapidwater-")]
FLOW = [s for s in BS if s.get("expect", {}).get("at") == {"of": "wheel"}]

P = S.Plan()
PLT = PLANT.Plant(P, origin=(0, 0, 20), placed=True)
ILT, LADLE_STAND, TAP_STAND = (PLT.cell(n) for n in ("ladle", "ladle-stand", "tap-stand"))
P.door = "door-cu"
P.floor = [24, 0, 63]
add = P.add
def place(i, code, at, **kw): add(S.place(i, code, at, **kw))
def craft(out, times=None, **kw): add(S.craft(out, times, **kw))
def thread(blanks):
    for step in S.threads(blanks):
        add(step)
door_lever, charge, light = P.door_lever, P.charge, P.light
def soak(until, half=3, rounds=8): P.soak(until, half, rounds)
SL = P.sl
SL["tool"], SL["rest"] = 9, 8
BOLTS, RIVETS = 72, 5
LS = 0

K = 26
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
LADLE_ST = {"of": "ladle"}
STEEL_STAND, STOPPER, SUPPORT = PLT.c((19, 1, 22)), PLT.c((18, 0, 22)), PLT.c((17, 1, 20))
UNITS = {"at": LADLE_ST, "member": "Units"}
TEMP = {"at": LADLE_ST, "member": "Temperature"}
LIFT = 15900
# Per pit: id, the cell its diagram is used on (its east face), the stand, the press cell, the pattern, its units and product
PITS = (
    ("pit-a", (11, -1, 25), (11, 1, 25), (13, -1, 26), "castkilncone", 10650, "iiex:cast-kiln-cone"),
    ("pit-b", (8, -1, 25), (8, 1, 25), (10, -1, 26), "castkilnhead", 4150, "iiex:cast-kiln-head"),
)
CUPOLA = {"at": {"of": "cupola"}}
HEARTH = PLT.c((25, 2, 40))
FRAME, DOOR, RING, PLATE = 2765, 295, 815, 505
PIT, PIT_STAND, PIT_PRESS = {"of": "pit"}, PLT.c((18, 1, 34)), PLT.c((19, 1, 36))
FLASK_B, FLASK_B_STAND = {"of": "flask-b"}, PLT.c((19, 1, 46))
LONG, LONG_CELL, LONG_STAND = {"of": "long"}, {"of": "long", "cell": [0, -1, 0]}, PLT.cell("long-stand")
LFEED, LONG_END = PLT.cell("long-feed"), PLT.cell("long-end")
TEE_PIT, TEE_COUPLING, PIT_CUT_STAND = PLT.c((18, 1, 40)), PLT.c((22, 1, 40)), PLT.cell("trunk-cut-stand")
PIT_CELLS, STUB_B = [PLT.c((18, 1, 39)), PLT.c((18, 1, 38))], [PLT.c((19, 1, 41)), PLT.c((19, 1, 42))]
# Per door flask: its id and the west column of its 2 x 2 cells at z 43-44
DOORS = (("door-1", 27), ("door-2", 31))
# The middle of a north floor flask's tap in sixteenths of its principal cell, where a carried pour lands
FLOOR_CUP = [8.0, 14.0, 13.0]
# Per round: its kind, its feed (start or top, pigs, boxes of bits, the pool waited for) and the pool's bounds after a
# canal-only tap.
ROUNDS = (
    ("ring", ("start", 70, 0, 4900), (0, 5119)),
    ("ring", ("top", 60, 0, 4600), (0, 5119)),
    ("ring", ("start", 70, 0, 4900), (0, 5119)),
    ("ring", ("top", 60, 0, 4600), (0, 5119)),
    ("door", ("top", 70, 0, 4400), None),
    ("door", ("start", 70, 0, 4900), None),
    ("door", ("top", 70, 0, 4400), None),
    ("door", ("top", 70, 0, 4400), None),
    ("plate", ("start", 70, 0, 4900), (0, 5119)),
    ("plate", ("top", 30, 0, 4600), (0, 5119)),
)
PARCELS = iter((0, 0, 0, 0))
PATTERNS = ("castcanalplate", "castkilncone", "castkilnhead", "castkilneyeframe", "castkilneyedoor", "castkilnringsegment",
            "castkilnfloorplate")

# Stations, diagrams, patterns, the ladle and its support, the bolts and the canal pieces the ladle's routes take
PLT.lay("table")
add({"complete": {"of": "table"}})
PLT.lay("bench")
add({"complete": {"of": "bench"}})
for dg in ("molten-smallflask", "molten-sandbed", "pipe-riveted", "furnace-cupola", "item-plate", "molten-ladle",
           "item-stock", "furnace-kiln"):
    craft("iiex:diagram-" + dg, at={"of": "table"}, with_={"medium": "game:charcoal", "parchment": "game:paper-parchment"})
PLT.lay("anvil-bench")
for out in ["iiex:rivet"] * RIVETS + ["iiex:hoop"] * 6 + ["iiex:hoop-thin"] * 3:
    add({"interact": {"at": {"of": "anvil-bench"}, "with": {"stack": "game:ingot-iron", "temperature": 1100}, "keys": ["sneak"], "returns": True}})
    add({"call": {"at": {"of": "anvil-bench"}, "method": "Smith", "args": [out]}})
craft("iiex:pipe-riveted-bend-nw", 2, at={"of": "bench"})
craft("iiex:pipe-riveted-tjunction-uns", 1, at={"of": "bench"})
craft("iiex:cupolahat", at={"of": "bench"})
craft("iiex:patternboard", (len(PATTERNS) * 2 + 3) // 4)
for pat in PATTERNS:
    craft("iiex:pattern-" + pat, at={"of": "bench"})
craft("iiex:casting-smallflask-n", len(PLATES), at={"of": "bench"})
thread(BOLTS)
craft("iiex:molten-ladle-n", at={"of": "bench"})
craft("iiex:molten-ladlesupport-n", at={"of": "bench"})
for code, times in (("start-fire-s", 1), ("straight-fire-ns", 16), ("bend-fire-nw", 2), ("tjunction-fire-esw", 2)):
    craft(CF + code, times, at={"of": "bench"})

# The ground with the small pit's hole, the ladle's pit, the outlet's trench and the two pits open; each pit's three
# courses sunk so its top course takes the outlet at y -1
OPEN = {(x, z) for x in range(18, 20) for z in range(36, 38)}
OPEN |= {(x, z) for x in range(16, 19) for z in range(21, 24)} | {(17, 20)}
OPEN |= {(x, 22) for x in range(9, 16)} | {(12, 23), (12, 24), (9, 23), (9, 24)}
OPEN |= {(x, z) for x in (12, 13, 9, 10) for z in range(25, 27)}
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
for a, b in (((18, -1, 36), (19, -1, 37)), ((17, -1, 20), (17, -1, 23)), ((9, -1, 22), (16, -1, 22)),
             ((12, -1, 23), (12, -1, 24)), ((9, -1, 23), (9, -1, 24)), ((12, -3, 25), (13, -1, 26)), ((9, -3, 25), (10, -1, 26))):
    add({"dig": {"from": PLT.c(a), "to": PLT.c(b)}})

# The plant re-laid: the wheel, the cupola with its drive, the canal with the gather tee in the second coupling's place
PLT.raw(RACE)
PLT.lay("wheel")
PLT.raw(WATER)
add({"wait": {"seconds": 3}})
PLT.raw(FLOW)
PLT.lay("axle-line")
PLT.lay("cupola-drive")
PLT.lay("main-twin", "second-set", "cupola")
PLT.lay("iron-start")
PLANT.LAYOUT["kiln-canal"] = [row for row in PLANT.LAYOUT["small-canal"]
                              if row[1] not in ("tee-stub-c", "coupling-feed", "pit-feed") and row[1] != (21, 1, 40)]
PLT.lay("kiln-canal")
place("gather-tee", CF + "tjunction-fire-wne", GATHER_TEE)
for n, cell in enumerate(PLATES):
    place("plate-%d" % (n + 1), "iiex:casting-smallflask-n", PLT.c(cell))
add(S.fill(PLANT.GRANITE, P.drop, P.drop))


def pay(at, mats, tool=None):
    """Pays one construction stage of the block at: each (code, count) of mats from its own hotbar slot from 1 up, then
    the tool used 30 s from slot 0 when given. ret: each payment's interact must report handled."""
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
MORTAR = "game:mortar"
LSTAGES = [
    ([(PLATE_I, 3), (NAIL, 3)], HAMMER), ([(PLATE_I, 2), (NAIL, 2)], HAMMER), ([(PLATE_I, 2), (NAIL, 2)], HAMMER),
    ([(PLATE_I, 1), (NAIL, 1), (ROD, 4), (BOLT, 2)], HAMMER),
    ([(BRICK, 4), (MORTAR, 1)], TROWEL), ([(BRICK, 3), (MORTAR, 1)], TROWEL), ([(BRICK, 3), (MORTAR, 1)], TROWEL),
    ([("game:clay-fire", 4), (ROD, 2), (BOLT, 1)], WRENCH), ([(ROD, 1), ("iiex:lever", 1), (PLATE_I, 1), (BOLT, 1)], WRENCH),
]
add({"stand": {"at": STEEL_STAND}})
place("ladle", "iiex:molten-ladle-n", PLT.c((17, 0, 22)))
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


# The outlet canal on the trench floor from the nozzle to a tee, south to pit A's top course and west to pit B's
place("outlet", CF + "start-fire-w", PLT.c((17, -1, 22)))
run("outlet-w", "straight-fire-we", (13, -1, 22), (16, -1, 22), "w", "e")
place("outlet-tee", CF + "tjunction-fire-esw", PLT.c((12, -1, 22)))
run("outlet-a", "straight-fire-ns", (12, -1, 23), (12, -1, 24), "n", "s")
run("outlet-bw", "straight-fire-we", (10, -1, 22), (11, -1, 22), "w", "e")
place("outlet-bend", CF + "bend-fire-se", PLT.c((9, -1, 22)))
run("outlet-b", "straight-fire-ns", (9, -1, 23), (9, -1, 24), "n", "s")
for pid, cell, stand, _, _, _, _ in PITS:
    add({"stand": {"at": PLT.c(stand)}})
    add({"use": {"id": pid, "at": PLT.c(cell), "face": "e", "with": {"stack": PLANT.DIAGRAM_FLASK},
                 "offHand": {"stack": PLANT.SAND, "count": 4}, "seconds": 0}})
    add({"complete": {"of": pid}})

RAMMED = set()
GREENSAND = [0]


def greensand():
    """Takes one greensand from the stock, crafting a batch of 8 when it is out."""
    if not GREENSAND[0]:
        craft("iiex:greensand", with_={"S": "game:sand-granite", "C": "game:clay-blue"})
        GREENSAND[0] = 8
    GREENSAND[0] -= 1


def sand(cell):
    """Returns the control keys of a click on the cell: the long flask's sand, none for any other."""
    return {"control": "sand"} if cell == LONG_CELL else {}


def ram(F, stand, pattern, press=None, times=1, at=None):
    """Rams the flask F with greensand at the cell at (F when None) from stand, once (a shaken-out flask stands full),
    and presses the pattern times: on the flask, or at the cell press for a pit's or the long flask's."""
    add({"stand": {"at": stand}})
    if json.dumps(F) not in RAMMED:
        RAMMED.add(json.dumps(F))
        greensand()
        add({"interact": {"at": at or F, **sand(at), "with": {"stack": "iiex:greensand"}, "returns": True}})
    add({"expect": {"at": F, "member": "Sand", "equals": "Full"}})
    for _ in range(times):
        add({"interact": {"at": press or F, **sand(press), "with": {"stack": "iiex:pattern-" + pattern}, "returns": True}})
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
    add({"interact": {"at": TAP, "face": "w", "control": "irontap", "returns": True, "with": {"stack": "iiex:tool-rabble"}}})
    add({"select": {"slot": LS}})
    add({"wait": {"until": {"at": ILT, "member": "LadleCurrentUnits", "min": units}, "max": 400}})
    add({"select": {"slot": SL["tool"]}})
    add({"interact": {"at": TAP, "face": "w", "control": "irontap", "with": {"stack": "game:clay-fire", "count": 4}, "returns": True}})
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
    add({"interact": {"at": TAP, "face": "w", "control": "irontap", "returns": True, "with": {"stack": "iiex:tool-rabble"}}})
    add({"wait": {"until": dict(UNITS, min=least), "max": 300}})
    add({"interact": {"at": TAP, "face": "w", "control": "irontap", "with": {"stack": "game:clay-fire", "count": 4}, "returns": True}})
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
place("g-bend", CF + "bend-fire-ws", PLT.c((21, 1, 19)))
run("g-west", "straight-fire-we", (18, 1, 19), (20, 1, 19), "w", "e")
place("g-pull", CF + "bend-fire-se", PLT.c((17, 1, 19)))
cut(GATHER_TEE, "w")
add({"select": {"slot": SL["rest"]}})

# Heat 1's four ladle taps, the ladle covered after the first; pits A and B rammed and pressed before the fourth, and
# filled together in one lift of the stopper as soon as the ladle holds LIFT
P.top(3, 4700, 5119, 0, 40)
ladle_tap(4500)
add({"stand": {"at": STEEL_STAND}})
add({"select": {"slot": 7}})
add({"interact": {"at": {"of": "ladle", "cell": [-1, 1, 0]}, "with": {"stack": "game:charcoal", "count": 2}, "returns": True}})
add({"expect": {"at": LADLE_ST, "member": "Cover", "equals": "charcoal"}})
add({"select": {"slot": SL["rest"]}})
for least in (9000, 14000):
    live_top(7)
    ladle_tap(least)
for pid, _, stand, press, pat, _, _ in PITS:
    ram({"of": pid}, PLT.c(stand), pat, PLT.c(press))
    add({"expect": {"at": {"of": pid}, "member": CELL + "CellAmount", "equals": 0}})
add({"select": {"slot": SL["rest"]}})
live_top(4, 2800)
ladle_tap(LIFT)
add({"stand": {"at": STEEL_STAND}})
add({"expect": dict(UNITS, min=LIFT)})
add({"expect": dict(TEMP, min=MINPOUR)})
add({"interact": {"at": STOPPER, "control": "stopper", "returns": True}})
add({"expect": {"at": LADLE_ST, "member": "StopperOpen", "equals": True}})
for pid, _, _, _, _, units, _ in PITS:
    add({"wait": {"until": {"at": {"of": pid}, "member": CELL + "CellAmount", "min": units}, "max": 600}})
add({"interact": {"at": STOPPER, "control": "stopper", "returns": True}})
add({"expect": {"at": LADLE_ST, "member": "StopperOpen", "equals": False}})
add({"expect": dict(TEMP, min=MINPOUR)})
for pid, _, _, _, _, units, _ in PITS:
    add({"expect": {"at": {"of": pid}, "member": CELL + "CellAmount", "equals": units}})
    add({"expect": {"at": {"of": pid}, "member": "_coldBatches", "equals": 0}})
    add({"expect": {"at": {"of": pid}, "member": "_fillTemperature", "min": MINPOUR}})

# The castings set and shaken out hot with tongs, each into an empty slot
soak({"at": {"of": PITS[1][0]}, "member": CELL + "IsHardened", "equals": True})
for pid, *_ in PITS:
    add({"repeat": {"until": {"at": {"of": pid}, "member": CELL + "IsHardened", "equals": True}, "max": 24,
                    "steps": [{"advance": {"hours": 1}}]}})
for slot, (pid, _, stand, _, _, _, product) in enumerate(PITS, 2):
    add({"stand": {"at": PLT.c(stand)}})
    add({"select": {"slot": slot}})
    add({"interact": {"at": {"of": pid}, "offHand": {"stack": "game:tongs"}, "keep": True, "returns": True}})
    add({"expect": {"code": product, "count": 1}})
    add({"expect": {"at": {"of": pid}, "member": CELL + "CellAmount", "equals": 0}})
add({"select": {"slot": SL["rest"]}})

# The main's set iron chipped out to the gather tee, whose plate is moved from its west face to its north face
soak({"all": [{"at": c, "member": "IsHardened", "equals": True} for c in CHIP[:3]]})
P.chip(CHIP[:3], stow=[2, 3, 4])
add({"stand": {"at": CUT_STAND}})
add({"select": {"slot": SL["tool"]}})
add({"interact": {"at": GATHER_TEE, "control": "plate-w", "with": {"stack": "game:tongs"}, "returns": True}})
add({"expect": {"at": GATHER_TEE, "member": "PlateFace", "equals": ""}})
cut(GATHER_TEE, "n")
cut(TEE_PIT, "w", PIT_CUT_STAND)
add({"select": {"slot": SL["rest"]}})

# The small-ground branches laid after the cuts: the small pit on the tee-pit's north feed for the frames, floor flask
# B on the tee-b's south stub for the ring kits, two floor flasks east of the slag canal for the doors. A completed
# construction empties the hotbar, so the plates go on before them.
PLT._canal("pit-feed", (18, 1, 38), (18, 1, 39))
PLT.lay("small-pit")
for a, b in (((17, 1, 43), (17, 1, 44)), ((20, 1, 43), (20, 1, 44)), ((17, 1, 45), (20, 1, 45)), ((18, 1, 42), (18, 1, 42))):
    PLT._fill(PLANT.GRANITE, a, b)
PLT._canal("stub-b", (19, 1, 41), (19, 1, 42))
PLT._flask("flask-b", (19, 1, 46), (18, 0, 43))
for door, x in DOORS:
    for a, b in (((x - 1, 1, 42), (x - 1, 1, 45)), ((x + 2, 1, 42), (x + 2, 1, 45)), ((x, 1, 42), (x + 1, 1, 42)),
                 ((x, 1, 45), (x + 1, 1, 45))):
        PLT._fill(PLANT.GRANITE, a, b)
    PLT._flask(door, (x + 1, 1, 46), (x, 0, 43))


def kiln_trip(fed, pours, slack=20):
    """The one shank-ladle trip of a door round: the tap held open until each canal-fed (flask, units) of fed is full and
    the ladle parked beside them holds the units of every pour, the cupola plugged, the ladle picked up and poured. pours:
    (flask, stand, units) in the order poured. slack: the units the ladle may hold above the pours' sum."""
    units = sum(u for _, _, u in pours)
    add({"stand": {"at": LADLE_STAND}})
    add({"select": {"slot": LS}})
    add({"interact": {"at": ILT, "with": {"stack": LADLE}, "returns": True}})
    add({"expect": {"at": ILT, "member": "IsLadle", "equals": True}})
    add({"select": {"slot": SL["tool"]}})
    add({"interact": {"at": TAP, "face": "w", "control": "irontap", "returns": True, "with": {"stack": "iiex:tool-rabble"}}})
    for V, u in fed:
        add({"wait": {"until": {"at": V, "member": CELL + "CellAmount", "min": u}, "max": 600}})
    add({"wait": {"until": {"at": ILT, "member": "LadleCurrentUnits", "min": units}, "max": 90}})
    add({"interact": {"at": TAP, "face": "w", "control": "irontap", "with": {"stack": "game:clay-fire", "count": 4}, "returns": True}})
    add({"expect": {"at": {"of": "cupola"}, "member": "IronHole.IsPlugged", "equals": True}})
    add({"select": {"slot": LS}})
    add({"expect": {"at": ILT, "member": "LadleCurrentUnits", "min": units, "max": units + slack}})
    add({"expect": dict(POOL, min=0, max=5119)})
    add({"interact": {"at": ILT, "keys": ["sneak"], "keep": True, "returns": True}})
    add({"expect": {"at": ILT, "member": "IsLadle", "equals": False}})
    add({"expect": {"slot": LS, "code": LADLE}})
    for F, fstand, u in pours:
        add({"stand": {"at": fstand}})
        add({"use": {"at": F, "hit": FLOOR_CUP, "face": "u", "seconds": 16, "keep": True}})
        add({"expect": {"at": F, "member": CELL + "CellAmount", "equals": u}})


def canal_tap(fed, left):
    """One tap of the cupola held open until each canal-fed (flask, units) of fed is full, then plugged with the pool
    left between left's two bounds."""
    add({"stand": {"at": TAP_STAND}})
    add({"select": {"slot": SL["tool"]}})
    add({"interact": {"at": TAP, "face": "w", "control": "irontap", "returns": True, "with": {"stack": "iiex:tool-rabble"}}})
    for V, u in fed:
        add({"wait": {"until": {"at": V, "member": CELL + "CellAmount", "min": u}, "max": 600}})
    add({"interact": {"at": TAP, "face": "w", "control": "irontap", "with": {"stack": "game:clay-fire", "count": 4}, "returns": True}})
    add({"expect": {"at": {"of": "cupola"}, "member": "IronHole.IsPlugged", "equals": True}})
    add({"expect": dict(POOL, min=left[0], max=left[1])})


STOW = list(range(8))


def stow():
    """Puts every stack of hotbar slots 0 to 7 down at the drop, an empty slot passing."""
    for slot in STOW:
        add({"select": {"slot": slot}})
        add({"interact": {"at": P.drop}})


def tap_round(kind, left, cold):
    """One round of a cupola tap: its flasks rammed and pressed, filled through the canal or by a ladle trip, each
    checked for its units, no cold-shut batch and a fill at or above MINPOUR, set, shaken out one a hotbar slot and put
    down, and the canal chipped. kind: "ring" (a frame and a ring kit by canal), "door" (a frame by canal, two doors by
    one ladle) or "plate" (four floor plates in the long flask by canal). left: the pool's bounds after a canal-only tap.
    cold: the round follows a cold start and is fed 12 coke before its castings set."""
    vessels, fed = [], []
    if kind in ("ring", "door"):
        ram(PIT, PIT_STAND, "castkilneyeframe", PIT_PRESS)
        vessels.append((PIT, PIT_STAND, FRAME, "iiex:cast-kilneye-frame", 1, 24))
    if kind == "ring":
        ram(FLASK_B, FLASK_B_STAND, "castkilnringsegment")
        vessels.append((FLASK_B, FLASK_B_STAND, RING, "iiex:cast-kiln-ringsegment", 1, 12))
    if kind == "plate":
        ram(LONG, LONG_STAND, "castkilnfloorplate", LONG_CELL, 4, LONG_CELL)
        vessels.append((LONG, LONG_STAND, 4 * PLATE, "iiex:cast-kiln-floorplate", 4, 12))
    fed = [(F, u) for F, _, u, _, _, _ in vessels]
    if kind == "door":
        for door, x in DOORS:
            F, fstand = {"of": door}, PLT.c((x + 1, 1, 46))
            ram(F, fstand, "castkilneyedoor")
            vessels.append((F, fstand, DOOR, "iiex:cast-kilneye-door", 1, 12))
        kiln_trip(fed, [(F, fstand, units) for F, fstand, units, _, _, _ in vessels[1:]])
    else:
        canal_tap(fed, left)
    for F, _, units, _, _, _ in vessels:
        add({"expect": {"at": F, "member": CELL + "CellAmount", "equals": units}})
        add({"expect": {"at": F, "member": CELL + "CellTemperature", "min": MINPOUR}})
        add({"expect": {"at": F, "member": "_coldBatches", "equals": 0}})
        add({"expect": {"at": F, "member": "_fillTemperature", "min": MINPOUR}})
    if cold:
        add({"select": {"slot": SL["tool"]}})
        P.feed()
    add({"select": {"slot": SL["rest"]}})
    soak({"at": vessels[-1][0], "member": CELL + "IsHardened", "equals": True})
    for F, _, _, _, _, hours in vessels:
        add({"repeat": {"until": {"at": F, "member": CELL + "IsHardened", "equals": True}, "max": hours,
                        "steps": [{"advance": {"hours": 1}}]}})
    held = {}
    for slot, (F, fstand, _, product, count, _) in enumerate(vessels, 1):
        add({"stand": {"at": fstand}})
        add({"select": {"slot": slot}})
        add(S.shake_long("long") if F == LONG else {"interact": {"at": F, "keep": True, "returns": True}})
        held[product] = held.get(product, 0) + count
        add({"expect": {"code": product, "count": held[product]}})
        add({"expect": {"at": F, "member": CELL + "CellAmount", "equals": 0}})
    stow()
    add({"select": {"slot": SL["tool"]}})
    P.feed()
    if kind == "plate":
        cells = [CHIP[0], TEE_COUPLING, LFEED, LONG_END]
    else:
        cells = CHIP[:6] + [ILT] + PIT_CELLS + STUB_B
    soak({"all": [{"at": c, "member": "IsHardened", "equals": True} for c in cells]})
    P.chip(cells, stow=STOW)


def heat_out(parcels, dry=False):
    """The cupola let out: the coke left in its shaft lit and burnt down, advanced until idle with nothing left in the
    shaft and the iron set, then the set iron broken out of the hearth window with a crowbar and its bits picked up
    into parcels hotbar slots and put down at the drop. dry: the last tap left the pool empty, so there is no iron to
    set or break out."""
    add({"select": {"slot": SL["tool"]}})
    P.light()
    add({"select": {"slot": SL["rest"]}})
    add({"repeat": {"until": dict(CUPOLA, member="ShaftChargeUnits", max=0), "max": 60, "steps": [{"advance": {"hours": 1}}]}})
    add({"repeat": {"until": dict(CUPOLA, member="State", equals="Idle"), "max": 30, "steps": [{"advance": {"hours": 1}}]}})
    add({"expect": dict(CUPOLA, member="BlownIn", equals=False)})
    add({"expect": dict(CUPOLA, member="ShaftChargeUnits", min=0, max=0)})
    if dry:
        add({"expect": dict(CUPOLA, member="Pool.TotalUnits", equals=0)})
    else:
        add({"repeat": {"until": dict(CUPOLA, member="PoolHardened", equals=True), "max": 48, "steps": [{"advance": {"hours": 1}}]}})
        add({"stand": {"at": TAP_STAND}})
        add({"select": {"slot": SL["tool"]}})
        add({"expect": dict(CUPOLA, member="Pool.TotalUnits", min=1)})
        add({"repeat": {"until": dict(CUPOLA, member="Pool.TotalUnits", max=0), "max": 8,
                        "steps": [{"interact": {"at": HEARTH, "with": {"stack": "game:crowbar-iron"}, "offHand": {"stack": "game:tongs"},
                                             "seconds": 1, "returns": True}}]}})
    for n in range(1, parcels + 1):
        add({"select": {"slot": n}})
        add({"pickup": {"at": HEARTH, "code": BIT}})
    if parcels:
        add({"expect": {"code": BIT}})
    stow()
    add({"select": {"slot": SL["rest"]}})


def top(pigs, lo, bits, hi=5119, coke=12):
    """12 coke, the pigs in boxes of 10 and bits boxes of bits charged into the lit cupola, the pool waited for until it
    holds lo over at most 40 hours and stays at or under hi."""
    add({"select": {"slot": SL["tool"]}})
    door_lever(True)
    charge([("game:coke", coke)] * (coke > 0) + [("iiex:pig", 10)] * (pigs // 10) + [(BIT, BITBOX)] * bits)
    door_lever(False)
    add({"select": {"slot": SL["rest"]}})
    add({"repeat": {"until": dict(POOL, min=lo), "max": 40, "steps": [{"advance": {"hours": 1}}]}})
    add({"expect": dict(POOL, min=lo, max=hi)})


# The rounds: each heat begins with the last heat's iron let out and a cold start, each later round with a top-up
for n, (kind, (feed, pigs, bits, lo), left) in enumerate(ROUNDS, 1):
    if feed == "start":
        heat_out(next(PARCELS), n == 1)
        P.start(pigs // 10, bits, lo, 5119)
    else:
        if pigs == 70:
            top(40, 2700, bits, 6500)
            top(30, lo, 0, 6500, 0)
        else:
            top(pigs, lo, bits)
    if kind == "plate" and n == next(i for i, r in enumerate(ROUNDS, 1) if r[0] == "plate"):
        for z in range(32, 39):
            add({"break": {"at": PLT.c((21, 1, z)), "by": "world"}})
        PLT.lay("long-flask")
        PLT._canal("long-feed", (22, 1, 39), (22, 1, 39), True)
        add({"complete": {"of": "long", "to": 7}})
        add({"expect": {"at": LONG, "member": STAGE, "equals": 7}})
        add({"stand": {"at": LONG_STAND}})
        add({"expect": {"at": LONG, "member": "Sand", "equals": "Empty"}})
        add({"stand": {"at": PIT_CUT_STAND}})
        add({"select": {"slot": SL["tool"]}})
        add({"interact": {"at": TEE_PIT, "control": "plate-w", "with": {"stack": "game:tongs"}, "returns": True}})
        cut(TEE_COUPLING, "w")
        add({"select": {"slot": SL["rest"]}})
    tap_round(kind, left, feed == "start")
add({"select": {"slot": SL["rest"]}})

pack = S.pack(
    "all",
    {
        "game:charcoal": 10, "game:paper-parchment": 8, "game:plank-*": 36, "game:resin": 4,
        "game:hammer-iron": 1, "game:wrench-iron": 1, "game:chisel-iron": 1, "game:knife-generic-iron": 1, "game:tongs": 1, "game:crowbar-iron": 1,
        "game:torch-basic-lit-up": 1, "game:metalplate-iron": 30, "game:rod-iron": 19, "game:ingot-iron": 14, "game:refractorybricks-good-tier1": 1, "game:anvil-iron": 1,
        "game:sand-granite": 62, "game:clay-blue": 2, "game:clay-fire": 436, "game:coke": 868, "game:metalnailsandstrips-iron": 14,
        "game:refractorybrick-fired-tier1": 10, "game:burnedbrick-fire": 128, "game:mortar": 24,
    },
    after={"iiex/setups/casting-plant": 1, "iiex/setups/casting-plant-blast": K},
    grants=[
        {"code": "iiex:chargingbox", "count": 1, "until": "CBR"},
        {"code": "iiex:tool-rabble", "count": 1, "until": "IG32t"},
        {"code": "iiex:screwplate-iron", "count": 1, "until": "CL1"},
        {"code": "iiex:lever", "count": 1, "until": "HEARTH-9"},
        {"code": "iiex:trowel-iron", "count": 1, "until": "IG32t"},
        {"code": "iiex:cast-ladle-standard", "count": 2, "until": "LADLECAST"},
        {"code": "iiex:cast-ladlesupport-standard", "count": 1, "until": "LADLECAST"},
        {"code": "iiex:cast-ladlesupport-launder", "count": 1, "until": "POUR-MACH"},
        {"code": "iiex:bolt", "count": 40, "until": "CC4b"},
        {"code": "iiex:boltblank", "count": BOLTS, "until": "CL1"},
        {"code": "iiex:cast-longflask-dragbar", "count": 4, "until": "LONGFLASK"},
        {"code": "iiex:cast-longflask-dragside", "count": 6, "until": "LONGFLASK"},
        {"code": "iiex:cast-longflask-dragcornerl", "count": 2, "until": "LONGFLASK"},
        {"code": "iiex:cast-longflask-dragcornerr", "count": 2, "until": "LONGFLASK"},
        {"code": "iiex:cast-longflask-dragendnorth", "count": 1, "until": "LONGFLASK"},
        {"code": "iiex:cast-longflask-dragendsouth", "count": 1, "until": "LONGFLASK"},
        {"code": "iiex:cast-longflask-copesideeast", "count": 2, "until": "LONGFLASK"},
        {"code": "iiex:cast-longflask-copewest", "count": 1, "until": "LONGFLASK"},
        {"code": "iiex:cast-longflask-copesidemiddle", "count": 2, "until": "LONGFLASK"},
        {"code": "iiex:cast-longflask-copeendnorth", "count": 1, "until": "LONGFLASK"},
        {"code": "iiex:cast-longflask-copeendsouth", "count": 1, "until": "LONGFLASK"},
        {"code": "iiex:cast-longflask-copebar", "count": 4, "until": "LONGFLASK"},
        {"code": "iiex:cast-longflask-copehinge", "count": 2, "until": "LONGFLASK"},
        {"code": "iiex:cast-longflask-copeanchor", "count": 2, "until": "LONGFLASK"},
    ],
)

pack["ends"] = {"stacks": {"iiex:cast-kiln-cone": 1, "iiex:cast-kiln-head": 1, "iiex:cast-kilneye-frame": 8,
                           "iiex:cast-kilneye-door": 8, "iiex:cast-kiln-ringsegment": 4, "iiex:cast-kiln-floorplate": 8,
                           "iiex:bolt": 4, "iiex:trowel-iron": 1, "iiex:rivet": 12}}

DESCRIPTION = (
    "The calcining kiln's castings, poured from cupola iron: the cone and head through the stationary ladle, the "
    "eye frames, eye doors, ring segments and floor plates by tap rounds. The small-flask plant of "
    "play-power-foundry-small is re-laid on its wheel at (0, 0, 20), each of the cupola's nine shell courses hooped "
    "by a hoop smithed at the bench anvil from an iron ingot (six wide, three thin), its canal laid without the "
    "second coupling's tee, the coupling's feed and the pit's feed; a gather tee stands at (21, 1, 60) in the "
    "second coupling's place; a second tub set at (10, 3, 30) is piped to the main by a tee at (14, 3, 60). 72 bolts are threaded from 72 bolt blanks by a held right click with the screw plate. The stationary ladle of "
    "stationary-ladle is crafted from its two cast standards and a bolt, placed at its pit at (17, 0, 42) and built "
    "by its nine paid stages (plates and nails by the hammer, fired refractory brick by the trowel, the stopper "
    "by the wrench, four bolts among them), and its support, crafted from its cast standard and a bolt, is hung "
    "on its north side and paid a launder casting and two fire clay; four bolts are left over. The ladle's outlet "
    "canal runs on the trench floor from the nozzle west to a tee at (12, -1, 42), south to pit A and west and "
    "south to pit B, two pit flasks sunk three courses by the small flask diagram. The six kiln patterns and the "
    "canal plate pattern are made at the bench. The cupola is charged with 12 coke and 7 boxes of pigs and lit; "
    "its first pool pours two canal plates by shank ladle with the trunk to the casting bed open, and the canal "
    "is chipped. The gather canal is then laid from the gather tee's north face north along x 21 and west along z "
    "39 to the support's pull cell at (17, 1, 39), and the tee's west face is plated, so each tap runs down the "
    "gather canal into the ladle. The first heat gives four ladle taps: the first after a top-up of 12 coke and 3 "
    "boxes with the hours advanced, plugged at 4500 u in the ladle, which is then covered with charcoal; the "
    "second, third and fourth each after pigs alone tipped onto the burning coke with no hours advanced (7, 7 and "
    "4 boxes), so the gather canal stays hot, plugged at 9000, 14000 and 15900 u. Pit A is rammed and pressed "
    "with the cone pattern (10650 u) and pit B with the head pattern (4150 u) before the fourth tap; once the "
    "fourth has drained in, the stopper is lifted with the bath at or above 1300 C, held until both pits are full "
    "and dropped, with no cold-shut batch in either pit and each fill at or above 1300 C, the remainder left in "
    "the ladle. The cone and head are hardened and shaken out hot with tongs. The main's set iron is chipped out "
    "to the gather tee, whose plate is moved from its west face to its north face, and the pit tee at (18, 1, 60) "
    "is plated on its west face. The small pit is laid on the pit tee's north feed for the eye frames, floor "
    "flask B on the south stub of the tee at (19, 1, 60) for the ring segments, and two floor flasks at (27, 0, 63) "
    "and (31, 0, 63) for the eye doors. Ten tap rounds follow in four heats (rounds 1-2, 3-5, 6-8 and 9-10). Each "
    "heat begins with the last one let out: the coke left in the shaft burnt down, the set pool broken out of the "
    "hearth window with a crowbar, its slag and bits left where they fall; then a cold start of 24 coke and 7 boxes of pigs, waited to "
    "4900 u. Each later round of a heat is a top-up of 12 coke and 6 boxes of pigs, waited to 4600 u in rounds 2 "
    "and 4; rounds 5, 7 and 8 charge 12 coke and 4 boxes waited to 2700 u, then 3 boxes waited to 4400 u; round 10's is 3 boxes waited to 4600 u. Rounds 1-4 each pour an eye frame (2765 u) into the small pit and a ring segment kit (815 u) into flask B "
    "down the canal. Rounds 5-8 each pour an eye frame down the canal and two eye doors (295 u each) from one "
    "shank ladle, which fills under the canal tap while the frame does. Before round 9, "
    "seven cells of the spent gather canal, z 52 to 58, are broken out of the way and casting-plant's long flask is laid at (22, 1, 57) with its feed at (22, 1, 59), the pit tee's plate is taken off "
    "and the coupling tee at (22, 1, 60) is plated on its west face; rounds 9 and 10 each press the long flask four "
    "times and pour four floor plates (505 u each) through the feed. Every casting is checked for its units, no "
    "cold-shut batch and a fill at or above 1300 C, hardened, shaken out and put down, the cupola fed 12 coke and "
    "the canal chipped. The stage ends with the cone, the head, eight eye frames, eight eye doors, four ring "
    "segments, eight floor plates, four bolts and the trowel in ends.stacks. The grants are the charging box "
    "until CBR, the rabble and the trowel until IG32t, the ladle's two cast standards and the support's cast "
    "standard until LADLECAST, the support's launder casting until POUR-MACH, the long flask's castings until LONGFLASK, 72 bolt blanks until CL1 and forty bolts for the plant's riveted pipes until CC4b; the stand-ins are the tools gathered and the "
    "clay-fire. The pack takes %d runs of casting-plant-blast (36 pigs a run) and one of "
    "casting-plant." % K
)
out = S.head("play-kiln-foundry", DESCRIPTION, lead={"timeout": 6000, "plot": [36, 24, 68], "ground": 5}, live="playthrough")
out.update({
    "recipes": True,
    "load": [
        "game:rapidwater-*", "game:water-*", "game:waterwheel-*", "game:woodenaxle-*", "game:angledgears-*",
        "game:torch-basic-lit-up", "game:clay-fire", "game:rock-granite", "game:plank-*", "game:charcoal",
        "game:paper-parchment", "game:resin", "game:hammer-iron", "game:wrench-iron", "game:chisel-iron", "game:knife-generic-iron", "game:tongs", "game:crowbar-iron",
        "game:sand-granite", "game:clay-blue", "game:anvil-*", "game:ingot-iron", "game:workitem-iron", "game:coke", "game:metalnailsandstrips-iron",
        "game:rod-iron", "game:refractorybrick-fired-tier1", "game:metalplate-iron", "game:burnedbrick-fire", "game:mortar",
    ],
    "steps": P.steps,
    "seconds": 12,
    "record": {},
    "pack": pack,
})
with open(os.path.join(OUT, "play-kiln-foundry.json"), "w") as f:
    json.dump(out, f, indent=2)
    f.write("\n")
