"""Writes play-castvalve.json.

Reads cast-pipes.json from the setups dir for the drawn pit and its canal, and lathe-belt.json for the shaft that
turns the lathe.

Usage: python3 -I play-castvalve.py <setups dir> [<out dir>]; the out dir defaults to the setups dir.
"""
import json, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import steps as S

SET = sys.argv[1]
OUT = sys.argv[2] if len(sys.argv) > 2 else SET
PIPES = json.load(open(os.path.join(SET, "cast-pipes.json")))
BELT = json.load(open(os.path.join(SET, "lathe-belt.json")))

# The pit and canal of cast-pipes, its pipe runs left out
layout = PIPES["layout"]
layout["layers"]["4"] = []
drawn = set("".join(row for rows in layout["layers"].values() for row in rows))
layout["legend"] = {k: v for k, v in layout["legend"].items() if k in drawn}

P = S.Plan()
add = P.add
def craft(out, times=None, **kw): add(S.craft(out, times, **kw))
def interact(pos, stack, **kw): add(S.interact(pos, stack, **kw))
def expect(**kw): add({"expect": kw})

BODY = "iiex:castvalvebody-main"
TURNED = BODY + "-turned"
FLASK = {"of": "flask"}
BENCH = {"of": "bench"}
PRESS = [6, 3, 0]
POUR = 1280 + 198
# Litres, under the 30 one capped cell holds at 1 atm
AIR = 10

craft("iiex:patternboard", 5)
add({"place": {"id": "table", "code": "iiex:crafting-designtable-n", "at": [3, 4, 3]}})
add({"complete": {"of": "table"}})
add({"place": {"id": "bench", "code": "iiex:crafting-workbench-n", "at": [7, 4, 3]}})
add({"complete": {"of": "bench"}})
for diagram in ("molten-smallflask", "pipe-fittings"):
    craft("iiex:diagram-" + diagram, at={"of": "table"}, with_={"medium": "game:charcoal", "parchment": "game:paper-parchment"})
add({"place": {"id": "flask", "code": "iiex:casting-floorflask-pit-n", "at": [5, 3, 1]}})
add({"complete": {"of": "flask"}})
craft("iiex:pattern-castvalvebodymain", at=BENCH)
craft("iiex:corebox-castvalvebodymain", at=BENCH)

# The lathe on its turning shaft
direct = BELT["variants"]["direct"]
for s in BELT["steps"]:
    i = s.get("place", {}).get("id")
    if i in direct["drop"]:
        continue
    add(direct["replace"].get(i, s) if i else s)
add({"wait": {"seconds": 2}})

LATHE = {"of": "lathe"}
def lathe(cell): return {"of": "lathe", "cell": cell}
interact(lathe([1, 1, -1]), "iiex:machinecutter-steel", control="cutter")


def body():
    """One body from green core to the turned piece."""
    craft("iiex:greensand", with_={"S": "game:sand-granite", "C": "game:clay-blue"})
    craft("iiex:greensandcore-castvalvebodymain")
    add({"advance": {"hours": 25}, "draws": {"iiex:greensandcore-castvalvebodymain": 1},
         "gives": {"iiex:drysandcore-castvalvebodymain": 1}})
    for click in S.ram(P.steps, FLASK):
        add(click)
    expect(at=FLASK, member="Sand", equals="Full")
    interact(PRESS, "iiex:pattern-castvalvebodymain")
    expect(at=FLASK, member="Pressed", equals=1)
    interact(PRESS, "iiex:drysandcore-castvalvebodymain")
    expect(at=FLASK, member="Cores", equals=1)
    add({"repeat": {"until": {"at": FLASK, "member": "BEBehaviorMoltenCell.CellAmount", "equals": POUR}, "max": 120,
                    "steps": [{"call": {"at": {"of": "start"}, "method": "ReceiveLiquidMetal",
                                        "args": [{"stack": "iiex:ingot-castiron"}, 100, 1585]}}, {"wait": 1}]}})
    add({"repeat": {"until": {"at": FLASK, "member": "BEBehaviorMoltenCell.IsHardened", "equals": True}, "max": 60,
                    "steps": [{"advance": {"hours": 1}}]}})
    add({"interact": {"at": FLASK, "keep": True, "returns": True}, "gives": {BODY: 1}})
    add({"repeat": {"until": {"at": {"of": "start"}, "member": "IsHardened", "equals": True}, "max": 60,
                    "steps": [{"advance": {"hours": 1}}]}})
    for cell in ({"of": "start"}, [1, 3, 1], [2, 3, 1], [3, 3, 1], [4, 3, 1]):
        interact(cell, "game:chisel-iron", offHand={"stack": "game:hammer-iron"})

    interact(lathe([0, 1, 0]), BODY, control="chuck")
    expect(at=LATHE, member="_piece", equals=BODY)
    add({"interact": {"at": LATHE, "control": "turret", "seconds": 8, "returns": True}})
    expect(at=LATHE, member="_piece", equals=TURNED)
    add({"interact": {"at": lathe([0, 1, 0]), "control": "chuck", "returns": True}})
    expect(at=LATHE, member="_piece", equals="")


def valve(tier, x, z):
    """Crafts a valve at the bench, fits it between two capped straights of tier, opens and shuts it, puts air
    into the western straight and opens it again. A placed valve is shut."""
    craft("iiex:pipe-cast-valve-sn-u", at=BENCH)
    straight = "iiex:pipe-%s-straight-we" % tier
    west, mid, east = [x, 4, z], [x + 1, 4, z], [x + 2, 4, z]
    for i, cell in ((tier + "-west", west), (tier + "-east", east)):
        add({"place": {"id": i, "code": straight, "arms": "ew", "at": cell}})
    v = tier + "-valve"
    add({"place": {"id": v, "code": "iiex:pipe-cast-valve-we-u", "arms": "ew", "turn": "u", "at": mid}})
    add({"cap": {"at": west, "face": "w"}})
    add({"cap": {"at": east, "face": "e"}})

    def joined(is_open):
        expect(at={"of": v}, member="IsOpen()", equals=is_open)
        expect(at=west, network="pipe", member="Nodes.Count", equals=3 if is_open else 1)
        expect(at=east, network="pipe", member="Nodes.Count", equals=3 if is_open else 1)

    def holds(cell, litres):
        expect(at=cell, network="pipe", member="State.Volume", equals=litres)

    def empty(cell):
        expect(at=cell, network="pipe", member="State", equals="")

    def turn(is_open):
        add({"interact": {"at": {"of": v}, "control": "handwheel", "returns": True}})
        joined(is_open)

    joined(False)
    turn(True)
    turn(False)
    add({"call": {"at": west, "method": "TryProduce", "args": [AIR, 20, "Air", 1, False]}})
    add({"wait": {"seconds": 3}})
    holds(west, AIR)
    empty(east)
    turn(True)
    holds(west, AIR)
    holds(east, AIR)

body()
valve("cast", 0, 4)
body()
valve("riveted", 0, 8)

setup = S.head(
    "play-castvalve",
    "The cast valve from its pattern to a working stop. The pipe fittings diagram is drafted at the design table and "
    "the bench carves the valve body's pattern and core box. A green core is rammed and left a day to dry; the pit "
    "flask, drawn as a dug pit with a canal run to its launder face, is rammed full, pressed, cored and poured. The "
    "body is shaken out, its seat is cut on a turning lathe with the feed held, and the valve is finished at the bench "
    "with the wheel, the brass bush, the spindle and the bolts. It is bolted between two cast straights with capped "
    "far ends, opened and shut at the handwheel; air put into the western straight stays on that side until the "
    "valve is opened again. A second is made the same way and fitted between two riveted straights. Stand-ins: the "
    "iron is poured at the canal start by its receive call; the air is put in by the western straight's produce call; the harness's hotbar does not age items, so the day the "
    "green core dries is accounted by the advance step's draws and gives; the pit is drawn, not dug; the bush, "
    "spindle rod, handwheel, bolts, lathe cutter, straights and pipe caps are given already made.",
    between={"load": PIPES["load"], "seconds": PIPES["seconds"]})
setup["layout"] = layout
setup["pack"] = S.pack("stacks", {
    "game:charcoal": 2, "game:paper-parchment": 2, "game:plank-oak": 20, "game:resin": 5, "game:hammer-iron": 1,
    "game:wrench-iron": 1, "game:chisel-iron": 1, "game:knife-generic-iron": 1, "game:sand-granite": 48,
    "game:clay-blue": 6,
}, grants=[
    {"code": code, "count": count, "until": until}
    for code, count, until in (
        ("iiex:trowel-iron", 1, "IG32t"), ("iiex:bevelgear", 2, "CL1"),
        ("iiex:machinecutter-steel", 1, "CL1"), ("iiex:handwheel", 2, "CL1"), ("iiex:bush-brass", 2, "I4a"),
        ("iiex:turnedrod-iron", 2, "CL1"), ("iiex:bolt", 18, "CL1"), ("iiex:pipecap-cast", 2, "CC4b"),
        ("iiex:pipecap-riveted", 2, "CC4b"), ("iiex:pipe-cast-straight-ns", 2, "CC4b"),
        ("iiex:pipe-riveted-straight-ns", 2, "CC4b"),
    )
])
setup["steps"] = P.steps
setup["record"] = {}
json.dump(setup, open(os.path.join(OUT, "play-castvalve.json"), "w"), indent=2)
open(os.path.join(OUT, "play-castvalve.json"), "a").write("\n")
