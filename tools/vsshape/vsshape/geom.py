"""World-space geometry of shape elements, following the game's ShapeElement transform exactly.

Local matrix (animation version 0): T(origin) . RotateByXYZ(rot + pose.rot) . Scale(pose.stretch)
. T(from + pose.offset - origin), applied to local vertices in [0, size]; a child's matrix is composed
onto its parent's. All lengths in shape units, angles in degrees.
"""
from __future__ import annotations

import math
from dataclasses import dataclass

import numpy as np

from .shape import Element, Shape

FACES = ("north", "east", "south", "west", "up", "down")
FACE_NORMAL = {
    "north": np.array([0.0, 0.0, -1.0]),
    "east": np.array([1.0, 0.0, 0.0]),
    "south": np.array([0.0, 0.0, 1.0]),
    "west": np.array([-1.0, 0.0, 0.0]),
    "up": np.array([0.0, 1.0, 0.0]),
    "down": np.array([0.0, -1.0, 0.0]),
}
# Game vertex order per face (CubeMeshUtil.CubeVertices): bottom-right, top-right, top-left, bottom-left,
# as seen from outside; each entry picks the min (0) or max (1) corner on x, y, z.
FACE_CORNERS = {
    "north": ((0, 0, 0), (0, 1, 0), (1, 1, 0), (1, 0, 0)),
    "east": ((1, 0, 0), (1, 1, 0), (1, 1, 1), (1, 0, 1)),
    "south": ((1, 0, 1), (1, 1, 1), (0, 1, 1), (0, 0, 1)),
    "west": ((0, 0, 1), (0, 1, 1), (0, 1, 0), (0, 0, 0)),
    "up": ((1, 1, 1), (1, 1, 0), (0, 1, 0), (0, 1, 1)),
    "down": ((0, 0, 1), (0, 0, 0), (1, 0, 0), (1, 0, 1)),
}
# Which face axes span the uv rect: (u axis index, v axis index) in element space.
FACE_UV_AXES = {"north": (0, 1), "south": (0, 1), "east": (2, 1), "west": (2, 1), "up": (0, 2), "down": (0, 2)}


def rotate_by_xyz(rx: float, ry: float, rz: float) -> np.ndarray:
    """Mat4f.RotateByXYZ as a 4x4 matrix acting on column vectors: Rx . Ry . Rz."""
    sx, cx = math.sin(math.radians(rx)), math.cos(math.radians(rx))
    sy, cy = math.sin(math.radians(ry)), math.cos(math.radians(ry))
    sz, cz = math.sin(math.radians(rz)), math.cos(math.radians(rz))
    m = np.eye(4)
    m[0, 0] = cy * cz
    m[0, 1] = -cy * sz
    m[0, 2] = sy
    m[1, 0] = sx * sy * cz + cx * sz
    m[1, 1] = cx * cz - sx * sy * sz
    m[1, 2] = -sx * cy
    m[2, 0] = -cx * sy * cz + sx * sz
    m[2, 1] = sx * cz + cx * sy * sz
    m[2, 2] = cx * cy
    return m


def translate(v) -> np.ndarray:
    m = np.eye(4)
    m[:3, 3] = v
    return m


def scale(v) -> np.ndarray:
    m = np.eye(4)
    m[0, 0], m[1, 1], m[2, 2] = v
    return m


def local_matrix(el: Element, pose=None) -> np.ndarray:
    rot = el.rot if pose is None else el.rot + np.asarray(pose.rot, float)
    offset = np.zeros(3) if pose is None else np.asarray(pose.offset, float)
    stretch = np.ones(3) if pose is None else np.asarray(pose.stretch, float)
    return translate(el.origin) @ rotate_by_xyz(*rot) @ scale(stretch) @ translate(el.frm + offset - el.origin)


def world_matrices(shape: Shape, poses: dict | None = None) -> dict[str, np.ndarray]:
    """World matrix per element path. `poses` maps element NAME to a Pose (keyframes address names)."""
    out: dict[str, np.ndarray] = {}

    def rec(el: Element, parent_m: np.ndarray):
        pose = (poses or {}).get(el.name)
        m = parent_m @ local_matrix(el, pose)
        out[el.path] = m
        for c in el.children:
            rec(c, m)

    for el in shape.elements:
        rec(el, np.eye(4))
    return out


def corners(m: np.ndarray, size) -> np.ndarray:
    """The 8 world corners of an element, index bits x*4 + y*2 + z."""
    size = np.asarray(size, float)
    pts = np.array([[x * size[0], y * size[1], z * size[2], 1.0] for x in (0, 1) for y in (0, 1) for z in (0, 1)])
    return (m @ pts.T).T[:, :3]


def aabb(points: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    return points.min(axis=0), points.max(axis=0)


def touching(a, b, tol: float = 0.05) -> bool:
    """Whether two AABBs (lo, hi) overlap or abut within tol on every axis."""
    lo = np.maximum(a[0], b[0])
    hi = np.minimum(a[1], b[1])
    return bool(np.all(hi - lo >= -tol))


def overlap_volume(a, b) -> float:
    lo = np.maximum(a[0], b[0])
    hi = np.minimum(a[1], b[1])
    d = np.clip(hi - lo, 0, None)
    return float(d[0] * d[1] * d[2])


@dataclass
class Quad:
    face: str
    pts: np.ndarray       # (4,3) world corners in game order: bottom-right, top-right, top-left, bottom-left
    uv: np.ndarray        # [u1, v1, u2, v2] in texture pixels
    rotation: int
    texture: str          # key without the leading '#'
    normal: np.ndarray    # world unit normal
    path: str


def face_points(m: np.ndarray, size, face: str) -> np.ndarray:
    """The (4,3) world corners of `face` of a box of `size` placed by the 4x4 matrix `m`, in game order."""
    pts = np.array([[c[0] * size[0], c[1] * size[1], c[2] * size[2], 1.0] for c in FACE_CORNERS[face]])
    return (m @ pts.T).T[:, :3]


def face_quads(el: Element, m: np.ndarray) -> list[Quad]:
    """Enabled faces of an element as world quads."""
    out = []
    size = el.size
    rot3 = m[:3, :3]
    for face, spec in el.faces.items():
        if face not in FACE_CORNERS:
            continue
        world = face_points(m, size, face)
        n = rot3 @ FACE_NORMAL[face]
        n = n / (np.linalg.norm(n) or 1.0)
        uv = spec.get("uv")
        ua, va = FACE_UV_AXES[face]
        uv = np.array(uv if uv else [0, 0, size[ua], size[va]], float)
        tex = str(spec.get("texture", "")).lstrip("#")
        out.append(Quad(face, world, uv, int(spec.get("rotation", 0) or 0), tex, n, el.path))
    return out


def vertex_texels(uv, rotation: int = 0) -> np.ndarray:
    """The (4,2) [u, v] texel at each vertex of a face in game order (bottom-right, top-right, top-left,
    bottom-left) for the rect `uv` = [u1, v1, u2, v2] turned `rotation` degrees (a multiple of 90): unturned,
    top-left is (u1, v1) and bottom-right (u2, v2); each quarter turn hands every vertex the texel of the next."""
    u1, v1, u2, v2 = (float(x) for x in uv)
    corners = [(u2, v2), (u2, v1), (u1, v1), (u1, v2)]
    s = int(round(rotation / 90)) % 4
    return np.array([corners[(s + i) % 4] for i in range(4)])


def texel_at(q: Quad, p) -> np.ndarray:
    """The [u, v] texel of quad `q` at world point `p`, extended past the quad's edges."""
    t = vertex_texels(q.uv, q.rotation)
    e1 = q.pts[1] - q.pts[0]
    e2 = q.pts[3] - q.pts[0]
    r = np.asarray(p, float) - q.pts[0]
    return t[0] + (r @ e1) / (e1 @ e1) * (t[1] - t[0]) + (r @ e2) / (e2 @ e2) * (t[3] - t[0])


def seam_points(a: Quad, b: Quad) -> list[np.ndarray]:
    """The world points where quads `a` and `b` meet: the ends, along the line their planes cross, of the stretch
    both reach; for planes that do not cross, the midpoints of their nearest pair of corners and of the nearest
    pair sharing neither corner."""
    e = np.cross(a.normal, b.normal)
    if np.linalg.norm(e) > 1e-3:
        e = e / np.linalg.norm(e)
        x0 = np.linalg.solve(np.array([a.normal, b.normal, e]), [a.normal @ a.pts[0], b.normal @ b.pts[0], 0.0])
        ra, rb = a.pts @ e, b.pts @ e
        ends = sorted((max(ra.min(), rb.min()), min(ra.max(), rb.max())))
        return [x0 + t * e for t in ends]
    dist = np.linalg.norm(a.pts[:, None] - b.pts[None], axis=2)
    order = [divmod(int(k), 4) for k in np.argsort(dist, axis=None)]
    i, j = order[0]
    out = [(a.pts[i] + b.pts[j]) / 2]
    for i2, j2 in order[1:]:
        if i2 != i and j2 != j:
            out.append((a.pts[i2] + b.pts[j2]) / 2)
            break
    return out


def texel_gradient(q: Quad) -> np.ndarray:
    """The (2,3) world gradient of quad `q`'s texel: row 0 the direction u grows and row 1 v, each with the
    length of texels per voxel."""
    t = vertex_texels(q.uv, q.rotation)
    e1 = q.pts[1] - q.pts[0]
    e2 = q.pts[3] - q.pts[0]
    return np.outer(t[1] - t[0], e1 / (e1 @ e1)) + np.outer(t[3] - t[0], e2 / (e2 @ e2))


def expected_uv_size(el: Element, face: str) -> tuple[float, float]:
    ua, va = FACE_UV_AXES[face]
    return float(el.size[ua]), float(el.size[va])


def position_uv(face: str, frm, to, tile: float = 16.0) -> list[float]:
    """The uv rect [u1, v1, u2, v2] that maps a tiling texture onto `face` of an unturned box from `frm` to `to`
    by the face's place in the block: each texel lands where it lands on a whole block's face, so a pattern such
    as brick courses runs on across neighbouring boxes and round a box's corners.

    `frm` and `to` are the box's corners in block coordinates (voxels, not relative to a parent); `tile` is the
    texture's size in voxels on both axes. u runs left to right and v top to bottom as the face is seen from
    outside, in the game's corner order (FACE_CORNERS), so on the four sides v is `tile` less the height and u
    meets the neighbouring side's u at every vertical corner. Values are rounded to 4 places.

    Raises ValueError when the face crosses a multiple of `tile` on one of its axes, where its rect would leave
    the texture.
    """
    tl = FACE_CORNERS[face][2]
    out = []
    for a in FACE_UV_AXES[face]:
        lo, hi = sorted((float(frm[a]), float(to[a])))
        o = round((-hi if tl[a] else lo) % tile, 6)
        if o > tile - 1e-6:
            o = 0.0
        if o + hi - lo > tile + 1e-6:
            raise ValueError(f"{face} face {lo:g}..{hi:g} on axis {'xyz'[a]} crosses a {tile:g} tile")
        out.append((o, hi - lo))
    (u, su), (v, sv) = out
    return [round(u, 4), round(v, 4), round(u + su, 4), round(v + sv, 4)]


def sample_points(lo, hi, step: float) -> np.ndarray:
    """Grid of points from lo to hi inclusive, at most `step` apart on each axis."""
    axes = []
    for a in range(3):
        n = max(1, int(math.ceil((hi[a] - lo[a]) / step)) + 1)
        axes.append(np.linspace(lo[a], hi[a], n))
    g = np.meshgrid(*axes, indexing="ij")
    return np.stack([x.ravel() for x in g], axis=1)


def element_boxes(shape: Shape, poses: dict | None = None) -> dict[str, tuple[np.ndarray, np.ndarray]]:
    """World AABB per leaf element path."""
    mats = world_matrices(shape, poses)
    return {el.path: aabb(corners(mats[el.path], el.size)) for el in shape.leaves()}


def point_in_element(p, el: Element, m: np.ndarray, tol: float = 0.0) -> bool:
    """Whether a world point lies inside an element's (possibly rotated) box."""
    inv = np.linalg.inv(m)
    local = inv @ np.array([p[0], p[1], p[2], 1.0])
    return bool(np.all(local[:3] >= -tol) and np.all(local[:3] <= el.size + tol))


MAX_GRID_CELLS = 600_000_000  # occupancy grid bytes; the cap that keeps union_volume near 1 GB
_CHUNK_POINTS = 2_000_000


def _selection(shape: Shape, keep, mats):
    els = [e for e in shape.walk() if (keep is None or keep(e.path)) and np.all(e.size > 1e-6)]
    if not els:
        return els, None, None
    lo, hi = aabb(np.concatenate([corners(mats[e.path], e.size) for e in els]))
    return els, lo, hi


def grid_cells(shape: Shape, keep=None, step: float = 0.25) -> int:
    """Number of occupancy cells `union_volume` allocates for the selection at `step`; 0 when nothing is selected."""
    els, lo, hi = _selection(shape, keep, world_matrices(shape))
    if not els:
        return 0
    return int(np.prod([max(1, math.ceil((hi[a] - lo[a]) / step - 1e-9)) for a in range(3)]))


def union_volume(shape: Shape, keep=None, step: float = 0.25) -> float:
    """Volume in vx3 of the union of the element boxes whose path `keep(path)` accepts (all when None).

    Counts the cells of a boolean occupancy grid, `step` voxels on a side, whose centres lie inside an element;
    each element tests only the cells within its own world bounding box. Rotated elements are posed at rest.
    Overlaps count once. Elements with a zero-size axis are skipped. Returns 0.0 when nothing is selected.

    The reading is a sample count, so it is off by the boundary cells of curved or rotated parts: the error falls
    roughly in proportion to `step` (1 to 6% low at 0.25 on 16-gon and rotated parts, under 0.5% at 0.05).
    Axis-aligned boxes on the grid are exact. Memory is one byte per cell (see `grid_cells`, `MAX_GRID_CELLS`).
    """
    mats = world_matrices(shape)
    els, lo, hi = _selection(shape, keep, mats)
    if not els:
        return 0.0
    dims = [max(1, math.ceil((hi[a] - lo[a]) / step - 1e-9)) for a in range(3)]
    occ = np.zeros(dims, bool)
    for e in els:
        m = mats[e.path]
        elo, ehi = aabb(corners(m, e.size))
        rng = []
        for a in range(3):
            i0 = max(0, math.floor((elo[a] - lo[a]) / step - 0.5 - 1e-9) - 1)
            i1 = min(dims[a], math.ceil((ehi[a] - lo[a]) / step - 0.5 + 1e-9) + 2)
            rng.append(np.arange(i0, max(i0, i1)))
        if any(len(r) == 0 for r in rng):
            continue
        cs = [lo[a] + (rng[a] + 0.5) * step for a in range(3)]
        inv = np.linalg.inv(m)
        lin, off = inv[:3, :3], inv[:3, 3]
        k_lo, nk = rng[2][0], len(rng[2])
        slab = max(1, _CHUNK_POINTS // max(1, len(cs[1]) * nk))
        for s0 in range(0, len(cs[0]), slab):
            xs = cs[0][s0:s0 + slab]
            zlo = np.full((len(xs), len(cs[1])), -np.inf)
            zhi = np.full((len(xs), len(cs[1])), np.inf)
            for c in range(3):
                base = lin[c, 0] * xs[:, None] + lin[c, 1] * cs[1][None, :] + off[c]
                az = lin[c, 2]
                if abs(az) < 1e-12:
                    bad = (base < -1e-9) | (base > e.size[c] + 1e-9)
                    zlo[bad], zhi[bad] = np.inf, -np.inf
                    continue
                t0, t1 = (-1e-9 - base) / az, (e.size[c] + 1e-9 - base) / az
                zlo = np.maximum(zlo, np.minimum(t0, t1))
                zhi = np.minimum(zhi, np.maximum(t0, t1))
            ok = zlo <= zhi
            k0 = np.where(ok, np.ceil((np.where(ok, zlo, 0) - lo[2]) / step - 0.5 - 1e-9), 0).astype(np.int64)
            k1 = np.where(ok, np.floor((np.where(ok, zhi, 0) - lo[2]) / step - 0.5 + 1e-9) + 1, 0).astype(np.int64)
            ks = rng[2][None, None, :]
            mask = (ks >= k0[:, :, None]) & (ks < k1[:, :, None])
            occ[rng[0][s0]:rng[0][s0] + len(xs), rng[1][0]:rng[1][-1] + 1, k_lo:k_lo + nk] |= mask
    return float(occ.sum() * step**3)
