#!/usr/bin/env python3
"""Draws the ore seams page's pictures of the two ores in their rock, from the textures themselves.

    ore_look.py ASSETS OUTDIR

ASSETS is the assets folder of a game install. The blocks of each picture are listed in ore_look.json beside
this script. Run with a Python that has PIL.

Faces are lit as exlib-shapes lights them. Each block takes one of its texture variants at random, from a fixed
seed. Grass is tinted with one point of the game's plant colour map.
"""

import json
import math
import random
import sys
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[3]
SEAM = ROOT / "mods/iiex/assets/iiex/textures/block/stone/seam"
SKY = (28, 32, 36, 255)
TEXT = (235, 230, 220)
FONTS = ("/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf", "DejaVuSans.ttf")
TOP, FRONT, SIDE = 1.0, 0.75, 0.6
WIDTH = 780
SCALE = 2


class Textures:
    def __init__(self, assets):
        self.blocks = assets / "survival/textures/block"
        tint = Image.open(assets / "game/textures/environment/planttint.png").convert("RGB")
        self.tint = tint.getpixel((tint.width * 9 // 16, tint.height * 7 // 16))

    def open(self, path):
        return Image.open(path).convert("RGBA")

    def grass(self, name):
        layer = self.open(self.blocks / f"plant/grasscoverage/{name}.png")
        tinted = ImageChops.multiply(layer, Image.new("RGBA", layer.size, (*self.tint, 255)))
        tinted.putalpha(layer.getchannel("A"))
        return tinted

    def face(self, block, rock, top, rng):
        if block == "rock":
            return self.open(self.blocks / f"stone/rock/{rock}{rng.randint(1, 4)}.png")
        if block in ("ironstone", "massivehematite"):
            return self.open(SEAM / f"{block}{rng.randint(1, 4)}.png")
        if block == "hematite":
            face = self.open(self.blocks / f"stone/rock/{rock}1.png")
            face.alpha_composite(self.open(self.blocks / f"stone/ore/hematite{rng.randint(1, 3)}.png"))
            return face
        face = self.open(self.blocks / "soil/fertmedium.png")
        if block == "grass":
            face.alpha_composite(self.grass("normal-top" if top else "normal"))
        return face


def lit(image, shade):
    r, g, b, a = image.split()
    return Image.merge("RGBA", [c.point(lambda v: round(v * shade)) for c in (r, g, b)] + [a])


def quad(canvas, texture, origin, across, down, shade):
    """Lays the texture on the parallelogram at origin whose top edge is across and left edge is down."""
    (ox, oy), (ax, ay), (dx, dy) = origin, across, down
    big = lit(texture, shade).resize((256, 256), Image.NEAREST)
    det = ax * dy - dx * ay
    k = 256 / det
    matrix = (dy * k, -dx * k, (dx * oy - dy * ox) * k, -ay * k, ax * k, (ay * ox - ax * oy) * k)
    layer = big.transform(canvas.size, Image.AFFINE, matrix, Image.NEAREST)
    canvas.alpha_composite(layer)


def ground(textures, panel, width, seed):
    """One block of ground in iso. panel["columns"] lists each column's blocks from the top down."""
    rng = random.Random(seed)
    columns, depth = panel["columns"], panel["depth"]
    wide, high = len(columns), len(columns[0])
    w = width * SCALE
    edge = w * 0.94 / ((wide + depth) * math.cos(math.radians(30)))
    cx, cy = edge * math.cos(math.radians(30)), edge / 2
    canvas = Image.new("RGBA", (w, math.ceil((wide + depth) * cy + high * edge + 8 * SCALE)), SKY)

    def at(x, y, z):
        return (w * 0.03 + (x + z) * cx, 4 * SCALE + (depth - z + x) * cy + y * edge)

    for x, column in enumerate(columns):
        for y in reversed(range(high)):
            for z in reversed(range(depth)):
                block, rock = column[y], panel["rock"]
                if y == 0:
                    quad(canvas, textures.face(block, rock, True, rng), at(x, y, z + 1), (cx, cy), (-cx, cy), TOP)
                if z == 0:
                    quad(canvas, textures.face(block, rock, False, rng), at(x, y, 0), (cx, cy), (0, edge), FRONT)
                if x == wide - 1:
                    quad(canvas, textures.face(block, rock, False, rng), at(wide, y, z), (cx, -cy), (0, edge), SIDE)
    return canvas.resize((width, canvas.height // SCALE), Image.LANCZOS)


def cubes(textures, blocks, edge=150):
    """The named ore blocks standing side by side in iso, on a clear ground."""
    cx, cy, pad = edge * SCALE * math.cos(math.radians(30)), edge * SCALE / 2, 10 * SCALE
    high = edge * SCALE
    canvas = Image.new("RGBA", (round((2 * cx + 2 * pad) * len(blocks)), round(2 * cy + high + 2 * pad)))
    for i, block in enumerate(blocks):
        rng = random.Random(i + 1)
        left = pad + i * 2 * (cx + pad)
        top, front, side = (textures.face(block, None, up, rng) for up in (True, False, False))
        quad(canvas, top, (left + cx, pad), (cx, cy), (-cx, cy), TOP)
        quad(canvas, front, (left, pad + cy), (cx, cy), (0, high), FRONT)
        quad(canvas, side, (left + cx, pad + 2 * cy), (cx, -cy), (0, high), SIDE)
    return canvas.resize((canvas.width // SCALE, canvas.height // SCALE), Image.LANCZOS)


def font(size):
    for name in FONTS:
        try:
            return ImageFont.truetype(name, size)
        except OSError:
            pass
    return ImageFont.load_default(size)


def labelled(image, name, size=30):
    out = Image.new("RGBA", (image.width, image.height + size * 2), SKY)
    out.paste(image, (0, 0))
    ImageDraw.Draw(out).text(
        (image.width / 2, image.height + size * 0.7), name, TEXT, font(size), "mm"
    )
    return out


def grid(cells, across=2):
    w, h = cells[0].size
    out = Image.new("RGBA", (w * across, h * math.ceil(len(cells) / across)), SKY)
    for i, cell in enumerate(cells):
        out.paste(cell, (i % across * w, i // across * h))
    return out


def main():
    textures, outdir = Textures(Path(sys.argv[1])), Path(sys.argv[2])
    scenes = json.loads(Path(__file__).with_suffix(".json").read_text())
    for name, panels in scenes["ground"].items():
        cells = [
            labelled(ground(textures, p, WIDTH // 2, i + 1), p["name"]) for i, p in enumerate(panels)
        ]
        grid(cells).convert("RGB").save(outdir / f"{name}.webp", quality=88, method=6)
    for name, blocks in scenes["blocks"].items():
        cubes(textures, blocks).save(outdir / f"{name}.webp", quality=90, method=6)
    faces = [
        labelled(textures.face(block, rock, False, random.Random(1)).resize((384, 384), Image.NEAREST), label)
        for label, block, rock in scenes["faces"]
    ]
    spaced = [Image.new("RGBA", (WIDTH // 2, f.height), SKY) for f in faces]
    for cell, face in zip(spaced, faces):
        cell.paste(face, (3, 0))
    grid(spaced).convert("RGB").save(outdir / "ore-faces.webp", quality=90, method=6)


if __name__ == "__main__":
    main()
