"""Writes shaper-drill-build.json.

Usage: python3 -I shaper-drill-build.py <setups dir> [<out dir>]; the out dir defaults to the setups dir.
"""
import json, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import steps as S

SET = sys.argv[1]
OUT = sys.argv[2] if len(sys.argv) > 2 else SET

TABLE, BENCH = S.at("table"), S.at("bench")
SHAPER, DRILL = S.at("shaper"), S.at("drill")
STAGE = "ExRightClickConstructable.CurrentCompletedStage"
CELL = "BEBehaviorMoltenCell.CellAmount"
HARD = "BEBehaviorMoltenCell.IsHardened"
HAMMER, WRENCH = "game:hammer-iron", "game:wrench-iron"
ROD, PLATE, BOLT, SHAFT = "game:rod-iron", "game:metalplate-iron", "iiex:bolt", "iiex:mpenergy-shaft-main-ns"
# Flask id, canal start id, core kind, units its pattern takes, casting it shakes out to
POURS = [
    ("ramflask", "ramstart", "castshaperram", 1515, "iiex:cast-shaper-ram"),
    ("colflask", "colstart", "castdrillpresscolumn", 2283, "iiex:cast-drillpress-column"),
]
# One pour of a canal start, in units, and the seconds the run takes to carry it off
CHARGE, RUN_SECONDS = 100, 4

steps = []
add = steps.append


def expect(at, member, value):
    add({"expect": {"at": at, "member": member, "equals": value}})


def click(at, stack=None, **kw):
    d = {"at": at}
    if stack:
        d["with"] = {"stack": stack}
    d.update(kw)
    d.setdefault("returns", True)
    add({"interact": d})


def cell(flask, offset):
    return {"of": flask, "cell": offset}


def pay(at, mats, stage, tool=None):
    """Pays one construction stage of the block at: each (code, count) of mats from its own hotbar slot from 1 up, then
    the tool from slot 0 when given, and expects `stage` completed. Without a tool the last item's click pays."""
    for slot, (code, n) in enumerate(mats, 1):
        add({"select": {"slot": slot}})
        # A stage that names no tool takes every click on it, and the click that completes its items pays it.
        add({"interact": {"at": at, "with": {"stack": code, "count": n}, "keep": True, "returns": True}})
    add({"select": {"slot": 0}})
    if tool:
        click(at, tool, seconds=4)
    expect(at, STAGE, stage)


add(S.place("table", "iiex:crafting-designtable-n", [12, 0, 0]))
add({"complete": {"of": "table"}})
add(S.place("bench", "iiex:crafting-workbench-n", [15, 0, 0]))
add({"complete": {"of": "bench"}})
click(BENCH, "iiex:legvice")
for diagram in ("molten-smallflask", "shaper", "drillingpress"):
    add(S.craft("iiex:diagram-" + diagram, at=TABLE,
                with_={"medium": "game:charcoal", "parchment": "game:paper-parchment"}))

for (flask, *_), x in zip(POURS, (1, 6)):
    add({"use": {"id": flask, "at": [x, -1, 4], "with": {"stack": "iiex:diagram-molten-smallflask"},
                 "offHand": {"stack": "game:sand-granite", "count": 1}, "seconds": 0}})
    add({"complete": {"of": flask}})
    expect(S.at(flask), STAGE, 7)

add(S.craft("iiex:greensand", with_={"S": "game:sand-granite", "C": "game:clay-blue"}))
for _, _, kind, *_ in POURS:
    add(S.craft("iiex:greensandcore-" + kind))
add({"advance": {"hours": 25}, "draws": {"iiex:greensandcore-" + p[2]: 1 for p in POURS},
     "gives": {"iiex:drysandcore-" + p[2]: 1 for p in POURS}})

add({"select": {"slot": 0}})
for flask, _, kind, *_ in POURS:
    f = S.at(flask)
    drag = cell(flask, [0, -1, 0])
    click(drag, "iiex:greensand", control="sand")
    expect(f, "Sand", "Full")
    click(drag, "iiex:pattern-" + kind, control="sand")
    expect(f, "Pressed", 1)
    expect(f, "Cores", 0)
    click(drag, "iiex:drysandcore-" + kind, control="sand")
    expect(f, "Cores", 1)
    click(cell(flask, [-2, 1, 3]), control="cope")
    expect(f, "CopeOpen", False)
    click(cell(flask, [0, -1, 2]), "iiex:greensand", control="cope")
    expect(f, "CopeSand", "Full")
    click(cell(flask, [0, 0, 3]), HAMMER, control="cramp1")
    click(cell(flask, [0, 0, 0]), HAMMER, control="cramp2")
    expect(f, "Wedged", True)

for flask, start, _, units, _ in POURS:
    add({"repeat": {
        "until": {"at": S.at(flask), "member": CELL, "equals": units},
        "max": units // CHARGE + 10,
        "steps": [
            {"call": {"at": S.at(start), "method": "ReceiveLiquidMetal",
                      "args": [{"stack": "iiex:ingot-castiron"}, CHARGE, 1585]},
             "draws": {"metal:castiron": CHARGE}},
            {"wait": {"seconds": RUN_SECONDS}},
        ],
    }})

for flask, _, _, units, casting in POURS:
    f = S.at(flask)
    add({"repeat": {"until": {"at": f, "member": HARD, "equals": True}, "max": 40,
                    "steps": [{"advance": {"hours": 1}}]}})
    click(cell(flask, [0, 0, 3]), HAMMER, control="cramp1")
    click(cell(flask, [0, 0, 0]), HAMMER, control="cramp2")
    expect(f, "Wedged", False)
    click(cell(flask, [0, -1, 2]), control="cope")
    expect(f, "CopeOpen", True)
    add({"select": {"slot": 0}})
    add({**S.shake_long(flask), "gives": {casting: 1}})
    add({"expect": {"code": casting, "count": 1}})
    expect(f, CELL, 0)

for part in (
    "shaper-ways", "shaper-saddle", "shaper-ram", "shaper-toolhead",
    "drillpress-column", "drillpress-brackets", "drillpress-table", "drillpress-basecone",
    "drillpress-head", "drillpress-headfittings", "drillpress-headcone", "drillpress-sleeve",
):
    add(S.craft("iiex:" + part, at=BENCH))

add(S.craft("iiex:forming-shaper-n", at=BENCH))
add(S.place("shaper", "iiex:forming-shaper-n", [19, 0, 3]))
expect(SHAPER, STAGE, 0)
pay(SHAPER, [("iiex:shaper-saddle", 1), ("iiex:cast-shaper-table", 1), ("iiex:feedscrew", 1), (ROD, 2), (BOLT, 1)],
    1, HAMMER)
pay(SHAPER, [(SHAFT, 1), ("iiex:pinion", 1), ("iiex:spurgear", 1), ("iiex:assembly-shapercrank", 1),
             ("iiex:cast-shaper-rocker", 1), (ROD, 3), (PLATE, 2)], 2, HAMMER)
pay(SHAPER, [("iiex:shaper-ram", 1), ("iiex:shaper-toolhead", 1), ("iiex:feedscrew", 2), (ROD, 8), (PLATE, 3)],
    3, HAMMER)
expect(SHAPER, "IsConstructed", True)

add(S.craft("iiex:forming-drillingpress-n", at=BENCH))
add(S.place("drill", "iiex:forming-drillingpress-n", [25, 0, 3]))
expect(DRILL, STAGE, 0)
for stage, (mats, tool) in enumerate((
    ([("iiex:drillpress-column", 1), (BOLT, 1)], WRENCH),
    ([("iiex:drillpress-brackets", 1), (ROD, 1)], HAMMER),
    ([("iiex:drillpress-table", 1), (PLATE, 1)], HAMMER),
    ([("iiex:bearing-plain", 1), ("iiex:cast-drillpress-tie", 1), (BOLT, 1)], WRENCH),
    ([(SHAFT, 1), ("iiex:drillpress-basecone", 1)], None),
    ([("iiex:drillpress-head", 1), ("iiex:drillpress-headfittings", 1), (BOLT, 2)], WRENCH),
    ([("iiex:turnedrod-iron", 1), ("iiex:drillpress-headcone", 1)], None),
    ([("iiex:assembly-drillspindle", 1), ("iiex:drillpress-sleeve", 1), ("iiex:pinion", 1), (ROD, 1)], HAMMER),
    ([("iiex:belt", 1)], None),
), 1):
    pay(DRILL, mats, stage, tool)
expect(DRILL, "IsConstructed", True)


def line(name, code, cells):
    """Places the two shafts of one line, from the machine's port outwards, with a source on the far one."""
    for i, cell in enumerate(cells):
        add(S.place(name + str(i), code, cell))
    add({"power": {"at": S.at(name + "1"), "network": "mpshaft", "speed": 6, "torque": 1000}})


line("shaperline", "iiex:mpenergy-shaft-main-we", ([20, 0, 2], [21, 0, 2]))
click({"of": "shaper", "cell": [0, 1, 0]}, "iiex:machinecutter-steel", control="cutter")
click(SHAPER, "iiex:castshaft", control="window")
expect(SHAPER, "_piece", "iiex:castshaft")
add({"wait": {"seconds": 17}})
expect(SHAPER, "_piece", "iiex:castshaft-faced")
add({"select": {"slot": 0}})
add({"interact": {"at": SHAPER, "control": "window", "returns": True}})

line("drillline", "iiex:mpenergy-shaft-main-ns", ([25, 0, 1], [25, 0, 0]))
click({"of": "drill", "cell": [0, 1, 1]}, "iiex:machinedrill-steel", control="bit")
BED = {"of": "drill", "cell": [0, 0, 1]}
click(BED, "iiex:castshaft-faced", control="bed")
expect(DRILL, "_piece", "iiex:castshaft-faced")
add({"wait": {"seconds": 2}})
LEVER = {"of": "drill", "cell": [0, 1, 1]}
add({"interact": {"at": LEVER, "control": "hold", "seconds": 3, "returns": True}})
add({"wait": {"seconds": 2}})
expect(DRILL, "_piece", "iiex:mpenergy-shaft-main-ns")
# The bit stays down in a finished piece, and the bed gives it only after the lever's raise.
add({"interact": {"at": LEVER, "control": "hold", "returns": True}})
add({"wait": {"seconds": 2}})
add({"select": {"slot": 0}})
add({"interact": {"at": BED, "control": "bed", "returns": True}})


def grants(until, *items):
    return [{"code": c, "count": n, "until": until} for c, n in items]


def canal(start, run, end):
    return {
        start: {"id": run + "start", "code": "iiex:molten-canal-start-fire-n"},
        end: {"id": run + "end", "code": "iiex:molten-canal-straight-fire-ns"},
    }


legend = {
    **canal("S", "ram", "E"),
    "=": {"run": "ramfeed", "code": "iiex:molten-canal-straight-fire-ns", "family": ["iiex:molten-canal-straight-fire-*"]},
    **canal("T", "col", "F"),
    "+": {"run": "colfeed", "code": "iiex:molten-canal-straight-fire-ns", "family": ["iiex:molten-canal-straight-fire-*"]},
    "g": {"code": "game:rock-granite"},
}
ground = ["gggggggggg"] + ["g..ggg..gg"] * 5 + ["gEggggFggg"] + ["g=gggg+ggg"] * 2 + ["gSggggTggg"]


STAGES = {"series": {
    "state": {"words": [{"when": {"member": "IsConstructed", "equals": True}, "word": "built"}, "building"]},
    "stage": {"member": STAGE, "unit": "n"},
    "progress": {"member": "Progress", "unit": "x"},
}}


out = S.head(
    "shaper-drill-build",
    "The shaper and the drilling machine built from their castings. Two long flasks each take a canal run at their south"
    " face, the first pressed with the shaper ram's pattern and the second with the drill column's, a dried core seated in"
    " each before its cope is shut, rammed and wedged; iron is poured at each canal start until the flask holds its units,"
    " and the two castings are shaken out. They are dressed on the workbench with the other parts, the two frames are"
    " laid from their diagrams, and each machine is paid stage by stage by hand. Each is then put on a shaft line: the"
    " shaper's cutter is fitted and planes a cast shaft, and the drilling machine's bit is fitted and drills that shaft"
    " into a main shaft under the held lever; the lever raises the bit and the main shaft is taken, which the file hands on. Stand-ins: a harness source turns each line; the cupola's iron is poured"
    " at the canal start by the start's own receive call, drawn from the metal the cupola setup ends on; the patterns,"
    " core boxes, every other casting, the cast shaft, the cutter, the bit and the fittings no casting makes are granted.",
    between={"load": ["game:knife-generic-iron", "game:hammer-iron", "game:wrench-iron"]},
)
out.update({
    "ground": 1,
    "layout": {"origin": [0, -1], "legend": legend,
               "layers": {"1": [".........." for _ in ground], "0": ground}},
    "steps": steps,
    "seconds": 6,
    "record": {"machines": {"shaper": STAGES, "drill": STAGES}},
    "pack": S.pack(
        "stacks",
        {
            "game:charcoal": 3, "game:paper-parchment": 3, "game:sand-granite": 10, "game:clay-blue": 1,
            HAMMER: 1, WRENCH: 1, "game:chisel-iron": 1, "game:knife-generic-iron": 1, ROD: 15, PLATE: 6,
        },
        after={"iiex/setups/cupola": 20},
        ends={"stacks": {"iiex:mpenergy-shaft-main-ns": 1}, "standing": []},
        grants=grants(
            "POUR-MACH",
            ("iiex:pattern-castshaperram", 1), ("iiex:pattern-castdrillpresscolumn", 1),
            ("iiex:corebox-castshaperram", 1), ("iiex:corebox-castdrillpresscolumn", 1),
            ("iiex:cast-shaper-frame", 1), ("iiex:cast-shaper-standard", 1), ("iiex:cast-shaper-ways", 1),
            ("iiex:castslide", 1), ("iiex:cast-shaper-table", 1), ("iiex:cast-shaper-rocker", 1),
            ("iiex:cast-shaper-toolhead", 1), ("iiex:castsoleplate-full", 1), ("iiex:cast-drillpress-brackets", 1),
            ("iiex:cast-drillpress-table", 1), ("iiex:cast-drillpress-tie", 1), ("iiex:cast-drillpress-basecone", 1),
            ("iiex:cast-drillpress-head", 1), ("iiex:cast-drillpress-headfittings", 1),
            ("iiex:cast-drillpress-headcone", 1), ("iiex:cast-drillpress-sleeve", 1),
        ) + grants(
            "CL1",
            ("iiex:legvice", 1), ("iiex:file-iron", 1), ("iiex:scraper-iron", 1), ("iiex:calipers-iron", 1), ("iiex:handdrill-iron", 1), (BOLT, 9), ("iiex:feedscrew", 3), ("iiex:pinion", 2), ("iiex:spurgear", 1),
            ("iiex:assembly-shapercrank", 1), (SHAFT, 2),
            ("iiex:machinecutter-steel", 1), ("iiex:machinedrill-steel", 1), ("iiex:castshaft", 1),
            ("iiex:bearing-plain", 1), ("iiex:turnedrod-iron", 1),
            ("iiex:assembly-drillspindle", 1), ("iiex:belt", 1),
        ) + grants("IG32t", ("iiex:trowel-iron", 1)),
    ),
})
out["timeout"] = 6000
with open(os.path.join(OUT, "shaper-drill-build.json"), "w") as f:
    json.dump(out, f, indent=2)
    f.write("\n")
