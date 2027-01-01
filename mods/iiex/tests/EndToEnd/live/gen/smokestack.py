"""Writes smokestack-8.json, smokestack-9.json, smokestack-16.json, smokestack-roof.json and hollow-fire-flue.json.

Usage: python3 -I smokestack.py <setups dir> [<out dir>]; the out dir defaults to the setups dir.
"""
import json, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import steps as S

SET = sys.argv[1]
OUT = sys.argv[2] if len(sys.argv) > 2 else SET

BRICK = "game:claybricks-good-fire"
BOARD = "game:planks-oak-ud"
HAMMER = {"stack": "game:hammer-iron"}
IRONS = {"b": "iiex:band-thin", "h": "iiex:hoop-thin", "B": "iiex:band", "H": "iiex:hoop"}
# The intake's cell; the column stands one cell south of it, the first ironed course three cells up.
X, Y, Z = 8, 1, 4
FOOT = Y + 3
STACK = S.at("stack")


def ring(y):
    """Returns the eight cells round the column at height y, the north-west corner first."""
    return [[X + c, y, Z + r] for r in range(3) for c in (-1, 0, 1) if (c, r) != (0, 1)]


def base():
    """Returns the 32 cells of the pad and the base, the intake's left out."""
    pad = [[X + c, Y - 1, Z + r] for r in range(3) for c in (-1, 0, 1)]
    return pad + [at for y in range(Y, FOOT) for at in ring(y) if at != [X, Y, Z]]


def lay(cells, by_hand=False, late=False):
    """Returns the steps that lay a brick in every cell, drawn from the pack when by_hand.

    late: the cells are laid on a standing stack, so each fill tells its neighbours.
    """
    if by_hand:
        return [{"place": {"code": BRICK, "at": at}} for at in cells]
    steps = [S.fill(BRICK, at, at) for at in cells]
    for step in steps if late else []:
        step["fill"]["update"] = True
    return steps


def iron(course, letter, **kw):
    """Returns the step that sets the iron of a letter of IRONS on a course, counted from 0; kw goes into the use."""
    return {"use": {"at": ring(FOOT + course)[0], "with": {"stack": IRONS[letter]}, "offHand": HAMMER, "seconds": 0, **kw}}


def shaft(irons, by_hand=False):
    """Returns the steps that lay one course a letter of irons and set its iron."""
    out = []
    for course, letter in enumerate(irons):
        out += lay(ring(FOOT + course), by_hand) + [iron(course, letter)]
    return out


def reads(member, value):
    """Returns the step expecting a member of the stack to equal value."""
    return {"expect": {"at": STACK, "member": member, "equals": value}}


def tells(key):
    """Returns the step expecting the line of a lang key in the intake's info."""
    return {"expect": {"at": STACK, "info": {"lang": "iiex:smokestack-" + key}}}


def draws(courses):
    """Returns the steps that wait some ticks and expect the stack to draw at so many courses."""
    return [{"wait": 10}, reads("Draws", True), reads("Courses", courses), reads("Draught.Courses", courses)]


def stands(course, code):
    """Returns the step expecting the north side's middle brick of a course to be code."""
    return {"expect": {"at": [X, FOOT + course, Z], "block": code}}


def broken(cell):
    """Returns the step in which the player breaks the block in a cell."""
    return {"break": {"at": cell}}


FLOOR = S.fill("game:rock-granite", [X - 4, Y - 1, Z - 2], [X + 4, Y - 1, Z - 1])
FRONT = S.fill(BRICK, [X, Y, Z - 1], [X, Y, Z - 1])
INTAKE = S.place("stack", "iiex:smokestack-intake-fire-n", [X, Y, Z])


def write(name, description, steps, courses, pack, machines=None, live="player break"):
    """Writes one setup whose stack draws at so many courses at its end; machines are recorded beside the stack, live
    says why the harness does not run it."""
    out = S.head(name, description, lead={"timeout": 1200}, live=live,
                 between={"load": [BRICK, BOARD, "game:hammer-iron"]})
    out.update({
        "steps": steps,
        "seconds": 6,
        "record": {"machines": {"stack": {"series": {
            "state": {"words": [{"when": {"member": "Draws", "equals": True}, "word": "drawing"}, "still"]},
            "formed": {"when": {"at": STACK, "member": "StructureComplete", "equals": True}, "then": 1, "else": 0, "unit": "u"},
            "courses": {"member": "Courses", "unit": "u"},
            "draught": {"member": "Draught.Courses", "unit": "u"},
        }}, **(machines or {})}},
        "checks": [
            {"id": "formed", "says": "the stack stands whole", "window": "steady",
             "always": {"series": "stack.formed", "equals": 1}},
            {"id": "height", "says": "the stack draws at its %d courses" % courses, "window": "steady",
             "always": {"series": "stack.draught", "equals": courses}},
        ],
        "pack": pack,
    })
    with open(os.path.join(OUT, name + ".json"), "w") as f:
        json.dump(out, f, indent=2)
        f.write("\n")


def irons(**counts):
    """Returns the grants of so many irons, each by its letter of IRONS."""
    return [{"code": IRONS[k], "count": n, "until": "BANDHORN"} for k, n in counts.items()]


SIDE = [X + 1, Y + 1, Z + 1]
write(
    "smokestack-8",
    "The least smoke stack as a player builds it, its whole bill paid. The diagram is drafted at the design table, the"
    " intake made from it at the workbench of one iron rod, one fired brick and one mortar, and set down. Thirty-two bricks are laid"
    " in the pad and the base and sixty-four in eight courses round the open column, each course hooped with a thin"
    " hoop. At seven courses the intake says how many are missing; at eight the stack stands whole and draws, nothing"
    " joined. A brick broken out of the base stops it, and laid again it draws. The table and the bench are"
    " those of play-stations. Granted: the eight thin hoops.",
    [
        S.place("table", "iiex:crafting-designtable-n", [0, 0, 8]), {"complete": {"of": "table"}},
        S.place("bench", "iiex:crafting-workbench-n", [3, 0, 8]), {"complete": {"of": "bench"}},
        S.craft("iiex:diagram-smokestack", at=S.at("table"),
                with_={"medium": "game:charcoal", "parchment": "game:paper-parchment"}),
        S.craft("iiex:smokestack-intake-fire-n", at=S.at("bench")),
        FLOOR, FRONT,
    ]
    + lay(base(), by_hand=True) + [INTAKE] + shaft("hhhhhhh", by_hand=True)
    + [{"wait": 3}, reads("StructureComplete", False), tells("courses")]
    + lay(ring(FOOT + 7), by_hand=True) + [iron(7, "h")] + draws(8) + [tells("height"), tells("nothing")]
    + [broken(SIDE), {"wait": 3}, reads("Draws", False), tells("bricks")] + lay([SIDE], by_hand=True) + draws(8),
    8,
    S.pack("all", {
        "game:hammer-iron": 1, "game:charcoal": 1, "game:paper-parchment": 1, "game:rod-iron": 1,
        "game:burnedbrick-fire": 1, "game:mortar": 1, BRICK: 97,
    }, after={"iiex/setups/play-stations": 1}, grants=irons(h=8)),
)

NINTH = ring(FOOT + 8)
write(
    "smokestack-9",
    "A standing smoke stack of eight small-banded courses is raised by one. While the ninth course is bare the stack"
    " goes on drawing at eight and the intake says so; with its small band the ninth counts, and the head goes from the"
    " eighth course to the ninth. A brick broken out of the ninth takes the stack back to eight without stopping it;"
    " laid and banded again it draws at nine.",
    [FLOOR, FRONT] + lay(base()) + [INTAKE] + shaft("bbbbbbbb") + draws(8) + [stands(7, "iiex:bandedbrick-head-fire-n")]
    + lay(NINTH, late=True) + draws(8) + [tells("next"), stands(7, "iiex:bandedbrick-thin-fire-n"), iron(8, "b")] + draws(9)
    + [stands(8, "iiex:bandedbrick-head-fire-n"), stands(7, "iiex:bandedbrick-thin-fire-n"), broken(NINTH[0])]
    + draws(8) + lay(NINTH[:1], late=True) + [iron(8, "b")] + draws(9),
    9,
    S.pack("stacks", {"game:hammer-iron": 1}, grants=irons(b=10)),
)

FLUE = [X - 1, Y + 1, Z + 1]
END = [X - 2, Y + 1, Z + 1]
OVER = ring(FOOT + 16)
write(
    "smokestack-16",
    "The highest smoke stack: six wide banded courses and ten thin-hooped ones over them, the first of these the steps."
    " A brick flue stands in the base's west side at the hoods' height. While it opens on the air the intake names"
    " its open block; with a brick against it nothing is joined. A seventeenth course is laid, its hoop is refused and kept,"
    " and the stack goes on drawing at sixteen. The player breaks a brick of it, which changes nothing.",
    [FLOOR, FRONT] + lay([at for at in base() if at != FLUE]) + [INTAKE]
    + [S.place("flue", "iiex:flue-straight-fire-we", FLUE)] + shaft("BBBBBBhhhhhhhhhh") + draws(16)
    + [stands(5, "iiex:bandedbrick-face-fire-n"), stands(6, "iiex:hoopedbrick-step-fire-n"),
       stands(7, "iiex:hoopedbrick-thin-fire-n"), tells("openend-west"), reads("Draught.OpenSides.Count", 1)]
    + lay([END]) + draws(16) + [reads("Draught.OpenSides.Count", 0), tells("nothing")]
    + lay(OVER, late=True) + [iron(16, "h", keep=True), {"expect": {"code": "iiex:hoop-thin", "count": 1}}] + draws(16)
    + [broken(OVER[0])] + draws(16),
    16,
    S.pack("stacks", {"game:hammer-iron": 1}, grants=irons(B=6, h=11)),
)

# The roof lies level with the fourth course, on the walls' side of the shaft closed against it.
ROOF = FOOT + 3
CAP = [X, FOOT + 8, Z + 1]
roof = [
    S.fill(BOARD, [X - 3, ROOF, Z - 2], [X + 3, ROOF, Z - 1]), S.fill(BOARD, [X - 3, ROOF, Z + 3], [X + 3, ROOF, Z + 4]),
    S.fill(BOARD, [X - 3, ROOF, Z], [X - 2, ROOF, Z + 2]), S.fill(BOARD, [X + 2, ROOF, Z], [X + 3, ROOF, Z + 2]),
]
write(
    "smokestack-roof",
    "A square smoke stack of eight courses that passes a flat board roof. Its fourth course is laid and the roof closed"
    " round it on all four sides before the band goes on: the band takes the ring alone, and the wide course fills its"
    " cells against the boards. The steps follow in the open, then small bands and the head. A board laid over the"
    " column stops the draught and the intake says so; broken away by the player, the stack draws again.",
    [FLOOR, FRONT] + lay(base()) + [INTAKE] + shaft("BBB") + lay(ring(ROOF)) + roof + [iron(3, "B")]
    + [stands(3, "iiex:bandedbrick-face-fire-n"), {"expect": {"at": [X, ROOF, Z - 1], "block": BOARD}}]
    + [s for c, k in enumerate("bbbb", 4) for s in lay(ring(FOOT + c)) + [iron(c, k)]] + draws(8)
    + [stands(3, "iiex:bandedbrick-face-fire-n"), stands(4, "iiex:bandedbrick-step-fire-n"),
       stands(5, "iiex:bandedbrick-thin-fire-n"), stands(7, "iiex:bandedbrick-head-fire-n"), S.fill(BOARD, CAP, CAP),
       {"wait": 3}, reads("Draws", False), tells("covered"), broken(CAP)] + draws(8),
    8,
    S.pack("stacks", {"game:hammer-iron": 1}, grants=irons(B=4, b=4)),
)

# The fire stands west of the stack, its hood's back against the first cell of the run in the base's west side.
FIRE = S.at("fire")
FX, FZ = X - 6, Z + 2
BEHIND = [FX, Y + 1, FZ - 1]
RUN = [[x, Y + 1, Z + 1] for x in range(FX, X)]
FUEL, LEVER, OPENING = [FX, Y, FZ + 1], [FX + 1, Y, FZ + 1], [FX, Y - 1, FZ + 1]
REFIT = "iiex:diagram-furnace-hollowfire-flue"


def fire(member, value):
    """Returns the step expecting a member of the fire to equal value."""
    return {"expect": {"at": FIRE, "member": member, "equals": value}}


def fire_tells(key, control=None):
    """Returns the step expecting the line of a lang key in the fire's info, or in that of one control."""
    aim = {"at": OPENING, "control": control} if control else {"at": FIRE}
    return {"expect": {**aim, "info": {"lang": "iiex:hollowfire-" + key}}}


def carry(slot, code, count):
    """Returns the steps that leave a stack in a hotbar slot."""
    ground = [X - 4, Y - 1, Z - 2]
    return [{"select": {"slot": slot}},
            {"interact": {"at": ground, "with": {"stack": code, "count": count}, "face": "u", "keep": True}}]


def tool(code, **kw):
    """Returns the steps that click the fire's body with a tool in hand, the first slot's."""
    return [{"select": {"slot": 0}}, S.interact(FIRE, code, **kw), {"wait": 1}]


def door():
    """Returns the step that opens the door of the cleaning opening or shuts it."""
    return {"interact": {"at": OPENING, "control": "stopping"}}


def nudge(at):
    """Returns the step that lays a stone and tells the cells beside it, as the harness tells none by itself."""
    return {"fill": {"code": "game:rock-granite", "from": at, "to": at, "update": True}}


def close(face):
    """Returns the step in which the trowel closes a side of the run's first flue, the junction."""
    return {"use": {"at": RUN[0], "with": {"stack": "iiex:trowel-iron"}, "face": face, "seconds": 0}}


def reopen(face):
    """Returns the step in which a hammer opens a closed side of that junction."""
    return {"interact": {"at": RUN[0], "with": {"stack": "game:hammer-iron"}, "face": face, "returns": True}}


def junction(open_sides):
    """Returns the step expecting the run's first flue to be the junction open on these sides."""
    return {"expect": {"at": RUN[0], "block": "iiex:flue-junction-fire-" + open_sides}}


def holds(code, count):
    """Returns the step expecting so many of a code over the hotbar."""
    return {"expect": {"code": code, "count": count}}


write(
    "hollow-fire-flue",
    "A finished hollow fire stands beside a finished smoke stack of eight courses, a brick flue laid from the stack's"
    " base to behind the fire, every block by hand with the trowel in the off hand. The last block is a junction,"
    " laid open on all six sides, and the trowel closes the four the run does not use. The flue ends open there and the stack names the open block. The fire's flue is marked"
    " with its diagram, drafted at the design table, and paid by hand in its three stages: the mouth with the chisel,"
    " the hood with the trowel, the irons with the wrench. The flue joins when the irons are on and not before. The"
    " cleaning door is opened, the fire is lit and has the stack's full draught; shut it has"
    " none, and open again it has it back. A hammer opens the junction's top, which takes the draught until the trowel closes it again. The trowel closes the junction's side toward the stack by mistake and"
    " the draught is gone, the hammer opens it and the draught is back. The coke burns out, and the flue comes off stage by stage with the same tools:"
    " the rods, the bolts and the bricks come back, the clay does not, and the run is open again. Granted: the trowel,"
    " the rods, the bolts and the thin bands.",
    [S.place("table", "iiex:crafting-designtable-n", [0, 0, 11]), {"complete": {"of": "table"}},
     S.craft(REFIT, at=S.at("table"), with_={"medium": "game:charcoal", "parchment": "game:paper-parchment"}),
     FLOOR, FRONT] + lay([at for at in base() if at != RUN[-1]]) + [INTAKE]
    + [S.place("flue%d" % i, "iiex:flue-" + ("straight-fire-we" if i else "junction-fire-neswud"), at)
       for i, at in enumerate(RUN)] + [close(f) for f in "nwud"] + [junction("es")] + shaft("bbbbbbbb")
    + [S.place("fire", "iiex:furnace-hollowfire-n", [FX, Y - 1, FZ]), {"complete": {"of": "fire"}}] + draws(8)
    + [tells("openend-west"), fire("HasFlue", False)]
    + tool(REFIT) + carry(1, "game:clay-fire", 3) + tool("game:chisel-iron", offHand=HAMMER)
    + [holds("game:clay-fire", 2)]
    + carry(2, "game:refractorybrick-fired-tier1", 8) + tool("iiex:trowel-iron")
    + carry(3, "game:rod-iron", 4) + carry(4, "iiex:bolt", 1)
    + [fire("HasFlue", False), nudge([FX, Y + 1, FZ - 2]), {"wait": 10}, tells("openend-west")]
    + tool("game:wrench-iron")
    + [fire("HasFlue", True), nudge([FX, Y + 1, FZ - 2]), {"wait": 10}, {"expect": {"at": BEHIND, "block": "iiex:flue-junction-fire-es"}},
       reads("Draught.OpenSides.Count", 0), tells("forges"), fire("OnStack", True), fire_tells("stack-stopped"),
       fire_tells("stopping-in", "stopping"),
       {"interact": {"at": LEVER, "control": "leverE"}}, {"wait": 1},
       {"repeat": {"times": 4, "steps": [{"interact": {"at": FUEL, "control": "fuel", "with": {"stack": "game:coke", "count": 1}}}]}},
       door(), {"wait": 1}, fire("StoppingOut", True), fire_tells("stopping-out", "stopping"),
       {"ignite": {"at": FUEL, "control": "fuel"}}, {"wait": 10}, fire("Lit", True), fire("StackShare", 1),
       fire_tells("stack-share"), tells("fires"),
       door(), {"wait": 5}, fire("StoppingOut", False), fire("X", 0), fire_tells("stack-stopped"),
       door(), {"wait": 5}, fire("StoppingOut", True), fire("StackShare", 1), fire_tells("stack-share"),
       reopen("u"), {"wait": 10}, junction("esu"), fire("OnStack", False), fire("StackShare", 0), fire_tells("stack-open"),
       tells("openend-west"), reads("Draught.Fires.Count", 0),
       close("u"), {"wait": 10}, junction("es"), fire("StackShare", 1), fire_tells("stack-share"),
       close("e"), {"wait": 10}, junction("s"), fire("StackShare", 0), fire_tells("stack-none"),
       reopen("e"), {"wait": 10}, junction("es"), fire("StackShare", 1), fire_tells("stack-share")]
    + tool("game:wrench-iron", keys=["sneak"]) + [fire("HasFlue", True)]
    + [{"advance": {"hours": 12}}, {"wait": 5}, fire("Lit", False), fire("Coke", 0)]
    + tool("game:wrench-iron", keys=["sneak"])
    + [holds("game:rod-iron", 4), holds("iiex:bolt", 1), fire("HasFlue", False), fire("StoppingOut", True)]
    + tool("iiex:trowel-iron", keys=["sneak"]) + [holds("game:refractorybrick-fired-tier1", 8)]
    + tool("game:chisel-iron", keys=["sneak"], offHand=HAMMER)
    + [nudge([FX, Y + 2, FZ - 1]), {"wait": 10}, tells("openend-west"), fire("IsWorking", True)],
    8,
    S.pack("stacks", {
        "game:hammer-iron": 1, "game:wrench-iron": 1, "game:chisel-iron": 1, "game:charcoal": 1,
        "game:paper-parchment": 1, "game:clay-fire": 3, "game:refractorybrick-fired-tier1": 8, "game:coke": 4,
    }, grants=irons(b=8) + [
        {"code": "iiex:trowel-iron", "count": 1, "until": "IG32t"}, {"code": "game:rod-iron", "count": 4, "until": "PLR"},
        {"code": "iiex:bolt", "count": 1, "until": "CL1"},
    ]),
    {"fire": {"series": {
        "state": {"words": [{"when": {"member": "Lit", "equals": True}, "word": "lit"}, "unlit"]},
        "flue": {"when": {"at": FIRE, "member": "HasFlue", "equals": True}, "then": 1, "else": 0, "unit": "u"},
        "share": {"member": "StackShare", "unit": "u"},
    }}},
    live=None,
)
