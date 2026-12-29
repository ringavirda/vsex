"""Writes play-kiln.json.

The calcining kiln of calcining-kiln-build, laid and banded at the player's cost from play-kiln-foundry's castings,
then worked as calcining-kiln-right and calcining-kiln-flint-right work it.

Usage: python3 -I play-kiln.py <setups dir> [<out dir>]; the out dir defaults to the setups dir.
"""
import json, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import steps as S

SET = sys.argv[1]
OUT = sys.argv[2] if len(sys.argv) > 2 else SET

P = S.Plan()
add = P.add
def place(i, code, at, **kw): add(S.place(i, code, at, **kw))
def craft(out, times=None, **kw): add(S.craft(out, times, **kw))

KILN, FLOOR, HOPPER = S.at("kiln"), S.at("floor"), S.at("hopper")
DIAGRAM_WITH = {"medium": "game:charcoal", "parchment": "game:paper-parchment"}
SHOVEL = {"stack": "game:shovel-iron"}
EYE = "iiex:furnace-kilneye-left-n"
# The eye whose column takes a whole hopper load, and the charge pile it is drawn from.
DRAW_EYE, DRAW_STAND, DRAW_PILE = [4, 1, 3], [4, 0, 0], [4, 1, 4]
DRAW_SLOT = 8
BANDS = ([3, 0, 4], [3, 1, 3], [7, 1, 3], [3, 1, 6], [7, 1, 6], [3, 2, 3])
LAST_BAND = [3, 3, 3]
HOOPS = ([3, 4, 3], [3, 5, 3])
# Stand cell, eye cell clicked, face clicked, the eye block that results.
EYES = (
    ([4, 0, 10], [3, 1, 7], "e", [4, 1, 7], "iiex:furnace-kilneye-left-s"),
    ([5, 0, 10], [4, 1, 7], "e", [5, 1, 7], "iiex:furnace-kilneye-right-s"),
    ([6, 0, 10], [7, 1, 7], "w", [6, 1, 7], "iiex:furnace-kilneye-right-s"),
    ([6, 0, 0], [7, 1, 3], "w", [6, 1, 3], "iiex:furnace-kilneye-left-n"),
    ([5, 0, 0], [6, 1, 3], "w", [5, 1, 3], "iiex:furnace-kilneye-right-n"),
    ([4, 0, 0], [5, 1, 3], "w", [4, 1, 3], "iiex:furnace-kilneye-right-n"),
    ([0, 0, 5], [3, 1, 4], "s", [3, 1, 5], "iiex:furnace-kilneye-left-w"),
    ([10, 0, 5], [7, 1, 4], "s", [7, 1, 5], "iiex:furnace-kilneye-right-e"),
)
ORE, FLINT, COAL = "game:crushed-iron", "game:flint", "game:ore-bituminouscoal"
ORE_UNITS, FLINT_UNITS, COAL_UNITS = 36, 27, 2
ORE_GRADE, FLINT_GRADE = "iiex:beddingfloor-kiln-right", "iiex:beddingfloor-kiln-flint-right"
ROASTED, CALCINED = "iiex:roasted-ironstone", "game:calcined-flint"

def expect(at, member, value, key="equals"):
    add({"expect": {"at": at, "member": member, key: value}})

def bed_and_charge(burden, units, grade):
    """Beds units of burden under the coal on the floor, digs it as kiln charge and drops it in the top hopper; the
    hopper is emptied into the shaft over an hour."""
    for stack, count in ((burden, units), (COAL, COAL_UNITS)):
        add({"interact": {"at": FLOOR, "control": "bed", "with": {"stack": stack, "count": count}, "keys": ["ctrl"], "returns": True}})
    expect(FLOOR, "Bed.KilnGradeKey", grade)
    add({"break": {"at": {"of": "floor", "cell": [1, 0, 1]}, "with": SHOVEL, "take": True}})
    add({"expect": {"drops": [{"code": "iiex:kilncharge", "count": units}]}})
    add({"expect": {"code": "iiex:kilncharge", "count": units}})
    add({"select": {"code": "iiex:kilncharge"}})
    add({"interact": {"at": HOPPER, "face": "u", "keys": ["ctrl"], "returns": True}})
    expect(HOPPER, "TankCount", units)
    add({"advance": {"hours": 1}})
    add({"wait": {"seconds": 3}})
    expect(HOPPER, "TankCount", 0)
    expect(KILN, "ShaftChargeUnits", units)

def light():
    """Lights the draw eye's column with its door open."""
    add({"stand": {"at": DRAW_STAND}})
    expect(DRAW_EYE, "MainOpen", True)
    add({"ignite": {"at": DRAW_EYE}})
    expect(KILN, "LitColumns", 1)

def draw(rounds):
    """Draws the draw eye's pile by shovel until the shaft is empty, at most rounds times."""
    add({"select": {"slot": DRAW_SLOT}})
    add({"repeat": {"until": {"at": KILN, "member": "ShaftChargeUnits", "equals": 0}, "max": rounds,
                    "steps": [{"break": {"at": DRAW_PILE, "with": SHOVEL, "take": True}}]}})
    expect(KILN, "ShaftChargeUnits", 0)

place("table", "iiex:crafting-designtable-n", [12, 0, 3])
add({"complete": S.at("table")})
place("bench", "iiex:crafting-workbench-n", [15, 0, 3])
add({"complete": S.at("bench")})
place("anvil-bench", "game:anvil-iron", [12, 0, 8])
for dg in ("furnace-kiln", "hopper-top", "ore-beddingfloor"):
    craft("iiex:diagram-" + dg, at=S.at("table"), with_=DIAGRAM_WITH)
craft("iiex:furnace-kilncore-fire-n", at=S.at("bench"))
craft(EYE, 8, at=S.at("bench"))
craft("iiex:furnace-kilncone")
craft("iiex:furnace-kilnhead")
craft("iiex:hopper-top-fire", at=S.at("bench"), recipe="iiex:top hopper (fire brick)")
craft("iiex:ore-beddingfloor-cream-n", at=S.at("bench"))
for out in ["iiex:band"] * 7 + ["iiex:hoop-thin"] * 2:
    add({"interact": {"at": S.at("anvil-bench"), "with": {"stack": "game:ingot-iron", "temperature": 1100}, "keys": ["sneak"], "returns": True}})
    add({"call": {"at": S.at("anvil-bench"), "method": "Smith", "args": [out]}})

place("kiln", "iiex:furnace-kilncore-fire-n", [5, 0, 5])
expect(KILN, "StructureComplete", False)
expect(KILN, "State", "Idle", "matches")
for cell in BANDS:
    add({"use": {"at": cell, "with": {"stack": "iiex:band"}, "offHand": {"stack": "game:hammer-iron"}, "seconds": 0}})
for cell in HOOPS:
    add({"use": {"at": cell, "with": {"stack": "iiex:hoop-thin"}, "offHand": {"stack": "game:hammer-iron"}, "seconds": 0}})
place("cone", "iiex:furnace-kilncone", [5, 1, 5])
place("head", "iiex:furnace-kilnhead", [5, 5, 5])
place("hopper", "iiex:hopper-top-fire", [5, 6, 5])
for stand, cell, face, eye, code in EYES:
    add({"stand": {"at": stand}})
    add({"interact": {"at": cell, "with": {"stack": EYE}, "face": face, "keys": ["sneak"]}})
    add({"expect": {"at": eye, "block": code}})
for cell in ([3, 3, 3], [7, 3, 7], [5, 3, 5]):
    add({"expect": {"at": cell, "block": "game:claybricks-good-fire"}})
add({"wait": {"seconds": 5}})
expect(KILN, "StructureComplete", False)
expect(KILN, "IncompleteOutline().Count", 16)
add({"use": {"at": LAST_BAND, "with": {"stack": "iiex:band"}, "offHand": {"stack": "game:hammer-iron"}, "seconds": 0}})
add({"wait": {"seconds": 5}})
expect(KILN, "StructureComplete", True)
expect(KILN, "IncompleteOutline().Count", 0)
expect(KILN, "State", "Idle", "matches")

place("floor", "iiex:ore-beddingfloor-cream-n", [20, 0, 3])
add({"complete": FLOOR})
expect(FLOOR, "IsConstructed", True)

bed_and_charge(ORE, ORE_UNITS, ORE_GRADE)
add({"stand": {"at": DRAW_STAND}})
add({"interact": {"at": DRAW_EYE, "control": "door"}})
light()
add({"advance": {"hours": 16}})
add({"wait": {"seconds": 3}})
draw(ORE_UNITS // 2 + 2)

bed_and_charge(FLINT, FLINT_UNITS, FLINT_GRADE)
expect(KILN, "LitColumns", 0)
light()
add({"advance": {"hours": 16}})
add({"wait": {"seconds": 3}})
draw(FLINT_UNITS // 2 + 3)

bed_and_charge(ORE, ORE_UNITS, ORE_GRADE)
expect(KILN, "LitColumns", 0)
light()

pack = S.pack(
    "all",
    {
        "game:claybricks-good-fire": 91, "game:burnedbrick-fire": 3, "game:burnedbrick-cream": 7, "game:mortar": 2,
        "game:metalplate-iron": 2, "game:metalnailsandstrips-iron": 26, "game:charcoal": 3, "game:paper-parchment": 3,
        "game:hammer-iron": 1, "game:chisel-iron": 1, "game:ingot-iron": 9, "game:anvil-iron": 1, "game:shovel-iron": 1,
        ORE: ORE_UNITS * 2, FLINT: FLINT_UNITS, COAL: COAL_UNITS * 3,
    },
    after={"iiex/setups/play-kiln-foundry": 1, "iiex/setups/play-stations": 1},
)
pack["ends"] = {
    "stacks": {ROASTED: ORE_UNITS, CALCINED: FLINT_UNITS},
    "standing": [
        "game:claybricks-good-fire", "iiex:bandedbrick-*", "iiex:hoopedbrick-*", "iiex:furnace-kilncone",
        "iiex:furnace-kilnhead", "iiex:hopper-top-fire", "iiex:furnace-kilncore-fire-*",
        "iiex:ore-beddingfloor-cream-*",
    ],
}

DESCRIPTION = (
    "The calcining kiln built and worked from play-kiln-foundry's castings. The design table and the workbench "
    "of play-stations are placed at (12, 0, 3) and (15, 0, 3) and an anvil at (12, 0, 8); the kiln, top hopper "
    "and bedding floor diagrams are drawn, and the core, eight draw eyes, cone, head, fire-brick top hopper and "
    "cream-brick bedding floor are crafted from them, the eyes from the eight frames and eight doors, the cone "
    "from its casting and eight floor plates, the head from its casting, four ring segments and the four bolts. "
    "Seven bands and two thin hoops are smithed at the anvil from nine iron ingots at 1100 C. The 91 fire bricks "
    "of calcining-kiln-build's shell are laid round the core at (5, 0, 5), six bands and both hoops are put on "
    "by hand, each with the hammer in the off hand, the cone, head and hopper are placed and the eyes are set in pairs as that file sets them; the kiln "
    "stands idle and unformed with 16 cells outlined until the last band goes on at (3, 3, 3), and then reads "
    "formed, with no outline, still idle. The wrong-brick variant lays a refractory brick in the fifth course "
    "and fails formed. The bedding floor is placed at (20, 0, 3) and built at the player's cost. 36 crushed iron "
    "under 2 bituminous coal are bedded, read as a right kiln mix, dug as kiln charge and dropped in the top "
    "hopper, which empties the whole load into the column under the eye at (4, 1, 3); its door is opened and a "
    "flame held to it, and after 16 hours the pile at (4, 1, 4) is drawn by shovel until the shaft is empty, 36 "
    "roasted ironstone. The emptied column goes out. 27 flint under 2 coal, a right flint mix, are charged the "
    "same way, the eye lit again, and after 16 hours drawn out as 27 calcined flint. A third charge of 36 crushed "
    "iron under 2 coal is laid in and lit, and the stage ends with it roasting. The pack takes one run each of "
    "play-kiln-foundry (the castings, four bolts and the trowel) and play-stations; nothing is granted. Live "
    "only: the harness has no player to dig with."
)
out = S.head("play-kiln", DESCRIPTION, lead={"timeout": 6000, "plot": [32, 16, 16]}, live="playthrough")
out.update({
    "load": [
        "game:claybricks-good-fire", "game:refractorybricks-good-tier1", "game:burnedbrick-fire", "game:burnedbrick-cream",
        "game:mortar", "game:metalplate-iron", "game:metalnailsandstrips-iron", "game:charcoal", "game:paper-parchment",
        "game:hammer-iron", "game:chisel-iron", "game:anvil-*", "game:ingot-iron", "game:workitem-iron", "game:shovel-iron",
        ORE, FLINT, COAL, CALCINED,
    ],
    "steps": P.steps,
    "seconds": 10,
    "layout": {
        "origin": [3, 3],
        "legend": {"#": {"code": "game:claybricks-good-fire"}, "w": {"code": "game:refractorybricks-good-tier1"}},
        "layers": {
            "5": ["#####", "#...#", "#...#", "#...#", "#####"],
            "4": ["#####", "#...#", "#.#.#", "#...#", "#####"],
            "3": ["#####", "#...#", "#.#.#", "#...#", "#####"],
            "2": ["#####", "#...#", "#.#.#", "#...#", "#####"],
            "1": ["#...#", "#...#", ".....", "#...#", "#...#"],
            "0": ["#...#", "#####", ".#.#.", "#####", "#...#"],
        },
    },
    "record": {
        "machines": {
            "kiln": {
                "series": {
                    "state": {"words": [{"member": "State", "lower": True}]},
                    "outline": {"member": "IncompleteOutline().Count", "unit": "u"},
                    "formed": {"when": {"at": KILN, "member": "StructureComplete", "equals": True}, "then": 1, "else": 0, "unit": "u"},
                    "lit": {"member": "LitColumns", "unit": "u"},
                },
            },
        },
    },
    "checks": [
        {"id": "formed", "says": "the kiln stands formed", "window": "steady", "always": {"series": "kiln.formed", "equals": 1}},
        {"id": "lit", "says": "the third charge roasts in one lit column", "always": {"series": "kiln.lit", "equals": 1}},
    ],
    "variants": {
        "wrong-brick": {"layers": {"4": ["     ", "     ", "  w  ", "     ", "     "]}, "fails": "formed"},
    },
    "pack": pack,
})
with open(os.path.join(OUT, "play-kiln.json"), "w") as f:
    json.dump(out, f, indent=2)
    f.write("\n")
