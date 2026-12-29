"""Writes charging-box.json.

Usage: python3 -I charging-box.py <setups dir> [<out dir>]; the out dir defaults to the setups dir.
"""
import json, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import steps as S

SET = sys.argv[1]
OUT = sys.argv[2] if len(sys.argv) > 2 else SET

BOX = "iiex:chargingbox"
PLACED = "iiex:chargingbox-placed"
TOP = "iiex:furnace-cupolatop-n"
STAGE = "ExRightClickConstructable.CurrentCompletedStage"
# The cupola hearth, the cell its top's door part stands in and the floor cell the box is set down on.
HEARTH = [6, 1, 5]
DOOR = [HEARTH[0] + 1, HEARTH[1] + 5, HEARTH[2]]
SPOT = [2, 0, 8]
BOXCELL = [SPOT[0], SPOT[1] + 1, SPOT[2]]
# The far shaft cell, which carries the gear; the near one stands on the support.
SHAFT = [3, 2, 2]
GEARED = [3, 2, 3]
RING = [2, 2, 3]


def holds(at, code):
    return {"expect": {"at": at, "block": code}}


def click(at, **kw):
    kw.setdefault("returns", True)
    return {"interact": {"at": at, **kw}}


def box(state):
    return holds(BOXCELL, f"{PLACED}-{state}-*")


def set_down():
    return {"use": {"at": SPOT, "face": "u", "with": {"stack": BOX}, "keys": ["sneak"], "seconds": 0}}


def stock():
    return click(BOXCELL, **{"with": {"stack": "game:coke", "count": 12}})


def lined(mid):
    """The bare course of the top mid lined with the trowel, on the brick south of the door."""
    brick = {"of": mid, "cell": [0, 0, 1]}
    out = []
    for slot, (code, count) in enumerate((("game:refractorybrick-fired-tier1", 6), ("game:mortar", 1)), 1):
        out += [{"select": {"slot": slot}}, click(brick, **{"with": {"stack": code, "count": count}}, keep=True)]
    return out + [{"select": {"slot": 0}},
                  {"use": {"at": brick, "face": "e", "with": {"stack": "iiex:trowel-iron"}, "seconds": 0}}]


def door(**kw):
    return click(S.at("top"), control="tunneldoor", **kw)


steps = [
    S.fill("game:rock-granite", [0, 0, 0], [13, 0, 12]),
    # Standing room level with the top part, east and south of the furnace.
    S.fill("game:rock-granite", [9, 1, 3], [10, 4, 8]),
    S.fill("game:rock-granite", [4, 1, 8], [8, 4, 9]),
    S.place("cupola", "iiex:furnace-cupolahearth-n", HEARTH),
    {"complete": {"of": "cupola"}},
    {"break": {"at": DOOR}},
    {"expect": {"drops": "declared"}},
    holds(DOOR, "game:air"),
    S.place("top", TOP, DOOR),
    {"complete": {"of": "top"}},
    *lined("top"),
    holds(DOOR, TOP),
    door(),
    {"expect": {"at": S.at("top"), "member": "IsOpen", "equals": True}},
    set_down(),
    box("empty"),
    stock(),
    box("loaded"),
    click(BOXCELL, keys=["sneak"]),
    box("empty"),
    stock(),
    box("loaded"),
    click(BOXCELL, keep=True),
    holds(BOXCELL, "game:air"),
    door(),
    {"wait": {"until": {"at": S.at("top"), "member": "TankCount", "equals": 0}, "max": 120}},
    set_down(),
    box("empty"),
    stock(),
    box("loaded"),
    {"break": {"at": BOXCELL, "take": True}},
    {"expect": {"drops": [{"code": BOX, "count": 1}], "exact": True}},
    holds(BOXCELL, "game:air"),
    S.fill("game:rock-granite", [3, 1, 2], [3, 1, 2]),
    S.place("near", "iiex:mpenergy-shaft-main-ns", SHAFT),
    S.place("geared", "iiex:mpenergy-shaft-main-ns", GEARED),
    {"fit": {"at": S.at("geared"), "stack": "iiex:linegear-21-main"}},
    holds(GEARED, "iiex:mpenergy-shaft-linegear21-ns"),
    holds(RING, "exlib:structurefiller*"),
    {"takeoff": {"at": S.at("geared")}},
    holds(GEARED, "iiex:mpenergy-shaft-main-ns"),
    holds(RING, "game:air"),
]

out = S.head(
    "charging-box",
    "The loose parts of the cupola and the shaft line, each set by hand: the top part that the raised furnace carries is"
    " broken off for what it holds, set on the shaft again and built course by course; the charging box is set down on"
    " the floor, filled, emptied back into the pack, filled again, taken up and tipped into the door, then set down and"
    " broken with its load; a 21 wheel is fitted on a main shaft cell and taken off with the crowbar. Live only: the"
    " harness has no player to break with.",
    live="player break",
)
out.update({"steps": steps, "seconds": 6, "record": {}})
with open(os.path.join(OUT, "charging-box.json"), "w") as f:
    json.dump(out, f, indent=2)
    f.write("\n")
