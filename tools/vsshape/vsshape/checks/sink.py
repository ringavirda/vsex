"""Whether a cast small branch runs its depth into its body's wall, the wall covering its outer wall all round, at
rest.

The branch is a barrel group (--barrel, slash-separated element names as vsshape prints them) whose leaves are the
barrel's plates. --port gives the branch's port as `lint --ports` takes it: X,Y,Z the face centre and DX,DY,DZ the
world axis into the body. The barrel's inward end is the deepest corner of its leaves along that axis. On fallen's
octagon 0.01 outside the barrel's flats (2 across, so 1.01 out on the flats and 1.515 on |a| + |b|), 64 bearings
round the axis are sampled at 0.02 steps from 0.02 to DEPTH less 0.02 short of that end (--depth, default 0.5, the
rules' branch into its wall); each sample must lie inside a leaf outside the barrel group.

A branch that ends short of its wall, or whose end stands on another leaf's end face with the barrel open beyond it,
leaves samples uncovered where the bore line and the pipes lint read it as closed.

Prints the end's depth from the face, the samples covered and the shallowest uncovered one. Exits 1 when a sample is
uncovered, 2 when no leaf stands under --barrel, the shape cannot be read or --port is malformed.
"""
from __future__ import annotations

import argparse

import numpy as np

from .. import geom
from ..shape import Shape

OUT = 1.01
STEP = 0.02
BEARINGS = 64


def parse_port(text: str) -> tuple[np.ndarray, np.ndarray]:
    """(face centre, unit axis into the body) of an `X,Y,Z:DX,DY,DZ` port. Raises ValueError when malformed."""
    at, _, inward = text.partition(":")
    c = np.array([float(v) for v in at.split(",")])
    d = np.array([float(v) for v in inward.split(",")])
    if c.shape != (3,) or d.shape != (3,) or np.linalg.norm(d) < 1e-9:
        raise ValueError(f"--port {text}: expected X,Y,Z:DX,DY,DZ")
    return c, d / np.linalg.norm(d)


def sink(sh: Shape, c: np.ndarray, d: np.ndarray, barrel: str, depth: float):
    """(end, samples, uncovered) of the barrel at path `barrel`: its inward end's depth from the face centre `c` along
    unit `d`, the sample points and those no leaf outside the barrel covers; None when no leaf stands under it."""
    wm = geom.world_matrices(sh)
    mine = [e for e in sh.leaves() if str(e.path).startswith(barrel + "/")]
    if not mine:
        return None
    others = [e for e in sh.leaves() if not str(e.path).startswith(barrel + "/")]
    end = max(float(np.max((geom.corners(wm[e.path], e.size) - c) @ d)) for e in mine)
    e1 = np.array([1.0, 0.0, 0.0]) if abs(d[0]) < 0.5 else np.array([0.0, 1.0, 0.0])
    e2 = np.cross(d, e1)
    th = np.radians(np.arange(BEARINGS) * 360.0 / BEARINGS)
    co, si = np.abs(np.cos(th)), np.abs(np.sin(th))
    r = np.minimum(np.minimum(OUT / np.maximum(co, 1e-9), OUT / np.maximum(si, 1e-9)), 1.5 * OUT / (co + si))
    ring = np.outer(r * np.cos(th), e1) + np.outer(r * np.sin(th), e2)
    ts = np.arange(end - depth + STEP, end - STEP + 1e-9, STEP)
    pts = np.concatenate([c + t * d + ring for t in ts])
    hit = np.zeros(len(pts), bool)
    h = np.c_[pts, np.ones(len(pts))]
    for o in others:
        loc = (h @ np.linalg.inv(wm[o.path]).T)[:, :3]
        hit |= np.all((loc >= -1e-6) & (loc <= o.size + 1e-6), axis=1)
    return end, pts, hit


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape check sink", description=__doc__.split("\n")[0])
    ap.add_argument("shape")
    ap.add_argument("--port", required=True, metavar="X,Y,Z:DX,DY,DZ",
                    help="the branch's port: the face centre and the world axis into the body")
    ap.add_argument("--barrel", required=True, metavar="PATH", help="the branch's barrel group, slash-separated")
    ap.add_argument("--depth", type=float, default=0.5, help="voxels from the barrel's end held inside the wall")
    a = ap.parse_args(argv)
    try:
        c, d = parse_port(a.port)
        sh = Shape.load(a.shape)
    except (OSError, ValueError) as e:
        print(e)
        return 2
    res = sink(sh, c, d, a.barrel, a.depth)
    if res is None:
        print("no leaves under", a.barrel)
        return 2
    end, pts, hit = res
    print(f"port {a.port}: {a.barrel} ends {end:.3f} in from the face; {hit.sum()} of {len(pts)} samples on its "
          f"outer wall over the last {a.depth:.2f} covered")
    if hit.all():
        return 0
    miss = np.flatnonzero(~hit)
    t = float(min((pts[i] - c) @ d for i in miss))
    print(f"uncovered: {len(miss)} samples, the shallowest {t:.3f} in")
    return 1
