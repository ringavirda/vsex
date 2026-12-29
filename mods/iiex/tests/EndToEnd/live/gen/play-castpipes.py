"""Writes play-castpipes.json.

Reads casting-plant-blast.json from the setups dir for the wheel and race it re-lays.

Usage: python3 -I play-castpipes.py <setups dir> [<out dir>]; the out dir defaults to the setups dir.
"""
import functools, json, os, sys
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
P.floor = [22, 0, 42]
add = P.add
def place(i, code, at, **kw): add(S.place(i, code, at, **kw))
def fill(code, a, b): add(S.fill(code, a, b))
def craft(out, times=None, **kw): add(S.craft(out, times, **kw))
P.soak = functools.partial(P.soak, half=2, rounds=12)
door_lever, light, soak, chip, top = P.door_lever, P.light, P.soak, P.chip, P.top

PIGS = 70
RIVETS = 5
BOLTS = 102
POOL = {"at": {"of": "cupola"}, "member": "Pool.LiquidIronUnits"}
TAP = [24, 2, 40]
MINPOUR = 1300
P.pool, P.tap_at, P.tap_stand, P.minpour = POOL, TAP, [24, 1, 43], MINPOUR
P.bit, P.bitbox, P.bit_slots = "iiex:metalbit-castiron", 150, 0

# The plant floor west of the pit, under the stations
fill("game:rock-granite", [0, 0, 0], [17, 0, 47])

# Stations, diagrams, the patterns and core boxes of the three cast pipes
place("table", "iiex:crafting-designtable-n", [0, 1, 0])
add({"complete": {"of": "table"}})
place("bench", "iiex:crafting-workbench-n", [3, 1, 0])
add({"complete": {"of": "bench"}})
for dg in ("molten-smallflask", "pipe-cast", "pipe-riveted", "furnace-cupola"):
    craft("iiex:diagram-" + dg, at={"of": "table"}, with_={"medium": "game:charcoal", "parchment": "game:paper-parchment"})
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
craft("iiex:patternboard", 11)
KINDS = ("straight", "bend", "tjunction")
for k in KINDS + ("junction", "corner"):
    craft("iiex:pattern-castpipe" + k, at={"of": "bench"})
    craft("iiex:corebox-castpipe" + k, at={"of": "bench"})
craft("iiex:pattern-castpipecap", at={"of": "bench"})
craft("iiex:casting-smallflask-n", at={"of": "bench"})

# The plant re-laid from the standing blocks, the pit at x 18-19, z 36-37: its lowest course dug below the floor, the two above it the floor course and the course level with the canal, walled round on all three
fill("game:rock-granite", [18, 0, 0], [19, 0, 35])
fill("game:rock-granite", [18, 0, 38], [19, 0, 47])
fill("game:rock-granite", [20, 0, 0], [35, 0, 47])
fill("game:rock-granite", [17, 1, 36], [17, 1, 37])
fill("game:rock-granite", [20, 1, 36], [20, 1, 37])
fill("game:rock-granite", [18, 1, 35], [19, 1, 35])
fill("game:rock-granite", [19, 1, 38], [19, 1, 38])
add({"dig": {"id": "pit-dig", "from": [18, -1, 36], "to": [19, -1, 37]}})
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
place("axle-1", "game:woodenaxle-ns", [10, 2, 35])
place("turn", "game:angledgears-su", [10, 2, 33])
place("rise", "game:woodenaxle-ud", [10, 3, 33])
place("rise-turn", "game:angledgears-nd", [10, 4, 33])
place("axle-4", "game:woodenaxle-ns", [10, 4, 32])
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

# The iron canal: the cupola's tap west along z 40, a bend at x 18 and two cells north to the pit's launder cell
CF = "iiex:molten-canal-"
CFAM = [CF + "straight-fire-*", CF + "bend-fire-*"]
fill("game:rock-granite", [17, 1, 35], [17, 1, 38])
fill("game:rock-granite", [20, 1, 35], [20, 1, 37])
fill("game:rock-granite", [18, 1, 35], [19, 1, 35])
fill("game:rock-granite", [19, 1, 38], [19, 1, 38])
place("iron-start", CF + "start-fire-w", [23, 1, 40])

add({"run": {"id": "canal-north", "code": CF + "straight-fire-ns", "from": [18, 1, 38], "to": [18, 1, 39], "family": CFAM,
             "open": [{"at": [18, 1, 38], "face": "n"}, {"at": [18, 1, 39], "face": "s"}]}})

# The pit flask, placed by aiming the flask diagram with sand in the off hand at the pit floor
PIT = {"of": "pit"}
add({"stand": {"at": [18, 1, 34]}})
add({"use": {"id": "pit", "at": [17, 0, 36], "face": "e", "with": {"stack": "iiex:diagram-molten-smallflask"}, "offHand": {"stack": "game:sand-granite", "count": 4}, "seconds": 0}})
add({"complete": {"of": "pit"}})
add({"expect": {"at": [18, 1, 37], "block": "iiex:casting-floorflask-pit-*"}})

# The cores, dried
def cores(kind, n):
    craft("iiex:greensandcore-castpipe" + kind, n)
craft("iiex:greensand", 5, with_={"S": "game:sand-granite", "C": "game:clay-blue"})
JUNCTIONS, CORNERS, CAPS = 6, 3, 7
CORES = {"straight": 4, "bend": 2, "tjunction": 4, "junction": JUNCTIONS, "corner": CORNERS}
for k, n in CORES.items(): cores(k, n)
add({"advance": {"hours": 25}, "draws": {"iiex:greensandcore-castpipe" + k: n for k, n in CORES.items()},
     "gives": {"iiex:drysandcore-castpipe" + k: n for k, n in CORES.items()}})

# The cupola charged and lit
add({"select": {"slot": P.sl["tool"]}})
door_lever(True)
P.charge([("game:coke", 12)] + [("iiex:pig", 10)] * (PIGS // 10))
door_lever(False)
light()
add({"select": {"slot": P.sl["rest"]}})
add({"wait": {"until": dict(POOL, min=4900), "max": 600}})
add({"expect": dict(POOL, min=4900, max=5100)})

# The shaft's one column holds 12000 units; a box is tipped only when the whole box fits, since the door lays pieces
# at the column's room and the fire opens it at a few units a second
COLUMN, COKE_BOX, PIG_BOX = 12000, 12 * 188, 10 * 75


def room(units):
    add({"repeat": {"until": {"at": {"of": "cupola"}, "member": "ShaftChargeUnits", "max": COLUMN - units},
                    "max": 36, "steps": [{"advance": {"hours": 1}}]}})


def top(boxes, lo, hi, relight=False):
    """Tips one coke box and `boxes` pig boxes into the lit cupola, each once the shaft has room for it, and waits for the pool."""
    add({"select": {"slot": P.sl["tool"]}})
    door_lever(True)
    items = [("game:coke", 12, COKE_BOX)] + [("iiex:pig", 10, PIG_BOX)] * boxes
    for i, (code, n, units) in enumerate(items):
        room(units)
        u = {"at": P.floor, "face": "u", "offHand": {"stack": code, "count": n}, "seconds": 0, "keep": True}
        if i == 0:
            u["with"] = {"stack": "iiex:chargingbox"}
        add({"use": u})
        add({"interact": {"at": {"of": "door-cu"}, "control": "tunneldoor", "keep": i < len(items) - 1, "returns": True}})
        add({"wait": {"until": {"at": {"of": "door-cu"}, "member": "TankCount", "equals": 0}, "max": 120}})
    door_lever(False)
    if relight:
        light()
    add({"select": {"slot": P.sl["rest"]}})
    add({"repeat": {"until": dict(POOL, min=lo), "max": 30, "steps": [{"advance": {"hours": 1}}]}})
    add({"expect": dict(POOL, min=lo, max=hi)})


def capfeed():
    door_lever(True)
    room(COKE_BOX)
    add({"use": {"at": P.floor, "face": "u", "with": {"stack": "iiex:chargingbox"}, "offHand": {"stack": "game:coke", "count": 12}, "seconds": 0, "keep": True}})
    add({"interact": {"at": {"of": "door-cu"}, "control": "tunneldoor", "keep": False, "returns": True}})
    add({"wait": {"until": {"at": {"of": "door-cu"}, "member": "TankCount", "equals": 0}, "max": 120}})
    door_lever(False)


def capsoak(until):
    add({"select": {"slot": P.sl["tool"]}})
    add({"repeat": {"until": until, "max": 10, "steps": [{"advance": {"hours": 3}}] + P.grab(capfeed) + [{"advance": {"hours": 3}}]}})
    add({"select": {"slot": P.sl["rest"]}})


# The caps: a canal-fed small flask on a stub of the iron canal, one cap a pour. The tee at x 22 and the feed cell are laid
# before the canal's west run so the pit takes none of the iron; the small flask is rammed once, a shake-out leaves it full
SF = {"of": "capflask"}
CAPSTAND = [22, 1, 36]
add({"stand": {"at": CAPSTAND}})
place("cap-tee", CF + "tjunction-fire-wne", [22, 1, 40])
add({"run": {"id": "cap-feed", "code": CF + "straight-fire-ns", "from": [22, 1, 39], "to": [22, 1, 39], "family": CFAM,
             "open": [{"at": [22, 1, 39], "face": "n"}, {"at": [22, 1, 39], "face": "s"}]}})
place("capflask", "iiex:casting-smallflask-n", [22, 1, 38])
CAPCHIP = [[23, 1, 40], [22, 1, 40], [22, 1, 39]]
CELL = "Cell.CellAmount"
for n in range(CAPS):
    add({"select": {"slot": 9}})
    add({"stand": {"at": CAPSTAND}})
    if n == 0:
        craft("iiex:greensand", with_={"S": "game:sand-granite", "C": "game:clay-blue"})
        add({"interact": {"at": SF, "with": {"stack": "iiex:greensand"}, "returns": True}})
    add({"expect": {"at": SF, "member": "Sand", "equals": "Full"}})
    add({"stand": {"at": P.tap_stand}})
    add({"interact": {"at": TAP, "face": "w", "control": "irontap", "returns": True, "with": {"stack": "iiex:tool-rabble"}}})
    add({"wait": {"until": {"at": [22, 1, 39], "member": "CellAmount", "min": 100}, "max": 60}})
    add({"stand": {"at": CAPSTAND}})
    add({"interact": {"at": SF, "with": {"stack": "iiex:pattern-castpipecap"}, "returns": True}})
    add({"expect": {"at": SF, "member": "HasImpression", "equals": True}})
    add({"stand": {"at": P.tap_stand}})
    add({"wait": {"seconds": 5}})
    add({"wait": {"until": {"at": SF, "member": CELL, "min": 124}, "max": 120}})
    add({"interact": {"at": TAP, "face": "w", "control": "irontap", "with": {"stack": "game:clay-fire", "count": 4}, "returns": True}})
    add({"expect": {"at": {"of": "cupola"}, "member": "IronHole.IsPlugged", "equals": True}})
    add({"expect": {"at": SF, "member": CELL, "equals": 124}})
    add({"expect": {"at": SF, "member": "Cell.CellTemperature", "min": MINPOUR}})
    capsoak({"at": SF, "member": "Cell.IsHardened", "equals": True})
    add({"stand": {"at": CAPSTAND}})
    add({"select": {"slot": 9}})
    add({"interact": {"at": SF, "returns": True}, "gives": {"iiex:pipecap-cast": 1}})
    add({"expect": {"at": SF, "member": CELL, "equals": 0}})
    add({"select": {"slot": P.sl["tool"]}})
    door_lever(True)
    room(COKE_BOX)
    add({"use": {"at": P.floor, "face": "u", "with": {"stack": "iiex:chargingbox"}, "offHand": {"stack": "game:coke", "count": 12}, "seconds": 0, "keep": True}})
    add({"interact": {"at": {"of": "door-cu"}, "control": "tunneldoor", "keep": True, "returns": True}})
    add({"wait": {"until": {"at": {"of": "door-cu"}, "member": "TankCount", "equals": 0}, "max": 120}})
    pigs = 6 if n == CAPS - 1 else 10
    room(pigs * 75)
    add({"use": {"at": P.floor, "face": "u", "offHand": {"stack": "iiex:pig", "count": pigs}, "seconds": 0, "keep": True}})
    add({"interact": {"at": {"of": "door-cu"}, "control": "tunneldoor", "keep": False, "returns": True}})
    add({"wait": {"until": {"at": {"of": "door-cu"}, "member": "TankCount", "equals": 0}, "max": 120}})
    door_lever(False)
    add({"repeat": {"until": dict(POOL, min=800), "max": 12, "steps": [{"advance": {"hours": 1}}]}})
    add({"select": {"slot": 9}})
    add({"repeat": {"until": {"all": [{"at": c, "member": "IsHardened", "equals": True} for c in CAPCHIP]}, "max": 12, "steps": [{"advance": {"hours": 1}}]}})
    P.chip_cells, P.chip_stands = CAPCHIP, ([21, 1, 39], [22, 1, 41])
    chip()
    add({"select": {"code": "iiex:metalbit-castiron"}})
    add({"interact": {"at": SF, "returns": False}})
    add({"select": {"slot": 0}})
# The canal's west run
place("canal-bend", CF + "bend-fire-en", [18, 1, 40])
add({"run": {"id": "canal-west", "code": CF + "straight-fire-we", "from": [19, 1, 40], "to": [21, 1, 40], "family": CFAM,
             "open": [{"at": [19, 1, 40], "face": "w"}, {"at": [21, 1, 40], "face": "e"}]}})
add({"repeat": {"until": dict(POOL, min=2500), "max": 48, "steps": [{"advance": {"hours": 0.25}}]}})
add({"expect": dict(POOL, min=2500, max=6500)})

# The pit's pours: the pit rammed, pressed once an impression, cored, the cupola tapped, the casting shaken out and the canal chipped
CHIP = [[23, 1, 40], [22, 1, 40], [22, 1, 39], [21, 1, 40], [20, 1, 40], [19, 1, 40], [18, 1, 40], [18, 1, 39], [18, 1, 38]]
PITSTANDS = ([19, 1, 39], [22, 1, 41])
PRESS = [19, 1, 36]
POOLCELL = lambda lo, hi: dict(POOL, min=lo, max=hi)


def pour(kind, n, units, left):
    """Pours `n` pipes of `kind` into the pit, shakes them out, chips the canal and puts the bits down, a single pipe with them.

    units: the units the pit must hold. left: (min, max) units the cupola's pool holds after. The shake-out needs its
    slot empty, so every slot the bits and a single pipe land in is emptied."""
    P.chip_cells, P.chip_stands = CHIP, PITSTANDS
    add({"stand": {"at": [18, 1, 34]}})
    craft("iiex:greensand", with_={"S": "game:sand-granite", "C": "game:clay-blue"})
    for click in S.ram(P.steps, PIT):
        add(click)
    add({"expect": {"at": PIT, "member": "Sand", "equals": "Full"}})
    for _ in range(n):
        add({"interact": {"at": PRESS, "with": {"stack": "iiex:pattern-castpipe" + kind}, "returns": True}})
    add({"expect": {"at": PIT, "member": "Pressed", "equals": n}})
    for _ in range(n):
        add({"interact": {"at": PRESS, "with": {"stack": "iiex:drysandcore-castpipe" + kind}, "returns": True}})
    add({"expect": {"at": PIT, "member": "Cores", "equals": n}})
    add({"stand": {"at": P.tap_stand}})
    add({"interact": {"at": TAP, "face": "w", "control": "irontap", "returns": True, "with": {"stack": "iiex:tool-rabble"}}})
    add({"wait": {"until": {"at": PIT, "member": "BEBehaviorMoltenCell.CellAmount", "min": units}, "max": 120}})
    add({"interact": {"at": TAP, "face": "w", "control": "irontap", "with": {"stack": "game:clay-fire", "count": 4}, "returns": True}})
    add({"expect": {"at": {"of": "cupola"}, "member": "IronHole.IsPlugged", "equals": True}})
    add({"expect": POOLCELL(*left)})
    add({"expect": {"at": PIT, "member": "BEBehaviorMoltenCell.CellAmount", "min": units, "max": units + 100}})
    add({"expect": {"at": PIT, "member": "BEBehaviorMoltenCell.CellTemperature", "min": MINPOUR}})
    capsoak({"at": PIT, "member": "BEBehaviorMoltenCell.IsHardened", "equals": True})
    add({"stand": {"at": [18, 1, 34]}})
    if n == 1:
        add({"select": {"slot": 3}})
        add({"interact": {"at": PIT, "keep": True, "returns": True}, "gives": {"iiex:castpipe-" + kind: n}})
    else:
        add({"interact": {"at": PIT, "keep": True, "returns": True}, "gives": {"iiex:castpipe-" + kind: n}})
    add({"expect": {"at": PIT, "member": "BEBehaviorMoltenCell.CellAmount", "equals": 0}})
    soak({"all": [{"at": c, "member": "IsHardened", "equals": True} for c in CHIP]})
    for c in CHIP:
        add({"select": {"slot": 5}})
        st = min(PITSTANDS, key=lambda q: (q[0] - c[0]) ** 2 + (q[2] - c[2]) ** 2)
        add({"stand": {"at": st}})
        add({"interact": {"at": c, "with": {"stack": "game:chisel-iron"}, "offHand": {"stack": "game:hammer-iron"}, "returns": True}})
        add({"expect": {"at": c, "member": "Solidified", "equals": False}})
    add({"stand": {"at": [22, 1, 41]}})
    for slot in (0, 1, 2, 3) if n == 1 else (1, 2, 3):
        add({"select": {"slot": slot}})
        add({"interact": {"at": SF, "returns": False}})
    add({"select": {"slot": 0}})

pour("straight", 4, 3240, (400, 1600))
add({"expect": {"code": "iiex:castpipe-straight", "count": 4}})
craft("iiex:pipe-cast-straight-ns", 2, at={"of": "bench"})

top(3, 2500, 6500)
pour("bend", 2, 1400, (300, 2000))
add({"expect": {"code": "iiex:castpipe-bend", "count": 2}})
craft("iiex:pipe-cast-bend-nw", at={"of": "bench"})

for j in range(4):
    add({"advance": {"hours": 1}})
    top(3, 1700, 6500, relight=j == 3)
    pour("tjunction", 1, 1420, (0, 5000))
craft("iiex:pipe-cast-tjunction-uns", at={"of": "bench"})

# Junction and corner: one casting a pour, six and three of them for the grid recipes that yield six blocks and three
for j in range(JUNCTIONS):
    add({"advance": {"hours": 1}})
    top(3, 1900, 6500, relight=True)
    pour("junction", 1, 1800, (0, 4000))
craft("iiex:pipe-cast-junction-nsweud", at={"of": "bench"})
for j in range(CORNERS):
    add({"advance": {"hours": 1}})
    top(3, 1400, 6500, relight=True)
    pour("corner", 1, 1250, (0, 4000))
craft("iiex:pipe-cast-corner-unw", at={"of": "bench"})

pack = S.pack(
    "all",
    {
        "game:charcoal": 4, "game:paper-parchment": 4, "game:plank-*": 52, "game:resin": 20,
        "game:hammer-iron": 1, "game:wrench-iron": 1, "game:chisel-iron": 1, "game:knife-generic-iron": 1, "game:tongs": 1, "game:torch-basic-lit-up": 1,
        "game:metalplate-iron": 21, "game:rod-iron": 8, "game:ingot-iron": 14, "game:refractorybricks-good-tier1": 1, "game:anvil-iron": 1, "game:sand-granite": 400, "game:coke": 1064, "game:clay-blue": 120, "game:clay-fire": 204, "game:metalnailsandstrips-iron": 2,
    },
    after={"iiex/setups/casting-plant": 1, "iiex/setups/casting-plant-blast": 26},
    grants=[
        {"code": "iiex:chargingbox", "count": 1, "until": "CBR"},
        {"code": "iiex:tool-rabble", "count": 1, "until": "IG32t"},
        {"code": "iiex:trowel-iron", "count": 1, "until": "IG32t"},
        {"code": "iiex:bolt", "count": BOLTS, "until": "CC4b"},
    ],
)

RECFILE = os.path.join(SET, "..", "..", "Setups", "Recordings", "1.22", "play-castpipes.json")
if os.path.exists(RECFILE):
    rec = json.load(open(RECFILE))["pack"]
    pack["ends"] = {"stacks": dict({c: n for c, n in rec["end"].items() if c != "iiex:cupolahat"}, **{"iiex:rivet": 12}), "standing": S.cells([c for c, n in rec["standing"].items() for _ in range(n)], rec["standingAt"], SET, "play-castpipes")}

out = S.head("play-castpipes", "The pit and small-flask pours of the casting plant: the plant of casting-plant re-laid from its standing blocks with the cupola's nine brick courses each hooped by a hoop smithed at the bench anvil (six wide, three thin), a 2 x 2 x 3 pit whose lowest course is dug out of the ground below the plant floor with its top course level with the iron canal, the pit flask placed by aiming the flask diagram at the pit floor with sand in the off hand, then the patterns and core boxes made, their greensand cores dried, the cupola charged with pigs and lit, and the pours: seven pipe caps one a pour in a canal-fed small flask, four straights, two bends, four tees, six junctions and three corners in the pit, each cored, tapped from the cupola down the canal, set and shaken out, the canal chipped between pours, the castings made into cast pipe, the pipe cap, the junction and the corner blocks. The riveted main from the blower to the cupola's tuyeres is laid piece by piece by hand assembly, each joint fixed with the wrench in the off hand. Grants: the charging box until it is built, the rabble until it is forged, and the bolt bundles of the main's twenty joints (two each, forty) until they are crafted; the wrench is gathered.", lead={"timeout": 3600, "plot": [36, 24, 48], "ground": 2}, live="playthrough")
out.update({
    "recipes": True,
    "load": [
        "game:rapidwater-*", "game:water-*", "game:waterwheel-*", "game:woodenaxle-*", "game:angledgears-*",
        "game:torch-basic-lit-up", "game:clay-fire", "game:rock-granite", "game:plank-*", "game:charcoal",
        "game:paper-parchment", "game:resin", "game:hammer-iron", "game:chisel-iron", "game:wrench-iron", "game:knife-generic-iron", "game:tongs",
        "game:sand-granite", "game:clay-blue", "game:anvil-*", "game:ingot-iron", "game:workitem-iron", "game:metalnailsandstrips-iron",
    ],
    "steps": P.steps,
    "seconds": 12,
    "record": {},
    "pack": pack,
})
json.dump(out, open(os.path.join(OUT, "play-castpipes.json"), "w"), indent=2)
