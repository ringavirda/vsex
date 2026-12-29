"""Shape-review checks: `vsshape check NAME ARGS`.

Each module exposes `cli(argv: list[str]) -> int`, prints its findings and returns 0 when the shape passes, 1 on
a fault and 2 on a usage error. Checks never modify a shape file. docs/checks.md lists them.
"""
from __future__ import annotations

import importlib

CHECKS = ("facecheck", "octcheck", "ringcheck", "bearingfit", "mesh", "probe", "joints", "footsweep",
          "wrapcheck", "jumpcheck", "flushcheck", "curvecheck", "mitrecheck", "bearcheck", "couplingport",
          "couplingroom", "chain", "rest", "barcheck", "axischeck", "facetcheck", "woodkit", "seat", "sink",
          "restoverlap", "countercheck", "doorclips", "pincheck", "clipcheck", "selboxes", "sizes", "sourcecheck",
          "parentgrew", "uvwrapcheck")


def cli(argv: list[str]) -> int:
    if not argv or argv[0] not in CHECKS:
        print("usage: vsshape check {" + ",".join(CHECKS) + "} ARGS")
        return 2
    return int(importlib.import_module(f"vsshape.checks.{argv[0]}").cli(argv[1:]) or 0)
