#!/usr/bin/env python3
"""Draws one seed's views from the worldgen probe's files: a plan map, a dip section per body, a
cutaway of the largest body and a contact sheet of the three.

  worldgen-render.py PROBE.json ANALYSIS.json OUT_DIR [--sections N]

Run with a Python that has PIL.
"""

import argparse
import importlib.util
import json
import math
import os
import sys

from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
spec = importlib.util.spec_from_file_location("worldgen_probe", os.path.join(HERE, "worldgen-probe.py"))
wp = importlib.util.module_from_spec(spec)
spec.loader.exec_module(wp)

PLAN_SIZE = 1024
KIND_COLOUR = {"ironstone": (230, 120, 30), "massivehematite": (200, 30, 60)}
PROVINCE_TINT = [
    (120, 130, 150),
    (150, 150, 110),
    (140, 110, 130),
    (110, 140, 120),
    (150, 120, 100),
    (110, 130, 140),
]
SECTION_W = 520
SECTION_H = 300
CUT_WINDOW = 72
STEP = 4


def height_shade(h, lo, hi):
    t = 0 if hi == lo else (h - lo) / (hi - lo)
    return 0.55 + 0.45 * max(0.0, min(1.0, t))


def plan_map(report, analysis, terrain, path):
    x0, z0, x1, z1 = terrain.bounds()
    scale = PLAN_SIZE / max(x1 - x0, z1 - z0)
    heights = [h for _, hs in terrain.columns.values() for h in hs]
    lo, hi = min(heights), max(heights)
    img = Image.new("RGB", (int((x1 - x0) * scale), int((z1 - z0) * scale)), (20, 20, 20))
    px = img.load()
    for (cx, cz), (province, hs) in terrain.columns.items():
        tint = PROVINCE_TINT[province % len(PROVINCE_TINT)]
        for j in range(8):
            for i in range(8):
                k = height_shade(hs[j * 8 + i], lo, hi)
                colour = tuple(int(c * k) for c in tint)
                bx, bz = cx * 32 + i * 4, cz * 32 + j * 4
                sx0, sz0 = int((bx - x0) * scale), int((bz - z0) * scale)
                sx1, sz1 = int((bx + 4 - x0) * scale) + 1, int((bz + 4 - z0) * scale) + 1
                for y in range(sz0, min(sz1, img.height)):
                    for x in range(sx0, min(sx1, img.width)):
                        px[x, y] = colour
    d = ImageDraw.Draw(img)

    def at(x, z):
        return (x - x0) * scale, (z - z0) * scale

    for belt in analysis["belts"]:
        x, z = at(belt["x"], belt["z"])
        d.ellipse((x - 5, z - 5, x + 5, z + 5), outline=(255, 255, 255))
    for b in analysis["bodies"]:
        x, z = at(b["x"], b["z"])
        r = max(3, math.sqrt(b["blocks"]) * scale / 2)
        d.ellipse((x - r, z - r, x + r, z + r), outline=KIND_COLOUR[b["kind"]], width=2)
        a = math.radians(b["dipHeading"])
        d.line((x, z, x + 2 * r * math.cos(a), z + 2 * r * math.sin(a)), fill=(255, 255, 0))
    if analysis["spawn"]:
        x, z = at(analysis["spawn"][0], analysis["spawn"][2])
        d.polygon([(x, z - 8), (x + 7, z + 6), (x - 7, z + 6)], fill=(0, 255, 255))
    d.text((6, 6), f"seed {analysis['seed']}  {analysis['areaKm2']:.1f} km2  {len(analysis['bodies'])} bodies, "
           f"{len(analysis['belts'])} belts; ring=body, white=belt, yellow=dip heading, cyan=spawn", fill=(255, 255, 255))
    img.save(path)
    return img


def section(report, body, pts, terrain, path):
    """Blocks of one body projected on its dip heading: along-dip against y, with the surface line."""
    a = math.radians(body["dipHeading"])
    hx, hz = math.cos(a), math.sin(a)
    along = [(x - body["x"]) * hx + (z - body["z"]) * hz for x, _, z in pts]
    ys = [p[1] for p in pts]
    surface = []
    lo_s, hi_s = min(along), max(along)
    for i in range(int(lo_s), int(hi_s) + 1, STEP):
        h = terrain.height(round(body["x"] + i * hx), round(body["z"] + i * hz))
        if h is not None:
            surface.append((i, h))
    top = max([max(ys)] + [h for _, h in surface])
    bottom = min(ys)
    span_x = max(hi_s - lo_s, 1)
    span_y = max(top - bottom, 1)
    k = min((SECTION_W - 40) / span_x, (SECTION_H - 50) / span_y)

    def at(s, y):
        return 20 + (s - lo_s) * k, 30 + (top - y) * k

    img = Image.new("RGB", (SECTION_W, SECTION_H), (30, 30, 36))
    d = ImageDraw.Draw(img)
    if len(surface) > 1:
        d.line([at(s, h) for s, h in surface], fill=(120, 200, 120), width=2)
    colour = KIND_COLOUR[body["kind"]]
    for s, y in zip(along, ys):
        x, yy = at(s, y)
        d.rectangle((x, yy, x + max(k, 1), yy + max(k, 1)), fill=colour)
    d.text((6, 6), f"{body['kind']} {body['blocks']} blocks dip {body['dip']:.2f} heading "
           f"{body['dipHeading']:.0f} {body['province']}", fill=(255, 255, 255))
    d.text((6, SECTION_H - 14), f"along-dip {span_x:.0f} blocks, depth {span_y:.0f} blocks", fill=(200, 200, 200))
    img.save(path)
    return img


def cutaway(body, pts, terrain, path):
    """Isometric terrain around the body with its near quadrant cut away and the body drawn through."""
    cx, cz = body["x"], body["z"]
    floor = body["yMin"] - 6
    cells = []
    for x in range(cx - CUT_WINDOW, cx + CUT_WINDOW, STEP):
        for z in range(cz - CUT_WINDOW, cz + CUT_WINDOW, STEP):
            h = terrain.height(x, z)
            if h is not None:
                cells.append((x, z, h))
    cells.sort(key=lambda c: c[0] + c[1])
    k = 5.0
    cos30, sin30 = math.cos(math.radians(30)), 0.5

    def proj(x, y, z):
        return ((x - cx - (z - cz)) * cos30 * k * 0.5 + 520,
                (x - cx + z - cz) * sin30 * k * 0.5 - (y - floor) * k * 0.5 + 380)

    img = Image.new("RGB", (1040, 640), (30, 30, 36))
    d = ImageDraw.Draw(img)
    for x, z, h in cells:
        cut = x >= cx and z >= cz
        top = floor + 2 if cut else h
        if cut and not (x - STEP < cx or z - STEP < cz):
            continue
        shade = height_shade(h, floor, floor + 60)
        a = proj(x, top, z)
        b = proj(x + STEP, top, z)
        c = proj(x + STEP, top, z + STEP)
        e = proj(x, top, z + STEP)
        base = tuple(int(v * shade) for v in (110, 140, 100))
        side = tuple(int(v * 0.7) for v in base)
        d.polygon([e, c, proj(x + STEP, floor, z + STEP), proj(x, floor, z + STEP)], fill=side)
        d.polygon([b, c, proj(x + STEP, floor, z + STEP), proj(x + STEP, floor, z)], fill=tuple(int(v * 0.55) for v in base))
        d.polygon([a, b, c, e], fill=base)
    colour = KIND_COLOUR[body["kind"]]
    for x, y, z in sorted(pts, key=lambda p: p[0] + p[2]):
        if abs(x - cx) < CUT_WINDOW and abs(z - cz) < CUT_WINDOW:
            px, py = proj(x, y, z)
            d.rectangle((px, py, px + k * 0.7, py + k * 0.6), fill=colour)
    d.text((6, 6), f"{body['kind']} {body['blocks']} blocks at {cx},{cz}, {body['province']}, "
           f"near quadrant cut away, body drawn through the ground", fill=(255, 255, 255))
    img.save(path)
    return img


def contact_sheet(images, path, width=1600):
    gap = 8
    x = y = gap
    row = 0
    placed = []
    for im in images:
        if im.width > width:
            im = im.resize((width, int(im.height * width / im.width)))
        if x + im.width + gap > width and x > gap:
            x, y, row = gap, y + row + gap, 0
        placed.append((im, x, y))
        x += im.width + gap
        row = max(row, im.height)
    sheet = Image.new("RGB", (width + 2 * gap, y + row + gap), (10, 10, 10))
    for im, px, py in placed:
        sheet.paste(im, (px, py))
    sheet.save(path)


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("probe")
    ap.add_argument("analysis")
    ap.add_argument("out")
    ap.add_argument("--sections", type=int, default=6)
    args = ap.parse_args(argv)
    with open(args.probe) as f:
        report = json.load(f)
    with open(args.analysis) as f:
        analysis = json.load(f)
    here = os.path.dirname(os.path.abspath(args.probe))
    blocks = wp.read_blocks(os.path.join(here, report["blocksFile"]))
    terrain = wp.Terrain.read(os.path.join(here, report["terrainFile"]))
    os.makedirs(args.out, exist_ok=True)
    seed = analysis["seed"]
    views = [plan_map(report, analysis, terrain, os.path.join(args.out, f"plan-{seed}.png"))]
    sheets = wp.sheets_of(wp.by_code_of(report, blocks))
    ranked = sorted(zip(analysis["bodies"], sheets), key=lambda t: -t[0]["blocks"])
    for n, (body, (_, pts)) in enumerate(ranked[: args.sections]):
        views.append(section(report, body, pts, terrain, os.path.join(args.out, f"section-{seed}-{n}.png")))
    whole = [t for t in ranked if not t[0]["edge"]] or ranked
    if whole:
        body, (_, pts) = whole[0]
        views.append(cutaway(body, pts, terrain, os.path.join(args.out, f"cutaway-{seed}.png")))
    contact_sheet(views, os.path.join(args.out, f"contact-{seed}.png"))
    print(os.path.join(args.out, f"contact-{seed}.png"))
    return 0


if __name__ == "__main__":
    sys.exit(main())
