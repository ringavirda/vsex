"""Writes shaper-pinion.json.

Usage: python3 -I shaper-pinion.py <setups dir> [<out dir>]; the out dir defaults to the setups dir.
"""
import json, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import steps as S

SET = sys.argv[1]
OUT = sys.argv[2] if len(sys.argv) > 2 else SET

SHAFT_WE = "iiex:mpenergy-shaft-main-we"
SHAPER = S.at("shaper")
PORT = {"of": "shaper", "cell": [0, 0, -1]}
CUTTER = {"of": "shaper", "cell": [0, 1, 0]}
SECONDS = 78


def place(i, code, cell, **kw):
    """A place step with kw (arms) inside the place entry."""
    return {"place": dict({"id": i, "code": code, "at": cell}, **kw)}


def cut(at, stack, out, wait):
    """The piece stack mounted at `at` s, which starts the cut, and the output read wait s after."""
    return [
        {"at": at, "steps": [
            S.interact(SHAPER, stack, control="window"),
            {"expect": {"at": SHAPER, "member": "_piece", "equals": stack}},
        ]},
        {"at": at + wait + 2, "steps": [
            {"wait": {"until": {"at": SHAPER, "member": "_piece", "equals": out}, "max": 8}},
            {"expect": {"at": SHAPER, "member": "_piece", "equals": out}},
        ]},
    ]


steps = [
    place("shaper", "iiex:forming-shaper-n", [11, 2, 10], complete="all"),
    place("s1", SHAFT_WE, [12, 2, 9], arms="ew"),
    place("s0", SHAFT_WE, [13, 2, 9], arms="ew"),
    {"power": {"at": S.at("s0"), "network": "mpshaft", "speed": 6, "torque": 1000}},
]

during = [
    {"at": 2, "steps": [
        S.interact(CUTTER, "iiex:machinecutter-steel", control="cutter"),
    ]},
] + cut(5, "iiex:gearblanksmall-drilled", "iiex:pinion", 33) + [
    {"at": 42, "steps": [
        {"interact": {"at": SHAPER, "control": "window", "returns": True}},
    ]},
] + cut(45, "iiex:castshaft", "iiex:castshaft-faced", 12)


def net(at, member, unit):
    return {"at": at, "network": "mpshaft", "member": member, "unit": unit}


record = {"machines": {
    "shaper": {"series": {
        "state": {"words": [
            {"when": {"member": "IsRunning", "equals": True}, "word": "cutting"},
            {"member": "Verdict"},
        ]},
        "speed": {"member": "ReadDrive().SpeedRadS", "unit": "rad/s"},
        "torque": net(PORT, "NodeTorqueNm()", "N*m"),
        "nodes": net(PORT, "Store.NodeCount", "n"),
        "progress": {"member": "Progress", "unit": "x"},
    }},
}}

out = S.head(
    "shaper-pinion",
    "The shaper on a shaft line. A cast main along x ends at the shaper's drive cell on its east lip, the shaper stands"
    " north-facing, raised through its stages by complete, and a harness source on the main gives 1000 N*m at rest, falling to nothing"
    " at 6 rad/s. The cutter is fitted at 2 s. A drilled small gear blank is mounted at 5 s, which starts the cut, and"
    " the blank is a pinion by 40 s, a tooth cut at each stroke of the ram. The table is clicked empty-handed and takes the pinion"
    " out at 42 s, a cast shaft is mounted at 45 s, and it is a faced cast shaft by 59 s.",
    between={"load": ["game:hammer-iron", "game:wrench-iron"]},
)
out.update({
    "steps": steps,
    "seconds": SECONDS,
    "during": during,
    "record": record,
})
with open(os.path.join(OUT, "shaper-pinion.json"), "w") as f:
    json.dump(out, f, indent=2)
    f.write("\n")
