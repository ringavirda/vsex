"""Writes play-castanvil.json.

The plant's layout is plant.py's, laid at (0, 0, 20) with the one-cell canals placed. Reads casting-plant-blast.json
from the setups dir.

Usage: python3 -I play-castanvil.py <setups dir> [<out dir>]; the out dir defaults to the setups dir.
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
LONG_STAND, TAP_STAND, CASTANVIL = (PLT.cell(n) for n in ("long-stand", "tap-stand", "castanvil"))
P.door = "door-cu"
P.floor = [23, 1, 55]
add = P.add
def craft(out, times=None, **kw): add(S.craft(out, times, **kw))
def thread(blanks):
    for step in S.threads(blanks):
        add(step)
SL = P.sl
SL["tool"], SL["rest"] = 9, 8
BOLTS, RIVETS = 70, 5

MINPOUR = 1300
TAP = PLT.cell("iron-tap")
P.tap_at, P.tap_stand = TAP, TAP_STAND
POOL = {"at": {"of": "cupola"}, "member": "Pool.LiquidIronUnits"}
LONG = {"of": "long"}
CELL = "BEBehaviorMoltenCell."
ANVIL = ("castanvil", 1849, "iiex:castanvil-rough", 1)

# The ground first: the bench anvil falls (vanilla UnstableFalling) onto any air under it
PLT.lay("ground")

# Stations, diagrams and the pattern, and the parts the plant's main and cupola still need
PLT.lay("table")
add({"complete": {"of": "table"}})
PLT.lay("bench")
add({"complete": {"of": "bench"}})
for dg in ("pipe-riveted", "furnace-cupola", "item-castanvil"):
    craft("iiex:diagram-" + dg, at={"of": "table"}, with_={"medium": "game:charcoal", "parchment": "game:paper-parchment"})
PLT.lay("anvil-bench")
for out in ["iiex:rivet"] * RIVETS + ["iiex:hoop"] * 6 + ["iiex:hoop-thin"] * 3:
    add({"interact": {"at": {"of": "anvil-bench"}, "with": {"stack": "game:ingot-iron", "temperature": 1100}, "keys": ["sneak"], "returns": True}})
    add({"call": {"at": {"of": "anvil-bench"}, "method": "Smith", "args": [out]}})
craft("iiex:pipe-riveted-bend-nw", 2, at={"of": "bench"})
craft("iiex:pipe-riveted-tjunction-uns", 1, at={"of": "bench"})
craft("iiex:cupolahat", at={"of": "bench"})
craft("iiex:patternboard")
craft("iiex:pattern-" + ANVIL[0], at={"of": "bench"})
thread(BOLTS)

# The plant re-laid: the wheel, the cupola with its drive, the tap turned north into the long flask
PLT.raw(RACE)
PLT.lay("wheel-axle", "wheel")
PLT.raw(WATER)
add({"wait": {"seconds": 3}})
PLT.raw(FLOW)
PLT.lay("axle-line-on")
PLT.lay("cupola-drive")
PLT.lay("main-twin", "second-set-on", "cupola")
PLT.lay("iron-start")
PLT.lay("long-pour-on")

# The flask's cope fitted again: stage 7 paid by hand
add({"complete": {"of": "long", "to": 6}})
add({"expect": {"at": LONG, "member": "ExRightClickConstructable.CurrentCompletedStage", "equals": 6}})
add({"stand": {"at": LONG_STAND}})
add({"select": {"slot": 0}})
add({"interact": {"at": {"of": "long", "cell": [0, -1, 0]}, "control": "sand", "with": {"stack": "iiex:bolt", "count": 8}, "returns": True, "keep": True}})
add({"select": {"slot": 1}})
add({"interact": {"at": {"of": "long", "cell": [0, -1, 0]}, "control": "sand", "with": {"stack": "game:rod-iron", "count": 4}, "returns": True, "keep": True}})
add({"select": {"slot": 0}})
add({"expect": {"at": LONG, "member": "ExRightClickConstructable.CurrentCompletedStage", "equals": 7}})
add({"expect": {"at": LONG, "member": "CopeFitted", "equals": True}})
add({"expect": {"at": LONG, "member": "CopeOpen", "equals": True}})


def open_long(pattern, presses):
    """Rams the long flask's drag and presses the pattern `presses` times, the cope left thrown back, standing at
    long-stand: the flask then takes metal through its launder."""
    add({"stand": {"at": LONG_STAND}})
    craft("iiex:greensand", with_={"S": "game:sand-granite", "C": "game:clay-blue"})
    add({"interact": {"at": {"of": "long", "cell": [0, -1, 0]}, "control": "sand", "with": {"stack": "iiex:greensand"}, "returns": True}})
    add({"expect": {"at": LONG, "member": "Sand", "equals": "Full"}})
    for _ in range(presses):
        add({"interact": {"at": {"of": "long", "cell": [0, -1, 0]}, "control": "sand", "with": {"stack": "iiex:pattern-" + pattern}, "returns": True}})
    add({"expect": {"at": LONG, "member": "Pressed", "equals": presses}})
    add({"expect": {"at": LONG, "member": "CopeOpen", "equals": True}})


# The cupola's first heat: 12 coke and 70 pigs
add({"select": {"slot": SL["tool"]}})
P.door_lever(True)
P.charge([("game:coke", 12)] + [("iiex:pig", 10)] * 7)
P.door_lever(False)
P.light()
add({"select": {"slot": SL["rest"]}})
add({"wait": {"until": dict(POOL, min=4900), "max": 600}})
add({"expect": dict(POOL, min=4900, max=5119)})

# The open pour straight from the tap, the set, the shake-out
pattern, units, product, count = ANVIL
open_long(pattern, 1)
add({"stand": {"at": TAP_STAND}})
add({"select": {"slot": SL["tool"]}})
add({"interact": {"at": TAP, "face": "w", "control": "irontap", "returns": True, "with": {"stack": "iiex:tool-rabble"}}})
add({"wait": {"until": {"at": LONG, "member": CELL + "CellAmount", "min": units}, "max": 120}})
add({"interact": {"at": TAP, "face": "w", "control": "irontap", "with": {"stack": "game:clay-fire", "count": 4}, "returns": True}})
add({"expect": {"at": {"of": "cupola"}, "member": "IronHole.IsPlugged", "equals": True}})
add({"expect": {"at": LONG, "member": CELL + "CellAmount", "equals": units}})
add({"expect": {"at": LONG, "member": CELL + "CellTemperature", "min": MINPOUR}})
# A tap plugged by hand runs on while the canals fill behind a full flask.
add({"expect": dict(POOL, min=2439, max=2939)})
add({"select": {"slot": SL["rest"]}})
add({"repeat": {"until": {"at": LONG, "member": CELL + "IsHardened", "equals": True}, "max": 20, "steps": [{"advance": {"hours": 1}}]}})
add({"stand": {"at": LONG_STAND}})
add({"select": {"slot": 7}})
add({**S.shake_long("long"), "gives": {product: count}})
add({"expect": {"code": product, "count": count}})
add({"expect": {"at": LONG, "member": CELL + "CellAmount", "equals": 0}})

# One casting planed on the bench top and the bare anvil set down beside the iron anvil
craft("iiex:castanvil-bare", at={"of": "bench"})
add({"stand": {"at": PLT.c((8, 1, 2))}})
add(S.place("castanvil", "iiex:castanvil-bare", CASTANVIL))
add({"expect": {"at": CASTANVIL, "block": "iiex:castanvil-bare"}})
add({"expect": {"at": CASTANVIL, "info": {"lang": "iiex:castanvil-info-bare"}}})


def smith(at, ingot, out):
    """Puts a hot ingot on the anvil at `at` and smiths `out` from it by the stand-in."""
    add({"interact": {"at": at, "with": {"stack": ingot, "temperature": 1100}, "keys": ["sneak"], "face": "u", "returns": True}})
    add({"call": {"at": at, "method": "Smith", "args": [out]}})


def fit(face):
    """Seats the face plate of `face` on the bare anvil, slides the key in and drives it with three hammer blows."""
    add({"select": {"slot": 0}})
    add({"interact": {"at": CASTANVIL, "with": {"stack": "iiex:anvilface-" + face}, "keys": ["sneak"], "face": "u", "returns": True}})
    add({"expect": {"at": CASTANVIL, "info": {"lang": "iiex:castanvil-info-seated"}}})
    add({"interact": {"at": CASTANVIL, "with": {"stack": "iiex:anvilkey"}, "keys": ["sneak"], "face": "u", "returns": True}})
    add({"expect": {"at": CASTANVIL, "member": "KeyLoose", "equals": True}})
    add({"expect": {"at": CASTANVIL, "info": {"lang": "iiex:castanvil-info-keyloose"}}})
    add({"interact": {"at": CASTANVIL, "with": {"stack": "game:hammer-iron"}, "control": "key", "seconds": 2, "returns": True}})
    add({"expect": {"at": CASTANVIL, "block": "iiex:castanvil-" + face}})
    add({"expect": {"at": CASTANVIL, "member": "KeyLoose", "equals": False}})
    add({"expect": {"at": CASTANVIL, "info": {"lang": "iiex:castanvil-info-face"}}})


# The iron face and its key smithed at the bench anvil and driven home
smith({"of": "anvil-bench"}, "game:ingot-iron", "iiex:anvilface-iron")
smith({"of": "anvil-bench"}, "game:ingot-iron", "iiex:anvilkey")
fit("iron")
add({"expect": {"at": CASTANVIL, "member": "OwnMetalTier", "equals": 3}})

# The steel face smithed on the iron-faced anvil, the iron face knocked out and the steel one driven in its place
smith(CASTANVIL, "game:ingot-steel", "iiex:anvilface-steel")
add({"select": {"slot": 0}})
add({"interact": {"at": CASTANVIL, "with": {"stack": "game:hammer-iron"}, "keys": ["sneak"], "control": "key", "seconds": 2, "returns": True}})
add({"expect": {"at": CASTANVIL, "block": "iiex:castanvil-bare"}})
add({"expect": {"at": CASTANVIL, "member": "KeyLoose", "equals": True}})
add({"interact": {"at": CASTANVIL, "control": "key", "returns": True}})
add({"expect": {"at": CASTANVIL, "member": "KeyLoose", "equals": False}})
add({"interact": {"at": CASTANVIL, "face": "u", "returns": True}})
add({"expect": {"at": CASTANVIL, "info": {"lang": "iiex:castanvil-info-bare"}}})
fit("steel")
add({"expect": {"at": CASTANVIL, "member": "OwnMetalTier", "equals": 4}})
add({"select": {"slot": SL["rest"]}})

pack = S.pack(
    "all",
    {
        "game:charcoal": 3, "game:paper-parchment": 3, "game:plank-*": 36, "game:resin": 3,
        "game:hammer-iron": 1, "game:wrench-iron": 1, "game:chisel-iron": 1, "game:knife-generic-iron": 1, "game:tongs": 1,
        "game:torch-basic-lit-up": 1, "game:metalplate-iron": 21, "game:rod-iron": 12, "game:ingot-iron": 16, "game:refractorybricks-good-tier1": 1, "game:anvil-iron": 1,
        "game:sand-granite": 67, "game:clay-blue": 7, "game:clay-fire": 134, "game:coke": 28, "game:metalnailsandstrips-iron": 6,
    },
    after={"iiex/setups/casting-plant": 1, "iiex/setups/casting-plant-blast": 2},
    grants=[
        {"code": "iiex:chargingbox", "count": 1, "until": "CBR"},
        {"code": "iiex:tool-rabble", "count": 1, "until": "IG32t"},
        {"code": "iiex:trowel-iron", "count": 1, "until": "IG32t"},
        {"code": "iiex:bolt", "count": 40, "until": "CC4b"},
        {"code": "iiex:boltblank", "count": BOLTS, "until": "CL1"},
        {"code": "iiex:screwplate-iron", "count": 1, "until": "CL1"},
        {"code": "iiex:file-iron", "count": 1, "until": "CL1"},
        {"code": "game:ingot-steel", "count": 1, "until": "CR1"},
    ],
)

RECFILE = os.path.join(SET, "..", "..", "Setups", "Recordings", "1.22", "play-castanvil.json")
if os.path.exists(RECFILE):
    rec = json.load(open(RECFILE))["pack"]
    pack["ends"] = {"stacks": dict({c: n for c, n in rec["end"].items() if c != "iiex:cupolahat"}, **{"iiex:rivet": 12}), "standing": S.cells([c for c, n in rec["standing"].items() for _ in range(n)], rec["standingAt"], SET, "play-castanvil")}

DESCRIPTION = (
    "The cast anvil of play-power's casting, poured open straight from the cupola. The plant of casting-plant-blast is "
    "re-laid on its wheel at (0, 0, 20) with the cupola, its drive and the riveted main; a second tub set at (10, 3, 30) is piped to the main by a tee at (14, 3, 40), and 70 bolts are threaded from 70 bolt blanks by a held right click with the screw plate. The cupola shell's nine shell courses hooped by "
    "six wide and three thin hoops smithed at the bench anvil from iron ingots; the iron canal starts under the tap at (23, 1, 40) "
    "and turns north through a bend at (22, 1, 40) and two canal cells into the launder of the long flask at (22, 1, 37), each placed as a "
    "block. The long flask stands from casting-plant and is raised to stage 6 free; its stage 7, 8 bolts and 4 iron rods, "
    "is paid again by hand, standing in for the fitted cope, which a chained file does not carry. The diagrams and the "
    "anvil pattern are made at the table and the bench. The cupola is charged with 12 coke and 70 pigs in loads of 10, lit and "
    "run to a pool of 4900 to 5119 u. The drag is rammed with greensand and pressed once with the anvil pattern, the cope "
    "left thrown back; the tap is opened with the rabble, fills the cavity's 1849 u (one casting) at or above 1300 C and is "
    "plugged with 4 clay-fire. The casting sets and the flask is shaken out by hand into iiex:castanvil-rough. It is "
    "planed on the bench top, chisel under hammer and then file, into iiex:castanvil-bare, set down at (8, 1, 20). An iron "
    "face and a key are smithed at the bench anvil from two iron ingots (call Smith, standing in for the hammer blows), the face "
    "seated and the key slid in by sneak and right click and driven by a held hammer on the key, which makes iiex:castanvil-iron, "
    "tier 3. A steel face is smithed on it from a vanilla steel ingot, the key knocked out by sneak and a held hammer, the key "
    "and the iron face taken off by an empty hand, and the steel face and the key fitted and driven: iiex:castanvil-steel, "
    "tier 4. The grants are the charging box until CBR, the rabble until IG32t, the bolt blanks, screw plate and file until "
    "CL1, and the steel ingot until CR1. "
    "The pack takes 2 runs of casting-plant-blast (36 pigs a run) and 1 of casting-plant."
)
out = S.head("play-castanvil", DESCRIPTION, lead={"timeout": 6000, "plot": [36, 24, 68], "ground": 2}, live="playthrough")
out.update({
    "recipes": True,
    "load": [
        "game:rapidwater-*", "game:water-*", "game:waterwheel-*", "game:woodenaxle-*", "game:angledgears-*",
        "game:torch-basic-lit-up", "game:clay-fire", "game:rock-granite", "game:plank-*", "game:charcoal",
        "game:paper-parchment", "game:resin", "game:hammer-iron", "game:wrench-iron", "game:chisel-iron", "game:knife-generic-iron", "game:tongs",
        "game:sand-granite", "game:clay-blue", "game:anvil-*", "game:ingot-iron", "game:workitem-iron", "game:ingot-steel", "game:workitem-steel", "game:coke", "game:metalnailsandstrips-iron",
        "game:rod-iron",
    ],
    "steps": P.steps,
    "seconds": 12,
    "record": {},
    "pack": pack,
})
with open(os.path.join(OUT, "play-castanvil.json"), "w") as f:
    json.dump(out, f, indent=2)
    f.write("\n")
