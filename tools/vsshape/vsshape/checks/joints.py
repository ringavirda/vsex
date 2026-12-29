"""`vsshape check probe` output less the contacts a shape draws on purpose, folded to one line per part pair.

Joints come from the "joints" list of a per-machine checks file, each a pair [SIDE, SIDE] where a side is a list
of patterns: "PATH" matches a path that starts with it (so "Base/WheelBoss" takes WheelBoss1 and WheelBoss2),
"PATH=" that element alone, "PATH/" its subtree only, "*NAME" any path holding NAME as a whole segment. A probe
pair is a joint when one leaf matches one side and the other leaf the other, either way round: a shaft in the
bore that carries it, a gear in its mate (`vsshape check mesh` measures meshes), a pin in its eye.

Every other pair is folded to its part pair, each path cut to --depth segments (per top group with --group-depth
NAME=N), keeping the deepest leaf pair and its pose. Prints those deepest first, then the worst of each joint.
With --spec it exits 1 when a pair outside the joints is left; without it only folds, and exits 0.
"""
from __future__ import annotations

import argparse
import re
import sys

from .common import load_spec

LINE = re.compile(r"\s+(SWEEP|rest)\s+(\S+)\s+into\s+(\S+)\s+rest\s+([\d.]+)\s+worst\s+([\d.]+)\s+@(\S+)")


def matches(path: str, pattern: str) -> bool:
    if pattern.startswith("*"):
        return pattern[1:] in path.split("/")
    if pattern.endswith("="):
        return path == pattern[:-1]
    if pattern.endswith("/"):
        return path.startswith(pattern)
    return path.startswith(pattern)


def joint_of(a: str, b: str, joints: list):
    """The index of the first joint the leaf pair (a, b) falls under, either way round, or None."""
    for i, (x, y) in enumerate(joints):
        if (any(matches(a, p) for p in x) and any(matches(b, p) for p in y)) or \
                (any(matches(b, p) for p in x) and any(matches(a, p) for p in y)):
            return i
    return None


def fold(lines, joints: list, depth: int = 3, group_depth: dict | None = None):
    """(pairs left, worst per joint index): pairs left maps (run, part a, part b) to (worst, tag, rest, pose,
    leaf a, leaf b)."""
    group_depth = group_depth or {}

    def top(p):
        s = p.split("/")
        return "/".join(s[:group_depth.get(s[0], depth)])
    best, hits = {}, {}
    run = None
    for line in lines:
        if line.startswith("=="):
            run = line.split()[1]
            continue
        m = LINE.match(line)
        if not m:
            continue
        tag, la, lb, rest, w, at = m.groups()
        j = joint_of(la, lb, joints)
        if j is not None:
            hits[j] = max(hits.get(j, 0.0), float(w))
            continue
        key = (run, top(la), top(lb))
        if float(w) > best.get(key, (0.0,))[0]:
            best[key] = (float(w), tag, float(rest), at, la, lb)
    return best, hits


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape check joints", description=__doc__.split("\n")[0])
    ap.add_argument("probe", nargs="*", help="probe output files (default: standard input)")
    ap.add_argument("--spec", help="checks JSON with a \"joints\" list")
    ap.add_argument("--depth", type=int, default=3, help="path segments a part keeps (default 3)")
    ap.add_argument("--group-depth", action="append", default=[], help="NAME=N: segments under top group NAME")
    a = ap.parse_args(argv)
    joints = (load_spec(a.spec, "joints") or []) if a.spec else []
    lines = []
    for f in a.probe:
        with open(f, encoding="utf-8") as fh:
            lines += fh.readlines()
    if not a.probe:
        lines = sys.stdin.readlines()
    gd = {k: int(v) for k, v in (g.split("=") for g in a.group_depth)}
    best, hits = fold(lines, joints, a.depth, gd)
    for (run, pa, pb), (w, tag, rest, at, la, lb) in sorted(best.items(), key=lambda kv: -kv[1][0]):
        leaf = la.rsplit("/", 1)[-1] + ">" + lb.rsplit("/", 1)[-1]
        print(f"{run:16s} {tag:5s} {pa:40s} into {pb:40s} rest {rest:4.2f} worst {w:4.2f} @{at:6s} {leaf}")
    for i, (x, y) in enumerate(joints):
        if i in hits:
            print(f"  joint {' '.join(x)} / {' '.join(y)}: worst {hits[i]:.2f}")
    print(f"{len(best)} pairs outside the drawn joints")
    return 1 if best and joints else 0
