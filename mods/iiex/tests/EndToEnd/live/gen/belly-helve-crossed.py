"""Writes belly-helve-crossed.json.

Reads belly-helve.json from the setups dir for its head, pack and build steps, moves the helve to a second main
geared to the first, and keeps case 1.

Usage: python3 -I belly-helve-crossed.py <setups dir> [<out dir>]; the out dir defaults to the setups dir.
"""
import copy, json, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import steps as S

SET = sys.argv[1]
OUT = sys.argv[2] if len(sys.argv) > 2 else SET
base = json.load(open(os.path.join(SET, "belly-helve.json")))
B = base["steps"]

# The helve main stands 1 over from the drive main, the distance two L16 line gears mesh at, on the same x-line cells
# as the drive gear's shaft.
DY, DZ = 0, 1
HELVE = [19, 1 + DY, 11 + DZ]
M1 = [18, 2 + DY, 13 + DZ]
M2 = [20, 2 + DY, 13 + DZ]

drive, helve_main = S.at("s3"), S.at("m1")
HELVE_AT = next(i for i, s in enumerate(B) if s.get("place", {}).get("id") == "helve")
TAIL_AT = next(i for i, s in enumerate(B) if "fill" in s and i > HELVE_AT)
TAIL_END = next(i for i, s in enumerate(B) if "repeat" in s and i > TAIL_AT) + 1
build = B[0:HELVE_AT]
second = [
    S.place("helve", "iiex:forming-bellyhelve-s", HELVE),
    {"complete": {"of": "helve"}},
    {"place": {"id": "m1", "code": "iiex:mpenergy-shaft-main-we", "at": M1, "arms": "ew"}},
    {"place": {"id": "m2", "code": "iiex:mpenergy-shaft-main-we", "at": M2, "arms": "ew"}},
]
gears = [
    {"fit": {"at": drive, "stack": "iiex:linegear-16-main"}},
    {"fit": {"at": helve_main, "stack": "iiex:linegear-16-main"}},
]
tail = copy.deepcopy(B[TAIL_AT:TAIL_END])
for s in tail:
    until = s.get("wait", {}).get("until")
    if isinstance(until, dict) and until.get("member") == "Speed":
        until["max"] = -until.pop("min")
record = copy.deepcopy(base["record"])
record["machines"]["helve"]["series"]["speed"] = {"member": "_speed", "unit": "rad/s"}

out = {
    "setup": "belly-helve-crossed",
    "description": (
        "The belly helve of belly-helve, placed south-facing on a second cast main 1 cell over from play-power's main, "
        "the helve's ring cell at x 19 on the new main. The drive main turns against a helve that faces this way, and "
        "a pair of L16 line gears, one on the drive main's last shaft (x 18) and one on the helve main's shaft at the "
        "same x, turns the helve main the other way. The build is belly-helve's: the diagram, the seven stages, the "
        "helve's stages paid by complete. Stand-ins and grants are belly-helve's, with two more granted cast main "
        "shafts and four more shaft keys, two for the helve main's shafts and two for the gears (SH1), and two "
        "granted L16 line gears (SH-PULF). Both gears are fitted by fit. The run's Speed is read at the drive main's "
        "sense, below zero, and the helve's own speed above zero: a helve turned backward props itself and strikes "
        "nothing. Case 1 of belly-helve then runs: with the prop set a ball is laid, the prop knocked out, and the "
        "ball is worked to a bloom, which leaves the pad as a dropped iiex:stock-bloom. The mesh carries the cam's "
        "peak of 3.2 kN*m, which a crossed belt of size 2 pulleys (1.3 kN*m grip) does not."
    ),
    "load": base["load"],
    "mods": base["mods"],
    "game": base["game"],
    "steps": build + second + gears + tail,
    "seconds": base["seconds"],
    "steady": base["steady"],
    "pack": copy.deepcopy(base["pack"]),
    "record": record,
    "checks": base["checks"],
    "timeout": base["timeout"],
    "config": base["config"],
    "during": base["during"],
}
for g in out["pack"]["grants"]:
    if g["code"] in ("iiex:mpenergy-shaft-main-ns", "iiex:shaftkey"):
        g["count"] += 2
    if g["code"] == "iiex:shaftkey":
        g["count"] += 2
out["pack"]["grants"] += [
    {"code": "iiex:linegear-16-main", "count": 2, "until": "SH-PULF"},
]
json.dump(out, open(os.path.join(OUT, "belly-helve-crossed.json"), "w"), indent=2)
