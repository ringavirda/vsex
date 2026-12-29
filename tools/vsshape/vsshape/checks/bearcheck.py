"""Whether a support bears on the cell face it answers to and holds what it carries, at rest.

A support shape (a hanger, a chair, a wall bracket, a shaft pedestal) is drawn apart from the body it carries and
is read against that body in the same cell frame. Three things are held:

- It bears: the face square of the cell (0..16 on the face's two axes), sampled on a GRID grid FACE_IN inside the
  face, is covered by the support's leaves over at least --min square voxels. A support drawn only past the face,
  in the neighbour's block, does not bear.
- With --flat it bears only through leaves lying flat on the face: one face of the leaf has its outward normal within
  FLAT_DEG of the cell face's outward normal and its plane within REACH of the cell face plane. A plate crossing
  the face plane at a slant, or standing through it, covers the sampled grid without lying on it; --flat counts
  none of that area. A turn about the face normal keeps a plate flat. Under --flat a support under --min names the
  leaves that cross the face without lying flat, each with its angle off the face normal (the least over its six
  faces). Without --flat the output is unchanged.
- It holds: points on the support's leaf faces, REACH out along each face's normal, lie inside the body's leaves
  over at least --min square voxels (a ring or a roller standing on the barrel, not near it).
- It is one piece: leaves link where a face of one, REACH out, lies inside another; some leaf that bears is linked
  through leaves of the support to some leaf that holds.

Prints the bearing area and the leaves that bear, the holding area and the leaves that hold, and the load path
from face to body (or where it breaks). Exits 1 on a support that does not bear, hold or link; 2 on a shape that
cannot be read or an unknown face.
"""
from __future__ import annotations

import argparse
import math
from collections import deque

import numpy as np

from .. import geom
from ..shape import Shape

GRID = 0.05
STEP = 0.1
FACE_IN = 0.02
REACH = 0.05
FLAT_DEG = 1.0
CELL = 16.0
FACES = {"up": (1, 1), "down": (1, 0), "south": (2, 1), "north": (2, 0), "east": (0, 1), "west": (0, 0)}


class Leaves:
    """Inverse world matrices and sizes of a shape's leaves at rest, for point-in-leaf tests."""

    def __init__(self, sh: Shape):
        wm = geom.world_matrices(sh)
        self.els = sh.leaves()
        self.ms = np.array([wm[e.path] for e in self.els]).reshape(-1, 4, 4)
        self.sizes = np.array([e.size for e in self.els], float).reshape(-1, 3)
        self.inv = np.linalg.inv(self.ms) if len(self.els) else self.ms
        cw = np.array([geom.corners(m, s) for m, s in zip(self.ms, self.sizes)]).reshape(-1, 8, 3)
        self.lo, self.hi = cw.min(axis=1), cw.max(axis=1)

    def inside(self, pts: np.ndarray) -> np.ndarray:
        """(leaves x points) whether each point lies inside each leaf, boundary included within 1e-6."""
        out = np.zeros((len(self.els), len(pts)), bool)
        if not len(pts):
            return out
        near = np.flatnonzero(np.all((self.lo < pts.max(0) + 1e-4) & (self.hi > pts.min(0) - 1e-4), axis=1))
        h = np.c_[pts, np.ones(len(pts))].T
        for i in near:
            loc = (self.inv[i] @ h)[:3].T
            out[i] = np.all((loc > -1e-6) & (loc < self.sizes[i] + 1e-6), axis=1)
        return out


def face_samples(m: np.ndarray, size: np.ndarray):
    """(points, outward normals, area each) on a leaf's six faces, about STEP apart; faces of no area are left
    out."""
    pts, nrm, area = [], [], []
    for a in range(3):
        u, v = [i for i in range(3) if i != a]
        if size[u] < 1e-6 or size[v] < 1e-6:
            continue
        nu, nv = max(1, math.ceil(size[u] / STEP)), max(1, math.ceil(size[v] / STEP))
        gu = (np.arange(nu) + 0.5) * size[u] / nu
        gv = (np.arange(nv) + 0.5) * size[v] / nv
        U, V = np.meshgrid(gu, gv)
        for side in (0, 1):
            loc = np.zeros((U.size, 3))
            loc[:, u], loc[:, v], loc[:, a] = U.ravel(), V.ravel(), side * size[a]
            n = np.zeros(3)
            n[a] = 1.0 if side else -1.0
            w = (m @ np.c_[loc, np.ones(len(loc))].T)[:3].T
            wn = m[:3, :3] @ n
            wn /= np.linalg.norm(wn)
            pts.append(w)
            nrm.append(np.tile(wn, (len(w), 1)))
            area += [size[u] * size[v] / (nu * nv)] * len(w)
    if not pts:
        return np.zeros((0, 3)), np.zeros((0, 3)), np.zeros(0)
    return np.vstack(pts), np.vstack(nrm), np.array(area)


def face_grid(face: str, cell) -> tuple[np.ndarray, float]:
    """Points of the cell's face square FACE_IN inside the cell, and the area each stands for."""
    a, side = FACES[face]
    u, v = [i for i in range(3) if i != a]
    g = (np.arange(int(CELL / GRID)) + 0.5) * GRID
    U, V = np.meshgrid(g, g)
    pts = np.zeros((U.size, 3))
    pts[:, u], pts[:, v] = U.ravel(), V.ravel()
    pts[:, a] = CELL - FACE_IN if side else FACE_IN
    return pts + np.asarray(cell, float) * CELL, GRID * GRID


def flatness(sup: Shape, face: str, cell=(0, 0, 0)):
    """(lies flat per support leaf, least angle in degrees between any of the leaf's face normals and the cell
    face's outward normal, per leaf). A leaf lies flat when a face within FLAT_DEG of that normal has its plane
    within REACH of the cell face plane."""
    a, side = FACES[face]
    want = np.zeros(3)
    want[a] = 1.0 if side else -1.0
    plane = (cell[a] + side) * CELL
    L = Leaves(sup)
    flat = np.zeros(len(L.els), bool)
    ang = np.full(len(L.els), 180.0)
    for i, (m, size) in enumerate(zip(L.ms, L.sizes)):
        for k in range(3):
            for s in (0, 1):
                n = m[:3, k] / np.linalg.norm(m[:3, k]) * (1.0 if s else -1.0)
                deg = math.degrees(math.acos(max(-1.0, min(1.0, float(n @ want)))))
                ang[i] = min(ang[i], deg)
                loc = size / 2
                loc[k] = s * size[k]
                off = abs((m @ np.append(loc, 1.0))[a] - plane)
                if deg <= FLAT_DEG and off <= REACH:
                    flat[i] = True
    return flat, ang


def judge(sup: Shape, body: Shape, face: str, cell=(0, 0, 0)):
    """(bearing area per support leaf, holding area per leaf, links as a leaf-index adjacency list)."""
    s, b = Leaves(sup), Leaves(body)
    grid, cell_area = face_grid(face, cell)
    bear = s.inside(grid).sum(axis=1) * cell_area
    hold = np.zeros(len(s.els))
    links = [set() for _ in s.els]
    for i, (m, size) in enumerate(zip(s.ms, s.sizes)):
        p, n, ar = face_samples(m, size)
        out = p + REACH * n
        hold[i] = float(ar[b.inside(out).any(axis=0)].sum()) if len(b.els) else 0.0
        hit = s.inside(out)
        for j in np.flatnonzero(hit.any(axis=1)):
            if j != i:
                links[i].add(int(j))
                links[int(j)].add(i)
    return bear, hold, links


def path(links, starts, goals):
    """The shortest chain of leaf indices from any start to any goal, or None."""
    prev = {i: None for i in starts}
    q = deque(starts)
    while q:
        i = q.popleft()
        if i in goals:
            out = [i]
            while prev[out[-1]] is not None:
                out.append(prev[out[-1]])
            return out[::-1]
        for j in sorted(links[i]):
            if j not in prev:
                prev[j] = i
                q.append(j)
    return None


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape check bearcheck", description=__doc__.split("\n")[0])
    ap.add_argument("support")
    ap.add_argument("--on", required=True, help="the shape the support carries, in the same cell frame")
    ap.add_argument("--face", required=True, help="the cell face it bears on: " + " ".join(FACES))
    ap.add_argument("--cell", default="0,0,0", help="the cell whose face it is, x,y,z (default 0,0,0)")
    ap.add_argument("--flat", action="store_true", help="count only leaves lying flat on the face")
    ap.add_argument("--min", type=float, default=0.1, help="least bearing and holding area, square voxels")
    a = ap.parse_args(argv)
    if a.face not in FACES:
        print(f"unknown face {a.face!r}: one of {' '.join(FACES)}")
        return 2
    try:
        sup, body = Shape.load(a.support), Shape.load(a.on)
        cell = [int(x) for x in a.cell.split(",")]
    except (OSError, ValueError) as e:
        print(e)
        return 2
    bear, hold, links = judge(sup, body, a.face, cell)
    names = [e.path for e in Leaves(sup).els]
    crossing = []
    if a.flat:
        flat, ang = flatness(sup, a.face, cell)
        crossing = [i for i in np.flatnonzero((bear > 0) & ~flat)]
        bear = np.where(flat, bear, 0.0)
    starts = [i for i in np.flatnonzero(bear > 0)]
    goals = {int(i) for i in np.flatnonzero(hold > 0)}
    fault = 0
    print(f"bears on {a.face}: {bear.sum():.2f} sq vx on {len(starts)} leaves"
          + (f" ({', '.join(names[i] for i in starts[:4])})" if starts else ""))
    print(f"holds {a.on.rsplit('/', 1)[-1]}: {hold.sum():.2f} sq vx on {len(goals)} leaves"
          + (f" ({', '.join(names[i] for i in sorted(goals)[:4])})" if goals else ""))
    if bear.sum() < a.min:
        print(f"does not bear: {bear.sum():.2f} under {a.min}")
        for i in crossing:
            print(f"crosses {a.face} without lying flat: {names[i]} ({ang[i]:.1f} deg off the face normal)")
        fault = 1
    if hold.sum() < a.min:
        print(f"does not hold: {hold.sum():.2f} under {a.min}")
        fault = 1
    if not fault:
        p = path(links, [int(i) for i in starts], goals)
        if p is None:
            print("load path: broken, no chain of touching leaves from the face to the body")
            fault = 1
        else:
            print(f"load path: {' > '.join(names[i] for i in p)} ({len(p)} leaves)")
    return fault
