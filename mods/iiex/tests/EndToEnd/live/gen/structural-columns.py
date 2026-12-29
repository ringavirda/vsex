"""Writes structural-columns.json and structural-columns-square.json.

Reads nothing: both files are generated whole.

Usage: python3 -I structural-columns.py <setups dir> [<out dir>]; the out dir defaults to the setups dir.
"""
import json, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import steps as S
from steps import at, interact, ram

SECTIONS = {
    "round": {"base": (710, 3, 300), "shaft": (307, 1, 142), "head": (806, 1, 375), "flange": (110, 4, 0), "flangesteps": 4},
    "square": {"base": (770, 3, 295), "shaft": (387, 1, 135), "head": (940, 3, 295), "flange": (139, 4, 0)},
}

CHISEL = lambda pos: {"interact": {"at": pos, "returns": True, "with": {"stack": "game:chisel-iron"}, "offHand": {"stack": "game:hammer-iron"}}}

def pour(flask, start, amount, cells, press_at, flask_pos):
    return [
        {"repeat": {"until": {"at": at(flask), "member": "BEBehaviorMoltenCell.CellAmount", "equals": amount}, "max": 120,
                    "steps": [{"call": {"at": at(start), "method": "ReceiveLiquidMetal", "args": [{"stack": "iiex:ingot-castiron"}, 100, 1585]}}, {"wait": 1}]}},
        {"repeat": {"until": {"at": at(flask), "member": "BEBehaviorMoltenCell.IsHardened", "equals": True}, "max": 60, "steps": [{"advance": {"hours": 1}}]}},
    ]

def shake(flask, gives, cells, start):
    out = [{"interact": {"at": at(flask), "keep": True, "returns": True}, "gives": gives}]
    for code, n in gives.items():
        if code.startswith("iiex:cast"):
            out.append({"expect": {"slot": 0, "code": code, "count": n}})
    out.append({"repeat": {"until": {"at": at(start), "member": "IsHardened", "equals": True}, "max": 60, "steps": [{"advance": {"hours": 1}}]}})
    out.append(CHISEL(at(start)))
    for c in cells:
        out.append(CHISEL(c))
    return out

def build(section, extras):
    S = SECTIONS[section]
    cap = {p: S[p][0] * S[p][1] + S[p][2] for p in ("base", "shaft", "head")}
    steps = []
    steps.append({"craft": {"output": "iiex:patternboard", "times": 12}})
    steps.append({"place": {"id": "table", "code": "iiex:crafting-designtable-n", "at": [3, 4, 3]}})
    steps.append({"complete": {"of": "table"}})
    steps.append({"place": {"id": "bench", "code": "iiex:crafting-workbench-n", "at": [7, 4, 3]}})
    steps.append({"complete": {"of": "bench"}})
    D = {"medium": "game:charcoal", "parchment": "game:paper-parchment"}
    steps.append({"craft": {"at": at("table"), "output": "iiex:diagram-molten-smallflask", "with": D}})
    steps.append({"place": {"id": "flask", "code": "iiex:casting-floorflask-pit-n", "at": [5, 3, 1]}})
    steps.append({"complete": {"of": "flask"}})
    steps.append({"place": {"id": "floor", "code": "iiex:casting-floorflask-floor-n", "at": [15, 4, 1]}})
    steps.append({"complete": {"of": "floor"}})
    steps.append({"craft": {"at": at("table"), "output": "iiex:diagram-item-column", "with": D}})
    steps.append({"craft": {"at": at("table"), "output": "iiex:diagram-item-structural", "with": D}})
    for p in ("base", "shaft", "head"):
        steps.append({"craft": {"at": at("bench"), "output": f"iiex:pattern-castcolumn{p}{section}"}})
    steps.append({"craft": {"at": at("bench"), "output": f"iiex:corebox-castcolumn{section}"}})
    steps.append({"craft": {"at": at("bench"), "output": f"iiex:pattern-cast{section}flanges"}})
    if extras:
        steps.append({"craft": {"at": at("bench"), "output": "iiex:pattern-castendplates"}})
    ncores = sum(S[p][1] for p in ("base", "shaft", "head"))
    steps.append({"craft": {"output": "iiex:greensand", "with": {"S": "game:sand-granite", "C": "game:clay-blue"}, "times": 3}})
    steps.append({"craft": {"output": f"iiex:greensandcore-castcolumn{section}", "times": ncores}})
    steps.append({"advance": {"hours": 25}, "draws": {f"iiex:greensandcore-castcolumn{section}": ncores}, "gives": {f"iiex:drysandcore-castcolumn{section}": ncores}})
    pit_cells = [[1, 3, 1], [2, 3, 1], [3, 3, 1], [4, 3, 1]]
    for p in ("base", "shaft", "head"):
        units, n, share = S[p]
        steps += ram(steps, at("flask"))
        steps.append({"expect": {"at": at("flask"), "member": "Sand", "equals": "Full"}})
        for _ in range(n):
            steps.append(interact([6, 3, 0], f"iiex:pattern-castcolumn{p}{section}"))
        steps.append({"expect": {"at": at("flask"), "member": "Pressed", "equals": n}})
        for _ in range(n):
            steps.append(interact([6, 3, 0], f"iiex:drysandcore-castcolumn{section}"))
        steps.append({"expect": {"at": at("flask"), "member": "Cores", "equals": n}})
        steps += pour("flask", "start", cap[p], pit_cells, [6, 3, 0], None)
        steps += shake("flask", {f"iiex:castcolumn-{section}-{p}": n}, pit_cells, "start")
    # flanges at the floor flask
    fl_units, fl_n, fl_share = S["flange"]
    floor_cells = [[15, 4, 3], [15, 4, 2]]
    steps += ram(steps, at("floor"))
    steps.append({"expect": {"at": at("floor"), "member": "Sand", "equals": "Full"}})
    for _ in range(fl_n):
        steps.append(interact([16, 4, 0], f"iiex:pattern-cast{section}flanges"))
    steps.append({"expect": {"at": at("floor"), "member": "Pressed", "equals": fl_n}})
    steps += pour("floor", "start2", fl_units * fl_n + fl_share, floor_cells, [16, 4, 0], None)
    steps += shake("floor", {f"iiex:castflange-{section}": fl_n}, floor_cells, "start2")
    if extras:
        steps.append({"craft": {"output": "iiex:greensand", "with": {"S": "game:sand-granite", "C": "game:clay-blue"}}})
        steps += ram(steps, at("floor"))
        steps.append({"expect": {"at": at("floor"), "member": "Sand", "equals": "Full"}})
        for _ in range(2):
            steps.append(interact([16, 4, 0], "iiex:pattern-castendplates"))
        steps.append({"expect": {"at": at("floor"), "member": "Pressed", "equals": 2}})
        steps += pour("floor", "start2", 2 * 280, floor_cells, [16, 4, 0], None)
        steps += shake("floor", {"iiex:castendplate": 2}, floor_cells, "start2")
    for n in range(1, 10):
        steps.append({"select": {"slot": n}})
        steps.append({"interact": {"at": at("floor")}})
    steps.append({"select": {"slot": 0}})
    # bench
    for p in ("base", "shaft", "head"):
        steps.append({"craft": {"at": at("bench"), "output": f"iiex:castiron-column-{section}-{p}"}})
    if extras:
        steps.append({"craft": {"at": at("bench"), "output": "iiex:castiron-beam-n"}})
    # stack
    x = 20
    for part, y in (("base", 4), ("shaft", 5), ("head", 6)):
        steps.append({"assemble": {"id": part, "code": f"iiex:castiron-column-{section}-{part}", "at": [x, y, 5]}})
        steps.append({"expect": {"at": [x, y, 5], "block": f"iiex:castiron-column-{section}-{part}"}})
    if extras:
        steps.append({"assemble": {"id": "beam", "code": "iiex:castiron-beam-n", "at": [x, 7, 5]}})
        steps.append({"expect": {"at": [x, 7, 5], "block": "iiex:castiron-beam-*"}})
    return steps

def layout():
    W, H = 26, 8
    def row(z, y):
        s = ["g"] * W
        if y in (1, 2, 3) and z in (0, 1):
            s[5] = "."; s[6] = "."
        if y == 3 and z == 1:
            s[0] = "S"; s[1] = s[2] = s[3] = "="; s[4] = "E"
        return "".join(s)
    layers = {}
    l4 = ["." * W for _ in range(H)]
    for z, g in ((2, "F"), (3, "-"), (4, "T")):
        r = list(l4[z]); r[15] = g; l4[z] = "".join(r)
    layers["4"] = l4
    for y in (3, 2, 1, 0):
        layers[str(y)] = [row(z, y) for z in range(H)]
    return {"origin": [0, 0], "legend": {
        "S": {"id": "start", "code": "iiex:molten-canal-start-fire-e"},
        "=": {"run": "feed", "code": "iiex:molten-canal-straight-fire-we", "family": ["iiex:molten-canal-straight-fire-*"]},
        "E": {"id": "end", "code": "iiex:molten-canal-straight-fire-we"},
        "T": {"id": "start2", "code": "iiex:molten-canal-start-fire-n"},
        "-": {"run": "feed2", "code": "iiex:molten-canal-straight-fire-ns", "family": ["iiex:molten-canal-straight-fire-*"]},
        "F": {"id": "end2", "code": "iiex:molten-canal-straight-fire-ns"},
        "g": {"code": "game:rock-granite"}}, "layers": layers}

TROWEL = {"code": "iiex:trowel-iron", "count": 1, "until": "IG32t"}

def doc(section, extras, name, description, grants):
    pack = S.pack("stacks", {
        "game:charcoal": 3, "game:paper-parchment": 3, "game:plank-oak": 60, "game:resin": 14,
        "game:hammer-iron": 1, "game:chisel-iron": 1, "game:knife-generic-iron": 1, "game:wrench-iron": 1,
        "game:sand-granite": 40, "game:clay-blue": 8}, grants=[*(grants or []), TROWEL])
    d = S.head(name, description, between={"load": ["game:knife-generic-iron", "game:hammer-iron", "game:wrench-iron"]})
    d.update({"layout": layout(), "steps": build(section, extras), "seconds": 6, "timeout": 1200, "steady": [3, 5], "record": {}, "pack": pack})
    return d

def describe(section, extras):
    S = SECTIONS[section]
    cap = {p: S[p][0] * S[p][1] + S[p][2] for p in ("base", "shaft", "head")}
    fl = S["flange"][0] * S["flange"][1] + S["flange"][2]
    d = (f"The cast-iron {section} column as a player makes and raises it. The column diagram and the structural diagram are drafted at the design table, "
         f"and the bench carves the {section} base, shaft and head patterns, the {section} core box and the {section} flange pattern"
         + (" and the end plates pattern" if extras else "") + " from them. "
         f"{S['base'][1] + S['shaft'][1] + S['head'][1]} green cores are rammed in the core box from green sand and left a day to dry. "
         f"The pit flask, drawn as a dug 2 by 2 pit three courses deep with a canal run to its launder face, is rammed full and pressed for each piece, a dry core laid in each, "
         f"and cast iron at 1585 C is run down the canal until the cavities hold the pieces and the head's share: the base pressed {S['base'][1]} times to {cap['base']} u, "
         f"the shaft {S['shaft'][1]} times to {cap['shaft']} u, the head {S['head'][1]} times to {cap['head']} u. Each pour sets and is shaken out as its pieces, and the canal's set iron is chiselled out before the next. "
         f"At the floor flask the {section} flange pattern is pressed {S['flange'][1]} times and poured to {fl} u, shaken out as {S['flange'][1]} flange rings"
         + (", and the end plates pattern pressed twice and poured to 560 u gives 2 end plates" if extras else "") + ". "
         f"The chipped bits are put down at the floor flask so that the hotbar has room for a bolt. "
         f"The bench bolts a flange to the base, two to the shaft and one to the head, each with the wrench in the hand and the hammer beside it"
         + (", and the beam casting to its two end plates" if extras else "") + ". "
         "The base is fixed on the ground, the shaft on its top and the head on the shaft"
         + (", and the beam on the head" if extras else "") + ", each with one bolt and the wrench in the off hand, a sneak and a click on the face below; the bolts are granted. ")
    d += ("Stand-ins: the cupola's iron is poured at each canal start by its receive call; the harness's hotbar does not age items, so the day the green cores dry is accounted by the advance step's draws and gives; the pit is drawn, not dug"
          + ("; the beam casting is granted until POUR-MACH, since it casts closed only at the long flask under its cope, which pattern-casting proves." if extras else "."))
    return d

if __name__ == "__main__":
    out = sys.argv[2] if len(sys.argv) > 2 else sys.argv[1]
    r = doc("round", True, "structural-columns", describe("round", True), [{"code": "iiex:castbeam", "count": 1, "until": "POUR-MACH"}])
    json.dump(r, open(os.path.join(out, "structural-columns.json"), "w"), indent=2)
    s = doc("square", False, "structural-columns-square", describe("square", False), None)
    json.dump(s, open(os.path.join(out, "structural-columns-square.json"), "w"), indent=2)
