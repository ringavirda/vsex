"""Writes play-power-foundry-floor.json.

The plant's layout is plant.py's, laid at (0, 0, 20) with tees and one-cell canals placed, and the floor flasks' round
poured. Reads casting-plant-blast.json from the setups dir.

Usage: python3 -I play-power-foundry-floor.py <setups dir> [<out dir>]; the out dir defaults to the setups dir.
"""
import functools, json, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import steps as S
import plant as PLANT

SET = sys.argv[1]
OUT = sys.argv[2] if len(sys.argv) > 2 else SET
BS = json.load(open(os.path.join(SET, "casting-plant-blast.json")))["steps"]
BS_WHEEL = next(i for i, s in enumerate(BS) if s.get("place", {}).get("id") == "wheel")
RACE = [s for s in BS[:BS_WHEEL] if "fill" in s and s["fill"]["from"][1] > 0]
WATER = [s for s in BS if s.get("fill", {}).get("code", "").startswith("game:rapidwater-")]
FLOW = [s for s in BS if s.get("expect", {}).get("at") == {"of": "wheel"}]

P = S.Plan()
PLT = PLANT.Plant(P, origin=(0, 0, 20), placed=True)
ILT, LADLE_STAND, TAP_STAND = (PLT.cell(n) for n in ("ladle", "ladle-stand", "tap-stand"))
P.door = "door-cu"
P.floor = [19, 0, 63]
add = P.add
def place(i, code, at, **kw): add(S.place(i, code, at, **kw))
def craft(out, times=None, **kw): add(S.craft(out, times, **kw))
door_lever, charge, light = P.door_lever, P.charge, P.light


def blast(on, flow=True):
    """Works the clutches of the cupola's two drives from beside them with an empty hand and expects them engaged (on) or not, and the
    cupola's blast flow, when flow, to follow: over 1 L/s on, under 1 off (the air the second main still holds drains slowly). A cupola not yet lit draws no air."""
    add({"select": {"slot": SL["rest"]}})
    for clutch, stand in ((CLUTCH_A, CLUTCH_A_STAND), (CLUTCH, CLUTCH_STAND)):
        add({"stand": {"at": stand}})
        add({"interact": {"at": clutch, "returns": True}})
        add({"expect": {"at": clutch, "member": "Engaged", "equals": on}})
    if flow:
        add({"wait": {"until": dict(CUPOLA, member="BlastFlowLps", **({"min": 1} if on else {"max": 1})), "max": 120}})


P.soak = functools.partial(P.soak, half=2, rounds=12)
soak = P.soak


SL = P.sl
SL["tool"], SL["rest"] = 9, 8
LS = 0

K = 21
MINPOUR = 1300
MELT_MAX_HOURS = 50
HEAT_OUT_MAX_HOURS = 68
LADLE = "iiex:molten-shankladle-riveted-dried-n"
TAP = PLT.cell("iron-tap")
POOL = {"at": {"of": "cupola"}, "member": "Pool.LiquidIronUnits"}
CUPOLA = {"at": {"of": "cupola"}}
CLUTCH, CLUTCH_STAND = {"of": "clutch-cu"}, PLT.cell("clutch-stand")
CLUTCH_A, CLUTCH_A_STAND = {"of": "clutch-a"}, PLT.cell("clutch-a-stand")
BIT, BITBOX = "iiex:metalbit-castiron", 150
BIT_SLOTS = [0, 1, 2, 3]
P.pool, P.tap_at, P.tap_stand, P.minpour = POOL, TAP, TAP_STAND, MINPOUR
P.bit, P.bitbox, P.bit_slots = BIT, BITBOX, 3
CHIP, CHIPSTAND = PLT.chip(), PLT.chip_stands()
P.chip_cells, P.chip_stands, P.drop = CHIP, CHIPSTAND, PLT.c((17, 1, 35))

HEARTH = PLT.c((25, 2, 40))

BEAM = ("castbreastwheelbeam", 58, "iiex:cast-breastwheel-beam", 3)
BOSS = ("castflywheelboss", 1162, "iiex:cast-flywheel-boss", 1)
SPOKE = ("castflywheelspoke", 1390, "iiex:cast-flywheel-spoke", 1)
BLANK = ("castgearblankspur", 1214, "iiex:castgearblankspur", 1)
PITWHEEL = ("casttakeoffpitwheel", 927, "iiex:cast-takeoff-pitwheel", 1)
SOLEPLATE = ("castsoleplatefull", 960, "iiex:castsoleplate-full", 1)
RING = ("castbreastwheelringshroud", 1036, "iiex:cast-breastwheel-ringshroud", 1)

# Per tap: the floor flasks' pieces (pattern, units, product, impressions) in flask order, and the feed before it: a cold
# start of boxes of pigs, boxes of returned bits, the units the pool must reach and its upper limit; or a top-up of the
# most boxes of pigs it may charge, boxes of returned bits, the units the pool must reach and its upper limit, which is
# TOP_SPAN above the level.
TOP_SPAN = 720 + 40
CANAL_FILL = 1800
TOP_MAX = 4399


def top(boxes, bits, pieces):
    lo = min(sum(p[1] * p[3] for p in pieces) + CANAL_FILL, TOP_MAX)
    return ("top", boxes, bits, lo, lo + TOP_SPAN)


TAPS = (
    ([SPOKE, BOSS], top(6, 0, [SPOKE, BOSS])),
    ([SPOKE, RING], top(6, 1, [SPOKE, RING])),
    ([SPOKE, RING], top(6, 1, [SPOKE, RING])),
    ([SPOKE, SOLEPLATE], top(6, 1, [SPOKE, SOLEPLATE])),
    ([SPOKE, SOLEPLATE], top(6, 1, [SPOKE, SOLEPLATE])),
    ([SPOKE, SOLEPLATE], top(6, 1, [SPOKE, SOLEPLATE])),
    ([SPOKE, PITWHEEL], top(6, 1, [SPOKE, PITWHEEL])),
    ([SPOKE, RING], top(6, 1, [SPOKE, RING])),
    ([BLANK, BLANK], top(6, 1, [BLANK, BLANK])),
    ([BLANK, BEAM], top(6, 0, [BLANK, BEAM])),
    ([RING, RING, RING], top(6, 1, [RING, RING, RING])),
    ([RING, RING, RING], top(6, 1, [RING, RING, RING])),
    ([RING, RING, RING], top(6, 1, [RING, RING, RING])),
)
LADLE_FLASK, LADLE_FLASK_STAND = {"of": "plate-1"}, PLT.c((12, 1, 31))
PLATE_FLASK_2 = {"of": "plate-2"}
TEE_A, TEE_LONG = PLT.cell("tee-a"), PLT.cell("tee-long")
TRUNK_CUT_STAND, LONG_CUT_STAND = PLT.cell("trunk-cut-stand"), PLT.cell("long-cut-stand")
PATTERNS = ("castcanalplate", "castbreastwheelbeam", "castflywheelboss", "castflywheelspoke", "castgearblankspur",
            "casttakeoffpitwheel", "castsoleplatefull", "castbreastwheelringshroud")

# Stations, diagrams, patterns and the parts the plant's main and cupola still need
PLT.lay("table")
add({"complete": {"of": "table"}})
PLT.lay("bench")
add({"complete": {"of": "bench"}})
for dg in ("molten-smallflask", "molten-sandbed", "molten-canal", "pipe-riveted", "furnace-cupola", "item-plate", "item-gearblank",
           "mpenergy-breastwheel", "mpenergy-flywheel", "mpenergy-takeoff"):
    craft("iiex:diagram-" + dg, at={"of": "table"}, with_={"medium": "game:charcoal", "parchment": "game:paper-parchment"})
PLT.lay("anvil-bench")
for out in ["iiex:rivet"] * 5 + ["iiex:hoop"] * 6 + ["iiex:hoop-thin"] * 3:
    add({"interact": {"at": {"of": "anvil-bench"}, "with": {"stack": "game:ingot-iron", "temperature": 1100}, "keys": ["sneak"], "returns": True}})
    add({"call": {"at": {"of": "anvil-bench"}, "method": "Smith", "args": [out]}})
craft("iiex:pipe-riveted-bend-nw", 2, at={"of": "bench"})
craft("iiex:pipe-riveted-tjunction-uns", 1, at={"of": "bench"})
craft("iiex:molten-canal-bend-fire-nw", at={"of": "bench"})
craft("iiex:cupolahat", at={"of": "bench"})
craft("iiex:patternboard", -(-len(PATTERNS) // 2))
for pat in PATTERNS:
    craft("iiex:pattern-" + pat, at={"of": "bench"})
craft("iiex:casting-smallflask-n", 2, at={"of": "bench"})

# The plant re-laid: ground the wheel, the cupola with its drive, the canal with its stations and the floor flasks
PLT.lay("ground")
PLT.raw(RACE)
PLT.lay("wheel")
PLT.raw(WATER)
add({"wait": {"seconds": 3}})
PLT.raw(FLOW)
craft("game:angledgears-s", 4, with_={"S": "game:log-placed-aged-ud"}, at={"of": "bench"})
craft("game:transmission-ns", 2, at={"of": "bench"})
craft("game:clutch-north", 2, with_={"A": "game:log-placed-aged-ud"}, at={"of": "bench"})
PLT.lay("axle-line-cut")
PLT.lay("cupola-drive-cut")
PLT.lay("main-twin", "second-set", "cupola")
PLT.lay("iron-start")
PLT.lay("floor-flask")
PLT.lay("long-flask")
PLT.lay("iron-canal")
PLT.lay("stubs")
FLOOR = tuple(PLT.flasks)
place("plate-1", "iiex:casting-smallflask-n", PLT.c((12, 1, 33)))
place("plate-2", "iiex:casting-smallflask-n", PLT.c((13, 1, 33)))

RAMMED = set()
GREENSAND = [0]
CELL = "BEBehaviorMoltenCell.CellAmount"


def greensand():
    """Takes one greensand from the stock, crafting a batch of 8 when it is out."""
    if not GREENSAND[0]:
        craft("iiex:greensand", with_={"S": "game:sand-granite", "C": "game:clay-blue"})
        GREENSAND[0] = 8
    GREENSAND[0] -= 1


def ram(F, stand, pattern, press=None):
    """Rams the small flask F with greensand from stand, once (a shaken-out flask stands full), and presses the pattern: on
    the flask, or at the cell press for the pit's."""
    add({"stand": {"at": stand}})
    if json.dumps(F) not in RAMMED:
        RAMMED.add(json.dumps(F))
        greensand()
        add({"interact": {"at": F, "with": {"stack": "iiex:greensand"}, "returns": True}})
    add({"expect": {"at": F, "member": "Sand", "equals": "Full"}})
    add({"interact": {"at": press or F, "with": {"stack": "iiex:pattern-" + pattern}, "returns": True}})
    if press:
        add({"expect": {"at": F, "member": "Pressed", "equals": 1}})
    else:
        add({"expect": {"at": F, "member": "HasImpression", "equals": True}})


def ram_floor(fid, pattern, presses):
    """Rams the floor flask fid with greensand, once (a shaken-out flask stands full), and presses the pattern `presses` times."""
    F = {"of": fid}
    add({"stand": {"at": PLT.fstand[fid]}})
    if fid not in RAMMED:
        RAMMED.add(fid)
        greensand()
        add({"interact": {"at": F, "with": {"stack": "iiex:greensand"}, "returns": True}})
    add({"expect": {"at": F, "member": "Sand", "equals": "Full"}})
    for _ in range(presses):
        add({"interact": {"at": F, "with": {"stack": "iiex:pattern-" + pattern}, "returns": True}})
    add({"expect": {"at": F, "member": "HasImpression", "equals": True}})


def wait_fed(fed):
    """Waits for each canal-fed flask of fed, (flask, units) pairs, to hold its units, and expects it hot enough."""
    for V, u in fed:
        add({"wait": {"until": {"at": V, "member": CELL, "min": u}, "max": 600}})
        add({"expect": {"at": V, "member": "BEBehaviorMoltenCell.CellTemperature", "min": MINPOUR}})


def plug(fed, pool_min=0, pool_max=5119):
    """Plugs the tap with 4 fire clay and expects the pool between pool_min and pool_max and each fed flask at its units."""
    add({"select": {"slot": SL["tool"]}})
    add({"interact": {"at": TAP, "face": "w", "control": "irontap", "with": {"stack": "game:clay-fire", "count": 4}, "returns": True}})
    add({"expect": {"at": {"of": "cupola"}, "member": "IronHole.IsPlugged", "equals": True}})
    add({"expect": dict(POOL, min=pool_min, max=pool_max)})
    for V, u in fed:
        add({"expect": {"at": V, "member": CELL, "equals": u}})


def trip(F, fstand, units, fed, held=True, slack=0, pool=(0, 5119), into=None, more=()):
    """One ladle trip: the tap opened with the canal tap shut until the canal-fed flasks of fed, (flask, units) pairs, are
    full, then the ladle takes units at the canal tap and pours flask F. held: the ladle is in its slot, not in the pack.
    slack: the units the ladle may hold above units when the plug lands. pool: the band the pool must hold when the plug lands.
    into: the units F holds when it is poured, units when None. more: (flask, units) pairs poured from the same ladle after F, each from its own stand at fstand."""
    add({"stand": {"at": LADLE_STAND}})
    add({"select": {"slot": LS}})
    add({"interact": {"at": ILT, **({} if held else {"with": {"stack": LADLE}}), "returns": True}})
    add({"expect": {"at": ILT, "member": "IsLadle", "equals": True}})
    add({"select": {"slot": SL["tool"]}})
    add({"interact": {"at": TAP, "face": "w", "control": "irontap", "returns": True, "with": {"stack": "iiex:tool-rabble"}}})
    wait_fed(fed)
    add({"select": {"slot": LS}})
    add({"wait": {"until": {"at": ILT, "member": "LadleCurrentUnits", "min": units}, "max": 400}})
    plug(fed, *pool)
    add({"select": {"slot": LS}})
    add({"expect": {"at": ILT, "member": "LadleCurrentUnits", "min": units, "max": units + slack}})
    add({"interact": {"at": ILT, "keys": ["sneak"], "keep": True, "returns": True}})
    add({"expect": {"at": ILT, "member": "IsLadle", "equals": False}})
    add({"expect": {"slot": LS, "code": LADLE}})
    add({"wait": {"until": {"at": ILT, "member": "CellAmount", "min": 10, "max": 55}, "max": 10}})
    add({"stand": {"at": fstand}})
    for V, u in [(F, units if into is None else into)] + list(more):
        add({"use": {"at": V, "hit": [10.0, 13.5, 11.0], "face": "u", "seconds": 16, "keep": True}})
        add({"expect": {"at": V, "member": CELL, "equals": u}})
        add({"expect": {"at": V, "member": "BEBehaviorMoltenCell.CellTemperature", "min": MINPOUR}})
    add({"stand": {"at": LADLE_STAND}})
    add({"interact": {"at": ILT, "returns": True}})
    add({"expect": {"at": ILT, "member": "LadleCurrentUnits", "min": 0, "max": slack}})


def canal_tap(fed):
    """A tap with no ladle: the tap opened, the canal-fed flasks of fed, (flask, units) pairs, filled and the tap plugged."""
    add({"stand": {"at": LADLE_STAND}})
    add({"select": {"slot": SL["tool"]}})
    add({"interact": {"at": TAP, "face": "w", "control": "irontap", "returns": True, "with": {"stack": "iiex:tool-rabble"}}})
    wait_fed(fed)
    plug(fed)




def tap_round(floor):
    """One cupola tap: every floor flask of the round rammed and pressed, the tap held open until each holds its units, the
    castings set (one soak waiting for every casting), shaken out one flask a hotbar slot and put down, and the canal chipped.
    A round of three flasks first puts down the bits in hotbar slot 3, which its third casting takes. The soaks wait with the blast cut."""
    vessels, fed = [], []
    if len(floor) > 2:
        add({"select": {"slot": 3}})
        add({"interact": {"at": P.drop}})
    for fid, (pat, units, product, presses) in zip(FLOOR, floor):
        ram_floor(fid, pat, presses)
        fed.append(({"of": fid}, units * presses))
        vessels.append(({"of": fid}, PLT.fstand[fid], product, presses))
    canal_tap(fed)
    add({"select": {"slot": SL["rest"]}})
    soak({"all": [{"at": F, "member": "BEBehaviorMoltenCell.IsHardened", "equals": True} for F, _, _, _ in vessels]})
    held = {}
    for slot, (F, fstand, product, presses) in enumerate(vessels, 1):
        add({"stand": {"at": fstand}})
        add({"select": {"slot": slot}})
        add({"interact": {"at": F, "keep": True, "returns": True}})
        held[product] = held.get(product, 0) + presses
        add({"expect": {"code": product, "count": held[product]}})
        add({"expect": {"at": F, "member": CELL, "equals": 0}})
    for slot in range(1, len(vessels) + 1):
        add({"select": {"slot": slot}})
        add({"interact": {"at": P.drop}})
    soak({"all": [{"at": c, "member": "IsHardened", "equals": True} for c in CHIP]})
    P.chip(stow=BIT_SLOTS, tongs=True)


def pickup(gives=False):
    """The ladle taken off its stand into its own slot. gives: the pack takes the ladle back, true only after the trip that
    drew it."""
    add({"stand": {"at": LADLE_STAND}})
    add({"select": {"slot": LS}})
    step = {"interact": {"at": ILT, "keys": ["sneak"], "keep": True, "returns": True}}
    if gives:
        step["gives"] = {LADLE: 1}
    add(step)
    add({"expect": {"at": ILT, "member": "IsLadle", "equals": False}})


CANALPLATE = "iiex:canalplate"



def cut(tee, stand):
    """Puts a canal plate on the tee's n face from the stand."""
    add({"stand": {"at": stand}})
    add({"select": {"code": CANALPLATE}})
    add(S.plate_fit(tee, "n"))
    add({"expect": {"at": tee, "member": "HasPlate", "equals": True}})


def canal_plates():
    """The ladle's small flask pressed twice with the canal plate pattern and poured 240 u by ladle with the trunk to the
    casting bed open, shaken out into slot 1, the canal chipped, and the trunk shut at the first tee and the long flask's
    branch at its tee with one plate each."""
    ram(LADLE_FLASK, LADLE_FLASK_STAND, "castcanalplate")
    ram(PLATE_FLASK_2, LADLE_FLASK_STAND, "castcanalplate")
    trip(LADLE_FLASK, LADLE_FLASK_STAND, 240, [], False, 20, (2400, 3200), 120, [(PLATE_FLASK_2, 120)])
    add({"select": {"slot": SL["rest"]}})
    soak({"all": [{"at": V, "member": "BEBehaviorMoltenCell.IsHardened", "equals": True} for V in (LADLE_FLASK, PLATE_FLASK_2)]})
    pickup(True)
    add({"stand": {"at": LADLE_FLASK_STAND}})
    add({"select": {"slot": 1}})
    add({"interact": {"at": LADLE_FLASK, "keep": True, "returns": True}})
    add({"select": {"slot": 6}})
    add({"interact": {"at": PLATE_FLASK_2, "keep": True, "returns": True}})
    add({"expect": {"slot": 1, "code": CANALPLATE, "count": 2}})
    soak({"all": [{"at": c, "member": "IsHardened", "equals": True} for c in CHIP]})
    P.chip(CHIP, stow=[2, 3, 4, 5], tongs=True)
    cut(TEE_A, TRUNK_CUT_STAND)
    cut(TEE_LONG, LONG_CUT_STAND)
    add({"select": {"slot": SL["rest"]}})


def heat_out():
    """The cupola let out: advanced until idle, at most HEAT_OUT_MAX_HOURS hours (a bound reached fails the step), with
    nothing left in the shaft and the iron set, then the set iron broken out of the hearth window with a crowbar and its
    bits picked up and put down at the drop."""
    add({"select": {"slot": SL["rest"]}})
    add({"repeat": {"until": dict(CUPOLA, member="State", equals="Idle"), "max": HEAT_OUT_MAX_HOURS, "steps": [{"advance": {"hours": 1}}]}})
    add({"expect": dict(CUPOLA, member="BlownIn", equals=False)})
    add({"expect": dict(CUPOLA, member="ShaftChargeUnits", min=0, max=0)})
    add({"expect": dict(CUPOLA, member="Pool.LiquidIronUnits", min=1)})
    add({"repeat": {"until": dict(CUPOLA, member="PoolHardened", equals=True), "max": 30, "steps": [{"advance": {"hours": 1}}]}})
    add({"stand": {"at": TAP_STAND}})
    add({"select": {"slot": SL["tool"]}})
    add({"expect": dict(CUPOLA, member="Pool.TotalUnits", min=1)})
    add({"repeat": {"until": dict(CUPOLA, member="Pool.TotalUnits", max=0), "max": 8,
                    "steps": [{"interact": {"at": HEARTH, "with": {"stack": "game:crowbar-iron"}, "seconds": 1, "returns": True}}]}})
    add({"select": {"slot": 1}})
    add({"pickup": {"at": HEARTH, "code": BIT}})
    add({"expect": {"code": BIT}})
    add({"interact": {"at": P.drop}})
    add({"select": {"slot": SL["rest"]}})


def melt(code, n):
    """One metal box tipped in at the open door and shut, then advanced an hour at a time until the whole shaft's burden is
    melted, at most MELT_MAX_HOURS hours (a bound reached fails the step), and the raceway read to still hold carbon."""
    door_lever(True)
    charge([(code, n)])
    door_lever(False)
    add({"repeat": {"until": dict(CUPOLA, member="ShaftBurdenUnits", max=0), "max": MELT_MAX_HOURS, "steps": [{"advance": {"hours": 1}}]}})
    add({"expect": dict(CUPOLA, member="ZoneCarbonUnits", min=1)})


def top_up(boxes, bits, lo, hi):
    """The cupola topped up: the board reads no coke due, then the bit boxes and then
    boxes of pigs while the pool is under lo, each melted before the next goes in; the pool then holds between lo and hi,
    and a coke box makes up the bed the melting burned.

    boxes: the most boxes of pigs. bits: boxes of returned bits. lo, hi: the units of liquid iron the pool must reach and
    may hold."""
    add({"select": {"slot": SL["tool"]}})
    add({"expect": {"at": {"of": P.door}, "member": "CokeDue", "equals": False}})
    for _ in range(bits):
        melt(BIT, BITBOX)
    pig = P.grab(melt, "iiex:pig", 10)
    add({"repeat": {"until": dict(POOL, min=lo), "times": boxes, "steps": pig}})
    add({"select": {"slot": SL["rest"]}})
    add({"expect": dict(POOL, min=lo, max=hi)})
    add({"select": {"slot": SL["tool"]}})
    P.feed()
    add({"select": {"slot": SL["rest"]}})


blast(True, False)
add({"select": {"slot": SL["tool"]}})
door_lever(True)
charge([("game:coke", 12)] + [("iiex:pig", 10)] * 7)
door_lever(False)
light()
add({"select": {"slot": SL["rest"]}})
add({"wait": {"until": dict(POOL, min=4690), "max": 600}})
add({"expect": dict(POOL, min=4690, max=5119)})
canal_plates()
for floor, (kind, boxes, bits, lo, hi) in TAPS:
    if kind == "start":
        heat_out()
        P.start(boxes, bits, lo, hi)
    else:
        top_up(boxes, bits, lo, hi)
    tap_round(floor)
add({"select": {"slot": SL["rest"]}})

pack = S.pack(
    "all",
    {
        "game:charcoal": 10, "game:paper-parchment": 10, "game:plank-*": 64, "game:resin": 19, "game:stick": 24, "game:fat-rendered": 10, "game:log-placed-aged-ud": 6, "game:saw-iron": 1,
        "game:hammer-iron": 1, "game:wrench-iron": 1, "game:chisel-iron": 1, "game:knife-generic-iron": 1, "game:tongs": 1, "game:crowbar-iron": 1,
        "game:torch-basic-lit-up": 1, "game:metalplate-iron": 21, "game:rod-iron": 8, "game:ingot-iron": 14, "game:refractorybricks-good-tier1": 1, "game:anvil-iron": 1,
        "game:sand-granite": 43, "game:clay-blue": 1, "game:clay-fire": 70, "game:metalnailsandstrips-iron": 2,
        "game:burnedbrick-fire": 6, "game:mortar": 1,
        "game:coke": 840,
    },
    after={"iiex/setups/casting-plant": 1, "iiex/setups/casting-plant-blast": K},
    grants=[
        {"code": "iiex:chargingbox", "count": 1, "until": "CBR"},
        {"code": "iiex:tool-rabble", "count": 1, "until": "IG32t"},
        {"code": "iiex:trowel-iron", "count": 1, "until": "IG32t"},
        {"code": "iiex:bolt", "count": 102, "until": "CC4b"},
    ],
)

pack["ends"] = {"stacks": {"iiex:rivet": 12, "iiex:cast-flywheel-spoke": 8, "iiex:cast-flywheel-boss": 1,
                           "iiex:castsoleplate-full": 3, "iiex:cast-takeoff-pitwheel": 1,
                           "iiex:castgearblankspur": 3, "iiex:cast-breastwheel-beam": 3, "iiex:cast-breastwheel-ringshroud": 12,
                           "iiex:pig": 4, "iiex:molten-shankladle-riveted-dried-n": 1}}

DESCRIPTION = (
    "The floor-flask line of play-power's casting. The plant of casting-plant-blast is re-laid on its wheel at (0, 0, 20) as in "
    "play-power-foundry-small, laying two tub sets and two clutches, with the canal, the tap, the long flask's pit and the four floor flasks placed as blocks; the table and "
    "bench make the diagrams and the eight patterns. The canal plates are poured first, one shutting the trunk at the first tee and "
    "one the long flask's branch. Thirteen tap rounds follow, each rammed and pressed in the floor flasks as the round needs and "
    "opened by a top-up of the cupola: 29 pours in all, every one at or above 1300 C, "
    "the canal chipped after each round, its bits put down with tongs in the off hand, and charged back from the second round on. "
    "The file hands on 3 iiex:cast-breastwheel-beam, 1 iiex:cast-flywheel-boss, 8 iiex:cast-flywheel-spoke, 3 iiex:castgearblankspur, "
        "1 iiex:cast-takeoff-pitwheel, 3 iiex:castsoleplate-full, 12 iiex:cast-breastwheel-ringshroud, 4 iiex:pig and the dried shank ladle in ends.stacks. No casting is granted. "
    "The grants are the charging box until CBR, the rabble until IG32t and 40 bolts until CC4b; the stand-ins are the tools gathered. "
    "The pack takes %d runs of casting-plant-blast (36 pigs a run)." % K
)

out = S.head("play-power-foundry-floor", DESCRIPTION, lead={"timeout": 6000, "plot": [36, 24, 68], "ground": 2}, live="playthrough")
out.update({
    "recipes": True,
    "load": [
        "game:rapidwater-*", "game:water-*", "game:waterwheel-*", "game:woodenaxle-*", "game:angledgears-*",
        "game:torch-basic-lit-up", "game:clay-fire", "game:rock-granite", "game:plank-*", "game:charcoal",
        "game:paper-parchment", "game:resin", "game:stick", "game:fat-rendered", "game:log-placed-aged-ud", "game:saw-iron", "game:transmission-*", "game:clutch-*", "game:hammer-iron", "game:wrench-iron", "game:chisel-iron", "game:knife-generic-iron", "game:tongs", "game:crowbar-iron",
        "game:sand-granite", "game:clay-blue", "game:anvil-*", "game:ingot-iron", "game:workitem-iron", "game:coke", "game:metalnailsandstrips-iron",
    ],
    "steps": P.steps,
    "seconds": 12,
    "record": {},
    "pack": pack,
})
with open(os.path.join(OUT, "play-power-foundry-floor.json"), "w") as f:
    json.dump(out, f, indent=2)
    f.write("\n")
