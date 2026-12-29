"""Writes the kept-batch1-*.json setups that build the kept world: the cupola and the cold blast furnace, lit at
four turns, their parts at every construction stage, alone and in a furnace, parts across a chunk edge, a block over
each top, a chest of parts and a cupola door with stock in its tank.

No gate runs these setups, so the out dir is a scratch folder under tests/EndToEnd/live and the argument is required. Reads
cupola.json and blast-furnace-blowin.json from the setups dir for the two lit furnaces. Run the written setups in one
server with -Keep and save the world while their plots stand.

Usage: python3 -I kept-batch1.py <setups dir> <out dir>.
"""
import json, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import steps as S

SET, OUT = sys.argv[1], sys.argv[2]

SIDES = "nesw"
WORDS = ["north", "east", "south", "west"]
CUHEARTH, CUTOP = "iiex:furnace-cupolahearth-", "iiex:furnace-cupolatop-"
CBHEARTH, CBTOP = "iiex:furnace-coldblasthearth-", "iiex:furnace-coldblasttop-"
PASS = "iiex:pipe-cast-passthrough-fire-"
# The last construction stage of each part
LAST = {CUHEARTH: 10, CUTOP: 7, CBHEARTH: 13, CBTOP: 5}
# The stack and tool that pay a hearth's last stage, which `complete` would follow by raising the furnace
BY_HAND = {CUHEARTH: ({"stack": "iiex:hoop", "count": 3}, "game:hammer-iron"),
           CBHEARTH: ({"stack": "game:metalplate-iron", "count": 1}, "game:wrench-iron")}
LOAD = ["game:creativerotor-*", "game:woodenaxle-*", "game:torch-basic-lit-up", "game:clay-fire",
        "game:wrench-iron", "game:hammer-iron", "game:claybricks-good-fire", "game:metalplate-iron",
        "game:chest-east", "game:rock-granite"]


def write(name, description, steps, timeout=900, layout=None):
    d = {"setup": name, "description": description, "mods": ["iiex"], "game": "1.22", "load": LOAD,
         "seconds": 3, "timeout": timeout, "plot": [32, 24, 40], "steady": [0, 2],
         "record": {"runs": {}, "machines": {}}}
    if layout:
        d["layout"] = layout
    d["steps"] = steps
    with open(os.path.join(OUT, name + ".json"), "w") as f:
        json.dump(d, f, indent=1)
        f.write("\n")


# Turning: k quarter turns north to east, about the cell the source setups stand their hearth in

def turn_xz(x, z, k):
    for _ in range(k):
        x, z = -z, x
    return x, z


def turn_code(code, k):
    head, _, last = code.rpartition("-")
    if len(last) == 1 and last in SIDES:
        return head + "-" + SIDES[(SIDES.index(last) + k) % 4]
    if last in WORDS:
        return head + "-" + WORDS[(WORDS.index(last) + k) % 4]
    if last in ("we", "ns") and k % 2:
        return head + "-" + {"we": "ns", "ns": "we"}[last]
    return code


def turn_cell(cell, k):
    x, z = turn_xz(cell[0] - 20, cell[2] - 20, k)
    return [x, cell[1], z]


def turn_step(v, k, key=None):
    if isinstance(v, dict):
        if "fill" in v:
            a, b = turn_cell(v["fill"]["from"], k), turn_cell(v["fill"]["to"], k)
            return S.fill(turn_code(v["fill"]["code"], k), [min(p) for p in zip(a, b)], [max(p) for p in zip(a, b)])
        return {n: turn_step(x, k, n) for n, x in v.items()}
    if key == "at" and isinstance(v, list):
        return turn_cell(v, k)
    if key == "code" and isinstance(v, str):
        return turn_code(v, k)
    if key == "face" and len(v) == 1 and v in SIDES:
        return SIDES[(SIDES.index(v) + k) % 4]
    if isinstance(v, list):
        return [turn_step(x, k) for x in v]
    return v


def turn_layout(layout, k):
    ox, oz = layout["origin"]
    cells = {}
    for y, rows in layout["layers"].items():
        for z, row in enumerate(rows):
            for x, glyph in enumerate(row):
                if glyph != ".":
                    tx, _, tz = turn_cell([ox + x, 0, oz + z], k)
                    cells[(int(y), tx, tz)] = glyph
    x0, x1 = min(c[1] for c in cells), max(c[1] for c in cells)
    z0, z1 = min(c[2] for c in cells), max(c[2] for c in cells)
    layers = {y: ["".join(cells.get((int(y), x, z), ".") for x in range(x0, x1 + 1)) for z in range(z0, z1 + 1)]
              for y in layout["layers"]}
    legend = {g: {n: turn_code(v, k) if n == "code" else [turn_code(c, k) for c in v] if n == "family" else v
                  for n, v in e.items()} for g, e in layout["legend"].items()}
    return {"origin": [x0, z0], "legend": legend, "layers": layers}


def drive(axle, rotor, side, k):
    """Returns the steps that turn a blower from a creative rotor behind one axle, both cells and the rotor's side
    given as in the source setup."""
    return [S.place("drive-axle", turn_code("game:woodenaxle-ns", k), turn_cell(axle, k)),
            S.place("drive", turn_code("game:creativerotor-" + side, k), turn_cell(rotor, k)),
            {"set": {"at": {"of": "drive"}, "tree": {"s": 20, "p": 10}}}]


def turned_top(hearth_cell, code, east, height, k):
    """Returns the cell and code of a top turned against a hearth facing k: the source's top stands `east` blocks
    east of its hearth and `height` above it, facing north."""
    x, z = turn_xz(-east, 0, k)
    return [hearth_cell[0] + x, hearth_cell[1] + height, hearth_cell[2] + z], code + SIDES[(k + 2) % 4]


def lit_cupola(k):
    src = json.load(open(os.path.join(SET, "cupola.json")))
    all_ = src["steps"]
    first = next(i for i, s in enumerate(all_) if s.get("complete", {}).get("of") == "blower")
    hearth = next(i for i, s in enumerate(all_) if s.get("place", {}).get("id") == "cupola")
    door = next(i for i, s in enumerate(all_) if s.get("place", {}).get("id") == "door")
    cell = [0, 1, 0]
    top_cell, top_code = turned_top(cell, CUTOP, 1, 5, k)
    steps = [turn_step(s, k) for s in all_ if "fill" in s and s["fill"]["code"] == "game:rock-granite"
             and s["fill"]["from"][1] == 0]
    steps += [turn_step(all_[first], k)] + drive([5, 2, 19], [5, 2, 18], "north", k)
    steps += [S.place("cupola", CUHEARTH + SIDES[k], cell), S.place("door", top_code, top_cell)]
    steps += [turn_step(s, k) for s in all_[door + 1:]]
    steps += [turn_step(s, k) for s in src["during"][0]["steps"]]
    steps += [{"wait": {"seconds": 10}},
              {"expect": {"at": {"of": "cupola"}, "member": "BlownIn", "equals": True}}]
    assert first < hearth < door
    write("kept-batch1-cupola-lit-" + SIDES[k], "A cupola facing %s, its top turned against it, lit." % SIDES[k],
          steps, 900, turn_layout(src["layout"], k))


def lit_cold(k):
    src = json.load(open(os.path.join(SET, "blast-furnace-blowin.json")))
    all_ = src["steps"]
    index = lambda i: next(n for n, s in enumerate(all_) if s.get("place", {}).get("id") == i)
    walls = next(n for n, s in enumerate(all_) if s.get("fill", {}).get("code") == "game:claybricks-good-fire")
    complete = next(n for n, s in enumerate(all_) if s.get("complete", {}).get("of") == "furnace")
    charge = complete + 1
    lit = next(n for n, s in enumerate(all_) if s.get("expect", {}).get("member") == "BlownIn"
               and s["expect"]["equals"] is True)
    # The source tries the torch on eight boxes first and expects the furnace dark: that try is left out
    dark = next(n for n, s in enumerate(all_) if s.get("use", {}).get("with", {}).get("stack") == "game:torch-basic-lit-up")
    ninth = next(n for n in range(dark, lit) if "offHand" in all_[n].get("use", {}))
    boxes = [s for n, s in enumerate(all_[charge:lit + 1], charge) if not dark <= n < ninth
             and not ("expect" in s and s["expect"].get("equals") in (False, "Idle"))]
    cell = [0, 1, 0]
    top_cell, top_code = turned_top(cell, CBTOP, -1, 10, k)
    steps = [turn_step(all_[n], k) for n, s in enumerate(all_) if s.get("complete", {}).get("of") == "blower-a"]
    steps += drive([10, 4, 31], [10, 4, 32], "south", k)
    steps += [S.place("furnace", CBHEARTH + SIDES[k], cell)]
    steps += [turn_step(all_[index(i)], k) for i in ("pass-n", "pass-s")]
    steps += [S.place("door", top_code, top_cell)]
    steps += [turn_step(s, k) for s in all_[walls:complete + 1]]
    steps += [turn_step(s, k) for s in boxes]
    write("kept-batch1-cold-lit-" + SIDES[k],
          "A cold blast furnace facing %s, its top turned against it, lit under blast." % SIDES[k],
          steps, 1800, turn_layout(src["layout"], k))


# Parts and furnaces at a construction stage

def part(pid, code, cell, stage, side="n"):
    """Returns the steps that place a part at a construction stage, without raising the furnace round a hearth."""
    steps = [S.place(pid, code + side, cell)]
    short = min(stage, LAST[code] - 1) if code in BY_HAND else stage
    if short:
        steps.append({"complete": {"of": pid, "to": short}})
    if stage > short:
        stack, tool = BY_HAND[code]
        steps += [{"select": {"slot": 1}},
                  {"interact": {"at": {"of": pid}, "with": stack, "keep": True}},
                  {"select": {"slot": 0}},
                  {"interact": {"at": {"of": pid}, "with": {"stack": tool}, "returns": True}}]
    steps.append({"expect": {"at": {"of": pid}, "member": "ExRightClickConstructable.CurrentCompletedStage",
                             "equals": stage}})
    return steps


def whole_cupola(n, x, z):
    hid, tid = "cu%d" % n, "cut%d" % n
    return [S.place(hid, CUHEARTH + "n", [x, 1, z]), S.place(tid, CUTOP + "n", [x + 1, 6, z]),
            {"complete": {"of": hid}}, {"complete": {"of": tid}}]


def whole_cold(n, x, z):
    hid, tid = "cb%d" % n, "cbt%d" % n
    steps = [S.place(hid, CBHEARTH + "n", [x, 1, z]), S.place(hid + "-pn", PASS + "ns", [x, 3, z - 3]),
             S.place(hid + "-ps", PASS + "ns", [x, 3, z + 3]), S.place(tid, CBTOP + "n", [x - 1, 11, z])]
    for wz in (z - 3, z + 3):
        for y in (1, 2):
            steps.append(S.fill("game:claybricks-good-fire", [x - 3, y, wz], [x + 3, y, wz]))
        steps += [S.fill("game:claybricks-good-fire", [x - 3, 3, wz], [x - 1, 3, wz]),
                  S.fill("game:claybricks-good-fire", [x + 1, 3, wz], [x + 3, 3, wz])]
    for y in (1, 2, 3):
        steps.append({"interact": {"at": [x + (3 if y == 3 else 2), y, z + 1], "with": {"stack": "iiex:band"},
                                   "offHand": {"stack": "game:hammer-iron"}, "returns": True, "face": "e"}})
    return steps + [{"complete": {"of": hid}}]


def swap(pid, code, cell, stage):
    """Returns the steps that put a part at an earlier stage in a standing furnace's place for it."""
    return [S.fill("game:air", cell, cell)] + part(pid, code, cell, stage)


def floor():
    return [S.fill("game:rock-granite", [-31, 0, -39], [31, 0, 39])]


def stages_alone():
    steps = floor()
    for i in range(LAST[CUHEARTH] + 1):
        steps += part("cu%d" % i, CUHEARTH, [-30 + 6 * i, 1, -36], i)
    for i in range(LAST[CUTOP] + 1):
        steps += part("cut%d" % i, CUTOP, [-20 + 6 * i, 1, -26], i)
    for i in range(LAST[CBTOP] + 1):
        steps += part("cbt%d" % i, CBTOP, [-18 + 6 * i, 1, -16], i)
    for i in range(LAST[CBHEARTH] + 1):
        steps += part("cb%d" % i, CBHEARTH, [-27 + 9 * (i % 7), 1, 8 * (i // 7)], i)
    write("kept-batch1-stages-alone", "Each cupola and cold blast furnace part at every stage, alone.", steps)


def stages_cupola():
    steps = floor()
    for i in range(LAST[CUHEARTH] + 1):
        x, z = -25 + 10 * (i % 6), -10 + 16 * (i // 6)
        steps += whole_cupola(i, x, z)
        top, hearth = min(i, LAST[CUTOP]), i
        if top < LAST[CUTOP]:
            steps += swap("cut%d-old" % i, CUTOP, [x + 1, 6, z], top)
        if hearth < LAST[CUHEARTH]:
            steps += swap("cu%d-old" % i, CUHEARTH, [x, 1, z], hearth)
    write("kept-batch1-stages-cupola", "Cupolas with their hearth and top at every stage.", steps, 1800)


def stages_cold(half):
    steps = floor()
    stages = range(half * 7, half * 7 + 7)
    for i in stages:
        n = i - half * 7
        x, z = -21 + 14 * (n % 4), -10 + 20 * (n // 4)
        steps += whole_cold(i, x, z)
        top = min(i, LAST[CBTOP])
        if top < LAST[CBTOP]:
            steps += swap("cbt%d-old" % i, CBTOP, [x - 1, 11, z], top)
        if i < LAST[CBHEARTH]:
            steps += swap("cb%d-old" % i, CBHEARTH, [x, 1, z], i)
    write("kept-batch1-stages-cold-%d" % half,
          "Cold blast furnaces with their hearth and top at stages %d to %d." % (stages[0], stages[-1]), steps, 1800)


def extras():
    steps = floor()
    # Across the chunk edge at local x 16
    for pid, code, cell in (("edge-cu", CUHEARTH, [16, 1, -30]), ("edge-cut", CUTOP, [16, 1, -22]),
                            ("edge-cb", CBHEARTH, [16, 1, -12]), ("edge-cbt", CBTOP, [15, 1, -2])):
        steps += part(pid, code, cell, LAST[code])
    # A block in the cell each rebuilt furnace's top takes: 10 over a cupola hearth, 13 over a cold one
    steps += whole_cupola(0, -20, -25) + [S.fill("game:rock-granite", [-20, 11, -25], [-20, 11, -25])]
    steps += whole_cold(0, -20, 0) + [S.fill("game:rock-granite", [-20, 14, 0], [-20, 14, 0])]

    steps.append(S.place("chest", "game:chest-east", [0, 1, 20]))
    for code in (CUHEARTH + "n", CUTOP + "n", "iiex:cupolahat", CBHEARTH + "n", CBTOP + "n"):
        steps.append({"insert": {"at": {"of": "chest"}, "stack": code}})

    # The door drips into its furnace only while open: loaded and shut at once, the stock stays in its tank
    steps += whole_cupola(1, -20, 25)
    door = {"at": {"of": "cut1"}, "control": "tunneldoor", "returns": True}
    steps += [{"interact": door},
              {"use": {"at": [-20, -1, 30], "face": "u", "with": {"stack": "iiex:chargingbox"},
                       "offHand": {"stack": "game:coke", "count": 12}, "seconds": 0, "keep": True}},
              {"interact": dict(door, keep=False)},
              {"interact": door},
              {"expect": {"at": {"of": "cut1"}, "member": "IsOpen", "equals": False}},
              {"wait": {"seconds": 5}},
              {"expect": {"at": {"of": "cut1"}, "member": "TankCount", "min": 1}}]
    write("kept-batch1-extras",
          "Parts across a chunk edge, a block over each top, a chest of parts and a door with stock.", steps, 1800)


os.makedirs(OUT, exist_ok=True)
stages_alone()
stages_cupola()
stages_cold(0)
stages_cold(1)
extras()
for k in range(4):
    lit_cupola(k)
for k in range(4):
    lit_cold(k)
