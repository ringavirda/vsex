"""Writes riveted-tuyere.json.

Usage: python3 -I riveted-tuyere.py <setups dir> [<out dir>]; the out dir defaults to the setups dir.
"""
import json, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import steps as S

SET = sys.argv[1]
OUT = sys.argv[2] if len(sys.argv) > 2 else SET

TUYERE = "iiex:riveted-tuyere"
# Each hearth with the index of the construction stage before its north tuyere.
CUPOLA = ("cupola", "iiex:furnace-cupolahearth-n", [8, 1, 4], 6)
COLDBLAST = ("coldblast", "iiex:furnace-coldblasthearth-n", [22, 1, 14], 2)


def stage(of, n):
    return {"expect": {"at": S.at(of), "member": "ExRightClickConstructable.CurrentCompletedStage", "equals": n}}


def tuyere(of, side):
    return {"expect": {"at": S.at(of), "member": "Tuyere" + side, "equals": "riveted"}}


steps = [
    S.fill("game:rock-granite", [0, 0, 0], [30, 0, 22]),
    S.place("table", "iiex:crafting-designtable-n", [0, 1, 0]),
    {"complete": S.at("table")},
    S.place("bench", "iiex:crafting-workbench-n", [3, 1, 0]),
    {"complete": S.at("bench")},
    S.craft("iiex:diagram-furnace-cupola", at=S.at("table"),
            with_={"medium": "game:charcoal", "parchment": "game:paper-parchment"}),
    S.craft(TUYERE, 4, at=S.at("bench")),
]
for of, code, cell, before in (CUPOLA, COLDBLAST):
    steps += [
        S.place(of, code, cell),
        {"complete": {"of": of, "to": before}},
        stage(of, before),
        S.interact(S.at(of), TUYERE, returns=True),
        stage(of, before + 1),
        tuyere(of, "North"),
        S.interact(S.at(of), TUYERE, returns=True),
        stage(of, before + 2),
        tuyere(of, "South"),
    ]

out = S.head(
    "riveted-tuyere",
    "Four riveted tuyeres riveted at the bench from iron plates and rivets under the cupola diagram, and set by hand in"
    " both furnaces that take them. A cupola hearth is raised to its tuyere bricks and a cold blast hearth to its second"
    " course; each then takes a north and a south tuyere from the hand, and both read riveted.",
    between={"load": ["game:metalplate-iron", "game:charcoal", "game:paper-parchment", "game:hammer-iron", "game:wrench-iron"]},
)
out.update({
    "steps": steps,
    "seconds": 6,
    "record": {},
    "pack": S.pack("stacks", {"game:metalplate-iron": 12, "game:charcoal": 1, "game:paper-parchment": 1,
                               "game:wrench-iron": 1},
                   grants=[{"code": "iiex:rivet", "count": 48, "until": "CL3d"},
                           {"code": "game:hammer-iron", "count": 1, "until": "IG32t"},
                           {"code": "iiex:trowel-iron", "count": 1, "until": "IG32t"}]),
})
with open(os.path.join(OUT, "riveted-tuyere.json"), "w") as f:
    json.dump(out, f, indent=2)
    f.write("\n")
