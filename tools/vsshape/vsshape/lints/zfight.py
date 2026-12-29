"""Coplanar, same-facing, overlapping faces of different leaves - z-fighting in game.

Faces at any turn are read: two faces fight when their normals agree within 1e-5, every corner of the second lies
within 0.025 of the first's plane (the flicker of two faces 0.025 voxel apart shows at distance), and the area their
in-plane quads share (Sutherland-Hodgman on the exact rectangles) is over 0.01 square voxels. Bars side by side at a
pitch share no area and do not read as overlapping.

Only the part of a pair's shared area that shows counts: flushcheck's test, sampled on its 0.05 grid, where the point
0.01 out along the normal, past the nearer of the two faces, lies in no leaf. The plates of a round cast elbow's
neighbouring pieces run past their mitre and meet coplanar inside the next piece; that overlap is buried and is not
a fight.

A shape whose leaves include alternatives the game never draws together carries `<shape stem>.variants.json` beside
it: {"sets": {"<name>": ["<element pattern>", ...]}}, each set the patterns of one `selectiveElements` list (a
segment matched down the element path, `*` any run of characters, a trailing `*` the subtree). Two leaves are paired
only when some set keeps both, and a face counts as covered only where it is covered in every set that draws both
leaves. A shape with no sidecar draws everything together; a leaf no set keeps is paired with none.

A finding is an error unless its shape and pair stand in zfight-allow.tsv (tab-separated shape file name, path, path;
`#` lines are comments), where it is a warning: today's findings wait there until each is fixed. A shape built in
memory has no file name and allows nothing.
"""
from __future__ import annotations

import json
import re
from functools import lru_cache
from pathlib import Path

import numpy as np

from .. import geom
from ..checks.flushcheck import shown_overlap, uncovered
from ..shape import Shape
from . import Finding


def _ring(pts: np.ndarray) -> np.ndarray:
    """A face's four in-plane corners in turn round their centre, anticlockwise."""
    c = pts.mean(axis=0)
    return pts[np.argsort(np.arctan2(pts[:, 1] - c[1], pts[:, 0] - c[0]))]


def _shared(a: np.ndarray, b: np.ndarray) -> float:
    """The area two convex anticlockwise polygons share (Sutherland-Hodgman, b clipping a)."""
    out = list(a)
    for i in range(len(b)):
        p, q = b[i], b[(i + 1) % len(b)]
        edge = q - p
        inside = [float(edge[0] * (v[1] - p[1]) - edge[1] * (v[0] - p[0])) >= 0 for v in out]
        nxt = []
        for k in range(len(out)):
            v, w = out[k], out[(k + 1) % len(out)]
            if inside[k]:
                nxt.append(v)
            if inside[k] != inside[(k + 1) % len(out)]:
                d = w - v
                den = edge[0] * d[1] - edge[1] * d[0]
                t = float((edge[0] * (p[1] - v[1]) - edge[1] * (p[0] - v[0])) / den) if den else 0.0
                nxt.append(v + t * d)
        out = nxt
        if not out:
            return 0.0
    x, y = np.array(out)[:, 0], np.array(out)[:, 1]
    return float(abs(np.dot(x, np.roll(y, -1)) - np.dot(y, np.roll(x, -1))) / 2)


ALLOW = Path(__file__).with_name("zfight-allow.tsv")
COPLANAR = 0.025
SAME_FACING = 1 - 1e-5
MIN_SHARED = 0.01


@lru_cache(maxsize=1)
def allowed() -> frozenset:
    """The allowlist's (shape file name, sorted pair of leaf paths) rows; empty when the file is absent."""
    rows = set()
    if ALLOW.exists():
        for line in ALLOW.read_text(encoding="utf-8").splitlines():
            if line.strip() and not line.startswith("#"):
                shape, a, b = line.split("\t")
                rows.add((shape, tuple(sorted((a, b)))))
    return frozenset(rows)


def sidecar(shape_path: Path) -> Path:
    """The variants file beside a shape: its stem and `.variants.json`."""
    return shape_path.with_name(shape_path.stem + ".variants.json")


def variant_sets(shape_path: Path | None) -> dict:
    """The sidecar's sets of element patterns by name; empty when the shape has none or is built in memory."""
    if shape_path is None or not sidecar(shape_path).exists():
        return {}
    return json.loads(sidecar(shape_path).read_text(encoding="utf-8")).get("sets", {})


def _segment(pattern: str):
    return re.compile("^" + ".*".join(re.escape(p) for p in pattern.split("*")) + "$")


def keeps(patterns: list, path: str) -> bool:
    """Whether `selectiveElements` `patterns` draw the element at `path` (a sibling's `#n` suffix ignored)."""
    parts = [re.sub(r"#\d+$", "", seg) for seg in path.split("/")]
    for pattern in patterns:
        segs = pattern.split("/")
        depth = min(len(parts), len(segs))
        if all(_segment(segs[i]).match(parts[i]) for i in range(depth)) and (
                len(parts) <= len(segs) or segs[-1] == "*"):
            return True
    return False


def check(shape: Shape, ctx) -> list:
    findings = []
    mats = geom.world_matrices(shape)
    items = [(el.path, q) for el in shape.leaves() for q in geom.face_quads(el, mats[el.path])]
    if not items:
        return findings
    pts = np.array([q.pts for _, q in items])
    normals = np.array([q.normal for _, q in items])
    lo, hi = pts.min(axis=1), pts.max(axis=1)

    leaves = shape.leaves()
    sets = variant_sets(shape.path) or {"": ["*"]}
    members = {name: [el for el in leaves if keeps(patterns, el.path)] for name, patterns in sets.items()}
    drawn = {name: {el.path for el in els} for name, els in members.items()}
    covers: dict = {}

    def shows_for(name: str):
        if name not in covers:
            covers[name] = uncovered(members[name], mats)
        return covers[name]

    ok = allowed()
    name = shape.path.name if shape.path else None
    seen = set()
    for i in range(len(items) - 1):
        p1, q1 = items[i]
        n1 = normals[i]
        rest = np.arange(i + 1, len(items))
        near = np.all((lo[rest] <= hi[i] + COPLANAR) & (hi[rest] >= lo[i] - COPLANAR), axis=1)
        near &= normals[rest] @ n1 > SAME_FACING
        rest = rest[near]
        if not len(rest):
            continue
        off = np.abs((pts[rest] - q1.pts[0]) @ n1).max(axis=1)
        u = q1.pts[1] - q1.pts[0]
        if np.linalg.norm(u) < 1e-9:
            continue
        u = u / np.linalg.norm(u)
        v = np.cross(n1, u)
        ring1 = _ring(q1.pts @ np.array([u, v]).T)
        for j in rest[off <= COPLANAR]:
            p2, q2 = items[j]
            if p1 == p2:
                continue
            pair = frozenset((p1, p2))
            if pair in seen:
                continue
            both = [n for n in sets if p1 in drawn[n] and p2 in drawn[n]]
            if not both:
                continue
            if _shared(ring1, _ring(q2.pts @ np.array([u, v]).T)) <= MIN_SHARED:
                continue
            n2 = q2.normal
            area = max(shown_overlap(q1.pts, n1, float(n1 @ q1.pts[0]), q2.pts, n2, float(n2 @ q2.pts[0]),
                                     shows_for(n), COPLANAR) for n in both)
            if area <= MIN_SHARED:
                continue
            seen.add(pair)
            level = "warn" if (name, tuple(sorted(pair))) in ok else "error"
            findings.append(Finding(
                level, "zfight", "flush", p1,
                f"{p1} and {p2} share a coplanar, overlapping {q1.face} face",
                {"other": p2, "area": area},
            ))
    return findings
