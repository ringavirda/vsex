"""Whether the shapes a lane copies from are live drawings.

usage: vsshape check sourcecheck SOURCE...
Each SOURCE is a shape file a lane copies from; the copies are never judged. One line per fault:
  SOURCE: retired: it lies under an old/ directory         (a path component named `old`)
  SOURCE: a sketch stands beside it: NAME                  (SOURCE is STEM.json, not STEM-sketch.json, and
                                                            STEM-sketch.json exists in the same directory)
Prints `sourcecheck: N sources ok` on a pass. Exits 1 on a fault, 2 on a usage error: no SOURCE, a SOURCE that does
not exist.
"""
from __future__ import annotations

import argparse
from pathlib import Path


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape check sourcecheck", description=__doc__.split("\n")[0])
    ap.add_argument("sources", nargs="*")
    a = ap.parse_args(argv)
    if not a.sources:
        print("sourcecheck needs at least one SOURCE")
        return 2
    missing = [s for s in a.sources if not Path(s).is_file()]
    if missing:
        for s in missing:
            print(f"{s}: no such file")
        return 2
    faults = []
    for s in a.sources:
        p = Path(s)
        if "old" in p.resolve().parent.parts:
            faults.append(f"{s}: retired: it lies under an old/ directory")
        if p.suffix == ".json" and not p.stem.endswith("-sketch"):
            sketch = p.with_name(f"{p.stem}-sketch.json")
            if sketch.exists():
                faults.append(f"{s}: a sketch stands beside it: {sketch.name}")
    for f in faults:
        print(f)
    if faults:
        return 1
    print(f"sourcecheck: {len(a.sources)} sources ok")
    return 0
