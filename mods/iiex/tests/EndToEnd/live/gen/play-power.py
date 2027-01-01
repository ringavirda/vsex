"""Writes play-power.json.

Usage: python3 -I play-power.py <setups dir> [<out dir>]; the out dir defaults to the setups dir.
"""
import json, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import steps as S

SET = sys.argv[1]
OUT = sys.argv[2] if len(sys.argv) > 2 else SET

DESCRIPTION = (
    "The normal breast wheel built by its stages on a rapid stream the setup places, then the disengaging coupling, a flywheel, the cast main with the vanilla take-off on it ahead of a pair of line gears fitted by hand (an L11 on the main, an L21 on a parallel far main one cell west), a crop shear at the far main's end, its frame laid at the workbench from the shear diagram (two frames, the second handed on to the mill line); "
    "the take-off's vanilla cell turns the twin tubs through angled gears and axles on one side and, through an angled gear, a quern on the other, the quern and the angled gear under it read as the far side (the network reading is the run's reference speed, the same everywhere on it). "
    "The gears, axles, tubs and quern on the take-off's face are placed after the block, as a player builds them; "
    "the far-first variant places them before it as the harness's order-independence check, which joins lines by connectivity, and only this case runs live. "
    "The speeds are the recording's, negative because the north wheel turns the main backward, under the take-off's 241 N*m at the main (the tubs' computed load): s2 3.88 rad/s at 45 s and steady (the flywheel's journals standing against the wheel), the line gears halving it to the shear's 1.94 (the far main turning the other way, so the shear reads positive), and the take-off holding its axle at 3.88 / 3 / 5 = 0.259 vanilla units. "
    "Every casting is poured by the three setups it follows: the casing plates, the breast wheel's centres and shuttle, the flywheel's soles, the small gear blanks, the hand wheel and the coupling boxes by play-power-foundry-small; the beams, flywheel boss and spokes, the large gear blanks, the take-off's pit wheel, the three sole plates and the ring shrouds by play-power-foundry-floor; the shrouds, the take-off's standards, the flywheel's standards and the shear's sole plates, blade standards, side frames and levers (two of each, one set a shear) by play-power-foundry-long. "
    "The one rivet the frames need beyond the three foundry setups' is smithed at an anvil from an iron ingot. "
    "Stand-ins and grants: the vice parts, tools, cast shafts, shaft keys, bearings, bushes, the two line gears and the lever of the shear's hand lever are granted; "
    "the spur gears and the pinions are drilled and then toothed at the vice from the extra large and small gear blanks poured; "
    "the breast wheel's rim stage pays a spur gear worked at the vice from a poured large gear blank, its sluice stage a handwheel and the flywheel's axle stage a flywheel boss, each worked at the vice from its casting; "
    "the take-off's standards and pit wheel are worked on the bench top and its two timber sockets at the vice, from poured castings, its three cogs are cut from oak planks at the bench, and the take-off is crafted at the bench from its diagram and the sole plates and stands north-facing on the main's east side, its other stages' bill paid by complete; "
    "the rapid stream is placed by fill."
)
GATHERED = {
    "game:charcoal": 7, "game:paper-parchment": 7, "game:burnedbrick-cream": 60, "game:mortar": 16, "game:anvil-iron": 1, "game:ingot-iron": 1,
    "game:rod-iron": 98, "game:metalplate-iron": 44, "game:metalnailsandstrips-iron": 40, "game:wrench-iron": 1,
    "game:hammer-iron": 1, "game:chisel-iron": 1, "game:woodenaxle-ns": 1, "game:angledgears-nu": 1,
    "game:quern-granite": 1, "game:woodenaxle-we": 3, "game:angledgears-es": 1, "game:plank-*": 100, "game:stick": 60,
    "game:resin": 20, "game:supportbeam-*": 16, "game:log-placed-aged-ud": 6, "game:leather-normal-plain": 4,
    "game:hub-light4way-iron": 1, "game:candle": 2, "game:woodenaxle-ud": 2, "game:ingot-brass": 1,
    "game:clay-fire": 40, "game:stone-*": 2, "game:sand-granite": 20, "game:clay-blue": 5,
}
GRANTS = [
    ("iiex:boltblank", 102, "CL1"),
    ("iiex:screwplate-iron", 1, "CL1"),
    ("iiex:viceleg-fixed", 1, "CL1"),
    ("iiex:viceleg-hinged", 1, "CL1"),
    ("iiex:vicejaw", 2, "CL1"),
    ("iiex:vicescrew", 1, "CL1"),
    ("iiex:vicespring", 1, "CL1"),
    ("iiex:trowel-iron", 1, "IG32t"),
    ("iiex:lever", 1, "CL1"),
    ("iiex:castshaft", 18, "CL2"),
    ("iiex:shaftkey", 12, "SH1"),
    ("iiex:ingot-castiron", 18, "CL1"),
    ("iiex:file-iron", 1, "CL1"),
    ("iiex:calipers-iron", 1, "CL1"),
    ("iiex:handdrill-iron", 1, "CL1"),
    ("game:saw-iron", 1, "CL1"),
    ("game:knife-generic-iron", 1, "CL1"),
    ("game:fat-rendered", 32, "CL1"),
    ("iiex:bearing-plain", 12, "I4a"),
    ("iiex:bush-brass", 15, "I4a"),
    ("iiex:linegear-11-main", 1, "LG1"),
    ("iiex:linegear-21-main", 1, "LG1"),
]
LOAD = ["game:wrench-iron", "game:saw-iron", "game:knife-generic-iron", "game:water-still-7", "game:woodenaxle-*", "game:angledgears-*", "game:quern-*", "game:water-*", "game:anvil-*", "game:ingot-iron", "game:workitem-iron"]

P = S.Plan()
add = P.add
def place(i, code, at): add(S.place(i, code, at))
def complete(i): add({"complete": {"of": i}})
def bench(out, times=None, **with_):
    c = {"at": S.at("bench"), "output": out}
    if times:
        c["times"] = times
    if with_:
        c["with"] = with_
    add({"craft": c})

DIAGRAMS = (
    "mpenergy-breastwheel", "mpenergy-flywheel", "mpenergy-disengagingcoupling", "shear",
    "furnace-twintubblower", "mpenergy-takeoff",
)
# output, crafts (None for one), the recipe's named inputs
BENCH = [
    ("iiex:mpenergy-breastwheel-normal-cream-n", None, {"B": "game:burnedbrick-cream"}),
    ("iiex:mpenergy-flywheel-normal-ns", None, {}),
    ("iiex:mpenergy-disengagingcoupling-n-drawn", None, {}),
    ("iiex:mpenergy-shaft-main-ns", 18, {}),
    ("iiex:breastwheel-ringshroud", 12, {}),
    ("iiex:breastwheel-shuttle", None, {}),
    ("iiex:gearblanksmall-drilled", 5, {}),
    ("iiex:pinion", 5, {}),
    ("iiex:takeoff-standard", 2, {}),
    ("iiex:takeoff-pitwheel", None, {}),
    ("iiex:cog-oak", 3, {"P": "game:plank-oak"}),
    ("iiex:gearblankspur-drilled", 3, {}),
    ("iiex:spurgear", 3, {}),
    ("iiex:handwheel", None, {}),
    ("iiex:flywheel-boss", None, {}),
    ("iiex:turnedrod-iron", 6, {}),
    ("iiex:furnace-twintubblower-n", None, {}),
    ("iiex:mpenergy-takeoff-n", None, {}),
    ("iiex:forming-shear-n", 2, {}),
]
# the rapid stream: [x, 3, 18] cells from the wheel's tail to the pool's still end, by code
RAPIDS = [("game:rapidwater-w-%d" % n, 14 + n) for n in range(2, 8)] + [("game:rapidwater-still-7", 22)]

# id, code, cell, completed by its stage bill
WHEEL = ("wheel", "iiex:mpenergy-breastwheel-normal-cream-n", [12, 0, 18], True)
LINE = [
    ("s1", "iiex:mpenergy-shaft-main-ns", [13, 2, 16], False),
    ("coupling", "iiex:mpenergy-disengagingcoupling-s-drawn", [13, 2, 15], False),
    ("flywheel", "iiex:mpenergy-flywheel-normal-ns", [13, 1, 14], True),
    ("s2", "iiex:mpenergy-shaft-main-ns", [13, 2, 13], False),
    ("s3", "iiex:mpenergy-shaft-main-ns", [13, 2, 12], False),
    ("takeoff", "iiex:mpenergy-takeoff-n", [14, 1, 11], True),
]
FAR = [
    ("qgear", "game:angledgears-nu", [14, 2, 12], False),
    ("quern", "game:quern-granite", [14, 3, 12], False),
]
BEYOND = [
    ("s6", "iiex:mpenergy-shaft-main-ns", [13, 2, 10], False),
    ("s4", "iiex:mpenergy-shaft-main-ns", [13, 2, 9], False),
    ("drive", "iiex:mpenergy-shaft-main-ns", [13, 2, 8], False),
    ("s8", "iiex:mpenergy-shaft-main-ns", [12, 2, 6], False),
    ("s7", "iiex:mpenergy-shaft-main-ns", [12, 2, 7], False),
    ("far", "iiex:mpenergy-shaft-main-ns", [12, 2, 8], False),
    ("shear", "iiex:forming-shear-n", [12, 2, 5], True),
    ("gear", "game:angledgears-es", [14, 2, 10], False),
    ("a1", "game:woodenaxle-we", [15, 2, 10], False),
    ("a2", "game:woodenaxle-we", [16, 2, 10], False),
    ("a3", "game:woodenaxle-we", [17, 2, 10], False),
    ("tubs", "iiex:furnace-twintubblower-n", [18, 1, 10], True),
]
def lay(rows):
    for i, code, cell, done in rows:
        place(i, code, cell)
        if done:
            complete(i)

for step in S.threads(102):
    add(step)
place("table", "iiex:crafting-designtable-n", [0, 0, 6])
complete("table")
place("bench", "iiex:crafting-workbench-n", [3, 0, 6])
add(S.craft("iiex:legvice"))
complete("bench")
for dg in DIAGRAMS:
    add({"craft": {"at": S.at("table"), "output": "iiex:diagram-" + dg, "with": {"medium": "game:charcoal", "parchment": "game:paper-parchment"}}})
place("anvil", "game:anvil-iron", [8, 0, 2])
add({"interact": {"at": S.at("anvil"), "with": {"stack": "game:ingot-iron", "temperature": 1100}, "keys": ["sneak"], "returns": True}})
add({"call": {"at": S.at("anvil"), "method": "Smith", "args": ["iiex:rivet"]}})
for out, times, with_ in BENCH:
    bench(out, times, **with_)
add(S.fill("game:rock-granite", [16, 2, 17], [23, 2, 19]))
add(S.fill("game:rock-granite", [16, 3, 17], [22, 3, 17]))
add(S.fill("game:rock-granite", [16, 3, 19], [22, 3, 19]))
lay([WHEEL])
add({"repeat": {"times": 4, "steps": [{"interact": {"at": {"of": "wheel", "cell": [3, 3, 0]}, "control": "sluice", "returns": True}}]}})
lay(LINE)
lay(FAR)
for cell in ([13, 1, 9], [12, 1, 7], [12, 1, 6]):
    add(S.fill("game:rock-granite", cell, cell))
lay(BEYOND)
add({"fit": {"at": S.at("drive"), "stack": "iiex:linegear-11-main"}})
add({"fit": {"at": S.at("far"), "stack": "iiex:linegear-21-main"}})
for code, x in RAPIDS:
    add(S.fill(code, [x, 3, 18], [x, 3, 18]))
add({"wait": {"seconds": 2}})

def expect(of, member, network=None, **limits):
    e = {"at": S.at(of)}
    if network:
        e["network"] = network
    e["member"] = member
    e.update(limits)
    return {"expect": e}

# time in s, then the expect: id, member, network, limits
DURING = [
    (12, "wheel", "Streams", None, {"min": 0.5}),
    (20, "s1", "Speed", "mpshaft", {"max": -0.001}),
    (45, "s2", "Speed", "mpshaft", {"min": -3.98, "max": -3.78}),
    (55, "shear", "Speed", None, {"min": 1.89, "max": 1.99}),
    (55, "a1", "Speed", "mechanical", {"min": 0.25, "max": 0.27}),
    (55, "qgear", "Speed", "mechanical", {"min": 0.25, "max": 0.27}),
    (55, "quern", "Speed", "mechanical", {"min": 0.25, "max": 0.27}),
    (55, "takeoff", "Link.TorqueTakenNm", None, {"min": 1}),
    (55, "drive", "BEBehaviorLineGear.Fitted", None, {"equals": True}),
    (55, "far", "BEBehaviorLineGear.Fitted", None, {"equals": True}),
]
def during(rename=None):
    return [{"at": t, "step": expect((rename or {}).get(of, of), m, n, **lim)} for t, of, m, n, lim in DURING]

def words(when, word, rest):
    return {"words": [{"when": when, "word": word}] + rest}
RECORD = {"machines": {
    "wheel": {"series": {
        "state": words({"member": "Streams", "min": 0.5}, "watered", ["dry"]),
        "streams": {"member": "Streams", "unit": "streams"}}},
    "s2": {"series": {
        "state": words({"network": "mpshaft", "member": "Speed", "max": -0.1}, "turning", ["idle"]),
        "speed": {"network": "mpshaft", "member": "Speed", "unit": "rad/s"}}},
    "shear": {"series": {
        "state": words({"member": "Speed", "max": -0.1}, "turning", ["idle"]),
        "speed": {"member": "Speed", "unit": "rad/s"}}},
    "a1": {"series": {
        "state": words({"network": "mechanical", "member": "Speed", "min": 0.05}, "turning", ["idle"]),
        "speed": {"network": "mechanical", "member": "Speed", "unit": "vanilla"}}},
    "takeoff": {"series": {
        "state": words({"member": "Link.HeldSpeed", "min": 0.05}, "driving",
                       [{"when": {"member": "IsConstructed", "equals": True}, "word": "built"}, "frame"]),
        "held": {"member": "Link.HeldSpeed", "unit": "vanilla"},
        "taken": {"member": "Link.TorqueTakenNm", "unit": "N*m"},
        "ratio": {"member": "Link.Ratio", "unit": "x"}}},
}}

pack = S.pack(
    "all",
    GATHERED,
    after={"iiex/setups/play-power-foundry-small": 1, "iiex/setups/play-power-foundry-floor": 1, "iiex/setups/play-power-foundry-long": 1},
    ends={"standing": [
        "iiex:mpenergy-breastwheel-normal-*", "iiex:mpenergy-disengagingcoupling-*", "iiex:mpenergy-flywheel-normal-*",
        "iiex:mpenergy-shaft-main-*", "iiex:mpenergy-takeoff-*",
    ], "stacks": {"iiex:forming-shear-n": 1}},
    grants=[{"code": c, "count": n, "until": u} for c, n, u in GRANTS],
)

out = S.head("play-power", DESCRIPTION, lead={"load": LOAD}, live="playthrough")
out.update({
    "steps": P.steps,
    "seconds": 60,
    "during": during(),
    "record": RECORD,
    "pack": pack,
    "timeout": 6000,
    "variants": {"far-first": {
        "drop": ["qgear", "quern"],
        "after": {"s3": [S.place("qgearfirst", "game:angledgears-nu", [14, 2, 12]), S.place("quernfirst", "game:quern-granite", [14, 3, 12])]},
        "during": during({"qgear": "qgearfirst", "quern": "quernfirst"}),
    }},
})
with open(os.path.join(OUT, "play-power.json"), "w") as f:
    json.dump(out, f, indent=2)
    f.write("\n")
