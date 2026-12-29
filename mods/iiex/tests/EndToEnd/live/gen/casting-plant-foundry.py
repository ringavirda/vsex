"""Writes casting-plant-foundry.json.

The plant's layout is plant.py's. Reads casting-plant-blast.json and plant-air.json from the setups dir, and the
recording Setups/Recordings/1.22/casting-plant-foundry.json beside tests/live: the pack's ends come from that
recording's end stacks, with PACK_ENDS laid over them, and BUMP is added to the gathered stacks.

Usage: python3 -I casting-plant-foundry.py <setups dir> [<out dir>]; the out dir defaults to the setups dir.
"""
import functools, json, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import steps as S
import plant as PLANT

SET = sys.argv[1]
OUT = sys.argv[2] if len(sys.argv) > 2 else SET
blast = json.load(open(os.path.join(SET, "casting-plant-blast.json")))
BS = blast["steps"]
WHEEL = next(i for i, s in enumerate(BS) if s.get("place", {}).get("id") == "wheel")
# the race's stone above the ground, its water, and the two expects of the water the wheel takes
RACE = [s for s in BS[:WHEEL] if "fill" in s and s["fill"]["from"][1] > 0]
WATER = [s for s in BS if s.get("fill", {}).get("code", "").startswith("game:rapidwater-")]
FLOW = [s for s in BS if s.get("expect", {}).get("at") == {"of": "wheel"}]

P = S.Plan()
PLT = PLANT.Plant(P, placed=True)
DROP, ILT, TEE, LFEED, LONG_END = (PLT.cell(n) for n in ("drop", "ladle", "tee-long", "long-feed", "long-end"))
LADLE_STAND, TAP_STAND, LONG_STAND, FEED_STAND = (PLT.cell(n) for n in ("ladle-stand", "tap-stand", "long-stand", "feed-stand"))
LONG_CUT_STAND, TRUNK_CUT_STAND, TEE_A, TRUNK_END, IRON_START = (PLT.cell(n) for n in ("long-cut-stand", "trunk-cut-stand", "tee-a", "trunk-end", "iron-start"))
P.door, P.drop = "door-cu", DROP
P.floor = [23, 0, 43]
P.tap_at, P.tap_stand = PLT.cell("iron-tap"), TAP_STAND
add = P.add
def place(i, code, at, **kw): add(S.place(i, code, at, **kw))
def fill(code, a, b): add(S.fill(code, a, b))
def craft(out, times=None, **kw): add(S.craft(out, times, **kw))
def thread(blanks):
    for step in S.threads(blanks):
        add(step)
P.soak = functools.partial(P.soak, half=2, rounds=12)
_torch = P.light
def _light():
    add({"expect": {"at": {"of": "cupola"}, "member": "BlastPassing", "equals": True}})
    _torch()
P.light = _light
door_lever, charge, light, soak, chip, tap, top, start = P.door_lever, P.charge, P.light, P.soak, P.chip, P.tap, P.top, P.start
BOLTS, RIVETS = 121, 10
SL = P.sl

BUMP = {
    "game:metalplate-iron": 20, "game:refractorybrick-fired-tier1": 130, "game:refractorybricks-good-tier1": 15,
    "game:fat-rendered": 3, "game:leather-normal-plain": 4, "game:resin": 40, "game:rod-iron": 8, "game:plank-*": 99,
    "game:ingot-brass": 1, "game:stone-*": 2, "game:charcoal": 14, "game:paper-parchment": 6, "game:ingot-iron": 22, "game:candle": 3,
    "game:mortar": 53, "game:burnedbrick-fire": 300, "game:clay-fire": 307, "game:plank-aged": 58,
    "game:sand-granite": 297, "game:firepit-extinct": 1, "game:clay-blue": 41, "game:coke": 1244, "game:metalnailsandstrips-iron": 3,
}

PACK_ENDS = {
    "metal:slag": 0,
    "game:clay-blue": 11, "game:clay-fire": 7, "iiex:pig": 0, "game:coke": 8, "iiex:metalbit-castiron": 215, "metal:castiron": 314,
    "iiex:cast-longflask-copewest": 1, "iiex:cast-longflask-copesidewest": 0, "iiex:cast-longflask-copesidestaple": 0,
    "iiex:pattern-castlongflaskcopewest": 1, "iiex:pattern-castlongflaskcopesidewest": 0, "iiex:pattern-castlongflaskcopesidestaple": 0,
    "iiex:castplate-casing": 2, "iiex:furnace-tuyere-tier1-s": 0,
    "iiex:cast-longflask-dragbar": 0, "iiex:cast-longflask-dragcornerl": 0, "iiex:cast-longflask-dragcornerr": 0,
    "iiex:cast-longflask-dragendnorth": 0, "iiex:cast-longflask-dragendsouth": 0, "iiex:cast-longflask-dragside": 0,
    "game:sand-granite": 0, "game:plank-*": 65, "iiex:greensand": 185, "iiex:metalbit-pigiron": 0, "iiex:rivet": 3, "iiex:screwplate-iron": 0,
}


# Stations and crafted parts
thread(BOLTS)
PLT.lay("table")
add({"complete": {"of": "table"}})
PLT.lay("bench")
craft("iiex:legvice")
add({"complete": {"of": "bench"}})
for dg in ("pipe-riveted", "furnace-blast", "furnace-twintubblower", "furnace-cupola", "molten-canal", "molten-sandbed", "molten-smallflask", "shankladle", "item-plate"):
    craft("iiex:diagram-" + dg, at={"of": "table"}, with_={"medium": "game:charcoal", "parchment": "game:paper-parchment"})
PLT.lay("anvil-bench")
for _ in range(RIVETS):
    add({"interact": {"at": {"of": "anvil-bench"}, "with": {"stack": "game:ingot-iron", "temperature": 1100}, "keys": ["sneak"], "returns": True}})
    add({"call": {"at": {"of": "anvil-bench"}, "method": "Smith", "args": ["iiex:rivet"]}})
for out in ["iiex:hoop"] * 7 + ["iiex:hoop-thin"] * 2 + ["iiex:pullhook", "iiex:lever"]:
    add({"interact": {"at": {"of": "anvil-bench"}, "with": {"stack": "game:ingot-iron", "temperature": 1100}, "keys": ["sneak"], "returns": True}})
    add({"call": {"at": {"of": "anvil-bench"}, "method": "Smith", "args": [out]}})
craft("iiex:pipe-riveted-straight-ns", 3, at={"of": "bench"})
craft("iiex:pipe-riveted-bend-nw", 2, at={"of": "bench"})
craft("iiex:pipe-riveted-tjunction-uns", 1, at={"of": "bench"})
craft("iiex:riveted-tuyere", 2, at={"of": "bench"})
craft("iiex:furnace-twintubblower-n", 1, at={"of": "bench"})
craft("iiex:furnace-cupolahearth-n", at={"of": "bench"})
craft("iiex:furnace-cupolatop-n", at={"of": "bench"})
craft("iiex:cupolahat", at={"of": "bench"})
craft("game:woodenaxle-ud", 3, with_={"S": "game:log-placed-aged-ud"})
craft("iiex:molten-canal-start-fire-s", 2, at={"of": "bench"})
craft("iiex:molten-canal-straight-fire-ns", 20, at={"of": "bench"})
craft("iiex:molten-canal-bend-fire-nw", 1, at={"of": "bench"})
craft("iiex:molten-canal-tjunction-fire-esw", 2, at={"of": "bench"})
craft("iiex:molten-canal-tap-fire-s", 1, at={"of": "bench"})
craft("iiex:molten-shankladle-riveted-wet-n", at={"of": "bench"})
craft("iiex:patternboard", 20)
DRAG = ("side", "cornerl", "cornerr", "endnorth", "endsouth", "bar")
COPE = ("sideeast", "west", "sidemiddle", "endnorth", "endsouth", "bar", "hinge", "anchor")
for kind, kinds in (("drag", DRAG), ("cope", COPE)):
    craft("iiex:diagram-item-longflask" + kind, at={"of": "table"}, with_={"medium": "game:charcoal", "parchment": "game:paper-parchment"})
    for k in kinds:
        craft("iiex:pattern-castlongflask%s%s" % (kind, k), at={"of": "bench"})
craft("iiex:pattern-castcasingplates", at={"of": "bench"})

# the plant re-laid
PLT.lay("ground")
PLT.raw(RACE)
PLT.lay("wheel")
PLT.raw(WATER)
add({"wait": {"seconds": 3}})
PLT.raw(FLOW)
PLT.lay("axle-line")

# the helve on the axle line
PLT.lay("helve-bed")
add({"craft": {"output": "game:woodenaxle-ud", "with": {"S": "game:log-placed-aged-ud"}}})
craft("game:woodentoggle-ns")
craft("game:helvehammerbase-north")
craft("game:helvehammer-iron")
PLT.lay("helve")
add({"interact": {"at": {"of": "base"}, "with": {"stack": "game:helvehammer-iron"}, "returns": True}})
add({"wait": {"seconds": 3}})
add({"expect": {"at": {"of": "toggle"}, "network": "mechanical", "member": "Speed", "min": 0.01}})
for _ in range(2):
    add({"interact": {"at": {"of": "anvil"}, "with": {"stack": "iiex:pig", "temperature": 1100}, "keys": ["sneak"], "returns": True}})
    add({"repeat": {"times": 20, "steps": [{"call": {"at": {"of": "anvil"}, "method": "OnHelveHammerHit"}}]}})


# the cupola, its tub set and its main
PLT.lay("cupola-drive")
PLT.lay("main-twin", "second-set", "cupola")

# the iron canal: start, three tees, the long flask's and the floor flask's feeds, the ladle's tap on the middle tee, a bend and trunk to the casting bed
PLT.lay("iron-start")
# the floor flask: a 2 by 2 pit one deep in a granite ring, the diagram aimed at it
PLT.lay("floor-flask")
# the long flask in its dug 2 by 5 pit, its launder cell at the feed's end
PLT.lay("long-flask")
PLT.lay("iron-canal")
# three south stubs from the iron canal, a floor flask in a granite pit at the end of each
PLT.lay("stubs")
P.flasks = PLT.flasks
# the slag canal and its bed
PLT.lay("slag")

# the ladle dried in a firepit
place("fire", "game:firepit-extinct", [8, 1, 3])
add({"window": {"at": {"of": "fire"}, "open": True}})
add({"window": {"at": {"of": "fire"}, "put": {"slot": 0, "stack": "game:charcoal", "count": 8}}})
add({"expect": {"at": {"of": "fire"}, "member": "fuelSlot.Empty", "equals": False}})
add({"window": {"at": {"of": "fire"}, "put": {"slot": 1, "stack": "iiex:molten-shankladle-riveted-wet-n", "count": 1}}})
add({"expect": {"at": {"of": "fire"}, "member": "inputSlot.Empty", "equals": False}})
add({"window": {"at": {"of": "fire"}, "close": True}})
add({"ignite": {"at": {"of": "fire"}}})
add({"wait": 90})
add({"expect": {"at": {"of": "fire"}, "member": "outputSlot.Itemstack.Collectible.Code", "equals": "iiex:molten-shankladle-riveted-dried-n"}})
add({"window": {"at": {"of": "fire"}, "open": True}})
add({"window": {"at": {"of": "fire"}, "take": {"slot": 2}}})
add({"window": {"at": {"of": "fire"}, "close": True}})
add({"expect": {"code": "iiex:molten-shankladle-riveted-dried-n"}})

# the heats
def melt(lo, hi):
    add({"wait": {"until": {"at": {"of": "cupola"}, "member": "Pool.LiquidIronUnits", "min": lo}, "max": 600}})
    add({"expect": {"at": {"of": "cupola"}, "member": "Pool.LiquidIronUnits", "min": lo, "max": hi}})

add({"select": {"slot": 5}})
door_lever(True)
charge([("game:coke", 12)] * 2 + [("iiex:pig", 10)] * 7)
door_lever(False)
light()
melt(4900, 5100)


# the canal plates, cast in the small flask from a held pour
LADLE = "iiex:molten-shankladle-riveted-dried-n"
TAP = PLT.cell("iron-tap")
SMALL = {"of": "small"}
SMALL2 = {"of": "small-2"}
craft("iiex:casting-smallflask-n", at={"of": "bench"})
craft("iiex:casting-smallflask-n", at={"of": "bench"})
craft("iiex:pattern-castcanalplate", at={"of": "bench"})
place("small", "iiex:casting-smallflask-n", [13, 1, 33])
place("small-2", "iiex:casting-smallflask-n", [14, 1, 33])
add({"stand": {"at": [13, 1, 31]}})
for flask in (SMALL, SMALL2):
    craft("iiex:greensand", with_={"S": "game:sand-granite", "C": "game:clay-blue"})
    add({"interact": {"at": flask, "with": {"stack": "iiex:greensand"}, "returns": True}})
    add({"expect": {"at": flask, "member": "Sand", "equals": "Full"}})
    for _ in range(2):
        add({"interact": {"at": flask, "with": {"stack": "iiex:pattern-castcanalplate"}, "returns": True}})
    add({"expect": {"at": flask, "member": "HasImpression", "equals": True}})
add({"stand": {"at": LADLE_STAND}})
add({"select": {"slot": 0}})
add({"interact": {"at": ILT, "returns": True}})
add({"expect": {"at": ILT, "member": "IsLadle", "equals": True}})
add({"interact": {"at": TAP, "face": "w", "control": "irontap", "returns": True, "with": {"stack": "iiex:tool-rabble"}}})
add({"wait": {"until": {"at": ILT, "member": "LadleCurrentUnits", "min": 240}, "max": 60}})
add({"interact": {"at": TAP, "face": "w", "control": "irontap", "with": {"stack": "game:clay-fire", "count": 4}, "returns": True}})
add({"expect": {"at": {"of": "cupola"}, "member": "IronHole.IsPlugged", "equals": True}})
add({"expect": {"at": ILT, "member": "LadleCurrentUnits", "min": 240, "max": 260}})
add({"interact": {"at": ILT, "keys": ["sneak"], "keep": True, "returns": True}})
add({"expect": {"at": ILT, "member": "IsLadle", "equals": False}})
add({"stand": {"at": [13, 1, 31]}})
add({"select": {"slot": 0}})
for flask in (SMALL, SMALL2):
    add({"use": {"at": flask, "hit": [10.0, 13.5, 11.0], "face": "u", "seconds": 12, "keep": True}})
    add({"expect": {"at": flask, "member": "BEBehaviorMoltenCell.CellAmount", "equals": 120}})
soak({"at": SMALL, "member": "BEBehaviorMoltenCell.IsHardened", "equals": True})
add({"expect": {"at": SMALL, "member": "BEBehaviorMoltenCell.IsHardened", "equals": True}})
add({"expect": {"at": SMALL2, "member": "BEBehaviorMoltenCell.IsHardened", "equals": True}})
add({"stand": {"at": LADLE_STAND}})
add({"interact": {"at": ILT, "returns": True}})
add({"expect": {"at": ILT, "member": "LadleCurrentUnits", "min": 0, "max": 20}})
add({"stand": {"at": [13, 1, 31]}})
add({"interact": {"at": SMALL, "keep": True, "returns": True}})
add({"select": {"slot": 1}})
add({"interact": {"at": SMALL2, "keep": True, "returns": True}})
add({"select": {"slot": 0}})
add({"expect": {"code": "iiex:canalplate", "count": 2}})

# every cell the iron canal's run to the flasks holds after a pour, with the stand each is chiselled from
CHIP, CHIPSTAND = PLT.chip(), PLT.chip_stands()
P.chip_cells, P.chip_stands = CHIP, CHIPSTAND
soak({"at": CHIP[0], "member": "IsHardened", "equals": True})
chip(stow=[1])
# the trunk to the casting bed is cut at the first tee, the long flask's branch at its tee
add({"stand": {"at": TRUNK_CUT_STAND}})
add(S.plate_fit(TEE_A, "n"))
add({"expect": {"at": TEE_A, "member": "HasPlate", "equals": True}})
add({"stand": {"at": LONG_CUT_STAND}})
add(S.plate_fit(TEE, "n"))
add({"expect": {"at": TEE, "member": "HasPlate", "equals": True}})
SL["tool"], SL["rest"] = 9, 8
add({"select": {"slot": SL["rest"]}})

FSTAND = PLT.fstand
POOL = {"at": {"of": "cupola"}, "member": "Pool.LiquidIronUnits"}
P.fstand, P.pool, P.tap_at, P.tap_stand = FSTAND, POOL, TAP, TAP_STAND
HOME, HELD = P.home, P.held
P.bit_slots = BITSLOTS = 3

SIDE = ("castlongflaskdragside", 358, "iiex:cast-longflask-dragside")
CORNERL = ("castlongflaskdragcornerl", 409, "iiex:cast-longflask-dragcornerl")
CORNERR = ("castlongflaskdragcornerr", 409, "iiex:cast-longflask-dragcornerr")

MINPOUR = 1300
# heat C: boxes of pigs, boxes of bits, window
HC = (5, 0, 3500, 3700)
BIT, BITBOX = "iiex:metalbit-castiron", 150

P.minpour, P.bit, P.bitbox = MINPOUR, BIT, BITBOX

BAR = ("castlongflaskdragbar", 252, "iiex:cast-longflask-dragbar", 4)
top(2, 4332, 4532)
tap([SIDE] * 4, (1392, 1592))
top(1, 3551, 3751, 2)
tap([SIDE, SIDE, CORNERL, CORNERL], (507, 707))
top(2, 2667, 2867, 1)
tap([CORNERR, CORNERR, BAR], (89, 289))
add({"select": {"slot": 3}})
add({"interact": {"at": P.drop}})
add({"select": {"slot": SL["rest"]}})
# heat B: the cupola out and made ready again, then its charge, light, three taps and the ladle's pour

CUPOLA = {"at": {"of": "cupola"}}
add({"select": {"slot": SL["rest"]}})
add({"repeat": {"until": dict(CUPOLA, member="State", equals="Idle"), "max": 30, "steps": [{"advance": {"hours": 1}}]}})
add({"expect": dict(CUPOLA, member="BlownIn", equals=False)})
add({"expect": dict(CUPOLA, member="ShaftChargeUnits", min=0, max=0)})
ENDN = ("castlongflaskdragendnorth", 367, "iiex:cast-longflask-dragendnorth")
ENDS = ("castlongflaskdragendsouth", 367, "iiex:cast-longflask-dragendsouth")
CENDN = ("castlongflaskcopeendnorth", 490, "iiex:cast-longflask-copeendnorth")
CENDS = ("castlongflaskcopeendsouth", 340, "iiex:cast-longflask-copeendsouth")
CHINGE = ("castlongflaskcopehinge", 24, "iiex:cast-longflask-copehinge", 2)
CANCHOR = ("castlongflaskcopeanchor", 8, "iiex:cast-longflask-copeanchor", 2)
CBAR = ("castlongflaskcopebar", 492, "iiex:cast-longflask-copebar", 4)
CSM = ("castlongflaskcopesidemiddle", 640, "iiex:cast-longflask-copesidemiddle", 2)
start(4, 2, 4220, 4420)
# the iron left from heat A ran out as the tap was opened to light, and set in the canal
for c in CHIP:
    soak({"at": c, "member": "IsHardened", "equals": True})
chip()
tap([ENDN, ENDS, CHINGE, CANCHOR], (1922, 2122))
top(0, 4082, 4282, 3)
tap([CENDN, CENDS, CBAR, CSM], (638, 838))

# the casing plates: the canal fills, the floor flask is rammed, pressed twice and poured at the tap
top(1, 2798, 2998, 2)
chip([ILT], stow=[0, 1])
tap([("castcasingplates", 640, "iiex:castplate-casing", 2)], (250, 450))

# the long flask's drag raised from the castings the heats poured: the bars, a side each way, the two ends
LONG = {"of": "long"}
def stage(parts, done):
    for slot, (code, n) in enumerate(parts):
        add({"select": {"slot": slot}})
        add({"interact": {"at": LONG, "with": {"stack": code, "count": n}, "returns": True, "keep": True}})
    add({"expect": {"at": LONG, "member": "ExRightClickConstructable.CurrentCompletedStage", "equals": done}})
CAST = "iiex:cast-longflask-drag"
add({"stand": {"at": LONG_STAND}})
add({"select": {"slot": 0}})
add({"interact": {"at": DROP}})
stage([(CAST + "bar", 4)], 1)
for done in (2, 3):
    stage([(CAST + "side", 3), (CAST + "cornerl", 1), (CAST + "cornerr", 1), ("iiex:bolt", 1)], done)
stage([(CAST + "endnorth", 1), ("iiex:bolt", 1)], 4)
stage([(CAST + "endsouth", 1), ("iiex:bolt", 1)], 5)

# heat C: the cupola out again, the long branch opened and the trunk cut at its tee, then one pour a pair in the long flask's drag
add({"select": {"slot": SL["rest"]}})
add({"repeat": {"until": dict(CUPOLA, member="State", equals="Idle"), "max": 30, "steps": [{"advance": {"hours": 1}}]}})
add({"expect": dict(CUPOLA, member="BlownIn", equals=False)})
add({"expect": dict(CUPOLA, member="ShaftChargeUnits", min=0, max=0)})
PLATE = "iiex:canalplate"
add({"stand": {"at": FEED_STAND}})
add({"select": {"slot": SL["tool"]}})
for c in (LFEED, LONG_END, TRUNK_END):
    add({"expect": {"at": c, "member": "Solidified", "equals": True}})
    add({"interact": {"at": c, "with": {"stack": "game:chisel-iron"}, "offHand": {"stack": "game:hammer-iron"}, "returns": True}})
    add({"expect": {"at": c, "member": "Solidified", "equals": False}})
for at, face in ((TEE, "n"), (TEE_A, "n")):
    add({"interact": {"at": at, "control": "plate-" + face, "with": {"stack": "game:tongs"}, "returns": True}})
    add({"expect": {"at": at, "member": "HasPlate", "equals": False}})
add({"expect": {"code": PLATE, "count": 2}})
add({"select": {"code": PLATE}})
add(S.plate_fit(TEE, "w"))
add({"expect": {"at": TEE, "member": "HasPlate", "equals": True}})
for n in range(BITSLOTS):
    add({"select": {"slot": n}})
    add({"interact": {"at": DROP}})
add({"expect": {"slot": 3, "code": None}})
add({"select": {"slot": SL["rest"]}})

LCHIP = [IRON_START, TEE, LFEED, LONG_END]
def clear_long():
    """Chisels the set iron out of the long flask's branch, the bits left in the hotbar."""
    add({"select": {"slot": SL["tool"]}})
    add({"stand": {"at": FEED_STAND}})
    for c in LCHIP:
        add({"expect": {"at": c, "member": "Solidified", "equals": True}})
        add({"interact": {"at": c, "with": {"stack": "game:chisel-iron"}, "offHand": {"stack": "game:hammer-iron"}, "returns": True}})
        add({"expect": {"at": c, "member": "Solidified", "equals": False}})

def pour(pattern, units, product, n, left):
    """One tap fills the long flask's drag with n castings: rammed, pressed once for each, cut at its launder joint, set, shaken out, the canal chipped and the plate drawn."""
    add({"stand": {"at": LONG_STAND}})
    craft("iiex:greensand", with_={"S": "game:sand-granite", "C": "game:clay-blue"})
    for click in S.ram(P.steps, LONG):
        add(click)
    add({"expect": {"at": LONG, "member": "Sand", "equals": "Full"}})
    for _ in range(n):
        add({"interact": {"at": LONG, "with": {"stack": "iiex:pattern-" + pattern}, "returns": True}})
    add({"expect": {"at": LONG, "member": "Pressed", "equals": n}})
    add({"stand": {"at": TAP_STAND}})
    add({"interact": {"at": TAP, "face": "w", "control": "irontap", "returns": True, "with": {"stack": "iiex:tool-rabble"}}})
    add({"wait": {"until": {"at": LONG, "member": "BEBehaviorMoltenCell.CellAmount", "min": units}, "max": 90}})
    add({"interact": {"at": TAP, "face": "w", "control": "irontap", "with": {"stack": "game:clay-fire", "count": 4}, "returns": True}})
    add({"expect": {"at": {"of": "cupola"}, "member": "IronHole.IsPlugged", "equals": True}})
    add({"stand": {"at": FEED_STAND}})
    add(S.plate_fit(LFEED, "s", PLATE))
    add({"expect": {"at": LFEED, "member": "HasPlate", "equals": True}})
    add({"expect": dict(POOL, min=left[0], max=left[1])})
    add({"expect": {"at": LONG, "member": "BEBehaviorMoltenCell.CellAmount", "equals": units}})
    add({"expect": {"at": LONG, "member": "BEBehaviorMoltenCell.CellTemperature", "min": MINPOUR}})
    soak({"at": LONG, "member": "BEBehaviorMoltenCell.IsHardened", "equals": True})
    add({"stand": {"at": LONG_STAND}})
    add({"select": {"slot": 0}})
    add({"interact": {"at": LONG, "keep": True, "returns": True}})
    HELD[product] = HELD.get(product, 0) + n
    add({"expect": {"code": product, "count": HELD[product]}})
    add({"expect": {"at": LONG, "member": "BEBehaviorMoltenCell.CellAmount", "equals": 0}})
    add({"interact": {"at": DROP}})
    for c in LCHIP:
        soak({"at": c, "member": "IsHardened", "equals": True})
    clear_long()
    add({"interact": {"at": LFEED, "control": "plate-s", "with": {"stack": "game:tongs"}, "returns": True}})
    add({"expect": {"at": LFEED, "member": "HasPlate", "equals": False}})
    for n in range(BITSLOTS):
        add({"select": {"slot": n}})
        add({"interact": {"at": DROP}})
    add({"select": {"slot": SL["rest"]}})

CSE = ("castlongflaskcopesideeast", 1214, "iiex:cast-longflask-copesideeast", 2)
CW = ("castlongflaskcopewest", 1222, "iiex:cast-longflask-copewest", 1)
start(*HC)
# the iron left from heat B, as after heat A
for c in LCHIP:
    soak({"at": c, "member": "IsHardened", "equals": True})
clear_long()
for n in range(BITSLOTS):
    add({"select": {"slot": n}})
    add({"interact": {"at": DROP}})
add({"select": {"slot": SL["rest"]}})
pour(*CSE, left=(1900, 2100))
pour(*CW, left=(300, 500))
add({"select": {"slot": SL["rest"]}})
add({"repeat": {"until": dict(CUPOLA, member="State", equals="Idle"), "max": 30, "steps": [{"advance": {"hours": 1}}]}})
add({"expect": dict(CUPOLA, member="BlownIn", equals=False)})

# The coke bed for the air check
add({"interact": {"at": {"of": "door-cu"}, "control": "tunneldoor", "returns": True}})
add({"expect": {"at": {"of": "door-cu"}, "member": "IsOpen", "equals": True}})
add({"use": {"at": P.floor, "face": "u", "with": {"stack": "iiex:chargingbox"}, "offHand": {"stack": "game:coke", "count": 12}, "seconds": 0, "keep": True}})
add({"interact": {"at": {"of": "door-cu"}, "control": "tunneldoor", "keep": False, "returns": True}})
add({"wait": {"until": {"at": {"of": "door-cu"}, "member": "TankCount", "equals": 0}, "max": 120}})
add({"interact": {"at": {"of": "door-cu"}, "control": "tunneldoor", "returns": True}})
add({"expect": {"at": {"of": "door-cu"}, "member": "IsOpen", "equals": False}})

pack = S.pack(
    "all",
    {
        "game:plank-*": 40, "game:resin": 8, "game:fat-rendered": 2, "game:hammer-iron": 1, "game:wrench-iron": 1, "game:torch-basic-lit-up": 1,
        "game:chisel-iron": 1, "game:saw-iron": 1, "game:knife-generic-iron": 1, "game:charcoal": 6, "game:paper-parchment": 6,
        "game:log-placed-aged-ud": 4, "game:anvil-iron": 2, "game:ingot-iron": 3,
        "game:metalplate-iron": 40, "game:metalnailsandstrips-iron": 10, "game:rod-iron": 20,
        "game:clay-fire": 40, "game:refractorybrick-fired-*": 20, "game:refractorybricks-good-tier1": 1, "game:tongs": 1,
    },
    after={"iiex/setups/casting-plant-blast": 7},
    grants=[
        {"code": "iiex:boltblank", "count": 121, "until": "CL1"},
        {"code": "iiex:screwplate-iron", "count": 1, "until": "CL1"},
        {"code": "iiex:viceleg-fixed", "count": 1, "until": "CL1"},
        {"code": "iiex:viceleg-hinged", "count": 1, "until": "CL1"},
        {"code": "iiex:vicejaw", "count": 2, "until": "CL1"},
        {"code": "iiex:vicescrew", "count": 1, "until": "CL1"},
        {"code": "iiex:vicespring", "count": 1, "until": "CL1"},
        {"code": "iiex:chain-iron", "count": 2, "until": "CL1"},
        {"code": "iiex:trowel-iron", "count": 1, "until": "IG32t"},
        {"code": "iiex:tool-rabble", "count": 1, "until": "IG32t"},
        {"code": "iiex:chargingbox", "count": 1, "until": "CBR"},
        {"code": "iiex:bolt", "count": 40, "until": "CC4b"},
        {"code": "game:helvehammerhead-iron", "count": 1, "until": "HELVEHEAD"},
        {"code": "iiex:shankladle-bowl", "count": 1, "until": "SLBOWL"},
    ],
    ends={"stacks": {"iiex:metalchunk-pigiron": 2, "iiex:metalbit-pigiron": 20}},
)

RECFILE = os.path.join(SET, "..", "..", "Setups", "Recordings", "1.22", "casting-plant-foundry.json")
if os.path.exists(RECFILE):
    rec = json.load(open(RECFILE))["pack"]
    stacks = dict(rec["end"])
    stacks["iiex:molten-shankladle-riveted-dried-n"] = 1
    pack["ends"] = {"stacks": stacks, "standing": S.cells(PLANT.standing(), rec["standingAt"], SET, "casting-plant-foundry")}
if "ends" in pack:
    for k, v in PACK_ENDS.items():
        if v: pack["ends"]["stacks"][k] = v
        else: pack["ends"]["stacks"].pop(k, None)
for k, v in BUMP.items(): pack["gathered"][k] = pack["gathered"].get(k, 0) + v
pa = json.load(open(os.path.join(SET, "plant-air.json")))["record"]
REC = {
    "runs": {"blast-cu": {}},
    "machines": {k: pa["machines"][k] for k in ("wheel", "blower-a", "blower-cu", "cupola")},
}
for name, member in (("pouring", "IsPouring"), ("canal", "HasSinkBelow()")):
    REC["machines"]["cupola"]["series"][name]["when"] = {"at": {"of": "cupola"}, "member": "IronHole." + member, "equals": True}
REC["machines"]["toggle"] = {"series": {"state": {"words": [{"when": {"member": "BEBehaviorMPToggle.Network.Speed", "min": 0.01}, "word": "turning"}, "still"]}, "speed": {"abs": {"member": "BEBehaviorMPToggle.Network.Speed"}, "unit": "rad/s"}}}
DURING = [{"at": 0, "steps": [
    {"interact": {"at": P.tap_at, "face": "w", "control": "irontap", "returns": True, "with": {"stack": "iiex:tool-rabble"}}},
    {"use": {"at": P.tap_at, "face": "w", "with": {"stack": "game:torch-basic-lit-up"}, "keys": ["sneak"], "seconds": 4.2}},
    {"interact": {"at": P.tap_at, "face": "w", "control": "irontap", "with": {"stack": "game:clay-fire", "count": 4}, "returns": True}},
]}]
CHECKS = [
    {"id": "air", "says": "the cupola's main carries air from both tub sets, about 830 L/s at the network's 0.21 rad/s, 3.7 kPa gauge, through the steady window", "window": "steady",
     "always": {"all": [{"series": "blast-cu.medium", "equals": "Air"}, {"series": "blast-cu.pressure", "min": 1.03}]}},
    {"id": "flow", "says": "the main's mean flow is the two sets' sum at the network speed, 830 L/s within 5 percent", "window": "steady",
     "mean": {"series": "blast-cu.flow", "equals": 830, "within": 40}},
    {"id": "load-a", "says": "the first set loads the axle by PortLoad of the 3.7 kPa gauge, a mean of 0.415 within 5 percent", "window": "steady",
     "mean": {"series": "blower-a.load", "equals": 0.415, "within": 0.021}},
    {"id": "load-cu", "says": "the cupola's own set loads the axle the same, a mean of 0.415 within 5 percent", "window": "steady",
     "mean": {"series": "blower-cu.load", "equals": 0.415, "within": 0.021}},
    {"id": "melt", "says": "the cupola holds above 1770 C through the steady window", "window": "steady",
     "always": {"series": "cupola.temp", "min": 1770}},
    {"id": "helve", "says": "the helve's toggle turns with both tub sets on the one axle, its network turning at 0.12 rad/s or faster, whichever way, through the steady window", "window": "steady",
     "always": {"series": "toggle.speed", "min": 0.12}},
    {"id": "tubs", "says": "both tub sets turn on the one wheel's axle with the helve idle", "window": "steady",
     "always": {"all": [{"series": "blower-a.state", "equals": "turning"}, {"series": "blower-cu.state", "equals": "turning"}]}},
]
out = S.head("casting-plant-foundry", "The foundry of the casting plant: the plant of casting-plant-blast re-laid on its wheel (free, with the race laid again by fill), the vanilla helve with an iron anvil on the plant's axle, the cupola's shell bricks laid one a cell and each of its nine courses hooped by a hoop used on it, then raised by complete with its own twin-tub set and riveted main laid piece by piece by hand assembly, each joint fixed with the wrench in the off hand, the iron canal with its tees, feeds, ladle tap and carved casting bed, three stubs to floor flasks beside the first one, the slag canal and its bed, the long flask in its dug pit, the 15 drag and cope patterns, the canal plate and casing plate patterns drafted and carved, and the shank ladle crafted and dried in a firepit. Stand-ins: the helve is not struck by the harness, so its blows are calls of OnHelveHammerHit on the anvil, and a vanilla helve head is granted because the harness loads no vanilla smithing recipes; the ladle's bowl, the bolt blanks, the bolt bundles of the riveted main's joints (two each) until they are crafted, the wrench is gathered, the screw plate and the vice parts are granted until the horn route, the fastener machines and the vice are built; the cupola's shell bricks are placed one a cell, the cupola's taps, tuyeres and door placed, and the cupola raised by complete after each course is hooped, six wide hoops and three thin ones smithed at the bench anvil from iron ingots. Heat A: the cupola is charged with 70 pigs and lit, the canal plates are cast in the small flask from a held pour, then three taps fill four floor flasks each (six drag sides, two left and two right corners, two bars). Heat B: the cupola is left to go out and charged and lit again; three taps fill four floor flasks each (the drag ends and two more bars, the cope's ends, hinges and anchors, four cope bars), then the first floor flask is rammed, pressed three times with the casing plate pattern and filled with the 960 u of its three cavities at the canal tap. After each tap the set canal iron is chipped out as cast-iron bits, and the next top-up charges them back in boxes of 150 with the pigs it needs. Each flask is shaken out as a player does, one casting at a time into the lowest empty hotbar slot, and the cupola's iron is read after every charge and tap. The long flask's drag is raised from the castings poured: four bars, a side stage each way (three sides, a left and a right corner, two bolts and a wedge strip), and the two ends with a bolt each. Heat C: the cupola is left to go out and charged with 50 pigs and a box of returned bits and lit again; the long branch is opened and the trunk cut at its tee, then one tap each fills the long flask's drag with a cope side (east, west), 30 more pigs are charged, and a tap each fills the staple and middle sides, every one pressed twice, cut at its launder joint, shaken out and the canal chipped.", lead={"timeout": 3600, "plot": [36, 24, 48]}, live="playthrough")
out.update({
    "recipes": True,
    "load": [
        "game:rapidwater-*", "game:water-*", "game:waterwheel-*", "game:woodenaxle-*", "game:angledgears-*",
        "game:anvil-*", "game:torch-basic-lit-up", "game:ingot-castiron", "game:ingot-slag", "game:clay-fire", "game:woodentoggle-*", "game:helvehammer*", "game:log-placed-aged-ud", "game:charcoal", "game:paper-parchment", "game:rock-granite", "game:plank-*", "game:log-placed-aged-ud",
        "game:resin", "game:fat-rendered", "game:hammer-iron", "game:wrench-iron", "game:ingot-iron", "game:workitem-iron", "game:knife-generic-iron", "game:firepit-*", "game:tongs",
    ],
    "steps": P.steps,
    "seconds": 90,
    "steady": [60, 89],
    "record": REC,
    "during": DURING,
    "checks": CHECKS,
    "pack": pack,
    "variants": {"cupola-choked": {"config": {"iiex": {"CupolaBlastDemandK": 8}}, "fails": "flow"}},
})
json.dump(out, open(os.path.join(OUT, "casting-plant-foundry.json"), "w"), indent=2)
