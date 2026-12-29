"""Writes canal-laying.json.

Usage: python3 -I canal-laying.py <setups dir> [<out dir>]; the out dir defaults to the setups dir.
"""
import json, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import steps as S

SET = sys.argv[1]
OUT = sys.argv[2] if len(sys.argv) > 2 else SET
C = "iiex:molten-canal-"


def lay(i, piece, cell, **kw):
    d = {"id": i, "code": C + piece, "at": cell}
    d.update(kw)
    return {"assemble": d}


def code(of, piece):
    return {"expect": {"at": S.at(of), "block": C + piece}}


def held(cell):
    return {"expect": {"at": cell, "member": "CellAmount", "min": 1}}


DESCRIPTION = (
    "The page's walk laid with a trowel in the off hand and a piece in the main hand, in survival. The pieces are "
    "crafted at the bench from the canal diagram drafted at the design table, and the trowel is granted until IG32t. On a granite floor "
    "a start is laid and its outlet stepped once to the next side, a straight is laid in line with it, a bend and a "
    "second straight follow, and a tap hangs on the end of the run. Further on a start is laid on a granite pier, two "
    "straights follow, and the slope runner is laid whole against the last, its drop one block above a second start "
    "laid below it, with a straight and a tap after that. A 40 u iron pour put into the upper start by a call of "
    "ReceiveLiquidMetal, in place of a crucible's pour, runs down the runner and reaches the lower tap. The floor is "
    "dug from under a laid straight and the straight keeps its turn and its place; a laid straight is broken by the "
    "world and its cell stands empty. A straight laid with nothing in the off hand is refused for want of the tool "
    "and its cell stays empty. Not covered: the pickaxe's break giving the piece back, which is live only and which "
    "no world break without a breaker drops; the world's break stands in for it."
)
FLOOR = "game:rock-granite"
D = {"medium": "game:charcoal", "parchment": "game:paper-parchment"}
steps = [
    S.fill(FLOOR, [0, 0, 5], [11, 0, 5]),
    S.place("table", "iiex:crafting-designtable-n", [6, 0, 9]),
    {"complete": {"of": "table"}},
    S.place("bench", "iiex:crafting-workbench-n", [10, 0, 9]),
    {"complete": {"of": "bench"}},
    S.craft("iiex:diagram-molten-canal", at=S.at("table"), with_=D),
    S.craft(C + "start-fire-s", 3, at=S.at("bench")),
    S.craft(C + "straight-fire-ns", 2, at=S.at("bench")),
    S.craft(C + "bend-fire-nw", 1, at=S.at("bench")),
    S.craft(C + "tap-fire-s", 2, at=S.at("bench")),
    S.craft(C + "slope-fire-n", 1, at=S.at("bench")),
    lay("s1", "start-fire-e", [0, 0, 1], steps=1),
    code("s1", "start-fire-e"),
    lay("l1", "straight-fire-we", [1, 0, 1]),
    code("l1", "straight-fire-we"),
    lay("b1", "bend-fire-ws", [2, 0, 1], arms="sw"),
    code("b1", "bend-fire-ws"),
    lay("l2", "straight-fire-ns", [2, 0, 2]),
    lay("t1", "tap-fire-n", [2, 0, 3], arms="n"),
    code("t1", "tap-fire-n"),
    {"assemble": {"code": C + "straight-fire-we", "at": [6, 0, 1], "bare": True, "fails": "exlib-handassembly-needstool"}},
    {"expect": {"at": [6, 0, 1], "block": "game:air"}},
    lay("s2", "start-fire-e", [0, 1, 5], steps=1),
    lay("u1", "straight-fire-we", [1, 1, 5]),
    lay("u2", "straight-fire-we", [2, 1, 5]),
    code("u1", "straight-fire-we"),
    code("u2", "straight-fire-we"),
    code("s2", "start-fire-e"),
    lay("s3", "start-fire-e", [12, 0, 5], steps=1),
    lay("r1", "slope-fire-w", [3, 1, 5], face="e"),
    lay("d1", "straight-fire-we", [13, 0, 5]),
    lay("t2", "tap-fire-w", [14, 0, 5], arms="w"),
    code("t2", "tap-fire-w"),
    {"dig": {"at": [1, -1, 1]}},
    code("l1", "straight-fire-we"),
    {"break": {"at": S.at("l2"), "by": "world"}},
    {"expect": {"at": [2, 0, 2], "block": "game:air"}},
]
out = S.head("canal-laying", DESCRIPTION, lead={"ground": 1}, between={"load": ["game:ingot-iron", FLOOR]})
out.update({
    "steps": steps,
    "seconds": 40,
    "steady": [30, 39],
    "during": [{"at": 1, "step": {"call": {"at": S.at("s2"), "method": "ReceiveLiquidMetal", "args": [{"stack": "game:ingot-iron"}, 40, 1577]}}}],
    "record": {"machines": {"s3": {"series": {"state": {"words": [{"when": {"member": "CellAmount", "equals": 0}, "word": "empty"}, "holding"]}, "below": {"sum": [{"at": [12, 0, 5], "member": "CellAmount"}, {"at": [13, 0, 5], "member": "CellAmount"}, {"at": [14, 0, 5], "member": "CellAmount"}], "unit": "u"}}}}},
    "checks": [{"id": "a", "says": "the pour put into the laid upper start runs down the laid runner and the lower run and tap hold it", "window": "steady", "always": {"series": "s3.below", "min": 1}}],
    "pack": S.pack("stacks", {
        "game:charcoal": 1, "game:paper-parchment": 1, "game:hammer-iron": 1, "game:burnedbrick-fire": 44, "game:mortar": 13, "game:clay-fire": 78,
    }, grants=[{"code": "iiex:trowel-iron", "count": 1, "until": "IG32t"}]),
})
with open(os.path.join(OUT, "canal-laying.json"), "w") as f:
    json.dump(out, f, indent=2)
    f.write("\n")
