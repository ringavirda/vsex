"""Writes stationary-ladle.json and stationary-ladle-slab.json, the second going on from the first to pour a slab.

Reads casting-plant-blast.json and casting-plant-foundry.json from the setups dir for the wheel and race it re-lays
and the items it loads.

Usage: python3 -I stationary-ladle.py <setups dir> [<out dir>]; the out dir defaults to the setups dir.
"""
import json, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import steps as S

SET = sys.argv[1]
OUT = sys.argv[2] if len(sys.argv) > 2 else SET
BS = json.load(open(os.path.join(SET, "casting-plant-blast.json")))["steps"]
BS_WHEEL = next(i for i, s in enumerate(BS) if s.get("place", {}).get("id") == "wheel")
RACE = [s for s in BS[:BS_WHEEL] if "fill" in s and s["fill"]["from"][1] > 0]
WATER = [s for s in BS if s.get("fill", {}).get("code", "").startswith("game:rapidwater-")]
FLOW = [s for s in BS if s.get("expect", {}).get("at") == {"of": "wheel"}]
FOUNDRY_LOAD = json.load(open(os.path.join(SET, "casting-plant-foundry.json")))["load"]

P = S.Plan()
P.door = "door-cu"
P.floor = [15, 0, 27]
add = P.add
def place(i, code, at, **kw): add(S.place(i, code, at, **kw))
def anchor(i): add({"fill": {"id": i, "code": "game:rock-granite", "from": [35, 1, 47], "to": [35, 1, 47]}})
def fill(code, a, b): add(S.fill(code, a, b))
def craft(out, times=None, **kw): add(S.craft(out, times, **kw))
def thread(blanks): add(S.thread(blanks))
door_lever, light, chip = P.door_lever, P.light, P.chip

PIGS, TOPPIGS, K = 70, 40, 4
RIVETS = 5
TEE = [22, 1, 40]
POOL = {"at": {"of": "cupola"}, "member": "Pool.LiquidIronUnits"}
TAP = [24, 2, 40]
MINPOUR = 1300
P.pool, P.tap_at, P.tap_stand, P.minpour = POOL, TAP, [24, 1, 43], MINPOUR
P.bit, P.bitbox, P.bit_slots = "iiex:metalbit-castiron", 150, 0
CF = "iiex:molten-canal-"
PLATE = "iiex:canalplate"
SLAB = 5400

# Stations, diagrams and the patterns of the slab
place("table", "iiex:crafting-designtable-n", [0, 1, 0])
add({"complete": {"of": "table"}})
place("bench", "iiex:crafting-workbench-n", [3, 1, 0])
add({"complete": {"of": "bench"}})
for dg in ("pipe-riveted", "furnace-cupola", "molten-ladle", "item-stock"):
    craft("iiex:diagram-" + dg, at={"of": "table"}, with_={"medium": "game:charcoal", "parchment": "game:paper-parchment"})

# The plant re-laid from the standing blocks, with the pit for the ladle, its support, the flask and the canals dug below the floor
OPEN = {(x, z) for x in range(16, 19) for z in range(21, 24)}
OPEN |= {(17, 20)}
OPEN |= {(x, z) for x in range(12, 14) for z in range(25, 30)}
OPEN |= {(x, 22) for x in range(12, 16)} | {(12, 23), (12, 24)}
OPEN |= {(x, 30) for x in range(12, 23)}
for z in range(48):
    x = 0
    while x < 36:
        if (x, z) in OPEN:
            x += 1
            continue
        x1 = x
        while x1 + 1 < 36 and (x1 + 1, z) not in OPEN:
            x1 += 1
        fill("game:rock-granite", [x, 0, z], [x1, 0, z])
        x = x1 + 1
def dig(a, b): add({"dig": {"from": a, "to": b}})
dig([17, -1, 20], [17, -1, 23])
dig([12, -1, 22], [16, -1, 22])
dig([12, -1, 23], [12, -1, 24])
dig([12, -1, 25], [13, -1, 29])
dig([12, -1, 30], [12, -1, 30])
place("anvil-bench", "game:anvil-iron", [6, 1, 0])
for _ in range(RIVETS):
    add({"interact": {"at": {"of": "anvil-bench"}, "with": {"stack": "game:ingot-iron", "temperature": 1100}, "keys": ["sneak"], "returns": True}})
    add({"call": {"at": {"of": "anvil-bench"}, "method": "Smith", "args": ["iiex:rivet"]}})
for hoop in ["iiex:hoop"] * 6 + ["iiex:hoop-thin"] * 3:
    add({"interact": {"at": {"of": "anvil-bench"}, "with": {"stack": "game:ingot-iron", "temperature": 1100}, "keys": ["sneak"], "returns": True}})
    add({"call": {"at": {"of": "anvil-bench"}, "method": "Smith", "args": [hoop]}})
craft("iiex:pipe-riveted-bend-nw", 2, at={"of": "bench"})
craft("iiex:pipe-riveted-tjunction-uns", 1, at={"of": "bench"})
craft("iiex:cupolahat", at={"of": "bench"})
craft("iiex:patternboard", 2)
SLAB_CRAFT = len(P.steps)
craft("iiex:pattern-castslab", at={"of": "bench"})
thread(6)
craft("iiex:molten-ladle-n", at={"of": "bench"})
craft("iiex:molten-ladlesupport-n", at={"of": "bench"})
for code, times in (("start-fire-s", 3), ("straight-fire-ns", 15), ("bend-fire-nw", 2), ("tjunction-fire-esw", 1), ("slope-fire-n", 2)):
    craft(CF + code, times, at={"of": "bench"})

for s in RACE: P.steps.append(s)
place("wheel", "game:waterwheel-3m-south", [10, 2, 36])
add({"set": {"at": {"of": "wheel"}, "tree": {"currentStage": 6}}})
for s in WATER: P.steps.append(s)
add({"wait": {"seconds": 3}})
for s in FLOW: P.steps.append(s)

# The cupola, its tub set and its main
for i, z in enumerate((37, 38, 39)):
    place("axle-cu-%d" % (i + 1), "game:woodenaxle-ns", [10, 2, z])
place("blower-cu", "iiex:furnace-twintubblower-e", [10, 1, 40])
add({"complete": {"of": "blower-cu"}})
for x, z, top in ((10, 34, 1), (9, 33, 3), (9, 32, 4)):
    fill("game:rock-granite", [x, 1, z], [x, top, z])
place("axle-1", "game:woodenaxle-ns", [10, 2, 35])
place("axle-2", "game:woodenaxle-ns", [10, 2, 34])
place("rise", "game:woodenaxle-ud", [10, 3, 33])
place("turn", "game:angledgears-su", [10, 2, 33])
place("axle-4", "game:woodenaxle-ns", [10, 4, 32])
place("rise-turn", "game:angledgears-nd", [10, 4, 33])
place("axle-3", "game:woodenaxle-ns", [10, 4, 31])
place("blower-a", "iiex:furnace-twintubblower-w", [10, 3, 30])
add({"complete": {"of": "blower-a"}})
FAM = ["iiex:pipe-riveted-straight-*", "iiex:pipe-riveted-bend-*", "iiex:pipe-riveted-tjunction-*"]
PL = "iiex:pipe-riveted-"
def mplace(i, code, at):
    arms = "".join(f for f in "nesw" "ud" if f in code.rsplit("-", 1)[1])
    add({"place": {"id": i, "code": PL + code, "arms": arms, "at": at}})
mplace("m-13-2-40", "bend-uw", [13, 2, 40])
mplace("m-13-3-40", "bend-de", [13, 3, 40])
mplace("m-14-3-40", "tjunction-esw", [14, 3, 40])
mplace("m-23-3-40", "tjunction-swn", [23, 3, 40])
mplace("m-23-3-38", "bend-se", [23, 3, 38])
mplace("m-25-3-38", "bend-ws", [25, 3, 38])
mplace("m-23-3-42", "bend-en", [23, 3, 42])
mplace("m-25-3-42", "bend-nw", [25, 3, 42])
def mrun(i, code, a, b, o1, o2):
    add({"run": {"id": i, "code": PL + code, "from": a, "to": b, "family": FAM,
                 "open": [{"at": a, "face": o1}, {"at": b, "face": o2}]}})
mrun("blast-cu", "straight-we", [15, 3, 40], [22, 3, 40], "w", "e")
mplace("m2-4-4-30", "bend-se", [4, 4, 30])
mplace("m2-4-4-43", "bend-en", [4, 4, 43])
mplace("m2-14-4-43", "bend-dw", [14, 4, 43])
mplace("m2-14-3-43", "bend-un", [14, 3, 43])
mrun("blast-a-n", "straight-we", [5, 4, 30], [7, 4, 30], "w", "e")
mrun("blast-a-w", "straight-ns", [4, 4, 31], [4, 4, 42], "n", "s")
mrun("blast-a-s", "straight-we", [5, 4, 43], [13, 4, 43], "w", "e")
mrun("blast-a-e", "straight-ns", [14, 3, 41], [14, 3, 42], "n", "s")
mrun("blast-cu-n1", "straight-ns", [23, 3, 39], [23, 3, 39], "s", "n")
mrun("blast-cu-n2", "straight-we", [24, 3, 38], [24, 3, 38], "w", "e")
mrun("blast-cu-s1", "straight-ns", [23, 3, 41], [23, 3, 41], "n", "s")
mrun("blast-cu-s2", "straight-we", [24, 3, 42], [24, 3, 42], "w", "e")
place("cupola", "iiex:furnace-cupolahearth-n", [25, 1, 40])
for y in (4, 5):
    for r, row in enumerate(("###", "#c#", "###")):
        for c, ch in enumerate(row):
            if ch == "#":
                place("cb-%d-%d-%d" % (c, y, r), "game:refractorybricks-good-tier1", [24 + c, y, 39 + r])
for y in (4, 5):
    add({"use": {"at": [24, y, 39], "with": {"stack": "iiex:hoop"}, "offHand": {"stack": "game:hammer-iron"}, "seconds": 0}})
    add({"expect": {"at": [24, y, 39], "block": "iiex:hoopedbrick-corner-tier1-*"}})
place("door-cu", "iiex:furnace-cupolatop-n", [26, 6, 40])
add({"complete": {"of": "cupola"}})
add({"complete": {"of": "door-cu"}})

# The ladle, built by stages at the spout's pit: nails and plates by the hammer, brick by the trowel, the stopper by the wrench
LADLE = {"of": "ladle"}
# The south standard: the principal cell shows no box before the bottom plate is on.
LADLE_STANDARD = {"of": "ladle", "cell": [0, 0, 1]}
STAGE = "ExRightClickConstructable.CurrentCompletedStage"
def pay(at, mats, tool=None):
    for slot, (code, n) in enumerate(mats, 1):
        add({"select": {"slot": slot}})
        add({"interact": {"at": at, "with": {"stack": code, "count": n}, "keep": True, "returns": True}})
    add({"select": {"slot": 0}})
    if tool:
        add({"interact": {"at": at, "with": {"stack": tool}, "seconds": 30, "returns": True}})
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
add({"stand": {"at": [19, 1, 22]}})
place("ladle", "iiex:molten-ladle-n", [17, 0, 22])
for n, (mats, tool) in enumerate(LSTAGES, 1):
    pay(LADLE_STANDARD, mats, tool)
    add({"expect": {"at": LADLE, "member": STAGE, "equals": n}})
add({"expect": {"at": LADLE, "member": "IsConstructed", "equals": True}})
add({"expect": {"at": LADLE, "member": "LeverSide.Code", "equals": "east"}})

# The support, hung on the ladle's north side by its kit, then its launder and lining paid
add({"select": {"slot": 1}})
add({"interact": {"at": [17, 1, 21], "face": "n", "with": {"stack": "iiex:molten-ladlesupport-n"}, "aim": "ray"}})
SUPPORT = [17, 1, 20]
add({"expect": {"at": SUPPORT, "block": "iiex:molten-ladlesupport-s"}})
pay(SUPPORT, [("iiex:cast-ladlesupport-launder", 1)])
add({"expect": {"at": SUPPORT, "member": STAGE, "equals": 1}})
pay(SUPPORT, [("game:clay-fire", 2)])
add({"expect": {"at": SUPPORT, "member": STAGE, "equals": 2}})

# The outlet canal on the pit floor, flat from the nozzle to the flask's far runner box
place("outlet", CF + "start-fire-w", [17, -1, 22])
place("outlet-bend", CF + "bend-fire-se", [12, -1, 22])
add({"run": {"id": "outlet-w", "code": CF + "straight-fire-we", "from": [13, -1, 22], "to": [16, -1, 22],
             "family": [CF + "straight-fire-*", CF + "bend-fire-*"],
             "open": [{"at": [13, -1, 22], "face": "w"}, {"at": [16, -1, 22], "face": "e"}]}})
add({"run": {"id": "outlet-s", "code": CF + "straight-fire-ns", "from": [12, -1, 23], "to": [12, -1, 24],
             "family": [CF + "straight-fire-*", CF + "bend-fire-*"],
             "open": [{"at": [12, -1, 23], "face": "n"}, {"at": [12, -1, 24], "face": "s"}]}})

# The gather canal at y 1 from the cupola's spout to the support's pull cell
GFAM = [CF + "straight-fire-*", CF + "bend-fire-*", CF + "tjunction-fire-*"]
place("spout", CF + "start-fire-w", [23, 1, 40])
place("tee", CF + "tjunction-fire-wne", [22, 1, 40])
add({"run": {"id": "g-east", "code": CF + "straight-fire-we", "from": [21, 1, 40], "to": [21, 1, 40], "family": GFAM,
             "open": [{"at": [21, 1, 40], "face": "w"}, {"at": [21, 1, 40], "face": "e"}]}})
place("g-bend-a", CF + "bend-fire-en", [20, 1, 40])
add({"run": {"id": "g-north", "code": CF + "straight-fire-ns", "from": [20, 1, 20], "to": [20, 1, 39], "family": GFAM,
             "open": [{"at": [20, 1, 20], "face": "n"}, {"at": [20, 1, 39], "face": "s"}]}})
place("g-bend-b", CF + "bend-fire-ws", [20, 1, 19])
add({"run": {"id": "g-west", "code": CF + "straight-fire-we", "from": [18, 1, 19], "to": [19, 1, 19], "family": GFAM,
             "open": [{"at": [18, 1, 19], "face": "w"}, {"at": [19, 1, 19], "face": "e"}]}})
place("g-pull", CF + "bend-fire-se", [17, 1, 19])

# The slope runs from the tee's north face, two levels down to the first runner box
place("start-2", CF + "start-fire-w", [22, 0, 30])
# the runner takes ten cells from this one northward, so the stand is off its line
add({"stand": {"at": [24, 1, 38]}})
place("sa", CF + "slope-fire-s", [22, 1, 39])
place("start-3", CF + "start-fire-n", [12, -1, 30])
place("sb", CF + "slope-fire-e", [21, 0, 30])

# The flask with its drag in the sunk course level with the canals, built through its drag with no cope
place("long", "iiex:casting-longflask-fire-n", [12, 0, 29])
add({"complete": {"of": "long", "to": 5}})
add({"expect": {"at": {"of": "long"}, "member": STAGE, "equals": 5}})
add({"stand": {"at": [15, 1, 27]}})
add({"expect": {"at": {"of": "long"}, "member": "Sand", "equals": "Empty"}})

# The cupola charged and lit, 70 pigs
add({"select": {"slot": P.sl["tool"]}})
door_lever(True)
P.charge([("game:coke", 12)] + [("iiex:pig", 10)] * (PIGS // 10))
door_lever(False)
light()
add({"select": {"slot": P.sl["rest"]}})
add({"wait": {"until": dict(POOL, min=4900), "max": 600}})
add({"expect": dict(POOL, min=4900, max=5100)})

def tap_open():
    add({"stand": {"at": P.tap_stand}})
    add({"interact": {"at": TAP, "face": "w", "control": "irontap", "returns": True, "with": {"stack": "iiex:tool-rabble"}}})
def tap_plug():
    add({"interact": {"at": TAP, "face": "w", "control": "irontap", "with": {"stack": "game:clay-fire", "count": 4}, "returns": True}})
    add({"expect": {"at": {"of": "cupola"}, "member": "IronHole.IsPlugged", "equals": True}})
def plate(face, drive, held=False):
    add({"stand": {"at": [22, 1, 41]}})
    if drive:
        if held:
            add({"select": {"code": PLATE}})
        add(S.plate_fit(TEE, face, None if held else PLATE))
    else:
        add({"interact": {"at": TEE, "control": "plate-" + face, "with": {"stack": "game:tongs"}, "returns": True}})
    add({"expect": {"at": TEE, "member": "HasPlate", "equals": drive}})

# The first taps: the tee's north face plated so the iron goes down the gather canal, the support drawing it into the ladle
add({"select": {"slot": P.sl["tool"]}})
plate("n", True)
tap_open()
add({"wait": {"until": {"at": LADLE, "member": "Units", "min": 1500}, "max": 180}})
tap_plug()
add({"wait": {"seconds": 45}})
add({"expect": {"at": LADLE, "member": "Units", "min": 4000, "max": 4600}})
add({"select": {"slot": 1}})
add({"interact": {"at": {"of": "ladle", "cell": [-1, 1, 0]}, "with": {"stack": "game:charcoal", "count": 2}, "returns": True}})
add({"expect": {"at": LADLE, "member": "Cover", "equals": "charcoal"}})
add({"select": {"slot": P.sl["rest"]}})
ALPHA_END = len(P.steps)

# The melt topped up, the canal's skins chipped from the spout, the tee and the gather canal's first cell, the plate moved to the west face
P.top(TOPPIGS // 10, 3000, 3600)
P.soak({"at": TEE, "member": "IsHardened", "equals": True})
P.chip_cells, P.chip_stands = [[23, 1, 40], TEE, [21, 1, 40]], [[22, 1, 41]]
chip()
add({"select": {"slot": P.sl["tool"]}})
plate("n", False)
plate("w", True, held=True)
add({"select": {"slot": P.sl["rest"]}})

# The flask rammed and pressed once; the tap opened, and the stopper lifted once the slopes are fed
add({"stand": {"at": [15, 1, 27]}})
craft("iiex:greensand", with_={"S": "game:sand-granite", "C": "game:clay-blue"})
add({"interact": {"at": {"of": "long", "cell": [0, -1, 0]}, "control": "sand", "with": {"stack": "iiex:greensand"}, "returns": True}})
add({"expect": {"at": {"of": "long"}, "member": "Sand", "equals": "Full"}})
add({"interact": {"at": {"of": "long", "cell": [0, -1, 0]}, "control": "sand", "with": {"stack": "iiex:pattern-castslab"}, "returns": True}})
add({"expect": {"at": {"of": "long"}, "member": "Pressed", "equals": 1}})
add({"expect": {"at": {"of": "long"}, "member": "HasImpression", "equals": True}})
anchor("flask-pressed")
FLASK = {"at": {"of": "long"}, "member": "BEBehaviorMoltenCell.CellAmount"}
tap_open()
add({"wait": {"seconds": 14}})
add({"stand": {"at": [19, 1, 22]}})
add({"interact": {"at": [18, 0, 22], "control": "stopper", "returns": True}})
add({"expect": {"at": LADLE, "member": "StopperOpen", "equals": True}})
add({"wait": {"until": dict(FLASK, min=2500), "max": 120}})
add({"stand": {"at": P.tap_stand}})
tap_plug()
add({"wait": {"until": dict(FLASK, min=SLAB), "max": 120}})
add({"stand": {"at": [19, 1, 22]}})
add({"interact": {"at": [18, 0, 22], "control": "stopper", "returns": True}})
add({"expect": {"at": LADLE, "member": "StopperOpen", "equals": False}})
add({"expect": {"at": LADLE, "member": "Units", "min": 1500, "max": 2200}})
add({"expect": dict(FLASK, equals=SLAB)})
add({"expect": {"at": {"of": "long"}, "member": "BEBehaviorMoltenCell.CellTemperature", "min": MINPOUR}})

# The slab set and shaken out
P.soak({"at": {"of": "long"}, "member": "BEBehaviorMoltenCell.IsHardened", "equals": True})
add({"stand": {"at": [15, 1, 27]}})
add({"select": {"slot": 0}})
add(S.shake_long("long"))
add({"expect": {"code": "iiex:caststock-slab", "count": 1}})
add({"expect": dict(FLASK, equals=0)})

VARIANTS = {
    "stopper-shut": {
        "after": {"flask-pressed": [
            {"expect": {"at": LADLE, "member": "StopperOpen", "equals": False}},
            {"wait": {"seconds": 20}},
            {"expect": dict(FLASK, equals=0)},
            {"expect": {"at": LADLE, "member": "Units", "min": 4000, "max": 4600}},
        ]},
    },
}

pack = S.pack(
    "all",
    {
        "game:charcoal": 8, "game:paper-parchment": 6, "game:plank-*": 40, "game:resin": 10,
        "game:hammer-iron": 1, "game:chisel-iron": 1, "game:knife-generic-iron": 1, "game:tongs": 1, "game:torch-basic-lit-up": 1,
        "game:wrench-iron": 1,
        "game:metalplate-iron": 33, "game:metalnailsandstrips-iron": 10, "game:rod-iron": 20, "game:ingot-iron": 14, "game:refractorybricks-good-tier1": 1, "game:anvil-iron": 1,
        "game:refractorybrick-fired-tier1": 10, "game:burnedbrick-fire": 142, "game:mortar": 38,
        "game:sand-granite": 100, "game:clay-blue": 30, "game:clay-fire": 254, "game:coke": 112,
    },
    after={"iiex/setups/casting-plant": 1, "iiex/setups/casting-plant-blast": K},
    grants=[
        {"code": "iiex:chargingbox", "count": 1, "until": "CBR"},
        {"code": "iiex:tool-rabble", "count": 1, "until": "IG32t"},
        {"code": "iiex:screwplate-iron", "count": 1, "until": "CL1"},
        {"code": "iiex:lever", "count": 1, "until": "HEARTH-9"},
        {"code": "iiex:canalplate", "count": 1, "until": "CANALPLATE"},
        {"code": "iiex:boltblank", "count": 6, "until": "CL1"},
        {"code": "iiex:bolt", "count": 102, "until": "CC4b"},
        {"code": "iiex:trowel-iron", "count": 1, "until": "IG32t"},
        {"code": "iiex:cast-ladle-standard", "count": 2, "until": "LADLECAST"},
        {"code": "iiex:cast-ladlesupport-standard", "count": 1, "until": "LADLECAST"},
        {"code": "iiex:cast-ladlesupport-launder", "count": 1, "until": "POUR-MACH"},
    ],
)

DESC = "The stationary ladle of the casting plant: the plant of casting-plant re-laid from its standing blocks, the cupola's nine brick courses each hooped by a hoop smithed at the bench anvil (six wide, three thin), the riveted main laid piece by piece by hand assembly with the wrench, each joint fixed with two bolts, with a pit dug below the floor, the ladle crafted and built by stages with its support hung on its north side by the kit, the cupola's tap carried by the gather canal to the support's pull cell so a melt's first taps are drawn into the ladle"
GRANTS = " Grants: the charging box until it is built, the rabble until it is forged, the ladle's two cast standards and the support's cast standard until the ladle is cast in a flask, the support's cast launder until the machine castings have patterns, the bolt blanks and the 40 bolts of the riveted main's joints (beyond the 6 threaded) until the fastener machines are built."


def emit(name, description, steps, variants):
    """Writes <name>.json; its pack's ends come from the recording of the same name, where there is one."""
    rec_file = os.path.join(SET, "..", "..", "Recordings", "1.22", name + ".json")
    own = dict(pack)
    if os.path.exists(rec_file):
        rec = json.load(open(rec_file))["pack"]
        poured = {"metal:castiron": 900, "iiex:rivet": 12} if name.endswith("-slab") else {}
        own["ends"] = {"stacks": dict({c: n for c, n in rec["end"].items() if c != "iiex:cupolahat"}, **poured), "standing": S.cells([c for c, n in rec["standing"].items() for _ in range(n)], rec["standingAt"], SET, name)}
    out = S.head(name, description, lead={"timeout": 3600, "plot": [36, 24, 48], "ground": 3})
    out.update({
        "recipes": True,
        "load": FOUNDRY_LOAD + ["game:wrench-iron"],
        "steps": steps,
        "seconds": 12,
        "record": {},
    })
    if variants:
        out["variants"] = variants
    out["pack"] = own
    json.dump(out, open(os.path.join(OUT, name + ".json"), "w"), indent=2)


emit("stationary-ladle", DESC + ", and the ladle covered with charcoal." + GRANTS,
     [step for i, step in enumerate(P.steps[:ALPHA_END]) if i != SLAB_CRAFT], None)
emit("stationary-ladle-slab", DESC + ", the ladle covered with charcoal, casting-plant's long flask re-laid on the pit floor and completed through its drag, rammed and pressed once with the slab pattern, then the last tap sent down two levels of slope canal to the flask's first tap while the stopper is lifted over the flat canal to its far tap, and the slab shaken out whole." + GRANTS, P.steps, VARIANTS)
