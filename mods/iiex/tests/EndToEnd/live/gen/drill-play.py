"""Writes drill-play.json: the drilling machine paid stage by stage as shaper-drill-build pays it, then worked.

Usage: python3 -I drill-play.py <setups dir> [<out dir>]; the out dir defaults to the setups dir.
"""

import json
import sys
from pathlib import Path

SETUPS = Path(sys.argv[1])
OUT = Path(sys.argv[2]) if len(sys.argv) > 2 else SETUPS
CELL = {"of": "drill"}
HEAD = {"of": "drill", "cell": [0, 1, 1]}
BED = {"of": "drill", "cell": [0, 0, 1]}


def expect(member, **test):
    return {"expect": {"at": CELL, "member": member, **test}}


def wait(seconds):
    return {"wait": {"seconds": seconds}}


def lever(seconds=None):
    body = {"at": HEAD, "control": "hold"}
    if seconds:
        body["seconds"] = seconds
    return {"interact": {**body, "returns": True}}


def bed(stack=None):
    body = {"at": BED, "control": "bed"}
    if stack:
        body["with"] = {"stack": stack}
    return {"interact": {**body, "returns": True}}


def bit(stack):
    return {
        "interact": {
            "at": HEAD,
            "with": {"stack": stack},
            "control": "bit",
            "returns": True,
        }
    }


def shaft(name, z):
    return {
        "place": {
            "id": name,
            "code": "iiex:mpenergy-shaft-main-ns",
            "at": [4, 0, z],
        }
    }


def stages():
    donor = json.loads((SETUPS / "shaper-drill-build.json").read_text())["steps"]
    first = next(
        i
        for i, s in enumerate(donor)
        if s.get("place", {}).get("id") == "drill"
    )
    last = next(
        i
        for i, s in enumerate(donor)
        if s.get("expect", {}).get("at") == CELL
        and s["expect"].get("member") == "IsConstructed"
    )
    paid = donor[first + 1 : last + 1]
    for step in paid:
        if "interact" in step:
            step["interact"].pop("returns", None)
    return paid


steps = [
    {
        "place": {
            "id": "drill",
            "code": "iiex:forming-drillingpress-n",
            "at": [4, 0, 5],
        }
    },
    *stages(),
    shaft("near", 3),
    shaft("far", 2),
    {
        "power": {
            "at": {"of": "far"},
            "network": "mpshaft",
            "speed": 6,
            "torque": 1000,
        }
    },
    {"select": {"slot": 0}},
    bed(),
    bit("iiex:machinedrill-iron"),
    bed("iiex:castlinegearblank-16"),
    expect("_piece", equals="iiex:castlinegearblank-16"),
    wait(2),
    lever(1),
    wait(2),
    expect("Progress", min=0.05, max=0.45),
    lever(8),
    wait(2),
    expect("Progress", min=0.49, max=0.51),
    lever(),
    wait(2),
    bed(),
    wait(3),
    lever(1),
    {"break": {"at": {"of": "near"}}},
    wait(2),
    lever(3),
    expect("Progress", min=0.52, max=0.95),
    expect("_piece", equals="iiex:castlinegearblank-16"),
    shaft("again", 3),
    wait(2),
    lever(8),
    wait(2),
    expect("_piece", equals="iiex:linegearblank-16-drilled"),
    lever(),
    wait(2),
    bit("iiex:machinedrill-steel"),
    bed(),
    {"break": {"at": CELL}},
    {"expect": {"at": [4, 0, 5], "block": "game:air"}},
]

setup = {
    "setup": "drill-play",
    "live": "player break",
    "description": "The drilling machine played whole: laid, paid stage by stage by hand, put on a shaft line of two cast mains"
    " a harness source turns, clicked at the empty bed, given the iron bit and a line gear blank 16. The lever is let go"
    " partway, held to the stop at the half, the blank turned over, the near shaft broken before the cut ends and laid again,"
    " and the cut finished. The bit is changed for a steel one, the drilled blank taken and the machine broken. Stand-ins: the"
    " source; every part is granted.",
    "mods": ["iiex"],
    "load": ["game:hammer-iron", "game:wrench-iron", "game:rod-iron", "game:metalplate-iron"],
    "game": "1.22",
    "steps": steps,
    "seconds": 6,
    "record": {
        "machines": {
            "far": {
                "series": {
                    "state": {
                        "words": [
                            {
                                "when": {
                                    "network": "mpshaft",
                                    "member": "Speed",
                                    "max": -0.1,
                                },
                                "word": "turning",
                            },
                            "idle",
                        ]
                    },
                    "speed": {
                        "network": "mpshaft",
                        "member": "Speed",
                        "unit": "rad/s",
                    }
                }
            }
        }
    },
}
(OUT / "drill-play.json").write_text(json.dumps(setup, indent=2) + "\n")
