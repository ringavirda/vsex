"""Ring plates: a 45-degree plate must run tangent to its ring, and neighbours around the ring must meet.

A ring's square plates are the family members that another member matches in size; a one-of-a-kind part (a
leg, a brace, a hub) is not a plate and does not move the ring's centre. A ring whose square plates run radial (a
boss of sectors, spokes) takes radial 45-degree plates as its own and is not held to closure. A plate a mitre cuts
shorter than its neighbours (its length along the ring's axis differs, its section matches) takes part in the
closure only. Messages give the angle off radial: 0 is radial, 90 tangent.
"""
from __future__ import annotations

import math
import re
from collections import defaultdict

import numpy as np

from .. import geom
from ..shape import Shape
from . import Finding

GAP_TOL = 0.15
# in-plane longer side over shorter side below which a plate has no long axis to judge radial or skew by
MIN_ASPECT = 1.5
# voxels by which two plates' sorted sides may differ and still be the same plate of a ring (staggers are 0.01..0.03)
SAME_SIZE = 0.1

# recipe part suffixes: side letters (N S E W U D and their corner pairs), split pieces (s0) and indices
_SUFFIX = re.compile(r"(NE|NW|SE|SW|[NSEWUD]|s[0-9]+|[A-Z]?[0-9]+)$")
# the pieces a cut leaves: the plate's name with s1, s2 ... and x after each (shape-review carve)
_SPLIT = re.compile(r"(s[0-9]+x*)+$")


def _prefix(name: str) -> str:
    """A part's family: its name with side letters, split and index suffixes stripped (`TubAWD`, a strip
    of a holed west flat, and `TubANE`, a chord, both read `TubA`). Families that hold several rings
    (`BandA0` and `BandB0` both read `Band`) are split again by contact in `_components`."""
    p = _SPLIT.sub("", name) or name
    for _ in range(3):
        q = _SUFFIX.sub("", p)
        if not q or q == p:
            break
        p = q
    return p or name


def _components(members: list, mats: dict) -> list[list]:
    """Connected sets of touching parts: one ring's plates touch each other, two rings of the same family
    (bands at two stations, tubs side by side) do not."""
    boxes = [geom.aabb(geom.corners(mats[m.path], m.size)) for m in members]
    parent = list(range(len(members)))

    def find(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i

    for i in range(len(members)):
        for j in range(i + 1, len(members)):
            if geom.touching(boxes[i], boxes[j]):
                parent[find(i)] = find(j)
    out: dict[int, list] = defaultdict(list)
    for i, m in enumerate(members):
        out[find(i)].append(m)
    return list(out.values())


def _single_axis_45(el) -> int | None:
    """Axis index (0=x,1=y,2=z) if the element is rotated 45 degrees about exactly that axis, else None."""
    nonzero = [a for a in range(3) if abs(el.rot[a]) > 1e-6]
    if len(nonzero) != 1:
        return None
    axis = nonzero[0]
    if abs(abs(el.rot[axis]) % 90 - 45) < 1e-3:
        return axis
    return None


def _ring_basis(mat: np.ndarray, axis: int) -> np.ndarray:
    """Two orthonormal world directions (rows of a 2 x 3 array) spanning the plane square to the plate's own
    rotation axis `axis` carried into the world by `mat`, so a ring under a rotated parent is measured in its
    own plane."""
    d = mat[:3, :3] @ np.eye(3)[axis]
    d = d / np.linalg.norm(d)
    a = np.eye(3)[0] if abs(d[0]) < 0.9 else np.eye(3)[1]
    u = np.cross(d, a)
    u = u / np.linalg.norm(u)
    return np.stack([u, np.cross(d, u)])


def _in_plane_edges(corners: np.ndarray, basis: np.ndarray) -> list[np.ndarray]:
    """The plate's three local edges from its world corners, projected into `basis` coordinates, longest
    first; the edge along the ring's axis projects to near zero and comes last."""
    p = corners @ basis.T
    edges = [p[4] - p[0], p[2] - p[0], p[1] - p[0]]   # x, y, z local edges (corners() index x*4+y*2+z)
    return sorted(edges, key=lambda v: -np.linalg.norm(v))


def _turn_axis(members: list) -> int | None:
    """The local axis most members are turned about alone (the ring's axis), None when none is."""
    axes = [int(np.flatnonzero(np.abs(m.rot) > 1e-6)[0]) for m in members
            if np.count_nonzero(np.abs(m.rot) > 1e-6) == 1]
    return max(set(axes), key=axes.count) if axes else None


def _segments(members: list, cut: bool = False) -> list:
    """The members repeated round a ring: each has another member of its size (sides sorted, within SAME_SIZE
    voxels), as a ring's plates do, or is a piece of a cut plate (the plate's name, or it with split suffixes s1,
    s1x, s1s2 ..., beside another piece of it). A leg, lug or brace cast on with the ring, one of a kind, is left
    out. With `cut`, the length along the ring's axis (the axis most members are turned about alone) is free to
    differ from another's by up to its widest side across the axis: mitres cut each plate to its own length, and the
    plate cut shortest has no twin."""
    k = _turn_axis(members) if cut else None
    across = [np.sort(np.delete(m.size, k)) if k is not None else np.sort(m.size) for m in members]
    names = {m.name for m in members}
    plate = [_SPLIT.sub("", m.name) for m in members]
    pieces = defaultdict(int)
    for p in plate:
        if p in names:
            pieces[p] += 1

    def twins(i: int, j: int) -> bool:
        if not np.all(np.abs(across[i] - across[j]) <= SAME_SIZE):
            return False
        return k is None or abs(members[i].size[k] - members[j].size[k]) <= max(SAME_SIZE, across[i][-1])

    return [m for i, m in enumerate(members) if pieces[plate[i]] >= 2
            or any(j != i and twins(i, j) for j in range(len(members)))]


def _off_radial(el, mats: dict, basis: np.ndarray, centre: np.ndarray) -> float | None:
    """Degrees (0 to 90) between the plate's long in-plane side and the radial through its centre, in the ring
    plane `basis`; None when the plate sits on the centre or has no long side (MIN_ASPECT)."""
    c = geom.corners(mats[el.path], el.size)
    radial = basis @ (c.mean(axis=0) - centre)
    norm = np.linalg.norm(radial)
    if norm < 1e-6:
        return None
    edges = _in_plane_edges(c, basis)
    long_n, short_n = np.linalg.norm(edges[0]), np.linalg.norm(edges[1])
    if long_n < MIN_ASPECT * short_n:
        return None
    cos_a = min(1.0, abs(float(np.dot(edges[0] / long_n, radial / norm))))
    return math.degrees(math.acos(cos_a))


def check(shape: Shape, ctx) -> list:
    findings = []
    mats = geom.world_matrices(shape)
    leaves = shape.leaves()

    groups: dict[tuple, list] = defaultdict(list)
    for el in leaves:
        parent_path = el.parent.path if el.parent is not None else ""
        groups[(parent_path, _prefix(el.name))].append(el)
    # a sized head whose children are its ring's other plates (a bored hub headed by its first plate) is one of them
    for el in shape.walk():
        if el.children and np.all(el.size > 1e-6) and (el.path, _prefix(el.name)) in groups:
            groups[(el.path, _prefix(el.name))].append(el)

    for (_parent, _pre), family in groups.items():
        for component in _components(family, mats):
            plain = [m for m in component if _single_axis_45(m) is None]
            flats = _segments(plain)
            diags = [(m, _single_axis_45(m)) for m in component if _single_axis_45(m) is not None]
            own = {id(m) for m in flats}
            members = flats + [m for m in _segments(plain, cut=True) if id(m) not in own] + [m for m, _ in diags]
            if len(flats) < 3 or not diags:
                continue
            boxes = [geom.aabb(geom.corners(mats[m.path], m.size)) for m in flats]
            lo = np.min([b[0] for b in boxes], axis=0)
            hi = np.max([b[1] for b in boxes], axis=0)
            centre = (lo + hi) / 2
            plane = _ring_basis(mats[diags[0][0].path], diags[0][1])
            flat_angles = [a for a in (_off_radial(m, mats, plane, centre) for m in flats) if a is not None]
            sectors = bool(flat_angles) and float(np.median(flat_angles)) < 30

            for el, axis in diags:
                angle = _off_radial(el, mats, _ring_basis(mats[el.path], axis), centre)
                if angle is None:
                    continue
                if angle < 30 and not sectors:
                    level, kind = "error", "radial"
                elif 30 <= angle <= 60:
                    level, kind = "warn", "skew"
                else:
                    continue
                findings.append(Finding(
                    level, "rings", kind, el.path,
                    f"{el.path} runs {angle:.1f} degrees off radial in its ring (tangent is 90)",
                    {"angle": angle},
                ))

            # closure: order every member by its angle about the centre and require each neighbouring pair to
            # share a corner (within GAP_TOL in the ring plane); a stave ring cut to the circle chord instead
            # of the octagon side leaves a seam at every corner that AABB contact cannot see
            basis = plane
            # only a hollow ring of tangent plates at uniform radius has neighbours that must meet; spokes and
            # sector bosses, crossed slabs (discs, crank webs), a ring round a hub and grouped sub-assemblies
            # do not
            if sectors:
                continue
            radii = [np.linalg.norm(basis @ (geom.corners(mats[m.path], m.size).mean(axis=0) - centre)) for m in members]
            if min(radii) < 1e-6 or max(radii) / min(radii) > 1.25:
                continue
            if any(geom.point_in_element(centre, m, mats[m.path]) for m in component):
                continue
            ordered = []
            for m in members:
                c = geom.corners(mats[m.path], m.size)
                cen = basis @ (c.mean(axis=0) - centre)
                ordered.append((math.atan2(cen[1], cen[0]), m, c @ basis.T))
            ordered.sort(key=lambda x: x[0])
            for i, (_, m, c) in enumerate(ordered):
                _, n, cn = ordered[(i + 1) % len(ordered)]
                gap = float(np.min(np.linalg.norm(c[:, None, :] - cn[None, :, :], axis=2)))
                if gap > GAP_TOL:
                    findings.append(Finding(
                        "error", "rings", "gap", m.path,
                        f"{m.path} and {n.path} are neighbours in a ring but their nearest corners are {gap:.2f} apart",
                        {"gap": gap, "other": n.path},
                    ))
    return findings
