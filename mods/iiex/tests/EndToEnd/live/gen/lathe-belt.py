"""Writes lathe-belt.json.

Usage: python3 -I lathe-belt.py <setups dir> [<out dir>]; the out dir defaults to the setups dir.
"""
import json, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import steps as S

SET = sys.argv[1]
OUT = sys.argv[2] if len(sys.argv) > 2 else SET

SHAFT_NS, SHAFT_WE = "iiex:mpenergy-shaft-main-ns", "iiex:mpenergy-shaft-main-we"
LATHE = S.at("lathe")
PORT = {"of": "lathe", "cell": [1, 0, 0]}
HOLD_AT, HOLD_FOR, SECONDS = 15, 6, 30


def place(i, code, cell, **kw):
    """A place step with kw (arms, complete) inside the place entry."""
    return {"place": dict({"id": i, "code": code, "at": cell}, **kw)}


steps = [
    S.fill("game:rock-granite", [16, 5, 8], [16, 5, 10]),
    S.fill("game:rock-granite", [17, 5, 10], [18, 5, 10]),
    place("lathe", "iiex:forming-lathe-e", [13, 2, 4], complete="all"),
    place("s0", SHAFT_WE, [18, 6, 10], arms="ew"),
    place("s1", SHAFT_WE, [17, 6, 10], arms="ew"),
    place("side1", SHAFT_NS, [16, 6, 9]),
    place("side2", SHAFT_NS, [16, 6, 8]),
    place("drive", SHAFT_NS, [16, 6, 7]),
    place("junction", SHAFT_NS, [16, 6, 10]),
    {"fit": {"at": S.at("junction"), "stack": "iiex:bevelgear"}},
    {"fit": {"at": S.at("junction"), "hit": [15, 8, 8], "stack": "iiex:bevelgear"}},
    {"expect": {"at": S.at("junction"), "block": "iiex:mpenergy-bevel-ns"}},
    place("input", SHAFT_NS, [13, 2, 6]),
    place("driven", SHAFT_NS, [13, 2, 7]),
    {"power": {"at": S.at("s0"), "network": "mpshaft", "speed": 6, "torque": 1000}},
]


def belt(drive_size):
    """The pulleys fitted and the belt strung in the first two seconds, a size drive_size pulley on the drive."""
    return [
        {"at": 1, "steps": [
            {"fit": {"at": S.at("drive"), "stack": "iiex:pulley-%d-main" % drive_size}},
            {"fit": {"at": S.at("driven"), "stack": "iiex:pulley-1-main"}},
        ]},
        {"at": 2, "steps": [
            {"use": {"at": S.at("drive"), "with": {"stack": "iiex:belt"}, "seconds": 0, "keep": True}},
            {"use": {"at": S.at("driven"), "seconds": 0, "keep": False}},
        ]},
        {"at": 3, "steps": [{"expect": {"at": S.at("drive"), "member": "BEBehaviorPulley.Belted", "equals": True}}]},
    ]


def job(held=True):
    """The cutter fitted and an iron rod set at the tailstock and chucked at 5 s; with held, the turret held from HOLD_AT for HOLD_FOR s."""
    out = [{"at": 5, "steps": [
        S.interact({"of": "lathe", "cell": [1, 1, -1]}, "iiex:machinecutter-steel", control="cutter"),
        S.interact({"of": "lathe", "cell": [-1, 0, 0]}, "game:rod-iron", control="tailstock"),
        S.interact({"of": "lathe", "cell": [0, 1, 0]}, "game:rod-iron", control="chuck"),
        {"expect": {"at": LATHE, "member": "_piece", "equals": "game:rod-iron"}},
    ]}]
    if held:
        out.append({"at": HOLD_AT, "steps": [
            {"interact": {"at": LATHE, "control": "turret", "seconds": HOLD_FOR, "returns": True}},
        ]})
        out.append({"at": HOLD_AT + HOLD_FOR + 1, "steps": [
            {"expect": {"at": LATHE, "member": "_piece", "equals": "iiex:turnedrod-iron"}},
        ]})
    return out


def net(at, member, unit):
    return {"at": at, "network": "mpshaft", "member": member, "unit": unit}


def loaded(i):
    """State words of a shaft: carrying while its cell's joints carry torque, else idle."""
    when = {"at": S.at(i), "network": "mpshaft", "member": "NodeTorqueNm()", "min": 0.5}
    return {"words": [{"when": when, "word": "carrying"}, "idle"]}


record = {"machines": {
    "lathe": {"series": {
        "state": {"words": [
            {"when": {"member": "IsCutting", "equals": True}, "word": "cutting"},
            {"when": {"member": "IsRunning", "equals": True}, "word": "held"},
            {"member": "Verdict"},
        ]},
        "speed": {"member": "ReadDrive().SpeedRadS", "unit": "rad/s"},
        "given": {"member": "ReadDrive().AvailableTorqueNm", "unit": "N*m"},
        "standing": {"member": "StandingNm", "unit": "N*m"},
        "torque": net(PORT, "NodeTorqueNm()", "N*m"),
        "nodes": net(PORT, "Store.NodeCount", "n"),
        "progress": {"member": "Progress", "unit": "x"},
    }},
    "s1": {"series": {
        "state": loaded("s1"),
        "speed": net(S.at("s1"), "Speed", "rad/s"),
        "torque": net(S.at("s1"), "NodeTorqueNm()", "N*m"),
        "nodes": net(S.at("s1"), "Store.NodeCount", "n"),
    }},
    "junction": {"series": {"state": loaded("junction"), "torque": net(S.at("junction"), "NodeTorqueNm()", "N*m")}},
    "drive": {"series": {
        "state": {"words": [
            {"when": {"member": "BEBehaviorPulley._slipping", "equals": True}, "word": "slipping"},
            {"when": {"member": "BEBehaviorMpBelt.Engaged", "equals": True}, "word": "holds"},
            {"when": {"member": "BEBehaviorPulley.Belted", "equals": True}, "word": "disengaged"},
            "bare",
        ]},
        "ratio": {"member": "BEBehaviorMpBelt.Ratio", "unit": "x"},
        "sign": {"member": "BEBehaviorMpBelt.Sign", "unit": "x"},
        "cap": {"member": "BEBehaviorMpBelt.CapNm", "unit": "N*m"},
        "carried": net(S.at("drive"), "CarriedNm()", "N*m"),
        "torque": net(S.at("drive"), "NodeTorqueNm()", "N*m"),
    }},
    "driven": {"series": {
        "state": loaded("driven"),
        "torque": net(S.at("driven"), "NodeTorqueNm()", "N*m"),
        "nodes": net(S.at("driven"), "Store.NodeCount", "n"),
    }},
}}

variants = {
    "direct": {
        "drop": ["drive", "driven", "input"],
        "replace": {"lathe": place("lathe", "iiex:forming-lathe-e", [16, 6, 6], complete="all")},
        "during": job(),
        "record": "lathe-belt-direct",
    },
    "belt-1to1": {"during": belt(1) + job(), "record": "lathe-belt-1to1"},
    "unheld": {"during": belt(2) + job(held=False), "record": "lathe-belt-unheld"},
}

out = S.head(
    "lathe-belt",
    "A belt drive to the lathe off a bevel branch: a harness source on a cast main run along x (1000 N*m at rest,"
    " falling to nothing at 6 rad/s) turns a bevel junction whose side shaft runs north three cells to a size 2"
    " pulley; a belt runs from it 3 cells over and 4 down (5.0 blocks) to a size 1 pulley on a cast main that enters"
    " the lathe's drive cell from the south. The cutter is fitted and an iron rod set at the tailstock and chucked at 5 s, the turret"
    " stands unheld until 15 s, is held for 6 s and is let go, and the rod is turned by 22 s. The variants: direct (the lathe on the side shaft"
    " itself, no belt), belt-1to1 (a size 1 pulley on the drive) and unheld (the turret never held, the rod"
    " stays uncut).",
    between={"load": ["game:hammer-iron", "game:wrench-iron"]},
)
out.update({
    "steps": steps,
    "seconds": SECONDS,
    "during": belt(2) + job(),
    "record": record,
    "variants": variants,
})
with open(os.path.join(OUT, "lathe-belt.json"), "w") as f:
    json.dump(out, f, indent=2)
    f.write("\n")
