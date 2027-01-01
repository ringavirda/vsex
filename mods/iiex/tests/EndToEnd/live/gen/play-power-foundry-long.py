"""Writes play-power-foundry-long.json.

The plant of play-power-foundry-floor, its floor flasks left empty, and the long flask raised by complete: the sixteen pours of
play-power's long castings, the shrouds in threes and the take-off standards one a pour open in the drag, the two flywheel
standard soles closed under the cope, the shear's sole plates, blade standard, side frames and lever, twice over, one a pour open in the drag. Reads casting-plant-blast.json from the setups dir.

Usage: python3 -I play-power-foundry-long.py <setups dir> [<out dir>]; the out dir defaults to the setups dir.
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

K = 16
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
P.pool, P.tap_at, P.tap_stand, P.minpour = POOL, TAP, TAP_STAND, MINPOUR
P.bit, P.bitbox, P.bit_slots = BIT, BITBOX, 3
CHIP, CHIPSTAND = PLT.chip(), PLT.chip_stands()
P.chip_cells, P.chip_stands, P.drop = CHIP, CHIPSTAND, PLT.c((17, 1, 35))

HEARTH = PLT.c((25, 2, 40))


# A pour is fed by a top-up of the most boxes of pigs it may charge, boxes of returned bits, the units the pool must reach and
# its upper limit, the pool's capacity.
POOL_CAP = 5119
CANAL_FILL = 600
TOP_MAX = 4399


def top(boxes, bits, units):
    lo = min(units + CANAL_FILL, TOP_MAX)
    return ("top", boxes, bits, lo, POOL_CAP)

LADLE_FLASK, LADLE_FLASK_STAND = {"of": "plate-1"}, PLT.c((12, 1, 31))
PLATE_FLASK_2 = {"of": "plate-2"}
TEE_LONG = PLT.cell("tee-long")
PATTERNS = ("castcanalplate", "castbreastwheelshroud", "casttakeoffstandard", "castflywheelstandardsole",
            "castshearsoleplates", "castshearbladestandard", "castshearsideframes", "castshearlever")

# Stations, diagrams, patterns and the parts the plant's main and cupola still need
PLT.lay("table")
add({"complete": {"of": "table"}})
PLT.lay("bench")
add({"complete": {"of": "bench"}})
for dg in ("molten-smallflask", "molten-sandbed", "molten-canal", "pipe-riveted", "furnace-cupola", "item-plate",
           "mpenergy-breastwheel", "mpenergy-flywheel", "mpenergy-takeoff", "shear"):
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



def canal_plates():
    """The ladle's small flask pressed twice with the canal plate pattern and poured 240 u by ladle with the trunk to the
    casting bed open, shaken out into slot 1 and the canal chipped."""
    ram(LADLE_FLASK, LADLE_FLASK_STAND, "castcanalplate")
    ram(PLATE_FLASK_2, LADLE_FLASK_STAND, "castcanalplate")
    trip(LADLE_FLASK, LADLE_FLASK_STAND, 240, [], False, 20, (2400, 3200), 120, [(PLATE_FLASK_2, 120)])
    add({"select": {"slot": SL["rest"]}})
    soak({"all": [{"at": V, "member": "BEBehaviorMoltenCell.IsHardened", "equals": True} for V in (LADLE_FLASK, PLATE_FLASK_2)]})
    pickup(True)
    add({"stand": {"at": LADLE_FLASK_STAND}})
    add({"select": {"slot": 1}})
    add({"interact": {"at": LADLE_FLASK, "keep": True, "returns": True}, "gives": {CANALPLATE: 1}})
    add({"select": {"slot": 6}})
    add({"interact": {"at": PLATE_FLASK_2, "keep": True, "returns": True}, "gives": {CANALPLATE: 1}})
    add({"expect": {"slot": 1, "code": CANALPLATE, "count": 2}})
    soak({"all": [{"at": c, "member": "IsHardened", "equals": True} for c in CHIP]})
    P.chip(CHIP, stow=[2, 3, 4, 5])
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
    boxes of pigs while the pool is under lo, each melted before the next goes in; the pool then holds between lo and hi.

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


add({"complete": {"of": "long"}})
add({"expect": {"at": {"of": "long"}, "member": "ExRightClickConstructable.CurrentCompletedStage", "equals": 7}})
add({"expect": {"at": {"of": "long"}, "member": "CopeFitted", "equals": True}})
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
LONG = {"of": "long"}
LONG_CELL = {"of": "long", "cell": [0, -1, 0]}
FEED_STAND, LONG_STAND = PLT.cell("feed-stand"), PLT.cell("long-stand")
LFEED, LONG_END = PLT.cell("long-feed"), PLT.cell("long-end")
HAMMER = {"stack": "game:hammer-iron"}
COPE_CELL = {"of": "long", "cell": [-2, 1, 3]}
COPE_TOP_CELL = {"of": "long", "cell": [0, -1, 2]}
CRAMPS = (("cramp1", {"of": "long", "cell": [0, 0, 3]}), ("cramp2", {"of": "long", "cell": [0, 0, 0]}))
LCHIP = [PLT.cell("iron-start"), TEE_LONG, LFEED, LONG_END]


def chip_long():
    """The set iron of the tap line chiselled out cell by cell from the feed stand, the plate drawn off the long feed's south
    face, and the bits put down at the drop."""
    soak({"all": [{"at": c, "member": "IsHardened", "equals": True} for c in LCHIP]})
    add({"select": {"slot": SL["tool"]}})
    add({"stand": {"at": FEED_STAND}})
    for c in LCHIP:
        add({"expect": {"at": c, "member": "Solidified", "equals": True}})
        add({"interact": {"at": c, "with": {"stack": "game:chisel-iron"}, "offHand": HAMMER, "returns": True}})
        add({"expect": {"at": c, "member": "Solidified", "equals": False}})
    add({"interact": {"at": LFEED, "control": "plate-s", "with": {"stack": "game:tongs"}, "returns": True}, "gives": {CANALPLATE: 1}})
    add({"expect": {"at": LFEED, "member": "HasPlate", "equals": False}})
    for n in range(2, 5):
        add({"select": {"slot": n}})
        add({"interact": {"at": P.drop}})
    add({"expect": {"slot": 5, "code": None}})
    add({"select": {"slot": SL["rest"]}})


def open_branch():
    """The long branch opened after the canal plates are cast: one plate put on the long tee's west face so the tap's iron
    reaches only the long flask, and the set iron of the long feed and end chiselled out."""
    add({"stand": {"at": FEED_STAND}})
    add({"expect": {"slot": 1, "code": CANALPLATE, "count": 2}})
    add({"select": {"slot": 1}})
    add(S.plate_fit(TEE_LONG, "w"))
    add({"expect": {"at": TEE_LONG, "member": "HasPlate", "equals": True}})
    add({"expect": {"slot": 1, "code": CANALPLATE, "count": 1}})
    add({"select": {"slot": SL["tool"]}})
    for c in (LFEED, LONG_END):
        add({"expect": {"at": c, "member": "Solidified", "equals": True}})
        add({"interact": {"at": c, "with": {"stack": "game:chisel-iron"}, "offHand": HAMMER, "returns": True}})
        add({"expect": {"at": c, "member": "Solidified", "equals": False}})
    for n in range(2, 5):
        add({"select": {"slot": n}})
        add({"interact": {"at": P.drop}})
    add({"select": {"slot": SL["rest"]}})


def long_pour(pattern, units, product, presses, closed=False, share=0):
    """One long pour: the drag rammed before the first (a shaken-out flask stands full), `pattern` pressed `presses` times, the cope closed, rammed and wedged when closed, the
    tap held open until the cell holds units * presses + share, the cast set and shaken out into the lowest free hotbar slot, which then holds that casting."""
    total = units * presses + share
    add({"stand": {"at": LONG_STAND}})
    add({"select": {"slot": SL["rest"]}})
    if "long" not in RAMMED:
        RAMMED.add("long")
        greensand()
        add({"interact": {"at": LONG_CELL, "control": "sand", "with": {"stack": "iiex:greensand"}, "returns": True}})
    add({"expect": {"at": LONG, "member": "Sand", "equals": "Full"}})
    for _ in range(presses):
        add({"interact": {"at": LONG_CELL, "control": "sand", "with": {"stack": "iiex:pattern-" + pattern}, "returns": True}})
    add({"expect": {"at": LONG, "member": "Pressed", "equals": presses}})
    if closed:
        add({"interact": {"at": COPE_CELL, "control": "cope", "returns": True}})
        add({"expect": {"at": LONG, "member": "CopeOpen", "equals": False}})
        greensand()
        add({"interact": {"at": COPE_TOP_CELL, "control": "cope", "with": {"stack": "iiex:greensand"}, "returns": True}})
        add({"expect": {"at": LONG, "member": "CopeSand", "equals": "Full"}})
        for c, cell in CRAMPS:
            add({"interact": {"at": cell, "control": c, "with": HAMMER, "returns": True}})
        add({"expect": {"at": LONG, "member": "Wedged", "equals": True}})
    canal_tap([(LONG, total)])
    add({"expect": {"at": LONG, "member": CELL, "equals": total}})
    add({"stand": {"at": FEED_STAND}})
    add(S.plate_fit(LFEED, "s", CANALPLATE))
    add({"expect": {"at": LFEED, "member": "HasPlate", "equals": True}})
    add({"select": {"slot": SL["rest"]}})
    soak({"at": LONG, "member": "BEBehaviorMoltenCell.IsHardened", "equals": True})
    add({"stand": {"at": LONG_STAND}})
    if closed:
        for c, cell in CRAMPS:
            add({"interact": {"at": cell, "control": c, "with": HAMMER, "returns": True}})
        add({"expect": {"at": LONG, "member": "Wedged", "equals": False}})
        add({"interact": {"at": COPE_TOP_CELL, "control": "cope", "returns": True}})
        add({"expect": {"at": LONG, "member": "CopeOpen", "equals": True}})
    add({"select": {"slot": 2}})
    add(S.shake_long("long"))
    add({"expect": {"code": product, "count": presses}})
    add({"expect": {"at": LONG, "member": CELL, "equals": 0}})
    chip_long()


POURS = (
    [("castbreastwheelshroud", 472, "iiex:cast-breastwheel-shroud", 3, False, 0)] * 4
    + [("casttakeoffstandard", 1665, "iiex:cast-takeoff-standard", 1, False, 0)] * 2
    + [("castflywheelstandardsole", 3465, "iiex:cast-flywheel-standardsole", 1, True, 190)] * 2
    + [("castshearsoleplates", 2220, "iiex:cast-shear-soleplates", 1, False, 0),
       ("castshearbladestandard", 1435, "iiex:cast-shear-bladestandard", 1, False, 0),
       ("castshearsideframes", 1115, "iiex:cast-shear-sideframes", 1, False, 0),
       ("castshearlever", 2510, "iiex:cast-shear-lever", 1, False, 0)] * 2
)

open_branch()
for n, (pat, units, product, presses, closed, share) in enumerate(POURS):
    kind, boxes, bits, lo, hi = top(6, 0, units * presses + share)
    top_up(boxes, bits, lo, hi)
    long_pour(pat, units, product, presses, closed, share)
add({"select": {"slot": SL["rest"]}})

pack = S.pack(
    "all",
    {
        "game:charcoal": 10, "game:paper-parchment": 10, "game:plank-*": 64, "game:resin": 19, "game:stick": 24, "game:fat-rendered": 10, "game:log-placed-aged-ud": 6, "game:saw-iron": 1,
        "game:hammer-iron": 1, "game:wrench-iron": 1, "game:chisel-iron": 1, "game:knife-generic-iron": 1, "game:tongs": 1, "game:crowbar-iron": 1,
        "game:torch-basic-lit-up": 1, "game:metalplate-iron": 21, "game:rod-iron": 12, "game:ingot-iron": 14, "game:refractorybricks-good-tier1": 1, "game:anvil-iron": 1,
        "game:sand-granite": 43, "game:clay-blue": 1, "game:clay-fire": 82, "game:metalnailsandstrips-iron": 2,
        "game:burnedbrick-fire": 6, "game:mortar": 1,
        "game:coke": 828,
    },
    after={"iiex/setups/casting-plant": 1, "iiex/setups/casting-plant-blast": K},
    grants=[
        {"code": "iiex:chargingbox", "count": 1, "until": "CBR"},
        {"code": "iiex:tool-rabble", "count": 1, "until": "IG32t"},
        {"code": "iiex:bolt", "count": 102, "until": "CC4b"},
        {"code": "iiex:trowel-iron", "count": 1, "until": "IG32t"},
        {"code": "iiex:cast-longflask-dragbar", "count": 4, "until": "LONGFLASK"},
        {"code": "iiex:cast-longflask-dragside", "count": 6, "until": "LONGFLASK"},
        {"code": "iiex:cast-longflask-dragcornerl", "count": 2, "until": "LONGFLASK"},
        {"code": "iiex:cast-longflask-dragcornerr", "count": 2, "until": "LONGFLASK"},
        {"code": "iiex:cast-longflask-dragendnorth", "count": 1, "until": "LONGFLASK"},
        {"code": "iiex:cast-longflask-dragendsouth", "count": 1, "until": "LONGFLASK"},
        {"code": "iiex:cast-longflask-copesideeast", "count": 2, "until": "LONGFLASK"},
        {"code": "iiex:cast-longflask-copewest", "count": 1, "until": "LONGFLASK"},
        {"code": "iiex:cast-longflask-copesidemiddle", "count": 2, "until": "LONGFLASK"},
        {"code": "iiex:cast-longflask-copeendnorth", "count": 1, "until": "LONGFLASK"},
        {"code": "iiex:cast-longflask-copeendsouth", "count": 1, "until": "LONGFLASK"},
        {"code": "iiex:cast-longflask-copebar", "count": 4, "until": "LONGFLASK"},
        {"code": "iiex:cast-longflask-copehinge", "count": 2, "until": "LONGFLASK"},
        {"code": "iiex:cast-longflask-copeanchor", "count": 2, "until": "LONGFLASK"},
    ],
)

pack["ends"] = {"stacks": {"iiex:rivet": 12, "iiex:cast-breastwheel-shroud": 12, "iiex:cast-takeoff-standard": 2,
                           "iiex:cast-flywheel-standardsole": 2, "iiex:cast-shear-soleplates": 2, "iiex:cast-shear-bladestandard": 2,
                           "iiex:cast-shear-sideframes": 2, "iiex:cast-shear-lever": 2, "iiex:canalplate": 2, "iiex:pig": 4, "iiex:molten-shankladle-riveted-dried-n": 1}}

DESCRIPTION = (
    "The long-flask line of play-power's casting. The plant of casting-plant-blast is re-laid on its wheel at (0, 0, 20) as in "
    "play-power-foundry-floor, laying two tub sets and two clutches as play-power-foundry-small does, with the canal, tap and the long flask's pit placed as blocks and the long flask raised by complete. "
    "The canal plates are poured first, then the long branch is opened and sixteen long pours follow, each fed by a top-up: the "
    "shrouds in threes and the take-off standards one a pour open in the drag, the two flywheel standard soles closed under the cope, and the shear's sole plates, blade standard, side frames and lever, twice over, one a pour open in the drag."
)

out = S.head("play-power-foundry-long", DESCRIPTION, lead={"timeout": 6000, "plot": [36, 24, 68], "ground": 2}, live="playthrough")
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
with open(os.path.join(OUT, "play-power-foundry-long.json"), "w") as f:
    json.dump(out, f, indent=2)
    f.write("\n")
