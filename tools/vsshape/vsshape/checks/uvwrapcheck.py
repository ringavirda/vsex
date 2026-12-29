"""Whether the uv of every round run of boxes runs on round it, so a texture reads as one unbroken surface.

A round run is six or more sibling boxes of one size (two of the three sides within 5%, a fan of bars cut to
different lengths) whose centres circle one line and
turn about it with their angle on the circle (or half a turn off it, a bar flipped over), as a cone's staves do, or
that turn about one axis through one pivot, as a fan of bars does, or an octagon octcheck finds (a bar,
its transposed box and four chamfers) or a plate ring of ringcheck's. The axis of the first is the line the centres circle: a plane
fitted to them, a circle fitted in the plane (its radius at least 0.05, no centre off it by more than 15% of the
radius), each box turned about the plane's normal within 15 deg of its place on the circle, or of half a turn from
it; of the second the line through the pivots, each box's turn from the first about one axis within 10 deg, the
turns spreading over 30 deg or more, each pivot of a turned box within 0.1 of the line.
Each box contributes its outward faces: those whose normal, within 30 deg of the line from the axis to the
face's centre, points away from the axis and is not an end face (within 17 deg of the axis' own direction);
where several faces point one way (3 deg), the one reaching furthest from the axis. The faces are ordered by the
angle of their normals round the axis. Each face's circumferential uv axis is the one of its two that runs
less along the axis; its rect on it is [lo, hi]. A neighbouring pair runs on when the next rect starts where the
previous ends (0.01), in either direction round, or starts at 0 where it would otherwise leave the texture; a run
whose faces reach all the way round is closed and may break once, at its seam. A run FAILS on a break, on
every face carrying one rect, or on a face with a quarter-turned rotation. The physical direction a face's uv
axis runs is not judged; `--directed` judges it (verdict_directed): in world terms, every neighbouring pair of
faces meets one texel at the edge they share, a quarter turn allowed, and a wood texture's u runs along the axis.
A run is reported only when its faces are one surface: of the pivot kind, each member whose centre is more than 0.1 off
the axis turns with its angular place on it (a turned copy; a member on the axis is not judged), and every neighbouring
pair of faces meets, their extents along the circumference within 0.05 of each other or overlapping, except across an
angle over 1.5 times the median step (a step of a fan absent from the run). A bolt circle or scattered pieces are no run.
One line per run: file, parent path, members, texture key, verdict, first break. `--list` prints the same and
exits 0; otherwise the exit is 1 on any failure.
"""
from __future__ import annotations

import argparse
import math

import numpy as np

from .. import geom
from ..recipes.uvmap import row_kind
from ..shape import Shape
from .octcheck import on_corner, turned
from .ringcheck import STRAY, plate_rings

SIZE_TOL = 0.05
MIN_RUN = 6
CIRCLE_TOL = 0.15
TURN_TOL = 15.0
OUTWARD = math.cos(math.radians(30))
END_FACE = math.sin(math.radians(17))
SAME_WAY = 3.0
JOIN = 0.01
MEET = 0.05
ON_AXIS = 0.1
EDGE = 1e-6


def _centre(wm, el):
    return (wm[el.path] @ np.append(el.size / 2, 1.0))[:3]


def _similar(a, b):
    return sum(abs(x - y) <= max(0.05, SIZE_TOL * max(x, y)) for x, y in zip(a.size, b.size)) >= 2


def _wrap(deg):
    return (deg + 180.0) % 360.0 - 180.0


def _circle(members, wm):
    """(point on the axis, unit axis) when the members' centres circle one line and each turns with its place on
    the circle, else None."""
    pts = np.array([_centre(wm, m) for m in members])
    mean = pts.mean(0)
    _, s, vt = np.linalg.svd(pts - mean)
    if s[0] < 1e-6 or s[1] < 0.15 * s[0] or s[2] > 0.3 * s[1]:
        return None
    d = vt[2] / np.linalg.norm(vt[2])
    f1 = vt[0]
    f2 = np.cross(d, f1)
    xy = np.array([[(p - mean) @ f1, (p - mean) @ f2] for p in pts])
    sol = np.linalg.lstsq(np.c_[2 * xy, np.ones(len(xy))], (xy ** 2).sum(1), rcond=None)[0]
    cx, cy = sol[0], sol[1]
    r = math.sqrt(max(sol[2] + cx * cx + cy * cy, 0.0))
    if r < 0.05 or np.max(np.abs(np.hypot(xy[:, 0] - cx, xy[:, 1] - cy) - r)) > CIRCLE_TOL * r:
        return None
    p0 = mean + cx * f1 + cy * f2
    rots = [wm[m.path][:3, :3] for m in members]
    col = min(range(3), key=lambda j: abs(rots[0][:, j] @ d))
    if np.linalg.norm(rots[0][:, col] - (rots[0][:, col] @ d) * d) < 0.5:
        return None

    def angle(v):
        return math.degrees(math.atan2(v @ f2, v @ f1))

    base = angle(rots[0][:, col])
    phi0 = math.atan2(xy[0, 1] - cy, xy[0, 0] - cx)
    for rot, (x, y) in zip(rots, xy):
        place = math.degrees(math.atan2(y - cy, x - cx) - phi0)
        if abs(_wrap(2 * (place - (angle(rot[:, col]) - base)))) > 2 * TURN_TOL:
            return None
    return p0, d


def _pivots(members, wm):
    """(point on the axis, unit axis) when the members are one box turned about a common axis through a common
    pivot (a fan of bars), else None: each member's turn from the first about one axis within 10 deg, the turns
    spreading over 30 deg or more, and every pivot of a turned member within 0.1 of the line they define."""
    rots = [wm[m.path][:3, :3] for m in members]
    axes = []
    for rot in rots[1:]:
        rel = rot @ rots[0].T
        angle = math.degrees(math.acos(max(-1.0, min(1.0, (np.trace(rel) - 1) / 2))))
        if angle < 5.0:
            continue
        w, v = np.linalg.eigh((rel + rel.T) / 2)
        axes.append((angle, v[:, -1]))
    if not axes or max(a for a, _ in axes) < 30.0:
        return None
    d = max(axes, key=lambda a: a[0])[1]
    if any(abs(v @ d) < math.cos(math.radians(10.0)) for _, v in axes):
        return None
    pts = np.array([(wm[m.path] @ np.append(m.origin - m.frm, 1.0))[:3] for m, rot in zip(members, rots)
                    if np.linalg.norm(rot - rots[0]) > 0.05])
    mean = pts.mean(0)
    off = pts - mean
    if np.max(np.linalg.norm(off - np.outer(off @ d, d), axis=1)) > 0.1:
        return None
    if not _turn_with_place(members, rots, mean, d, wm):
        return None
    return mean, d


def _turn_with_place(members, rots, p0, d, wm):
    """Whether each member whose centre lies more than ON_AXIS off the axis through `p0` along `d` turns with its
    angular place on the axis, as a turned copy does (a half turn off it allowed), against the first such member.
    Members on the axis have no place and are not judged."""
    f1, f2 = _frame(d)
    col = min(range(3), key=lambda j: abs(rots[0][:, j] @ d))
    ref = None
    for m, rot in zip(members, rots):
        c = _centre(wm, m) - p0
        c = c - (c @ d) * d
        if np.linalg.norm(c) <= ON_AXIS:
            continue
        v = rot[:, col]
        place = math.degrees(math.atan2(c @ f2, c @ f1))
        turn = math.degrees(math.atan2(v @ f2, v @ f1))
        if ref is None:
            ref = (place, turn)
        elif abs(_wrap(2 * ((place - ref[0]) - (turn - ref[1])))) > 2 * TURN_TOL:
            return False
    return True


def _frame(d):
    """(f1, f2), unit vectors spanning the plane normal to `d`, the angle of a normal being measured from f1 towards f2."""
    f1 = np.cross(d, [1.0, 0.0, 0.0] if abs(d[0]) < 0.9 else [0.0, 1.0, 0.0])
    f1 /= np.linalg.norm(f1)
    return f1, np.cross(d, f1)


def _meet(a, b, d):
    """Whether the faces `a` and `b` (angle in deg, element, face, rect) overlap or come within MEET of each other
    along the circumference, measured on the tangent half way between their angles."""
    f1, f2 = _frame(d)
    phi = math.radians(a[0] + _wrap(b[0] - a[0]) / 2)
    t = -math.sin(phi) * f1 + math.cos(phi) * f2
    lo_a, hi_a = sorted(float(x) for x in a[2].pts @ t)[::3]
    lo_b, hi_b = sorted(float(x) for x in b[2].pts @ t)[::3]
    return max(lo_a, lo_b) - min(hi_a, hi_b) <= MEET


def _joined(faces, d):
    """Whether the angular neighbour pairs of a run's faces as _faces gives them meet, the last joining the first
    when the faces reach all the way round. A pair that does not meet is let where the angle between them is over
    1.5 times the median step, a step of the fan being absent from the run."""
    n = len(faces)
    if n < 2:
        return True
    ang = [f[0] for f in faces]
    gaps = [(ang[(i + 1) % n] - ang[i]) % 360.0 for i in range(n)]
    step = float(np.median(gaps))
    closed = n > 2 and max(gaps) <= 1.5 * step
    return all(_meet(faces[i], faces[(i + 1) % n], d) or gaps[i] > 1.5 * step for i in range(n if closed else n - 1))


def _faces(members, wm, p0, d):
    """[(angle in deg, element, face, rect on the circumference)] of the members' outward faces, in angle round
    the axis; an open run starts past its widest gap, so it may step through 0 deg."""
    f1, f2 = _frame(d)
    found = []
    for m in members:
        for q in geom.face_quads(m, wm[m.path]):
            centre = q.pts.mean(0) - p0
            radial = centre - (centre @ d) * d
            reach = float(np.linalg.norm(radial))
            if reach < 1e-6 or abs(q.normal @ d) > END_FACE or q.normal @ radial / reach < OUTWARD:
                continue
            u = q.pts[1] - q.pts[2]
            v = q.pts[3] - q.pts[2]
            c = 1 if abs(u @ d) / np.linalg.norm(u) > abs(v @ d) / np.linalg.norm(v) else 0
            if q.rotation in (90, 270):
                c = 1 - c
            found.append([math.degrees(math.atan2(q.normal @ f2, q.normal @ f1)) % 360.0, reach, m, q,
                          tuple(sorted((q.uv[c], q.uv[c + 2])))])
    found.sort(key=lambda f: -f[1])
    kept = []
    for f in found:
        if all(abs(_wrap(f[0] - k[0])) > SAME_WAY for k in kept):
            kept.append(f)
    kept.sort(key=lambda f: f[0])
    out = [(f[0], f[2], f[3], f[4]) for f in kept]
    if out:
        gaps, closed = _steps(out)
        if not closed:
            first = gaps.index(max(gaps)) + 1
            out = out[first:] + out[:first]
    return out


def _breaks(rects, closed, tex):
    """(index of the first rect of the pair, text) for each neighbouring pair of `rects`, taken in order, whose
    second does not start where the first ends or at 0 where it would leave the texture; the last pair joins
    the last rect to the first when `closed`."""
    n = len(rects)
    out = []
    for i in range(n if closed else n - 1):
        end, (start, stop) = rects[i][1], rects[(i + 1) % n]
        if abs(end - start) <= JOIN or (start < JOIN and end + (stop - start) > tex + JOIN):
            continue
        out.append((i, f"ends at {end:g}, the next starts at {start:g}"))
    return out


def verdict(faces, tex):
    """(passes, first break) of a run's faces as _faces gives them; the break is empty on a pass."""
    if not faces:
        return False, "no outward face"
    if any(f[2].rotation in (90, 270) for f in faces):
        return False, "a face is turned a quarter"
    if len(faces) > 1 and len({tuple(round(float(x), 2) for x in f[2].uv) for f in faces}) == 1:
        return False, f"all {len(faces)} faces carry one rect"
    _, closed = _steps(faces)
    best = None
    for order in (list(range(len(faces))), list(range(len(faces)))[::-1]):
        found = _breaks([faces[j][3] for j in order], closed, tex)
        if best is None or len(found) < len(best[1]):
            best = (order, found)
    order, found = best
    if len(found) <= (1 if closed else 0):
        return True, ""
    i, text = found[0]
    a, b = faces[order[i]], faces[order[(i + 1) % len(order)]]
    return False, f"{a[1].path} {a[2].face} to {b[1].path} {b[2].face}: {text}"


def _octagons(sh, wm):
    """(parent path, members, point on the axis, unit axis) per octagon octcheck reads: a box, its unturned
    children and the four chamfers turned 45 deg about one axis whose pivots lie on the box's corners."""
    for el in sh.walk():
        if not np.all(el.size > 1e-6):
            continue
        for ax in sorted({turned(k)[0] for k in el.children if turned(k) and turned(k)[0] is not None}):
            chamfers = [k for k in el.children if turned(k) and turned(k)[0] == ax
                        and abs(abs(turned(k)[1]) - 45.0) < 1e-6 and np.all(k.size > 1e-6) and on_corner(el, k, ax)]
            if len(chamfers) != 4:
                continue
            a, b = [i for i in range(3) if i != ax]
            flat = [k for k in el.children if turned(k) == (None, 0.0) and np.all(k.size > 1e-6)
                    and abs((k.frm[a] + k.to[a] - el.size[a]) / 2) < 0.05 and abs((k.frm[b] + k.to[b] - el.size[b]) / 2) < 0.05]
            d = wm[el.path][:3, ax]
            yield el.parent.path if el.parent else "", [el] + flat + chamfers, _centre(wm, el), d / np.linalg.norm(d)


def _plate_rings(sh, wm):
    for g, ax, kids, pivot in plate_rings(sh, STRAY):
        d = wm[g.path][:3, ax]
        yield g.path, kids, (wm[g.path] @ np.append(pivot, 1.0))[:3], d / np.linalg.norm(d)


def _generic(sh, wm):
    groups = [("", sh.elements)] + [(e.path, e.children) for e in sh.walk() if e.children]
    for parent, kids in groups:
        boxes = [k for k in kids if k.is_leaf() and np.all(k.size > 1e-6)]
        while boxes:
            same = [b for b in boxes if _similar(boxes[0], b)]
            boxes = [b for b in boxes if not any(b is s for s in same)]
            if len(same) >= MIN_RUN:
                axis = _circle(same, wm) or _pivots(same, wm)
                if axis:
                    yield parent, same, axis[0], axis[1]


def round_runs(sh, wm=None, nested=True):
    """(parent path, members, point on the axis, unit axis, faces) per round run of `sh`, the faces as _faces gives
    them, in angle round the axis (right-handed about it). `wm` is geom.world_matrices(sh) when the caller has it.
    A run whose members are all members of another is dropped when it is found after that one; with `nested` False
    it is also dropped when the other is found after it."""
    wm = wm or geom.world_matrices(sh)
    seen = []
    found = []
    for parent, members, p0, d in [*_generic(sh, wm), *_octagons(sh, wm), *_plate_rings(sh, wm)]:
        paths = {m.path for m in members}
        if len(members) < MIN_RUN or any(paths <= s for s in seen):
            continue
        faces = _faces(members, wm, p0, d)
        if not _joined(faces, d):
            continue
        seen.append(paths)
        found.append((parent, members, p0, d, faces, paths))
    return [f[:5] for f in found if nested or not any(f[5] < g[5] for g in found)]


def _steps(faces):
    """(gaps in deg to the next face, closed) of a run's faces as _faces gives them."""
    ang = [f[0] for f in faces]
    gaps = [(ang[(i + 1) % len(ang)] - ang[i]) % 360.0 for i in range(len(ang))]
    return gaps, len(ang) > 2 and max(gaps) <= 1.5 * float(np.median(gaps))


def _axial(q, d):
    """0 when quad `q`'s u grows more along the axis `d` than its v does, else 1."""
    g = geom.texel_gradient(q)
    return 0 if abs(g[0] @ d) / (np.linalg.norm(g[0]) or 1.0) >= abs(g[1] @ d) / (np.linalg.norm(g[1]) or 1.0) else 1


def _restarts(x, y, p, d, tex):
    """Whether quad `y` starts the texture over after quad `x` at world point `p`: its circumferential texels begin
    at 0 where `x`'s texel there plus `y`'s span would leave the texture."""
    c = 1 - _axial(y, d)
    t = geom.vertex_texels(y.uv, y.rotation)[:, c]
    return float(t.min()) <= JOIN and float(geom.texel_at(x, p)[c]) + float(t.max() - t.min()) > tex + JOIN


def verdict_directed(faces, d, tex):
    """(passes, first break) of a run's faces as _faces gives them, judged in world terms: every neighbouring pair
    of faces meets one texel, both coordinates within JOIN, at each end of the edge they share (a pair a gap of the
    fan separates, over 1.5 times the median step, is not judged); a pair may instead break where one starts the
    texture over at 0 because it would leave it, and a closed run may break once, at its seam. A wood face's u must
    grow more along the axis `d` than its v. The break is empty on a pass."""
    if not faces:
        return False, "no outward face"
    for f in faces:
        if row_kind(f[2].texture) == "wood" and _axial(f[2], d) != 0:
            return False, f"{f[1].path} {f[2].face}: the grain runs round the axis"
    gaps, closed = _steps(faces)
    step = float(np.median(gaps))
    found = []
    for i in range(len(faces) if closed else len(faces) - 1):
        a, b = faces[i][2], faces[(i + 1) % len(faces)][2]
        if gaps[i] > 1.5 * step:
            continue
        for p in geom.seam_points(a, b):
            ta, tb = geom.texel_at(a, p), geom.texel_at(b, p)
            if float(np.max(np.abs(ta - tb))) > JOIN and not (_restarts(a, b, p, d, tex) or _restarts(b, a, p, d, tex)):
                found.append(f"{faces[i][1].path} {a.face} to {faces[(i + 1) % len(faces)][1].path} {b.face}: "
                             f"texel {ta[0]:g},{ta[1]:g} meets {tb[0]:g},{tb[1]:g}")
                break
    if len(found) <= (1 if closed else 0):
        return True, ""
    return False, found[0]


def runs(sh, tex=16.0, directed=False):
    """(parent path, member count, texture keys, passes, first break) per round run of `sh`, judged by verdict or,
    with `directed`, by verdict_directed."""
    out = []
    for parent, members, _, d, faces in round_runs(sh, nested=not directed):
        keys = sorted({f[2].texture for f in faces})
        ok, text = verdict_directed(faces, d, tex) if directed else verdict(faces, tex)
        out.append((parent or "/", len(members), ",".join("#" + k for k in keys) or "-", ok, text))
    return out


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape check uvwrapcheck", description=__doc__.split("\n")[0])
    ap.add_argument("shapes", nargs="+")
    ap.add_argument("--list", action="store_true", help="print every run with its verdict and exit 0")
    ap.add_argument("--tex", type=float, default=16.0, help="texture size in voxels")
    ap.add_argument("--directed", action="store_true", help="judge the texels the faces meet in world terms, and wood's u along the axis")
    a = ap.parse_args(argv)
    failed = 0
    total = 0
    for path in a.shapes:
        for parent, n, keys, ok, text in runs(Shape.load(path), a.tex, a.directed):
            total += 1
            failed += not ok
            print(f"{path}  {parent}  {n} members  {keys}  {'PASS' if ok else 'FAIL'}" + (f"  {text}" if text else ""))
    print(f"{total} round runs; {failed} fail")
    return 0 if a.list or not failed else 1
