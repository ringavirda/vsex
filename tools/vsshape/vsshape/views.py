"""Pictures for judging a shape by eye: a flat-shaded view from a player's eye, and a sheet of renders.

`vsshape eyeview SHAPE OUT.png --eye X,Y,Z --target X,Y,Z` stands a camera at EYE (voxels, the shape's own frame)
looking at TARGET with a vertical field of view of --fov degrees (default 75). Each face is filled with the mean
colour of its texture, resolved against the --texroot DOMAIN=DIR folders (a code without a domain reads "game";
a key with no file draws mid grey), and shaded by its angle to the light; element edges are drawn over. Prints,
per top group, the share of the image and the pixels it covers, and whether it lies wholly outside the view.

`vsshape sheet OUT.png VIEWS DIR...` lays each DIR's renders side by side, three DIRs to a row, labelled: VIEWS
is a comma list of view names and each DIR a render output named PREFIX-LABEL holding
PREFIX-LABEL-VIEW[-fFRAME].png per view.
"""
from __future__ import annotations

import argparse
import glob
import os

import numpy as np

from . import anim, geom
from .shape import Shape

LIGHT = np.array([0.35, 0.8, -0.5]) / np.linalg.norm([0.35, 0.8, -0.5])


def colour(code: str, roots: dict, cache: dict) -> np.ndarray:
    """Mean RGB of the opaque pixels of texture `code`, mid grey when its file is not found."""
    if code in cache:
        return cache[code]
    from PIL import Image
    dom, _, rest = code.partition(":") if ":" in code else ("game", "", code)
    root = roots.get(dom, roots.get("game"))
    c = np.array([128, 128, 128], float)
    f = os.path.join(root, rest + ".png") if root else None
    if f and os.path.exists(f):
        im = np.asarray(Image.open(f).convert("RGBA"), float)
        a = im[..., 3] > 0
        if a.any():
            c = im[..., :3][a].mean(axis=0)
    cache[code] = c
    return c


def look(eye, target):
    f = target - eye
    f /= np.linalg.norm(f)
    r = np.cross(f, [0.0, 1.0, 0.0])
    r /= np.linalg.norm(r)
    return r, np.cross(r, f), f


NEAR = 0.5


def clip_near(pts, eye, f, near):
    """The polygon `pts` cut to the half-space at least `near` ahead of `eye` along the view direction `f`."""
    out = []
    n = len(pts)
    for i in range(n):
        a, b = pts[i], pts[(i + 1) % n]
        da, db = (a - eye) @ f - near, (b - eye) @ f - near
        if da >= 0:
            out.append(a)
        if (da >= 0) != (db >= 0):
            out.append(a + (b - a) * (da / (da - db)))
    return out


def eyeview(sh: Shape, eye, target, size=(960, 640), fov: float = 75.0, poses=None, hide=(), roots=None):
    """(PIL image, [(top group, covered pixels)]) of the shape seen from `eye`."""
    from PIL import Image, ImageDraw
    W, H = size
    tex = sh.textures
    wm = geom.world_matrices(sh, poses)
    r, u, f = look(eye, target)
    fpx = (H / 2) / np.tan(np.radians(fov) / 2)
    cache: dict = {}

    def project(p):
        d = p - eye
        z = d @ f
        return np.c_[W / 2 + fpx * (d @ r) / z, H / 2 - fpx * (d @ u) / z], z

    zbuf = np.full((H, W), np.inf)
    img = np.full((H, W, 3), 215.0)
    owner = np.full((H, W), -1, int)
    groups, edges = [], []
    ys, xs = np.mgrid[0:H, 0:W]
    for e in sh.walk():
        if not np.all(e.size > 0) or e.path.split("/")[0] in hide:
            continue
        g = e.path.split("/")[0]
        if g not in groups:
            groups.append(g)
        gi = groups.index(g)
        for q in geom.face_quads(e, wm[e.path]):
            if q.normal @ (eye - q.pts.mean(axis=0)) <= 0:
                continue
            poly = clip_near(list(q.pts), eye, f, NEAR)
            if len(poly) < 3:
                continue
            s, z = project(np.array(poly))
            shade = 0.45 + 0.55 * max(0.0, float(q.normal @ LIGHT))
            col = np.minimum(255.0, 40.0 + colour(tex.get(q.texture, ""), roots or {}, cache) * shade * 1.2)
            edges.append((s, z))
            for k in range(1, len(poly) - 1):
                tri = (0, k, k + 1)
                p, zz = s[list(tri)], z[list(tri)]
                x0, x1 = int(max(0, np.floor(p[:, 0].min()))), int(min(W - 1, np.ceil(p[:, 0].max())))
                y0, y1 = int(max(0, np.floor(p[:, 1].min()))), int(min(H - 1, np.ceil(p[:, 1].max())))
                if x0 > x1 or y0 > y1:
                    continue
                px, py = xs[y0:y1 + 1, x0:x1 + 1] + 0.5, ys[y0:y1 + 1, x0:x1 + 1] + 0.5
                (ax, ay), (bx, by), (cx, cy) = p
                den = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy)
                if abs(den) < 1e-9:
                    continue
                w0 = ((by - cy) * (px - cx) + (cx - bx) * (py - cy)) / den
                w1 = ((cy - ay) * (px - cx) + (ax - cx) * (py - cy)) / den
                w2 = 1 - w0 - w1
                inside = (w0 >= -1e-6) & (w1 >= -1e-6) & (w2 >= -1e-6)
                inv = w0 / zz[0] + w1 / zz[1] + w2 / zz[2]
                depth = 1 / np.where(inv > 0, inv, 1e-9)
                sub = zbuf[y0:y1 + 1, x0:x1 + 1]
                win = inside & (depth < sub)
                sub[win] = depth[win]
                img[y0:y1 + 1, x0:x1 + 1][win] = col
                owner[y0:y1 + 1, x0:x1 + 1][win] = gi
    out = Image.fromarray(img.clip(0, 255).astype(np.uint8))
    dr = ImageDraw.Draw(out)
    for s, z in edges:
        n_pts = len(s)
        for i in range(n_pts):
            p0, p1 = s[i], s[(i + 1) % n_pts]
            n = int(max(2, np.hypot(*(p1 - p0))))
            t = np.linspace(0, 1, n)
            pts = p0 + (p1 - p0) * t[:, None]
            zz = 1 / ((1 - t) / z[i] + t / z[(i + 1) % n_pts])
            for (x, y), d in zip(pts, zz):
                xi, yi = int(x), int(y)
                if 0 <= xi < W and 0 <= yi < H and d <= zbuf[yi, xi] * 1.01 + 0.05:
                    dr.point((xi, yi), fill=(40, 40, 40))
    return out, [(g, int((owner == gi).sum())) for gi, g in enumerate(groups)]


def eyeview_cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape eyeview", description="A perspective view from a player's eye.")
    ap.add_argument("shape")
    ap.add_argument("out")
    ap.add_argument("--eye", required=True)
    ap.add_argument("--target", required=True)
    ap.add_argument("--fov", type=float, default=75.0)
    ap.add_argument("--size", default="960,640")
    ap.add_argument("--clip")
    ap.add_argument("--frame", type=float, default=0.0)
    ap.add_argument("--hide", nargs="*", default=[], help="top groups left out")
    ap.add_argument("--texroot", action="append", default=[], help="DOMAIN=DIR where that domain's textures lie")
    a = ap.parse_args(argv)
    sh = Shape.load(a.shape)
    W, H = (int(v) for v in a.size.split(","))
    img, cover = eyeview(sh, np.array([float(v) for v in a.eye.split(",")]),
                         np.array([float(v) for v in a.target.split(",")]), (W, H), a.fov,
                         anim.pose_at(sh, a.clip, a.frame) if a.clip else None, a.hide,
                         dict(t.split("=", 1) for t in a.texroot))
    img.save(a.out)
    for g, px in cover:
        print(f"{g:14s} {100 * px / (W * H):5.1f}% of the view, {px} px{'  (not in view)' if px == 0 else ''}")
    return 0


def sheet_cli(argv: list[str]) -> int:
    from PIL import Image, ImageDraw
    ap = argparse.ArgumentParser(prog="vsshape sheet", description="Renders side by side, three to a row.")
    ap.add_argument("out")
    ap.add_argument("views")
    ap.add_argument("dirs", nargs="+")
    ap.add_argument("--cols", type=int, default=3)
    a = ap.parse_args(argv)
    views = a.views.split(",")
    rows = []
    for d in a.dirs:
        name = os.path.basename(d.rstrip("/"))
        ims = []
        for v in views:
            found = sorted(glob.glob(os.path.join(d, f"*-{v}.png")) + glob.glob(os.path.join(d, f"*-{v}-f*.png")))
            if not found:
                print(f"no {v} render in {d}")
                return 1
            ims.append(Image.open(found[0]).convert("RGB"))
        rows.append((name.split("-", 1)[-1], ims))
    cellw = max(sum(i.width for i in ims) for _, ims in rows) + 10
    cellh = max(max(i.height for i in ims) for _, ims in rows) + 24
    nrow = (len(rows) + a.cols - 1) // a.cols
    sheet = Image.new("RGB", (cellw * a.cols, cellh * nrow), (240, 240, 236))
    dr = ImageDraw.Draw(sheet)
    for n, (name, ims) in enumerate(rows):
        x, y = (n % a.cols) * cellw, (n // a.cols) * cellh
        dr.text((x + 6, y + 4), f"{name}: {' | '.join(views)}", fill=(0, 0, 0))
        for im in ims:
            sheet.paste(im, (x, y + 22))
            x += im.width
    sheet.save(a.out)
    return 0
