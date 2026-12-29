#!/usr/bin/env python3
"""Draws the ore seams page's figures from one run of the worldgen probe.

    seam_figures.py cutaway PROBE.json OUT.webp --body X Z [--at U V]
    seam_figures.py section PROBE.json OUT.svg --body X Z [--length BLOCKS]
    seam_figures.py lens PROBE.json OUT.svg --body X Z [--length BLOCKS]

PROBE.json is a run of tools/family/worldgen-drive.py, its .blocks and .terrain files beside it. The figure
shows the body whose centre is nearest X Z: ironstone for cutaway and section, massive hematite for lens. Run
with a Python that has PIL.

The probe records ground height, seam blocks and loose stones only: the rock is drawn as shale (limestone for
the lens), the soil as three blocks deep, and the trees and the person are added for scale.
"""

import argparse
import importlib.util
import json
import math
import statistics
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[3]
spec = importlib.util.spec_from_file_location("worldgen_probe", ROOT / "tools/family/worldgen-probe.py")
wp = importlib.util.module_from_spec(spec)
spec.loader.exec_module(wp)

SEA = 110
SOIL = 3
PERSON = 1.85

# Average colours of the game's textures; the ores are the average of their own, brightened.
GRASS = (104, 138, 62)
EARTH = (100, 74, 45)
SHALE = (92, 91, 89)
IRONSTONE = (214, 132, 54)
WATER = (58, 104, 150)
STONE = (92, 64, 52)
STONE_ON_SKY = (176, 128, 98)
TRUNK = (92, 66, 40)
LEAVES = (58, 96, 44)
SKY = (28, 32, 36)
TEXT = (235, 230, 220)
LIMESTONE = (128, 121, 102)
HEMATITE = (190, 74, 62)
SEA_LINE = (122, 180, 226)
REACH = (170, 176, 184)

SVG_WIDTH = 460
SVG_SHOWN = 600
MARGIN = 10
PICK_REACH = 48

FONTS = ("/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf", "DejaVuSans.ttf")


def font(size):
    for name in FONTS:
        try:
            return ImageFont.truetype(name, size)
        except OSError:
            pass
    return ImageFont.load_default(size)


class Probe:
    def __init__(self, path):
        report = json.loads(path.read_text())
        self.terrain = wp.Terrain.read(path.with_suffix(".terrain"))
        by_code = wp.by_code_of(report, wp.read_blocks(path.with_suffix(".blocks")))
        self.sheets = wp.sheets_of(by_code)
        self.loose = [p for c, ps in by_code.items() if c.startswith("iiex:looseore-ironstone") for p in ps]

    def body(self, x, z, kind="ironstone"):
        def off(points):
            return math.dist((x, z), (statistics.fmean(p[0] for p in points), statistics.fmean(p[2] for p in points)))

        return min((points for k, points in self.sheets if k == kind), key=off)

    def height(self, x, z):
        """The ground's height at a point, between the probe's samples of every fourth block."""
        gx, gz = (x - 2) / 4, (z - 2) / 4
        ix, iz = math.floor(gx), math.floor(gz)
        total = weight = 0.0
        for i, wx in ((ix, 1 - (gx - ix)), (ix + 1, gx - ix)):
            for j, wz in ((iz, 1 - (gz - iz)), (iz + 1, gz - iz)):
                h = self.terrain.height(i * 4, j * 4)
                if h is not None:
                    total += h * wx * wz
                    weight += wx * wz
        return total / weight if weight else None


class Frame:
    """Blocks of the world in axes of one body: u down its slope, v along it."""

    def __init__(self, points):
        b, c = wp.fit_plane(points)
        self.slope = math.hypot(b, c)
        self.du = (-b / self.slope, -c / self.slope)
        self.dv = (-self.du[1], self.du[0])

    def local(self, x, z):
        return x * self.du[0] + z * self.du[1], x * self.dv[0] + z * self.dv[1]

    def world(self, u, v):
        return u * self.du[0] + v * self.dv[0], u * self.du[1] + v * self.dv[1]


def shade(colour, k):
    return tuple(max(0, min(255, round(c * k))) for c in colour)


def cutaway(probe, out, x, z, at):
    points = probe.body(x, z)
    frame = Frame(points)
    size_u, size_v = 96, 88
    cut_u, cut_v = 26, 42

    by_column = {}
    for p in points:
        by_column.setdefault((p[0], p[2]), []).append(p[1])

    mine = set(by_column)
    stones = [frame.local(p[0] + 0.5, p[2] + 0.5) for p in probe.loose if (p[0], p[2]) in mine]
    if at:
        u0, v0 = at
    else:
        v_mid = statistics.median(s[1] for s in stones)
        band = [frame.local(cx, cz)[0] for cx, cz in mine if abs(frame.local(cx, cz)[1] - v_mid) < 20]
        u0, v0 = min(band) - 16, v_mid - size_v * 0.6

    ground, seam = {}, {}
    for i in range(size_u):
        for j in range(size_v):
            wx, wz = frame.world(u0 + i + 0.5, v0 + j + 0.5)
            ground[i, j] = math.floor(probe.height(wx, wz)) + 1
            ys = by_column.get((math.floor(wx), math.floor(wz)))
            if ys:
                seam[i, j] = (min(ys), max(ys) + 1)

    plane_b, plane_c = wp.fit_plane(points)
    mx = statistics.fmean(p[0] for p in points)
    mz = statistics.fmean(p[2] for p in points)
    mtop = statistics.fmean(max(v) for v in by_column.values()) + 1

    def cut_height(i, j):
        if (i, j) in seam:
            return seam[i, j][1]
        wx, wz = frame.world(u0 + i + 0.5, v0 + j + 0.5)
        return round(mtop + plane_b * (wx - mx) + plane_c * (wz - mz))

    lows = [low for low, _ in seam.values()] + [cut_height(i, j) - 4 for i in (size_u - 1,) for j in range(cut_v, size_v)]
    floor = min(min(lows), min(ground.values()) - SOIL) - 6
    columns = {}
    for (i, j), g in ground.items():
        top = g
        cut = i >= cut_u and j >= cut_v
        if cut:
            top = min(g, cut_height(i, j))
        layers = [(floor, min(top, g - SOIL), SHALE), (g - SOIL, min(top, g - 1), EARTH), (g - 1, top, GRASS)]
        if (i, j) in seam:
            low, high = seam[i, j]
            high = min(high, top)
            layers = [(a, min(b, low), col) for a, b, col in layers] + [(low, high, IRONSTONE)] + [
                (max(a, high), b, col) for a, b, col in layers
            ]
        if not cut and g < SEA:
            layers.append((g, SEA, WATER))
        columns[i, j] = [(a, b, col) for a, b, col in layers if b > a]

    scale_up = 3
    width = 1040
    cos30 = math.cos(math.radians(30))
    k = (width - 24) / ((size_u + size_v) * cos30)
    top_margin = 150

    def flat(i, j, y):
        return (i - j) * cos30 * k + 12 + size_v * cos30 * k, (i + j) * 0.5 * k - y * k

    y_low = max(flat(size_u, size_v, floor)[1], flat(size_u, cut_v, floor)[1])
    y_high = min(flat(i, j, max(b for _, b, _ in layers))[1] for (i, j), layers in columns.items())
    shift = top_margin - y_high
    height = round(y_low + shift + 16)

    def proj(i, j, y):
        sx, sy = flat(i, j, y)
        return sx * scale_up, (sy + shift) * scale_up

    img = Image.new("RGB", (width * scale_up, height * scale_up), SKY)
    d = ImageDraw.Draw(img)

    def relief(i, j):
        h = ground[i, j]
        west = ground.get((i - 3, j), h)
        north = ground.get((i, j - 3), h)
        return 1 + max(-0.22, min(0.22, 0.05 * ((h - west) + (h - north))))

    marked = {}
    for u, v in stones:
        i, j = math.floor(u - u0), math.floor(v - v0)
        if (i, j) in columns and columns[i, j][-1][2] == GRASS:
            marked[i, j] = True

    trees = {(10, 30): 9, (16, 36): 7, (9, 74): 8, (58, 16): 8, (95, 30): 7}
    person = (22, 58)

    for i, j in sorted(columns, key=lambda c: (c[0] + c[1], c[0])):
        layers = columns[i, j]
        for a, b, colour in layers:
            if i + 1 >= size_u or (i + 1, j) not in columns or columns[i + 1, j] != layers:
                d.polygon([proj(i + 1, j, b), proj(i + 1, j + 1, b), proj(i + 1, j + 1, a), proj(i + 1, j, a)],
                          fill=shade(colour, 0.66 if colour != IRONSTONE else 0.8))
            if j + 1 >= size_v or (i, j + 1) not in columns or columns[i, j + 1] != layers:
                d.polygon([proj(i, j + 1, b), proj(i + 1, j + 1, b), proj(i + 1, j + 1, a), proj(i, j + 1, a)],
                          fill=shade(colour, 0.84 if colour != IRONSTONE else 0.92))
        _, top, colour = layers[-1]
        lit = 1.0
        if colour == GRASS:
            lit = relief(i, j)
        elif colour == IRONSTONE:
            drop = top - (columns.get((i - 2, j), layers)[-1][1])
            lit = 1.16 - 0.36 * min(1, max(0, ground[i, j] - top) / 40) + max(-0.08, min(0.08, 0.04 * drop))
        d.polygon([proj(i, j, top), proj(i + 1, j, top), proj(i + 1, j + 1, top), proj(i, j + 1, top)],
                  fill=shade(colour, lit))
        if (i, j) in marked:
            cube(d, proj, i + 0.5, j + 0.5, top, 0.75, 0.8, STONE)
        if (i, j) in trees:
            tall = trees[i, j]
            cube(d, proj, i + 0.5, j + 0.5, top, 0.6, tall * 0.55, TRUNK)
            cube(d, proj, i + 0.5, j + 0.5, top + tall * 0.4, 2.6, tall * 0.35, LEAVES)
            cube(d, proj, i + 0.5, j + 0.5, top + tall * 0.75, 1.6, tall * 0.25, LEAVES)
        if (i, j) == person:
            cube(d, proj, i + 0.5, j + 0.5, top, 0.45, PERSON * 0.75, (196, 74, 60))
            cube(d, proj, i + 0.5, j + 0.5, top + PERSON * 0.75, 0.35, PERSON * 0.3, (224, 184, 150))

    img = img.resize((width, height), Image.LANCZOS)
    d = ImageDraw.Draw(img)

    def on_top(i, j):
        sx, sy = proj(i + 0.5, j + 0.5, columns[i, j][-1][1])
        return sx / scale_up, sy / scale_up

    def label(words, spot, place, anchor):
        big = font(34)
        left, top, right, bottom = d.textbbox(place, words, font=big, anchor=anchor)
        near = (min(max(spot[0], left), right), top - 6 if spot[1] < top else bottom + 6)
        d.line([near, spot], fill=TEXT, width=3)
        d.ellipse((spot[0] - 4, spot[1] - 4, spot[0] + 4, spot[1] + 4), fill=TEXT)
        d.text(place, words, font=big, fill=TEXT, anchor=anchor)

    sheet = [c for c in columns if columns[c][-1][2] == IRONSTONE]
    middle = (round(statistics.fmean(c[0] for c in sheet)) + 8, round(statistics.fmean(c[1] for c in sheet)))
    stone = sorted(marked)[len(marked) // 2]
    sx, sy = on_top(*stone)
    label("Loose ironstone", (sx, sy), (width - 18, 24), "ra")
    sx, sy = on_top(*person)
    label("A person", (sx, sy - PERSON * k), (18, 24), "la")
    sx, sy = on_top(*min(sheet, key=lambda c: math.dist(c, middle)))
    label("Ironstone seam", (sx, sy), (18, height - 20), "ld")
    img.save(out, "WEBP", quality=86, method=6)
    b = statistics.fmean(p[0] for p in points), statistics.fmean(p[2] for p in points)
    print(
        f"{out}: {width}x{height}, body {len(points)} blocks at {b[0]:.0f} {b[1]:.0f}, slope {frame.slope:.2f}, "
        f"corner u {u0:.0f} v {v0:.0f}, {len(marked)} loose stones drawn"
    )


def cube(d, proj, i, j, y, half, tall, colour):
    a, b, c, e = i - half, i + half, j - half, j + half
    d.polygon([proj(b, c, y + tall), proj(b, e, y + tall), proj(b, e, y), proj(b, c, y)], fill=shade(colour, 0.68))
    d.polygon([proj(a, e, y + tall), proj(b, e, y + tall), proj(b, e, y), proj(a, e, y)], fill=shade(colour, 0.85))
    d.polygon([proj(a, c, y + tall), proj(b, c, y + tall), proj(b, e, y + tall), proj(a, e, y + tall)], fill=colour)


def hexed(colour):
    return "#%02x%02x%02x" % colour


class Section:
    """A true-scale vertical cut through one body, along its slope, as an SVG."""

    def __init__(self, probe, points, length, lead, rock):
        frame = Frame(points)
        by_column = {}
        for x, y, z in points:
            by_column.setdefault((x, z), []).append(y)
        mine = set(by_column)
        self.stones_local = [frame.local(p[0] + 0.5, p[2] + 0.5) for p in probe.loose if (p[0], p[2]) in mine]
        rows, counts = {}, {}
        for x, z in mine:
            u, v = frame.local(x + 0.5, z + 0.5)
            rows.setdefault(round(v / 3), set()).add(round(u))
        for u, v in self.stones_local:
            counts[round(v / 3)] = counts.get(round(v / 3), 0) + 1
        best = max(rows, key=lambda r: min(len(rows[r]), length - lead) + 12 * min(4, counts.get(r, 0)))
        v = best * 3
        u0 = min(rows[best]) - lead

        self.length, self.scale = length, (SVG_WIDTH - 2 * MARGIN) / length
        self.ground, self.seam, self.stones = [], {}, set()
        for s in range(length + 1):
            wx, wz = frame.world(u0 + s + 0.5, v)
            self.ground.append(probe.height(wx, wz) + 1)
            ys = by_column.get((math.floor(wx), math.floor(wz)))
            if ys and s < length:
                self.seam[s] = sorted(ys)
        for u, w in self.stones_local:
            if abs(w - v) <= 6 and 0 <= u - u0 < length:
                self.stones.add(round(u - u0))
        self.rock = rock
        self.parts = []

    def frame_heights(self, sky, below):
        self.high = max(self.ground) + sky
        self.low = below
        self.height = (self.high - self.low) * self.scale

    def x(self, s):
        return MARGIN + s * self.scale

    def y(self, level):
        return (self.high - level) * self.scale

    def path(self, d, fill="none", stroke="none", width=1.0, extra=""):
        self.parts.append(f'<path d="{d}" fill="{fill}" stroke="{stroke}" stroke-width="{width}" {extra}/>')

    def text(self, x, y, words, anchor="start", colour=TEXT):
        self.parts.append(f'<text x="{x:.1f}" y="{y:.1f}" fill="{hexed(colour)}" text-anchor="{anchor}">{words}</text>')

    def leader(self, x1, y1, x2, y2):
        self.path(f"M{x1:.1f} {y1:.1f}L{x2:.1f} {y2:.1f}", stroke=hexed(TEXT), width=1)
        self.parts.append(f'<circle cx="{x2:.1f}" cy="{y2:.1f}" r="2" fill="{hexed(TEXT)}"/>')

    def line_of(self, drop):
        return "".join(f"L{self.x(s):.1f} {self.y(h - drop):.1f}" for s, h in enumerate(self.ground))

    def draw_ground(self):
        bottom = self.height
        for drop, colour in ((0, GRASS), (1, EARTH), (SOIL, self.rock)):
            self.path(
                f"M{self.x(0):.1f} {bottom:.1f}{self.line_of(drop)}L{self.x(self.length):.1f} {bottom:.1f}z",
                hexed(colour),
            )

    def draw_body(self, colour):
        d = []
        for s, ys in self.seam.items():
            for y in ys:
                d.append(f"M{self.x(s):.2f} {self.y(y + 1):.2f}h{self.scale + 0.15:.2f}v{self.scale + 0.15:.2f}"
                         f"h{-self.scale - 0.15:.2f}z")
        self.path("".join(d), hexed(colour))

    def person(self, s):
        foot, head = self.y(self.ground[s]), self.y(self.ground[s] + PERSON)
        x = self.x(s)
        self.path(f"M{x:.1f} {foot:.1f}V{head + 1.5:.1f}", stroke=hexed(TEXT), width=2.4)
        self.parts.append(f'<circle cx="{x:.1f}" cy="{head:.1f}" r="2.2" fill="{hexed(TEXT)}"/>')
        return x, head

    def scale_bar(self, blocks):
        x, y = MARGIN + 6, self.height - 10
        self.path(f"M{x:.1f} {y - 5:.1f}v5h{blocks * self.scale:.1f}v-5", stroke=hexed(TEXT), width=1.4)
        self.text(x + blocks * self.scale + 7, y + 1, f"{blocks} blocks")

    def write(self, out):
        shown = round(SVG_SHOWN * self.height / SVG_WIDTH)
        out.write_text(
            f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {SVG_WIDTH} {self.height:.0f}" width="{SVG_SHOWN}" '
            f'height="{shown}" font-family="\'IBM Plex Sans\', \'Segoe UI\', Helvetica, Arial, sans-serif" font-size="15">\n'
            f'<rect width="{SVG_WIDTH}" height="{self.height:.0f}" fill="{hexed(SKY)}"/>\n' + "\n".join(self.parts) + "\n</svg>\n"
        )


def section(probe, out, x, z, length):
    points = probe.body(x, z)
    cut = Section(probe, points, length, 24, SHALE)
    deepest = min(min(min(ys) for ys in cut.seam.values()), min(cut.ground) - PICK_REACH)
    cut.frame_heights(20, deepest - 9)
    cut.draw_ground()
    cut.draw_body(IRONSTONE)

    sea = cut.y(SEA)
    wet = [s for s, h in enumerate(cut.ground) if h < SEA]
    for s in wet:
        cut.path(f"M{cut.x(s):.1f} {sea:.1f}h{cut.scale + 0.1:.2f}V{cut.y(cut.ground[s]):.1f}h{-cut.scale - 0.1:.2f}z",
                 hexed(WATER))
    cut.path(f"M{MARGIN} {sea:.1f}H{SVG_WIDTH - MARGIN}", stroke=hexed(SEA_LINE), width=1.2, extra='stroke-dasharray="2 4"')
    reach = cut.line_of(PICK_REACH)
    cut.path("M" + reach[1:], stroke=hexed(REACH), width=1.4, extra='stroke-dasharray="7 5"')

    for s in sorted(cut.stones):
        cut.path(f"M{cut.x(s):.1f} {cut.y(cut.ground[s]):.1f}v-3.6h{cut.scale * 1.2:.1f}v3.6z", hexed(STONE_ON_SKY))
    first, last = min(cut.stones), max(cut.stones) + 1
    top = cut.y(max(cut.ground[first:last])) - 10
    cut.path(f"M{cut.x(first):.1f} {top + 6:.1f}v-6H{cut.x(last):.1f}v6", stroke=hexed(TEXT), width=1.4)
    cut.text((cut.x(first) + cut.x(last)) / 2, top - 8, "Loose ironstone", "middle")

    man = min(length - 6, last + 18)
    px, head = cut.person(man)
    cut.text(px, head - 12, "A person", "middle")
    cut.text(MARGIN + 6, sea + 30, "Sea level", "start", SEA_LINE)

    mid = sorted(cut.seam)[int(len(cut.seam) * 0.55)]
    spot = cut.x(mid), cut.y(cut.seam[mid][len(cut.seam[mid]) // 2] + 0.5)
    cut.leader(spot[0] - 36, spot[1] + 42, spot[0], spot[1])
    cut.text(spot[0] - 36, spot[1] + 58, "Ironstone seam", "middle")

    at = length - 8
    edge = cut.y(cut.ground[at] - PICK_REACH)
    cut.path(f"M{cut.x(at):.1f} {cut.y(cut.ground[at]) + 3:.1f}V{edge - 2:.1f}", stroke=hexed(REACH), width=1.4)
    middle = cut.y(cut.ground[at] - PICK_REACH * 0.7)
    for n, words in enumerate(("A density reading", "looks at the top", f"{PICK_REACH} blocks")):
        cut.text(cut.x(at) - 7, middle + 18 * n, words, "end", TEXT)
    cut.scale_bar(20)
    cut.write(out)
    report(out, cut, points)


def lens(probe, out, x, z, length):
    points = probe.body(x, z, "massivehematite")
    frame = Frame(points)
    us = [frame.local(p[0] + 0.5, p[2] + 0.5)[0] for p in points]
    across = max(us) - min(us)
    cut = Section(probe, points, length, round((length - across) / 2), LIMESTONE)
    low = min(min(ys) for ys in cut.seam.values())
    cut.frame_heights(14, low - 12)
    cut.draw_ground()
    cut.draw_body(HEMATITE)
    s = sorted(cut.seam)[len(cut.seam) // 2]
    top, ground = cut.seam[s][-1] + 1, cut.ground[s]
    cut.path(f"M{cut.x(s):.1f} {cut.y(ground):.1f}V{cut.y(top):.1f}", stroke=hexed(TEXT), width=1.4,
             extra='stroke-dasharray="4 3"')
    cut.text(cut.x(s) + 7, cut.y((ground + top) / 2) + 5, f"{ground - top:.0f} blocks down")
    cut.text(cut.x(s), cut.y(low) + 19, "Massive hematite", "middle")
    cut.text(MARGIN + 6, cut.y(min(cut.ground) - SOIL) + 18, "Limestone")
    px, head = cut.person(8)
    cut.text(px - 8, head - 6, "A person")
    cut.scale_bar(10)
    cut.write(out)
    report(out, cut, points)


def report(out, cut, points):
    b = statistics.fmean(p[0] for p in points), statistics.fmean(p[2] for p in points)
    covers = [cut.ground[s] - ys[-1] - 1 for s, ys in cut.seam.items()]
    print(
        f"{out}: {SVG_WIDTH}x{cut.height:.0f}, body {len(points)} blocks at {b[0]:.0f} {b[1]:.0f}, "
        f"{cut.length} blocks long, cover {min(covers):.0f} to {max(covers):.0f}, {len(cut.stones)} stone places"
    )


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("figure", choices=["cutaway", "section", "lens"])
    ap.add_argument("probe", type=Path)
    ap.add_argument("out", type=Path)
    ap.add_argument("--body", nargs=2, type=float, required=True, metavar=("X", "Z"))
    ap.add_argument("--at", nargs=2, type=float, metavar=("U", "V"))
    ap.add_argument("--length", type=int)
    args = ap.parse_args()
    probe = Probe(args.probe)
    if args.figure == "cutaway":
        cutaway(probe, args.out, *args.body, args.at)
    elif args.figure == "section":
        section(probe, args.out, *args.body, args.length or 120)
    else:
        lens(probe, args.out, *args.body, args.length or 90)


if __name__ == "__main__":
    main()
