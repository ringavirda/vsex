#!/usr/bin/env python3
"""Reads the files of exlib's worldgen probe (`/exmod probe run ... +code @terrain`, `/exmod probe
reading`) for iiex's seam deposits.

  analyze PROBE.json [--readings R.json] [--baseline BASE.json] [--baseline2 BASE2.json] [--deposits DIR] -o OUT.json
      one seed: bodies per km2 by province, host share, measured dip, blocks per body by cover band,
      loose stones per belt, spawn to the nearest belt, density word, node counts, generation time
  assess OUT.json... [--skip NAME] [--time-limit PCT]
      the row's assertions over the analysed seeds; exit 1 when one fails
  table OUT.json...
      the per-seed table and the pooled line as markdown

worldgen-drive.py boots a server per seed and runs the probe; worldgen-render.py draws the views.

Block and terrain file layouts are those documented on exlib's WorldProbe.
"""

import argparse
import collections
import json
import math
import os
import random
import statistics
import struct
import sys

BANDS = (("dry", 0, 6), ("B", 6, 16), ("C", 16, 36), ("D", 36, 48))
KINDS = {
    "iiex:seamore-ironstone": "ironstone",
    "iiex:seamore-massivehematite": "massivehematite",
}
LOOSE = "iiex:looseore-ironstone-*"
LIMONITE = "game:ore-*-limonite-*"
VANILLA_ORE = "game:ore-*"
NODE_RADIUS = 6
NODE_HUGE = 160
OUTCROP_LINK = 24
WORDS = ("very poor", "poor", "decent", "high", "very high", "ultra high")
FOOTPRINT_AREA = 0.85
SPAWN_LIMIT = 600
BLOCKS_BAND = (1000, 26000)
TIME_LIMIT = 3.0
# Vanilla ore positions outside the seams that may differ from the seed's run without iiex, and the lost and
# the gained ones each, as a multiple of the positions two runs of the seed without iiex differ by.
ORE_NOISE_FACTOR = 2.25
# The median of the plane fitted to each body, below the drawn average of 0.3.
DIP_EXPECTED = 0.24
DIP_TOLERANCE = 0.07
HOST_BAND = (0.004, 0.086)


def read_blocks(path):
    with open(path, "rb") as f:
        data = f.read()
    return list(struct.iter_unpack("<4i", data))


class Terrain:
    """Heights every fourth block and the province index of each probed column."""

    def __init__(self, columns):
        self.columns = columns

    @classmethod
    def read(cls, path):
        columns = {}
        with open(path, "rb") as f:
            data = f.read()
        size = 12 + 128
        for off in range(0, len(data) - size + 1, size):
            cx, cz, province = struct.unpack_from("<3i", data, off)
            columns[(cx, cz)] = (province, struct.unpack_from("<64H", data, off + 12))
        return cls(columns)

    def height(self, x, z):
        column = self.columns.get((x >> 5, z >> 5))
        if column is None:
            return None
        return column[1][((z & 31) >> 2) * 8 + ((x & 31) >> 2)]

    def province(self, x, z):
        column = self.columns.get((x >> 5, z >> 5))
        return None if column is None else column[0]

    def bounds(self):
        xs = [c[0] for c in self.columns]
        zs = [c[1] for c in self.columns]
        return min(xs) * 32, min(zs) * 32, (max(xs) + 1) * 32, (max(zs) + 1) * 32


def components(cells, offsets):
    """Union-find over occupied cells; returns {cell: component id}."""
    parent = {c: c for c in cells}

    def find(c):
        while parent[c] != c:
            parent[c] = parent[parent[c]]
            c = parent[c]
        return c

    for c in cells:
        for o in offsets:
            n = tuple(a + b for a, b in zip(c, o))
            if n in parent:
                ra, rb = find(c), find(n)
                if ra != rb:
                    parent[ra] = rb
    return {c: find(c) for c in cells}


OFFSETS_3D = [
    (a, b, c)
    for a in (-1, 0, 1)
    for b in (-1, 0, 1)
    for c in (-1, 0, 1)
    if (a, b, c) != (0, 0, 0)
]
OFFSETS_2D = [(a, c) for a in (-1, 0, 1) for c in (-1, 0, 1) if (a, c) != (0, 0)]


def group(points, size, dims):
    """Clusters points whose size-wide grid cells touch; dims is 3 (x, y, z) or 2 (x, z)."""
    def cell(p):
        if dims == 3:
            return (p[0] // size, p[1] // size, p[2] // size)
        return (p[0] // size, p[2] // size)

    cells = {cell(p) for p in points}
    ids = components(cells, OFFSETS_3D if dims == 3 else OFFSETS_2D)
    out = collections.defaultdict(list)
    for p in points:
        out[ids[cell(p)]].append(p)
    return list(out.values())


def fit_plane(points):
    """Least squares y = a + b x + c z over (x, y, z) points; returns (b, c), (0, 0) when degenerate."""
    n = len(points)
    mx = sum(p[0] for p in points) / n
    my = sum(p[1] for p in points) / n
    mz = sum(p[2] for p in points) / n
    sxx = sxz = szz = sxy = szy = 0.0
    for x, y, z in points:
        dx, dy, dz = x - mx, y - my, z - mz
        sxx += dx * dx
        sxz += dx * dz
        szz += dz * dz
        sxy += dx * dy
        szy += dz * dy
    det = sxx * szz - sxz * sxz
    if abs(det) < 1e-9:
        return 0.0, 0.0
    return (sxy * szz - szy * sxz) / det, (szy * sxx - sxy * sxz) / det


def split_planes(points, min_blocks=300, tolerance=3.0, tries=80, seed=1):
    """Splits a cluster of seam blocks into the sheets it holds, each the blocks within `tolerance`
    vertical of a plane that most of the rest lies on; blocks left over are dropped."""
    rng = random.Random(seed)
    remaining = list(points)
    sheets = []
    while len(remaining) >= min_blocks:
        sample = rng.sample(remaining, min(len(remaining), 2000))
        best, best_n = None, 0
        for _ in range(tries):
            p0, p1, p2 = rng.sample(sample, 3)
            ux, uy, uz = p1[0] - p0[0], p1[1] - p0[1], p1[2] - p0[2]
            vx, vy, vz = p2[0] - p0[0], p2[1] - p0[1], p2[2] - p0[2]
            det = ux * vz - uz * vx
            if det == 0:
                continue
            b = (uy * vz - vy * uz) / det
            c = (ux * vy - vx * uy) / det
            n = sum(1 for p in sample if abs(p[1] - (p0[1] + b * (p[0] - p0[0]) + c * (p[2] - p0[2]))) <= 2.0)
            if n > best_n:
                best, best_n = (p0, b, c), n
        if best is None:
            break
        p0, b, c = best
        inliers = [p for p in remaining if abs(p[1] - (p0[1] + b * (p[0] - p0[0]) + c * (p[2] - p0[2]))) <= 2.0]
        b, c = fit_plane(inliers)
        mx = sum(p[0] for p in inliers) / len(inliers)
        my = sum(p[1] for p in inliers) / len(inliers)
        mz = sum(p[2] for p in inliers) / len(inliers)
        inliers = [p for p in remaining if abs(p[1] - (my + b * (p[0] - mx) + c * (p[2] - mz))) <= tolerance]
        if len(inliers) < min_blocks:
            break
        taken = set(inliers)
        remaining = [p for p in remaining if p not in taken]
        sheets.append(inliers)
    return sheets


def density_word(total_factor):
    return WORDS[int(max(0, min(5, total_factor * 7.5)))]


def band_of(cover):
    for name, lo, hi in BANDS:
        if lo <= cover < hi:
            return name
    return "deeper" if cover >= BANDS[-1][2] else "above"


def node_count(points, centre):
    """Blocks of the body within NODE_RADIUS of the block nearest centre, a cube as the pick counts."""
    have = {(p[0], p[1], p[2]) for p in points}
    mid = min(points, key=lambda p: (p[0] - centre[0]) ** 2 + (p[2] - centre[1]) ** 2)
    r = NODE_RADIUS
    n = sum(
        1
        for dx in range(-r, r + 1)
        for dy in range(-r, r + 1)
        for dz in range(-r, r + 1)
        if (mid[0] + dx, mid[1] + dy, mid[2] + dz) in have
    )
    return n


def nominal_blocks(attrs):
    layer = sum(layer["thickness"]["avg"] for layer in attrs["layers"])
    return (
        attrs["footprint"]["run"]["avg"]
        * attrs["footprint"]["strike"]["avg"]
        * layer
        * FOOTPRINT_AREA
    )


def sheets_of(by_code):
    """(kind, blocks) of every seam body in by_code, a {block code: [(x, y, z)]} map, in a fixed order."""
    out = []
    for block_code, kind in KINDS.items():
        points = by_code.get(block_code, [])
        for cluster in group(points, 4, 3) if points else []:
            out += [(kind, sheet) for sheet in split_planes(cluster)]
    return out


def by_code_of(report, blocks):
    out = collections.defaultdict(list)
    for code, x, y, z in blocks:
        out[report["codes"][code]].append((x, y, z))
    return out


def ore_positions(report, blocks):
    """The set of (x, y, z) of VANILLA_ORE in a run, None when the run did not count it."""
    if VANILLA_ORE not in report["codes"]:
        return None
    ore = report["codes"].index(VANILLA_ORE)
    return {(x, y, z) for c, x, y, z in blocks if c == ore}


def ore_comparison(report, blocks, base_report, base_blocks, footprint, other=None):
    """Vanilla ore blocks of a run against the same seed without iiex, by position. footprint is the set of
    (x, z) columns the run's seam bodies cover, one block wide around them. other is a second run of the
    seed without iiex as (report, blocks); its positions outside the footprint that differ from the first
    run's are "noise". None when either run did not count VANILLA_ORE."""
    mine = ore_positions(report, blocks)
    theirs = ore_positions(base_report, base_blocks)
    if mine is None or theirs is None:
        return None

    def outside(points):
        return {p for p in points if (p[0], p[2]) not in footprint}

    differing = outside(mine ^ theirs)
    result = {
        "with": len(mine),
        "baseline": len(theirs),
        "outsideWith": len(outside(mine)),
        "outsideBaseline": len(outside(theirs)),
        "differing": len(differing),
        "differingSample": sorted(differing)[:10],
        "insideWith": len(mine) - len(outside(mine)),
        "insideBaseline": len(theirs) - len(outside(theirs)),
        "lost": len(outside(theirs - mine)),
        "gained": len(outside(mine - theirs)),
    }
    second = ore_positions(*other) if other else None
    if second is not None:
        result["noise"] = len(outside(second ^ theirs))
    return result


def analyze(report, blocks, terrain, deposits, readings=None, baseline=None, baseline_blocks=None, other=None):
    """One seed's numbers. deposits maps a deposit code to its file's first variant. baseline and
    baseline_blocks are the same seed's run without iiex; other is a second such run as (report, blocks)."""
    provinces = report["provinces"]
    x0, z0, x1, z1 = terrain.bounds()
    area_km2 = (x1 - x0) * (z1 - z0) / 1e6
    province_area = collections.Counter()
    for (cx, cz), (p, _) in terrain.columns.items():
        province_area[p] += 1024 / 1e6

    def pname(p):
        return provinces[p] if p is not None and 0 <= p < len(provinces) else "unknown"

    by_code = by_code_of(report, blocks)

    bodies = []
    for kind, pts in sheets_of(by_code):
        attrs = deposits[kind]["attributes"] if kind in deposits else None
        cx = sum(p[0] for p in pts) / len(pts)
        cz = sum(p[2] for p in pts) / len(pts)
        b, c = fit_plane(pts)
        edge = (
            min(p[0] for p in pts) <= x0 + 8
            or max(p[0] for p in pts) >= x1 - 8
            or min(p[2] for p in pts) <= z0 + 8
            or max(p[2] for p in pts) >= z1 - 8
        )
        cover = collections.Counter()
        for x, y, z in pts:
            h = terrain.height(x, z)
            cover[band_of(h - y) if h is not None else "unknown"] += 1
        body = {
            "kind": kind,
            "blocks": len(pts),
            "x": round(cx),
            "z": round(cz),
            "yMin": min(p[1] for p in pts),
            "yMax": max(p[1] for p in pts),
            "edge": edge,
            "province": pname(terrain.province(round(cx), round(cz))),
            "dip": math.hypot(b, c),
            "dipHeading": math.degrees(math.atan2(-c, -b)) % 360,
            "bands": dict(cover),
            "hostShare": len(pts) / nominal_blocks(attrs) if attrs else None,
            "nodes": node_count(pts, (cx, cz)),
        }
        body["nodesHuge"] = body["nodes"] >= NODE_HUGE
        bodies.append(body)

    if readings:
        wanted = {(r["x"], r["z"]): r["codes"] for r in readings["readings"]}
        for body in bodies:
            reading = wanted.get((body["x"], body["z"]), {}).get(body["kind"])
            if reading:
                body["density"] = {
                    "word": density_word(reading["totalFactor"]),
                    "totalFactor": reading["totalFactor"],
                    "ppt": reading["ppt"],
                }
            else:
                body["density"] = {"word": "not mentioned"}

    per_province = {}
    for p, area in province_area.items():
        name = pname(p)
        row = per_province.setdefault(name, {"areaKm2": 0.0, "bodies": collections.Counter()})
        row["areaKm2"] += area
    for body in bodies:
        per_province.setdefault(
            body["province"], {"areaKm2": 0.0, "bodies": collections.Counter()}
        )["bodies"][body["kind"]] += 1
    for row in per_province.values():
        row["bodiesPerKm2"] = {
            k: n / row["areaKm2"] for k, n in row["bodies"].items() if row["areaKm2"] > 0
        }
        row["bodies"] = dict(row["bodies"])

    spawn = report.get("spawn")
    belts = []
    for pts in group(by_code.get(LOOSE, []), OUTCROP_LINK, 2):
        d = (
            min(math.hypot(p[0] - spawn[0], p[2] - spawn[2]) for p in pts)
            if spawn
            else None
        )
        belts.append(
            {
                "loose": len(pts),
                "x": round(sum(p[0] for p in pts) / len(pts)),
                "z": round(sum(p[2] for p in pts) / len(pts)),
                "spawnDistance": d,
            }
        )
    distances = [b["spawnDistance"] for b in belts if b["spawnDistance"] is not None]
    seconds = report["seconds"]
    out = {
        "seed": report["seed"],
        "areaKm2": area_km2,
        "columns": report["columns"],
        "seconds": seconds,
        "columnsPerSecond": report["columnsPerSecond"],
        "spawn": spawn,
        "spawnProvince": pname(terrain.province(spawn[0], spawn[2])) if spawn else None,
        "nearestBelt": min(distances) if distances else None,
        "provinces": per_province,
        "bodies": bodies,
        "belts": belts,
        "totals": report["totals"],
    }
    if baseline and baseline_blocks is not None:
        footprint = {
            (x + dx, z + dz)
            for _, pts in sheets_of(by_code)
            for x, _, z in pts
            for dx in (-1, 0, 1)
            for dz in (-1, 0, 1)
        }
        ore = ore_comparison(report, blocks, baseline, baseline_blocks, footprint, other)
        if ore:
            out["ore"] = ore
    if "seamSeconds" in report and report.get("cpuSeconds"):
        out["seamSeconds"] = report["seamSeconds"]
        out["seamSharePct"] = report["seamSeconds"] / report["cpuSeconds"] * 100
    if baseline:
        out["baselineSeconds"] = baseline["seconds"]
        out["extraTimePct"] = (seconds - baseline["seconds"]) / baseline["seconds"] * 100
        if "cpuSeconds" in report and "cpuSeconds" in baseline:
            out["cpuSeconds"] = report["cpuSeconds"]
            out["baselineCpuSeconds"] = baseline["cpuSeconds"]
            out["extraCpuPct"] = (
                (report["cpuSeconds"] - baseline["cpuSeconds"]) / baseline["cpuSeconds"] * 100
            )
    return out


def complete(analyses, kind):
    return [b for a in analyses for b in a["bodies"] if b["kind"] == kind and not b["edge"]]


def sedimentary(bodies):
    """The bodies whose centre lies where a sedimentary skin can host a seam: every province but shield."""
    return [b for b in bodies if b["province"] not in ("shield", "unknown")]


def median_or_none(values):
    return statistics.median(values) if values else None


def assess(analyses, skip=(), time_limit=TIME_LIMIT):
    """The row's assertions as (name, passed, detail); a missing measurement fails."""
    results = []
    stones = complete(analyses, "ironstone")
    results.append(("bodies", len(stones) > 0, f"{len(stones)} complete ironstone bodies"))

    dips = [b["dip"] for b in stones]
    md = median_or_none(dips)
    results.append(
        (
            "dip",
            md is not None and abs(md - DIP_EXPECTED) <= DIP_TOLERANCE,
            f"median measured dip {md}, expected {DIP_EXPECTED} +- {DIP_TOLERANCE}",
        )
    )

    skin = sedimentary(stones)
    shares = [b["hostShare"] for b in skin if b["hostShare"] is not None]
    ms = median_or_none(shares)
    results.append(
        (
            "host",
            ms is not None and HOST_BAND[0] <= ms <= HOST_BAND[1],
            f"median host share {ms}, band {HOST_BAND}",
        )
    )

    mb = median_or_none([b["blocks"] for b in skin])
    results.append(
        (
            "blocks",
            mb is not None and BLOCKS_BAND[0] <= mb <= BLOCKS_BAND[1],
            f"median blocks per body {mb}, band {BLOCKS_BAND}",
        )
    )

    belts = [b["loose"] for a in analyses for b in a["belts"]]
    results.append(("belts", len(belts) > 0, f"{len(belts)} belts, loose per belt {belts}"))

    near = [
        a["nearestBelt"]
        for a in analyses
        if a["spawnProvince"] not in (None, "shield", "unknown")
    ]
    mn = median_or_none([d if d is not None else math.inf for d in near])
    results.append(
        (
            "spawn",
            mn is not None and mn < SPAWN_LIMIT,
            f"median spawn to belt {mn} over {len(near)} sedimentary spawns, limit {SPAWN_LIMIT}",
        )
    )

    def ore_bound(o):
        return ORE_NOISE_FACTOR * o["noise"]

    unmatched = [a["seed"] for a in analyses if "ore" not in a]
    unpaired = [a["seed"] for a in analyses if "ore" in a and "noise" not in a["ore"]]
    over = [
        a["seed"]
        for a in analyses
        if "noise" in a.get("ore", {})
        and max(a["ore"]["differing"], a["ore"]["lost"], a["ore"]["gained"]) > ore_bound(a["ore"])
    ]
    ore = [a["ore"] for a in analyses if "ore" in a]
    results.append(
        (
            "vanilla",
            bool(ore) and not unmatched and not unpaired and not over,
            f"vanilla ore outside the bodies: {sum(o['outsideWith'] for o in ore)} with iiex, "
            f"{sum(o['outsideBaseline'] for o in ore)} without; per seed differing/lost/gained against "
            f"{ORE_NOISE_FACTOR} times the two runs without iiex: "
            + ", ".join(
                f"{a['seed']} {a['ore']['differing']}/{a['ore']['lost']}/{a['ore']['gained']} of {ore_bound(a['ore']):g}"
                for a in analyses
                if "noise" in a.get("ore", {})
            )
            + f"; seeds over the bound {over}, lacking a second run without iiex {unpaired}, lacking the count {unmatched}",
        )
    )

    timed = [a for a in analyses if "seamSharePct" in a]
    if timed:
        seam = sum(a["seamSeconds"] for a in timed)
        total = sum(a["cpuSeconds"] for a in timed)
        share = seam / total * 100
        detail = f"seam pass {seam:.1f} s of {total:.1f} s generation CPU, {share:.2f} % over {len(timed)} seeds"
        paired = [a for a in analyses if "extraCpuPct" in a]
        if paired:
            base = sum(a["baselineCpuSeconds"] for a in paired)
            extra = (sum(a["cpuSeconds"] for a in paired) - base) / base * 100
            detail += f"; paired run CPU {extra:+.2f} %"
        results.append(("time", share < time_limit, detail))
    else:
        results.append(("time", False, "no seam pass time logged"))
    return [r for r in results if r[0] not in skip]


def quartiles(values):
    """(Q1, median, Q3) by the inclusive method, None for no values."""
    if not values:
        return None
    if len(values) == 1:
        return (values[0],) * 3
    return tuple(statistics.quantiles(values, n=4, method="inclusive"))


def table(analyses):
    """Markdown: one row per seed, then the pooled line of the complete sedimentary ironstone bodies."""
    head = (
        "| seed | bodies (complete) | bodies per km2 by province | host share median | measured dip median "
        "| blocks per body Q1 / median / Q3 | loose per belt (belts: median, total) | spawn province, to belt | "
        "nodes median (huge) | extra time wall / cpu % |"
    )
    lines = [head, "|" + " --- |" * 10]
    for a in analyses:
        stones = [b for b in a["bodies"] if b["kind"] == "ironstone"]
        done = [b for b in stones if not b["edge"]]
        rates = ", ".join(
            f"{name} {sum(row['bodies'].values()) / row['areaKm2']:.2f}"
            for name, row in sorted(a["provinces"].items())
            if row["areaKm2"] > 0.05
        )
        q = quartiles([b["blocks"] for b in done])
        shares = [b["hostShare"] for b in done if b["hostShare"] is not None]
        loose = [b["loose"] for b in a["belts"]]
        nodes = [b["nodes"] for b in done]
        dist = a["nearestBelt"]
        lines.append(
            "| {seed} | {n} ({c}) | {rates} | {share} | {dip} | {q} | {loose} | {sp}, {dist} | {nodes} ({huge}) | {t} |".format(
                seed=a["seed"],
                n=len(stones),
                c=len(done),
                rates=rates,
                share=f"{statistics.median(shares):.3f}" if shares else "-",
                dip=f"{statistics.median([b['dip'] for b in done]):.3f}" if done else "-",
                q=" / ".join(f"{v:,.0f}" for v in q) if q else "-",
                loose=f"{len(loose)}: {statistics.median(loose):.0f}, {sum(loose)}" if loose else "0",
                sp=a["spawnProvince"],
                dist=f"{dist:.0f}" if dist is not None else "none",
                nodes=f"{statistics.median(nodes):.0f}" if nodes else "-",
                huge=sum(b["nodesHuge"] for b in done),
                t=(
                    f"{a['extraTimePct']:.1f} / {a['extraCpuPct']:.1f}"
                    if "extraCpuPct" in a
                    else (f"{a['extraTimePct']:.1f} / -" if "extraTimePct" in a else "-")
                ),
            )
        )
    pool = sedimentary(complete(analyses, "ironstone"))
    bq = quartiles([b["blocks"] for b in pool])
    hq = quartiles([b["hostShare"] for b in pool if b["hostShare"] is not None])
    lines.append("")
    if bq and hq:
        lines.append(
            f"Pooled, {len(pool)} complete sedimentary ironstone bodies on {len(analyses)} seeds: blocks per body "
            f"Q1 {bq[0]:,.0f}, median {bq[1]:,.0f}, Q3 {bq[2]:,.0f}; host share Q1 {hq[0]:.3f}, "
            f"median {hq[1]:.3f}, Q3 {hq[2]:.3f}."
        )
    else:
        lines.append("Pooled: no complete sedimentary ironstone bodies.")
    return lines


def teleports(analysis, terrain=None):
    """`/tp` lines for each body's centre and each belt, y from the body or 2 above the loose stones."""
    lines = [f"# seed {analysis['seed']}"]
    for b in analysis["bodies"]:
        lines.append(
            f"/tp {b['x']} {b['yMax'] + 8} {b['z']}   # {b['kind']} {b['blocks']} blocks, {b['province']}, dip {b['dip']:.2f}"
        )
    for b in analysis["belts"]:
        lines.append(f"/tp {b['x']} 160 {b['z']}   # belt of {b['loose']} loose stones")
    return lines


def load_deposits(root):
    out = {}
    for name in os.listdir(root):
        if name.endswith(".json"):
            with open(os.path.join(root, name)) as f:
                for variant in json.load(f):
                    out[variant["code"]] = variant
    return out


DEPOSITS_DEFAULT = os.path.join(
    os.path.dirname(os.path.abspath(__file__)),
    "..",
    "..",
    "mods",
    "iiex",
    "assets",
    "iiex",
    "worldgen",
    "seams",
)


def read_run(path):
    """A probe report and its blocks, the blocks None when the file is missing."""
    with open(path) as f:
        report = json.load(f)
    here = os.path.dirname(os.path.abspath(path))
    blocks_file = report.get("blocksFile")
    if blocks_file and os.path.exists(os.path.join(here, blocks_file)):
        return report, read_blocks(os.path.join(here, blocks_file))
    return report, None


def cmd_analyze(args):
    with open(args.probe) as f:
        report = json.load(f)
    here = os.path.dirname(os.path.abspath(args.probe))
    blocks = read_blocks(os.path.join(here, report["blocksFile"]))
    terrain = Terrain.read(os.path.join(here, report["terrainFile"]))
    readings = baseline = None
    if args.readings:
        with open(args.readings) as f:
            readings = json.load(f)
    baseline_blocks = None
    if args.baseline:
        baseline, baseline_blocks = read_run(args.baseline)
    other = read_run(args.baseline2) if args.baseline2 else None
    if other and other[1] is None:
        other = None
    out = analyze(report, blocks, terrain, load_deposits(args.deposits), readings, baseline, baseline_blocks, other)
    with open(args.output, "w") as f:
        json.dump(out, f, indent=1)
    print(args.output)


def cmd_assess(args):
    analyses = []
    for path in args.analyses:
        with open(path) as f:
            analyses.append(json.load(f))
    failed = False
    for name, ok, detail in assess(analyses, args.skip, args.time_limit):
        print(f"{'ok  ' if ok else 'FAIL'} {name}: {detail}")
        failed |= not ok
    return 1 if failed else 0


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    sub = ap.add_subparsers(dest="cmd", required=True)
    a = sub.add_parser("analyze")
    a.add_argument("probe")
    a.add_argument("--readings")
    a.add_argument("--baseline")
    a.add_argument("--baseline2")
    a.add_argument("--deposits", default=DEPOSITS_DEFAULT)
    a.add_argument("-o", "--output", required=True)
    s = sub.add_parser("assess")
    s.add_argument("analyses", nargs="+")
    s.add_argument("--skip", action="append", default=[])
    s.add_argument("--time-limit", type=float, default=TIME_LIMIT)
    t = sub.add_parser("table")
    t.add_argument("analyses", nargs="+")
    args = ap.parse_args(argv)
    if args.cmd == "analyze":
        cmd_analyze(args)
        return 0
    if args.cmd == "table":
        analyses = []
        for path in args.analyses:
            with open(path) as f:
                analyses.append(json.load(f))
        print("\n".join(table(analyses)))
        return 0
    return cmd_assess(args)


if __name__ == "__main__":
    sys.exit(main())
