"""Writes cupola-pour.json.

One cupola on two tub sets, charged with one box of coke and twelve of pigs, pours 7,818 u down its canal into the
kiln cone's pit. Reads casting-plant-blast.json from the setups dir for the wheel and race it re-lays.

Usage: python3 -I cupola-pour.py <setups dir> [<out dir>]; the out dir defaults to the setups dir.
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

P = S.Plan()
P.door = "door-cu"
P.floor = [18, 0, 34]
add = P.add
def place(i, code, at, **kw): add(S.place(i, code, at, **kw))
def fill(code, a, b): add(S.fill(code, a, b))
door_lever = P.door_lever

PIG_BOXES, POUR = 12, 7818
# The cone's pattern takes 10650 u, more than the hearth holds, so the pit is left short
CONE_PIT = {"of": "pit"}
PRESS = [19, 1, 36]
TAP, TAP_STAND = [24, 2, 40], [24, 1, 43]
POOL = {"at": {"of": "cupola"}, "member": "Pool.LiquidIronUnits"}
CELL = "BEBehaviorMoltenCell."
RABBLE = {"at": TAP, "face": "w", "control": "irontap", "returns": True, "with": {"stack": "iiex:tool-rabble"}}
PLUG = {"at": TAP, "face": "w", "control": "irontap", "returns": True, "with": {"stack": "game:clay-fire", "count": 4}}

# The floor, the pit at x 18-19, z 36-37 with its lowest course dug below it, and the race and wheel
fill("game:rock-granite", [0, 0, 0], [17, 0, 47])
fill("game:rock-granite", [18, 0, 0], [19, 0, 35])
fill("game:rock-granite", [18, 0, 38], [19, 0, 47])
fill("game:rock-granite", [20, 0, 0], [35, 0, 47])
add({"dig": {"id": "pit-dig", "from": [18, -1, 36], "to": [19, -1, 37]}})
for s in RACE: P.steps.append(s)
place("wheel", "game:waterwheel-3m-south", [10, 2, 36])
add({"set": {"at": {"of": "wheel"}, "tree": {"currentStage": 6}}})
for s in WATER: P.steps.append(s)
add({"wait": {"seconds": 3}})
for s in FLOW: P.steps.append(s)

# The cupola, its two tub sets and their mains
for i, z in enumerate((37, 38, 39)):
    place("axle-cu-%d" % (i + 1), "game:woodenaxle-ns", [10, 2, z])
place("blower-cu", "iiex:furnace-twintubblower-e", [10, 1, 40])
add({"complete": {"of": "blower-cu"}})
place("axle-1", "game:woodenaxle-ns", [10, 2, 35])
place("turn", "game:angledgears-su", [10, 2, 33])
place("rise", "game:woodenaxle-ud", [10, 3, 33])
place("rise-turn", "game:angledgears-nd", [10, 4, 33])
place("axle-4", "game:woodenaxle-ns", [10, 4, 32])
place("axle-3", "game:woodenaxle-ns", [10, 4, 31])
place("blower-a", "iiex:furnace-twintubblower-w", [10, 3, 30])
add({"complete": {"of": "blower-a"}})
PL = "iiex:pipe-riveted-"
FAM = [PL + "straight-*", PL + "bend-*", PL + "tjunction-*"]
def main(i, code, at):
    arms = "".join(f for f in "nesw" "ud" if f in code.rsplit("-", 1)[1])
    add({"place": {"id": i, "code": PL + code, "arms": arms, "at": at}})
def mains(i, code, a, b, o1, o2):
    add({"run": {"id": i, "code": PL + code, "from": a, "to": b, "family": FAM,
                 "open": [{"at": a, "face": o1}, {"at": b, "face": o2}]}})
for code, at in (("bend-uw", [13, 2, 40]), ("bend-de", [13, 3, 40]), ("tjunction-esw", [14, 3, 40]),
                 ("tjunction-swn", [23, 3, 40]), ("bend-se", [23, 3, 38]), ("bend-ws", [25, 3, 38]),
                 ("bend-en", [23, 3, 42]), ("bend-nw", [25, 3, 42])):
    main("m-%d-%d-%d" % tuple(at), code, at)
mains("blast-cu", "straight-we", [15, 3, 40], [22, 3, 40], "w", "e")
for code, at in (("bend-se", [4, 4, 30]), ("bend-en", [4, 4, 43]), ("bend-dw", [14, 4, 43]), ("bend-un", [14, 3, 43])):
    main("m2-%d-%d-%d" % tuple(at), code, at)
mains("blast-a-n", "straight-we", [5, 4, 30], [7, 4, 30], "w", "e")
mains("blast-a-w", "straight-ns", [4, 4, 31], [4, 4, 42], "n", "s")
mains("blast-a-s", "straight-we", [5, 4, 43], [13, 4, 43], "w", "e")
mains("blast-a-e", "straight-ns", [14, 3, 41], [14, 3, 42], "n", "s")
mains("blast-cu-n1", "straight-ns", [23, 3, 39], [23, 3, 39], "s", "n")
mains("blast-cu-n2", "straight-we", [24, 3, 38], [24, 3, 38], "w", "e")
mains("blast-cu-s1", "straight-ns", [23, 3, 41], [23, 3, 41], "n", "s")
mains("blast-cu-s2", "straight-we", [24, 3, 42], [24, 3, 42], "w", "e")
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

# The iron canal: the tap west along z 40, a bend at x 18 and two cells north to the pit's launder cell
CF = "iiex:molten-canal-"
CFAM = [CF + "straight-fire-*", CF + "bend-fire-*"]
def canal(i, code, a, b, o1, o2):
    add({"run": {"id": i, "code": CF + code, "from": a, "to": b, "family": CFAM,
                 "open": [{"at": a, "face": o1}, {"at": b, "face": o2}]}})
fill("game:rock-granite", [17, 1, 35], [17, 1, 38])
fill("game:rock-granite", [20, 1, 35], [20, 1, 37])
fill("game:rock-granite", [18, 1, 35], [19, 1, 35])
fill("game:rock-granite", [19, 1, 38], [19, 1, 38])
place("iron-start", CF + "start-fire-w", [23, 1, 40])
canal("canal-north", "straight-fire-ns", [18, 1, 38], [18, 1, 39], "n", "s")
place("canal-bend", CF + "bend-fire-en", [18, 1, 40])
canal("canal-west", "straight-fire-we", [19, 1, 40], [22, 1, 40], "w", "e")

# The pit, rammed and pressed with the cone before the cupola is lit
add({"stand": {"at": [18, 1, 34]}})
add({"use": {"id": "pit", "at": [17, 0, 36], "face": "e", "with": {"stack": "iiex:diagram-molten-smallflask"},
             "offHand": {"stack": "game:sand-granite", "count": 4}, "seconds": 0}})
add({"complete": {"of": "pit"}})
add({"expect": {"at": [18, 1, 37], "block": "iiex:casting-floorflask-pit-*"}})
add({"interact": {"at": CONE_PIT, "with": {"stack": "iiex:greensand"}, "returns": True}})
add({"expect": {"at": CONE_PIT, "member": "Sand", "equals": "Full"}})
add({"interact": {"at": PRESS, "with": {"stack": "iiex:pattern-castkilncone"}, "returns": True}})
add({"expect": {"at": CONE_PIT, "member": "Pressed", "equals": 1}})

# The charge, then the lighting at the open tap, which is stopped again
door_lever(True)
P.charge([("game:coke", 12)] + [("iiex:pig", 10)] * PIG_BOXES)
door_lever(False)
add({"stand": {"at": TAP_STAND}})
add({"interact": RABBLE})
add({"use": {"at": TAP, "face": "w", "with": {"stack": "game:torch-basic-lit-up"}, "keys": ["sneak"], "seconds": 4.2}})
add({"interact": PLUG})

# One tap of the full hearth into the pit
add({"wait": {"until": dict(POOL, min=8200), "max": 900}})
add({"interact": RABBLE})
add({"wait": {"until": {"at": CONE_PIT, "member": CELL + "CellAmount", "min": POUR}, "max": 600}})
add({"interact": PLUG})
add({"expect": {"at": {"of": "cupola"}, "member": "IronHole.IsPlugged", "equals": True}})
add({"expect": {"at": CONE_PIT, "member": CELL + "CellAmount", "min": POUR, "max": POUR + 100}})
add({"expect": {"at": CONE_PIT, "member": CELL + "CellTemperature", "min": 1300}})

out = S.head("cupola-pour", "One full cupola's iron poured by canal: 7,818 u into the pit pressed with the kiln cone, "
             "the largest mould there is. The cupola, on two tub sets off one wheel, is charged with one box of coke and "
             "twelve of pigs, 9,000 u, lit at its open iron tap, which is stopped with fire clay until the hearth holds "
             "8,200 u, and then tapped down eight canal cells into the pit until the pit holds 7,818 u. The cone takes "
             "10,650 u, so the pit is left short and nothing is shaken out.", lead={"timeout": 900, "plot": [36, 24, 48], "ground": 2})
out.update({
    "load": [
        "game:rapidwater-*", "game:water-*", "game:waterwheel-*", "game:woodenaxle-*", "game:angledgears-*",
        "game:torch-basic-lit-up", "game:clay-fire", "game:rock-granite", "game:sand-granite",
    ],
    "steps": P.steps,
    "seconds": 12,
    "record": {},
})
json.dump(out, open(os.path.join(OUT, "cupola-pour.json"), "w"), indent=2)
