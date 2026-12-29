"""Writes play-power-foundry-small.json.

The plant's layout is plant.py's, laid at (0, 0, 20) with tees and one-cell canals placed. Reads casting-plant-blast.json
from the setups dir.

Usage: python3 -I play-power-foundry-small.py <setups dir> [<out dir>]; the out dir defaults to the setups dir.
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
P.floor = [23, 0, 63]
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

K = 14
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
P.bit, P.bitbox = BIT, BITBOX
CHIP, CHIPSTAND = [c for c in PLT.small_chip() if c != PLT.c((22, 1, 39))], PLT.small_chip_stands()
P.drop = PLT.c((17, 1, 35))

HEARTH = PLT.c((25, 2, 40))

CASING = ("castcasingplates", 640, "iiex:castplate-casing", 2)
CENTRE = ("castbreastwheelcentre", 439, "iiex:cast-breastwheel-centre")
BLANK = ("castgearblankpinion", 391, "iiex:castgearblankpinion")
WHEEL = ("casthandwheel", 35, "iiex:casthandwheel")
BOX = ("castcouplingbox", 1426, "iiex:castcouplingbox", 2)
LAST_BOX = ("castcouplingbox", 713, "iiex:castcouplingbox", 1)
# The hotbar stacks of bits the shuttle's share comes out as.
SHARE_STACKS = 2
SHUTTLE = ("castbreastwheelshuttle", 1086, "iiex:cast-breastwheel-shuttle")

# Per round: the floor flasks' pieces (pattern, units, product, impressions) in flask order, the ladle's piece or None,
# whether the shuttle is canal-fed into the pit, and the feed before it: a cold start
# of boxes of pigs, boxes of returned bits, the units the pool must reach and, where a band wants more than the 350
# above it, its upper limit; or a top-up of the most boxes of pigs it may charge, boxes of returned bits, the units
# the pool must reach and its upper limit, which is TOP_SPAN above the level.
TOP_SPAN = 720 + 40
TAPS = (
    ([CASING, CASING], None, False, ("top", 3, 0, 3800, 3800 + TOP_SPAN)),
    ([CASING, CASING], CENTRE, False, ("top", 6, 1, 4000, 4000 + TOP_SPAN)),
    ([CASING, CASING], CENTRE, False, ("start", 5, 1, 4000, 4350)),
    ([CASING, CASING], BLANK, False, ("top", 6, 1, 4000, 4000 + TOP_SPAN)),
    ([CASING, CASING], BLANK, False, ("start", 5, 1, 4000, 4350)),
    ([CASING, CASING], BLANK, False, ("top", 5, 1, 3600, 3600 + TOP_SPAN)),
    ([BOX, BOX], BLANK, False, ("start", 6, 1, 4500, 5100)),
    ([BOX, BOX], BLANK, False, ("top", 6, 1, 4350, 4350 + TOP_SPAN)),
    ([LAST_BOX], WHEEL, True, ("top", 5, 1, 3300, 3300 + TOP_SPAN)),
)
LADLE_FLASK, LADLE_FLASK_STAND = {"of": "plate-1"}, PLT.c((12, 1, 31))
PLATE_FLASK_2 = {"of": "plate-2"}
FLOOR = ("flask-b", "flask-c")
PIT = {"of": "pit"}
TEE_PIT, CUT_STAND = PLT.c((18, 1, 40)), PLT.c((17, 1, 41))
PIT_STAND, PIT_PRESS = PLT.c((18, 1, 34)), PLT.c((19, 1, 36))
PATTERNS = ("castcanalplate", "castcasingplates", "castbreastwheelcentre", "castgearblankpinion", "casthandwheel",
            "castbreastwheelshuttle", "castcouplingbox")

# Stations, diagrams, patterns and the parts the plant's main and cupola still need
PLT.lay("table")
add({"complete": {"of": "table"}})
PLT.lay("bench")
add({"complete": {"of": "bench"}})
for dg in ("molten-smallflask", "molten-sandbed", "molten-canal", "pipe-riveted", "furnace-cupola", "item-plate", "item-gearblank",
           "mpenergy-breastwheel", "mpenergy-disengagingcoupling"):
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

# The plant re-laid: ground with the pit dug, the wheel, the cupola with its drive, the canal with its stations
PLT.lay("small-ground")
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
PLANT.LAYOUT["power-small-canal"] = [row for row in PLANT.LAYOUT["small-canal"]
                                     if row[1] not in ("tee-coupling", "coupling-feed", (22, 1, 40))]
place("run-east", PLANT.CF + "straight-fire-we", PLT.c((22, 1, 40)))
PLT.lay("power-small-canal")
PLT.lay("small-stubs")
PLT.lay("small-pit")
place("plate-1", "iiex:casting-smallflask-n", PLT.c((12, 1, 33)))
place("plate-2", "iiex:casting-smallflask-n", PLT.c((13, 1, 33)))

RAMMED = set()
GREENSAND = [0]
CELL = "BEBehaviorMoltenCell.CellAmount"


def put_down(slots):
    """Puts each hotbar slot's stack down at the drop, tongs in the off hand for metal still too hot to hold."""
    for slot in slots:
        add({"select": {"slot": slot, "offHand": {"stack": "game:tongs"}}})
        add({"interact": {"at": P.drop}})


def chip(cells, slots):
    """Chisels the set iron out of the canal cells and puts the bits down from the hotbar slots they fill."""
    add({"select": {"slot": SL["tool"]}})
    for c in cells:
        add({"stand": {"at": min(CHIPSTAND, key=lambda p: (p[0] - c[0]) ** 2 + (p[2] - c[2]) ** 2)}})
        add({"interact": {"at": c, "with": {"stack": "game:chisel-iron"}, "offHand": {"stack": "game:hammer-iron"}, "returns": True}})
        add({"expect": {"at": c, "member": "Solidified", "equals": False}})
    put_down(slots)
    add({"select": {"slot": SL["rest"]}})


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


def trip(F, fstand, units, held=True, slack=0, pool=(0, 5119), into=None, more=()):
    """One ladle trip: the ladle parked at the canal tap, the tap opened until the ladle holds units and plugged, the ladle
    lifted and poured into flask F. held: the ladle is in its slot, not in the pack, and stays in it after the pour.
    slack: the units the ladle may hold above units when the plug lands. pool: the band the pool must hold when the plug lands.
    into: the units F holds when it is poured, units when None. more: (flask, units) pairs poured from the same ladle after F, each from its own stand at fstand."""
    add({"stand": {"at": LADLE_STAND}})
    add({"select": {"slot": LS}})
    add({"interact": {"at": ILT, **({} if held else {"with": {"stack": LADLE}}), "returns": True}})
    add({"expect": {"at": ILT, "member": "IsLadle", "equals": True}})
    add({"select": {"slot": SL["tool"]}})
    add({"interact": {"at": TAP, "face": "w", "control": "irontap", "returns": True, "with": {"stack": "iiex:tool-rabble"}}})
    add({"select": {"slot": LS}})
    add({"wait": {"until": {"at": ILT, "member": "LadleCurrentUnits", "min": units}, "max": 400}})
    plug([], *pool)
    add({"select": {"slot": LS}})
    add({"expect": {"at": ILT, "member": "LadleCurrentUnits", "min": units, "max": units + slack}})
    add({"interact": {"at": ILT, "keys": ["sneak"], "keep": True, "returns": True}}, **({} if held else {"gives": {LADLE: 1}}))
    add({"expect": {"at": ILT, "member": "IsLadle", "equals": False}})
    add({"expect": {"slot": LS, "code": LADLE}})
    add({"wait": {"until": {"at": ILT, "member": "CellAmount", "min": 10, "max": 55}, "max": 10}})
    add({"stand": {"at": fstand}})
    for V, u in [(F, units if into is None else into)] + list(more):
        add({"use": {"at": V, "hit": [10.0, 13.5, 11.0], "face": "u", "seconds": 16, "keep": True}})
        add({"expect": {"at": V, "member": CELL, "equals": u}})
        add({"expect": {"at": V, "member": "BEBehaviorMoltenCell.CellTemperature", "min": MINPOUR}})
    add({"select": {"slot": SL["rest"]}})


def canal_tap(fed):
    """A tap with no ladle: the tap opened, the canal-fed flasks of fed, (flask, units) pairs, filled and the tap plugged."""
    add({"stand": {"at": LADLE_STAND}})
    add({"select": {"slot": SL["tool"]}})
    add({"interact": {"at": TAP, "face": "w", "control": "irontap", "returns": True, "with": {"stack": "iiex:tool-rabble"}}})
    wait_fed(fed)
    plug(fed)


MAIN = CHIP[:6]
LADLE_CELL, PIT_CELLS = PLT.c((20, 1, 39)), [PLT.c((18, 1, 39)), PLT.c((18, 1, 38))]
STUBS = CHIP[-5:]


def tap_round(floor, piece, shuttle, cold):
    """One round of castings: the ladle's piece on a tap of its own while no floor flask holds an impression, then the
    floor flasks and the pit rammed and pressed and filled on a second tap, the castings set (one soak waiting for every casting), shaken out one flask a
    hotbar slot and put down and the canal chipped."""
    vessels, fed = [], []
    if piece:
        ram(LADLE_FLASK, LADLE_FLASK_STAND, piece[0])
        trip(LADLE_FLASK, LADLE_FLASK_STAND, piece[1], slack=20)
    for fid, (pat, units, product, presses) in zip(FLOOR, floor):
        ram_floor(fid, pat, presses)
        fed.append(({"of": fid}, units))
        vessels.append(({"of": fid}, PLT.fstand[fid], product))
    if piece:
        vessels.append((LADLE_FLASK, LADLE_FLASK_STAND, piece[2]))
    if shuttle:
        ram(PIT, PIT_STAND, SHUTTLE[0], PIT_PRESS)
        fed.append((PIT, SHUTTLE[1]))
        vessels.append((PIT, PIT_STAND, SHUTTLE[2]))
    canal_tap(fed)
    add({"select": {"slot": SL["rest"]}})
    soak({"all": [{"at": F, "member": "BEBehaviorMoltenCell.IsHardened", "equals": True} for F, _, _ in vessels]})
    held = {}
    for slot, (F, fstand, product) in enumerate(vessels, 1):
        add({"stand": {"at": fstand}})
        add({"select": {"slot": slot}})
        add({"interact": {"at": F, "keep": True, "returns": True}})
        held[product] = held.get(product, 0) + next((p[3] for p in floor if p[2] == product), 1)
        add({"expect": {"code": product, "count": held[product]}})
        add({"expect": {"at": F, "member": CELL, "equals": 0}})
    put_down(range(1, len(vessels) + 1 + (SHARE_STACKS if shuttle else 0)))
    cells = MAIN + [LADLE_CELL] + STUBS + (PIT_CELLS if shuttle else [])
    soak({"all": [{"at": c, "member": "IsHardened", "equals": True} for c in cells]})
    chip(cells, [1, 2, 3, 4])


CANALPLATE = "iiex:canalplate"


def cut(tee, face):
    """Puts a canal plate on the tee's face from the cut stand."""
    add({"stand": {"at": CUT_STAND}})
    add({"select": {"code": CANALPLATE}})
    add(S.plate_fit(tee, face))
    add({"expect": {"at": tee, "member": "HasPlate", "equals": True}})


def canal_plates():
    """Two small flasks, each pressed with the canal plate pattern, poured 120 u each from one ladle with the tail to the
    casting bed open, both plates shaken out into slot 1, the canal chipped, and the tail shut at the pit's tee with one plate and the
    pit's feed with the other."""
    ram(LADLE_FLASK, LADLE_FLASK_STAND, "castcanalplate")
    ram(PLATE_FLASK_2, LADLE_FLASK_STAND, "castcanalplate")
    trip(LADLE_FLASK, LADLE_FLASK_STAND, 240, False, 20, (2600, 3200), 120, [(PLATE_FLASK_2, 120)])
    soak({"all": [{"at": V, "member": "BEBehaviorMoltenCell.IsHardened", "equals": True} for V in (LADLE_FLASK, PLATE_FLASK_2)]})
    add({"stand": {"at": LADLE_FLASK_STAND}})
    add({"select": {"slot": 1}})
    add({"interact": {"at": LADLE_FLASK, "keep": True, "returns": True}})
    add({"select": {"slot": 6}})
    add({"interact": {"at": PLATE_FLASK_2, "keep": True, "returns": True}})
    add({"expect": {"slot": 1, "code": CANALPLATE, "count": 2}})
    soak({"all": [{"at": c, "member": "IsHardened", "equals": True} for c in CHIP]})
    chip(CHIP, [2, 3, 4, 5])
    cut(TEE_PIT, "w")
    cut(TEE_PIT, "n")
    add({"select": {"slot": SL["rest"]}})


def open_pit():
    """The pit's feed opened: its n plate drawn with tongs, the w plate left shutting the tail, and put down at the drop."""
    add({"stand": {"at": CUT_STAND}})
    add({"select": {"slot": SL["tool"]}})
    add({"interact": {"at": TEE_PIT, "control": "plate-n", "with": {"stack": "game:tongs"}, "returns": True}})
    add({"expect": {"at": TEE_PIT, "member": "PlateFace", "equals": "w"}})
    add({"select": {"code": CANALPLATE}})
    add({"interact": {"at": P.drop}})
    add({"select": {"slot": SL["rest"]}})


def heat_out():
    """The cupola let out: advanced until idle, at most HEAT_OUT_MAX_HOURS hours (a bound reached fails the step), with
    nothing left in the shaft, and until its iron and slag have set, then the set iron broken out of the hearth window with a
    crowbar and its bits picked up with tongs and put down at the drop."""
    add({"select": {"slot": SL["rest"]}})
    add({"repeat": {"until": dict(CUPOLA, member="State", equals="Idle"), "max": HEAT_OUT_MAX_HOURS, "steps": [{"advance": {"hours": 1}}]}})
    add({"expect": dict(CUPOLA, member="BlownIn", equals=False)})
    add({"expect": dict(CUPOLA, member="ShaftChargeUnits", min=0, max=0)})
    add({"expect": dict(CUPOLA, member="Pool.LiquidIronUnits", min=1)})
    add({"repeat": {"until": {"all": [dict(CUPOLA, member=m, max=0) for m in ("Pool.LiquidIronUnits", "Pool.LiquidSlagUnits")]}, "max": 30, "steps": [{"advance": {"hours": 1}}]}})
    add({"stand": {"at": TAP_STAND}})
    add({"select": {"slot": SL["tool"]}})
    add({"expect": dict(CUPOLA, member="Pool.TotalUnits", min=1)})
    add({"repeat": {"until": dict(CUPOLA, member="Pool.TotalUnits", max=0), "max": 8,
                    "steps": [{"interact": {"at": HEARTH, "with": {"stack": "game:crowbar-iron"}, "seconds": 1, "returns": True}}]}})
    add({"select": {"slot": 1}})
    add({"pickup": {"at": HEARTH, "code": BIT, "offHand": {"stack": "game:tongs"}}})
    add({"expect": {"code": BIT}})
    put_down([1])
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
for floor, piece, shuttle, (kind, boxes, bits, lo, *wide) in TAPS:
    hi = wide[0] if wide else lo + 350
    if kind == "start":
        heat_out()
        P.start(boxes, bits, lo, hi)
    else:
        top_up(boxes, bits, lo, hi)
    if shuttle:
        open_pit()
    tap_round(floor, piece, shuttle, kind == "start")
add({"select": {"slot": SL["rest"]}})

pack = S.pack(
    "all",
    {
        "game:charcoal": 11, "game:paper-parchment": 11, "game:plank-*": 64, "game:resin": 19, "game:stick": 24, "game:fat-rendered": 10, "game:log-placed-aged-ud": 6, "game:saw-iron": 1,
        "game:hammer-iron": 1, "game:wrench-iron": 1, "game:chisel-iron": 1, "game:knife-generic-iron": 1, "game:tongs": 1, "game:crowbar-iron": 1,
        "game:torch-basic-lit-up": 1, "game:metalplate-iron": 21, "game:rod-iron": 8, "game:ingot-iron": 14, "game:refractorybricks-good-tier1": 1, "game:anvil-iron": 1,
        "game:sand-granite": 42, "game:clay-blue": 1, "game:clay-fire": 98, "game:metalnailsandstrips-iron": 2,
        "game:burnedbrick-fire": 6, "game:mortar": 1,
        "game:coke": 564,
    },
    after={"iiex/setups/casting-plant": 1, "iiex/setups/casting-plant-blast": K},
    grants=[
        {"code": "iiex:chargingbox", "count": 1, "until": "CBR"},
        {"code": "iiex:tool-rabble", "count": 1, "until": "IG32t"},
        {"code": "iiex:trowel-iron", "count": 1, "until": "IG32t"},
        {"code": "iiex:bolt", "count": 102, "until": "CC4b"},
    ],
)

pack["ends"] = {"stacks": {"iiex:rivet": 12, "iiex:castplate-casing": 24, "iiex:cast-breastwheel-centre": 2,
                           "iiex:castgearblankpinion": 5, "iiex:casthandwheel": 1,
                           "iiex:castcouplingbox": 9, "iiex:cast-breastwheel-shuttle": 1, "iiex:pig": 4,
                           "iiex:molten-shankladle-riveted-dried-n": 1}}

DESCRIPTION = (
    "The small-flask line of play-power's casting. The plant of casting-plant-blast is re-laid on its wheel at (0, 0, 20) (free, "
    "the race laid again by fill) with the cupola and two tub sets (blower-a on the wheel's north end, laid with a clutch of its own, piped into the cupola's main through a tee, and the cupola's own set), and the riveted main raised; each of the cupola's nine shell courses is hooped by a hoop used on it before the "
    "cupola is raised, six wide hoops and three thin ones smithed at the bench anvil from iron ingots. "
    "The iron canal and tap are placed as blocks, tees and one-cell canals included (a live run refuses them). The diagrams and the seven patterns are made at "
    "the table and the bench and greensand is crafted in batches of 8. Each of the two tub sets' drives carries a vanilla clutch and transmission (crafted at the bench from angled gears, planks, a log, sticks, resin and fat) between the wheel's axles and its blower; both clutches are engaged before the first charge. The cupola is charged with 12 coke and 7 boxes of pigs, lit, and filled to 4690 u. "
    "The canal plates are poured first: two small flasks, each pressed once with the canal plate pattern, take 120 u each from one ladle with the tail to the casting "
    "bed open, and its two plates, with a hammer in the off hand, shut the pit tee's w face (the tail) and its n face (the pit's feed). "
    "Nine tap rounds follow, each opened by a top-up or, before the third, fifth and seventh, by a cold start of 24 coke, boxes of 10 pigs and a box of "
    "150 returned bits, the pool then advanced to a level short of the tuyeres: 5 boxes of pigs to 4000 u twice and 6 to 4500 u. "
    "A top-up reads the door's board calling no coke, then tips its boxes of bits and then boxes of pigs one at a time while the pool is under the level it must reach; "
    "each metal box is melted by hours advanced one at a time, at most 50, ending when the whole shaft's burden reads 0 (a bound reached fails the step) and the raceway then read to hold carbon; the top-up ends on the pool at its level. One box of pigs adds 720 u, so the pool ends from the level to 720 u "
    "above it, held to 760 u above, and the pigs a top-up does not charge stay in the pack. The tops reach 3800 u with up to 3 boxes of pigs and none of bits, "
    "then with 1 of bits 4000 twice with up to 6, 3600 with 5, 4350 with 6 and 3300 with 5. Each round rams its flasks with greensand and presses its patterns: the two floor flasks with the casing plate "
    "pattern twice each in rounds 1 to 6 and with the coupling box pattern twice each in rounds 7 and 8, one of them once in round 9; the pit flask with the shuttle in round 9. Where "
    "the round has a ladle piece (the breast wheel centre in rounds 2 and 3, a small gear blank in rounds 4 to 8, the hand wheel in round 9) it is poured on a tap of its own, "
    "before the floor flasks are pressed: the ladle parked at the canal tap takes the piece's units with 20 u of slack, is lifted and pours the ladle's small flask, and stays in its hotbar slot. The tap is then "
    "opened with the rabble until each canal-fed flask holds its units (640 u a casing flask, 713 a coupling "
    "box, 1086 the shuttle with its share). The tap is plugged with 4 clay-fire a time, every pour arrives at or above 1300 C, and before round 9 the pit's n plate is drawn with "
    "tongs, the w plate left shutting the tail. Each round's castings are soaked until every one of them is set, in passes of 4 hours with a box of 12 coke tipped in halfway, "
    "each flask shaken out into the lowest empty hotbar slot and put down, and the canal and its tap chipped once set, the bits, still hot, put down with tongs in the off hand and charged back from the second round on. "
    "Before each cold start the cupola is let out until idle, at most 68 hours, with its shaft empty and its pool set, the set hearth iron is broken out of the hearth window "
    "with a crowbar until the pool holds nothing, and one stack of its bits is picked up with tongs and put down, the rest left in the pack. "
    "The file hands on 24 iiex:castplate-casing, 2 iiex:cast-breastwheel-centre, "
    "5 iiex:castgearblankpinion, 1 iiex:casthandwheel, 9 iiex:castcouplingbox, "
    "1 iiex:cast-breastwheel-shuttle, 4 iiex:pig and the dried shank ladle in ends.stacks. No casting is granted. The grants are the charging box until "
    "CBR and the rabble until IG32t; the stand-ins are the tools gathered (game:crowbar-iron among them, for the crowbar a player smiths at the anvil from "
    "one ingot) and the clay-fire. The pack takes %d runs of casting-plant-blast (36 pigs a run)." % K
)
out = S.head("play-power-foundry-small", DESCRIPTION, lead={"timeout": 6000, "plot": [36, 24, 68], "ground": 2}, live="playthrough")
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
with open(os.path.join(OUT, "play-power-foundry-small.json"), "w") as f:
    json.dump(out, f, indent=2)
    f.write("\n")
