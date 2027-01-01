"""Writes iron-grades.json.

Reads mill-line.json from the setups dir for the plant (breast wheel, main, rolling mill) it lays again.

Usage: python3 -I iron-grades.py <setups dir> [<out dir>]; the out dir defaults to the setups dir.
"""
import json, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import steps as S

SET = sys.argv[1]
OUT = sys.argv[2] if len(sys.argv) > 2 else SET
ML = json.load(open(os.path.join(SET, "mill-line.json")))["steps"]

MILL = S.at("mill")
SHEAR = S.at("shear")
TONGS = {"stack": "game:tongs"}
DECK = {"of": "mill", "cell": [0, 0, -1]}
TAKE = {"of": "mill", "cell": [0, 0, 1]}
SCREW = {"at": {"of": "mill", "cell": [-2, 1, 0]}, "control": "screwwest", "returns": True}
NEST = {"of": "shear", "cell": [-2, 0, 0]}
SHEAR_LEVER = {"of": "shear", "cell": [-1, 1, 0]}
OUT_CELL = {"of": "shear", "cell": [-2, 0, 0]}
SPEED = {"at": MILL, "network": "mpshaft", "member": "Speed"}


def mill_feed(**with_):
    """One pass: the piece laid on the input deck (a hot pile in hand-grid stack form when with_ names one, else the
    one the hand holds), the pass waited out and the piece taken off the output deck into the active slot."""
    d = {"at": DECK, "control": "decknorth", "offHand": TONGS, "keep": True, "returns": True}
    if with_:
        d["with"] = with_
    return [
        {"interact": d},
        {"expect": {"at": MILL, "member": "IsRolling", "equals": True}},
        {"wait": {"until": {"at": MILL, "member": "IsRolling", "equals": False}, "max": 90}},
        {"pickup": {"at": TAKE, "offHand": TONGS}},
        {"wait": {"seconds": 1}},
    ]


def shear_stroke():
    """One stroke of the shear on the pile in the active slot, once the flywheel has its speed back: the pile laid in the
    nest, the lever pulled and its heat set to the hollow fire's before the blades reach it."""
    return [
        {"wait": {"until": dict(SPEED, max=-3.0), "max": 60}},
        {"interact": {"at": NEST, "control": "nest", "offHand": TONGS, "returns": True}},
        {"interact": {"at": SHEAR_LEVER, "control": "clutch"}},
        {"set": {"at": SHEAR, "member": {"_tempC": 1100}}},
        {"wait": {"until": {"at": SHEAR, "member": "IsStroking", "equals": False}, "max": 60}},
    ]


def shear_cut(to):
    """One stroke of the shear, the square bar it cuts taken off the out cell into slot to and the pile left over back
    into the active slot."""
    return shear_stroke() + [
        {"select": {"slot": to}},
        {"pickup": {"at": OUT_CELL, "code": "iiex:squarebar", "offHand": TONGS}},
        {"select": {"slot": 0}},
        {"pickup": {"at": OUT_CELL, "code": "iiex:stock-pile4", "offHand": TONGS}},
    ]


def pile(slot, grade, **kw):
    return {"expect": dict({"slot": slot, "code": "iiex:stock-pile4", "grade": grade}, **kw)}


def wide_passes(pile_grade):
    """The pile laid hot across the wide set through its four passes, 1.5 twice then 1.0 twice, taken off as the
    plate; the gap is screwed down once between, and the last pass waits for the flywheel to have its speed back."""
    steps = [
        {"interact": {"at": MILL, "control": "rolls", "with": {"stack": "iiex:rollset-flatwide"}, "returns": True}},
        {"interact": dict(SCREW)},
        {"expect": {"at": MILL, "member": "RollGap", "equals": 1.5}},
    ]
    steps += mill_feed(stack="iiex:stock-pile4", temperature=1100, **({"grade": pile_grade} if pile_grade > 1 else {}))
    steps += mill_feed()
    steps += [{"interact": dict(SCREW, keep=True)}]
    steps += mill_feed()
    steps += [{"wait": {"until": dict(SPEED, max=-2.5), "max": 200}}]
    steps += mill_feed()
    return steps


PLANT_AT = next(i for i, st in enumerate(ML) if st.get("fill", {}).get("from") == [16, 2, 11])
MILL_FED = next(i for i, st in enumerate(ML) if st.get("insert", {}).get("stack") == "iiex:rollset-flatwide")
WATER_AT = next(i for i, st in enumerate(ML) if st.get("fill", {}).get("code", "").startswith("game:rapidwater-"))
WATER_END = next(i for i, st in enumerate(ML) if i > WATER_AT and "fill" not in st) + 2
steps = [dict(st) for st in ML[PLANT_AT:MILL_FED]]
steps += [
    {"insert": {"at": MILL, "stack": "iiex:rollset-grooved", "slot": 0}},
    {"expect": {"at": MILL, "member": "RollsRaised", "equals": False}},
]
steps += [dict(st) for st in ML[WATER_AT:WATER_END]]
steps += [
    {"place": {"id": "shear", "code": "iiex:forming-shear-n", "at": [13, 2, -1], "complete": "all"}},
    S.place("s8", "iiex:mpenergy-shaft-main-ns", [13, 2, 0]),
    {"insert": {"at": SHEAR, "stack": "iiex:shearblade-steel", "slot": 0}},
    {"wait": {"until": dict(SPEED, max=-2.0), "max": 200}},
    {"expect": {"at": SHEAR, "member": "ShaftFitted", "equals": True}},
    {"expect": {"at": SHEAR, "network": "mpshaft", "member": "Speed", "max": -2.0}},
]

# No. 1 merchant bar joined into a pile in the grid
steps += [
    S.craft("iiex:stock-pile4", recipe="iiex:four-bar pile, merchant bar",
            with_={"B": [{"code": "iiex:merchantbar"}] * 4}),
    pile(1, 1),
]
# Hot through the grooved set to the square bar's stage, which welds it to No. 2, then cut to four square bars
steps.append({"expect": {"at": MILL, "member": "IsConstructed", "equals": True}})
steps.append({"expect": {"at": MILL, "member": "DriveReversed", "equals": False}})
for n in range(4):
    steps += mill_feed(**({"stack": "iiex:stock-pile4", "temperature": 1100} if n == 0 else {}))
steps += [
    {"expect": {"slot": 0, "code": "iiex:stock-pile4", "grade": 2, "attribute": {"key": "stockThickness", "equals": 1.0}}},
]
for to in (3, 4):
    steps += shear_cut(to)
# The third stroke parts the last two bars
steps += shear_stroke()
for to in (5, 6):
    steps += [
        {"select": {"slot": to}},
        {"pickup": {"at": OUT_CELL, "code": "iiex:squarebar", "offHand": TONGS}},
    ]
steps += [{"select": {"slot": 0}}]
for slot in (3, 4, 5, 6):
    steps.append({"expect": {"slot": slot, "code": "iiex:squarebar", "grade": 2}})
# The four No. 2 square bars joined into a pile, which the wide set welds again to No. 3
steps += [
    S.craft("iiex:stock-pile4", recipe="iiex:four-bar pile, square bar",
            with_={"B": [{"code": "iiex:squarebar", "grade": 2}] * 4}),
    pile(2, 2),
]
steps += wide_passes(2)
steps += [{"expect": {"slot": 0, "code": "game:metalplate-iron", "grade": 3}}]
# A pickaxe head of the plate's grade crafted with a stick into the pickaxe
steps += [
    S.craft("game:pickaxe-iron",
            with_={"T": {"code": "game:pickaxehead-iron", "grade": 3}, "S": "game:stick"}),
    {"expect": {"slot": 7, "code": "game:pickaxe-iron", "grade": 3}},
]

mixed = [
    {"wait": {"until": dict(SPEED, max=-3.0), "max": 200}},
    S.craft("iiex:stock-pile4", recipe="iiex:four-bar pile, square bar",
            with_={"B": [{"code": "iiex:squarebar", "grade": 3}] * 3 + [{"code": "iiex:squarebar", "grade": 2}]}),
    pile(1, 2),
]
mixed += wide_passes(2)
mixed += [
    {"expect": {"slot": 0, "code": "game:metalplate-iron", "grade": 3}},
    {"select": {"slot": 0, "offHand": TONGS}},
    {"interact": {"at": [16, 2, 11], "offHand": TONGS}},
    {"select": {"slot": 1}},
    {"interact": {"at": [16, 2, 11]}},
    {"select": {"slot": 0}},
    {"interact": dict(SCREW, keys=["ctrl"])},
    {"interact": {"at": MILL, "control": "rolls", "with": {"stack": "iiex:rollset-grooved"}, "returns": True}},
    {"interact": {"at": [16, 2, 11]}},
]

out = S.head(
    "iron-grades",
    "Iron grades from merchant bar to a hafted pickaxe on the mill line of mill-line (breast wheel, coupling, flywheel,"
    " the main, the rolling mill) with a crop shear on the main past the mill. The file has no pack: the machines stand"
    " free and every stack the hand takes is given. Four plain merchant bars are crafted into a four-bar pile (No. 1,"
    " as the grid lays it); a hot pile is fed through four passes of the grooved set, which welds it to No. 2 at the"
    " first, and three strokes of the shear cut the pile to four square bars, each No. 2 as the shear carries the pile's grade. The four"
    " passes cool the pile under rolling heat and the line cannot carry a cold cut of its section, so each cut sets the pile"
    " under the blades to 1100 C, the stand-in for a reheat, once the flywheel has its speed back. Four"
    " of those are crafted into a pile (No. 2), a hot pile is fed through the wide set to the plate, which the second"
    " weld makes No. 3. A No. 3 pickaxe head, given because the harness"
    " loads no game smithing recipe to smith the plate by, is crafted with a stick into a No. 3 pickaxe."
    " A craft lays fresh stacks of its inputs, so the grade between two crafts is read by an expect on the stack the"
    " hand picks up at each stage, and the pile fed to a mill is given hot in place of the cold crafted one: the"
    " hollow fire's setups prove the heating. The variant mixed crafts three No. 3 square bars and one No. 2 into a"
    " pile (No. 2, the lowest of its inputs; the grid refuses a square bar under No. 2) and the wide set rolls it to a"
    " No. 3 plate: its weld raises the pile by one.",
    lead={"timeout": 600},
    between={"load": ["game:workitem-iron", "game:water-still-7"]},
)
out["steps"] = steps
out["seconds"] = 6
out["record"] = {"machines": {"mill": {"series": {
    "state": {"words": [{"when": {"member": "IsRolling", "equals": True}, "word": "rolling"}, "idle"]},
    "speed": {"network": "mpshaft", "member": "Speed", "unit": "rad/s"},
}}}}
out["variants"] = {"mixed": {"after": {"water": mixed}, "record": "iron-grades-mixed"}}
with open(os.path.join(OUT, "iron-grades.json"), "w") as f:
    json.dump(out, f, indent=2)
    f.write("\n")
