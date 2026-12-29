"""Raw-dict element builder in world coordinates, for propose scripts that add parts to fallen's shapes.

Every parent a `WorldDoc` adds under must itself be unturned all the way up, so a child's `from` is its world
position less its parent's. Faces are created without uvs; `UvMap.fit` maps them afterwards.
"""
from __future__ import annotations

import math
from collections import OrderedDict as OD

from .. import geom

FACES = ("north", "east", "south", "west", "up", "down")


def r4(v) -> list[float]:
    return [round(float(x), 4) for x in v]


class WorldDoc:
    """Builds elements at world positions. `first_free` numbers the unnamed ones CubeN upward."""

    def __init__(self, first_free: int):
        self.world: dict[int, list[float]] = {}
        self.next = first_free

    def name(self) -> str:
        n = self.next
        self.next += 1
        return "Cube%d" % n

    def place(self, el: dict, at) -> None:
        """Records world position `at` of an element added by other means, so children can be added under it."""
        self.world[id(el)] = [float(v) for v in at]

    def add(self, parent, name, wf, wt, tex, rot=None, origin=None, grain=None) -> dict:
        """A box from world `wf` to `wt` under `parent` (None: top level), every face on #tex; `rot` maps an axis
        letter to degrees, turned about world `origin` (default wf); `grain` is the world axis its texture grain
        runs along, for `UvMap.fit`. Returns the element."""
        pw = self.world[id(parent)] if parent is not None else [0.0, 0.0, 0.0]

        def loc(w):
            return r4([w[i] - pw[i] for i in range(3)])
        el = OD([("name", name or self.name()), ("from", loc(wf)), ("to", loc(wt)),
                 ("rotationOrigin", loc(origin or wf))])
        for axis, deg in (rot or {}).items():
            el["rotation" + axis] = float(deg)
        el["faces"] = OD((f, OD([("texture", "#" + tex)])) for f in FACES)
        if grain is not None:
            el["_grain"] = grain
        if parent is not None:
            parent.setdefault("children", []).append(el)
        self.world[id(el)] = list(wf)
        return el

    def slab(self, parent, name, p1, p2, towards, axes, span, tex, thick=None) -> dict:
        """A box turned 45 deg in the plane of world axes `axes` (a, b) whose face lies on the line p1..p2 (points
        (a, b)) and which extends `thick` (default: to the point `towards`) from it on towards's side; `span` is
        its extent along the third axis. Pivoted on p1. Returns the element; raises ValueError when p1..p2 does not
        run at 45 deg to the axes."""
        a, b = axes
        k = 3 - a - b
        p1, p2, towards = [list(map(float, p)) for p in (p1, p2, towards)]
        ln = math.dist(p1, p2)
        d = [(p2[0] - p1[0]) / ln, (p2[1] - p1[1]) / ln]
        n = [-d[1], d[0]]
        side = (towards[0] - p1[0]) * n[0] + (towards[1] - p1[1]) * n[1]
        if side < 0:
            n, side = [-n[0], -n[1]], -side
        t = thick if thick is not None else side
        for deg in (45.0, -45.0, 135.0, -135.0):
            m = geom.rotate_by_xyz(*(deg if i == k else 0.0 for i in range(3)))[:3, :3]
            for sl in (1, -1):
                for st in (1, -1):
                    el_, et = [0.0] * 3, [0.0] * 3
                    el_[a], et[b] = sl, st
                    wl, wt = m @ el_, m @ et
                    if (abs(wl[a] - d[0]) < 1e-9 and abs(wl[b] - d[1]) < 1e-9 and abs(wt[a] - n[0]) < 1e-9
                            and abs(wt[b] - n[1]) < 1e-9):
                        o = [0.0] * 3
                        o[a], o[b], o[k] = p1[0], p1[1], span[0]
                        q = list(o)
                        q[a] += sl * ln
                        q[b] += st * t
                        q[k] = span[1]
                        lo = [min(o[i], q[i]) for i in range(3)]
                        hi = [max(o[i], q[i]) for i in range(3)]
                        return self.add(parent, name, lo, hi, tex, rot={"XYZ"[k]: deg}, origin=o)
        raise ValueError("no 45 deg turn lays a box on %s..%s" % (p1, p2))

    def strut(self, parent, name, p1, p2, towards, thick, zspan, tex) -> dict:
        """A box turned about z whose face lies on the line p1..p2 (points (x, y)) and which extends `thick` from
        it on the side of the point `towards`; `zspan` is its z extent. Pivoted on p1. Returns the element."""
        (x1, y1), (x2, y2) = p1, p2
        ln = math.hypot(x2 - x1, y2 - y1)
        d = ((x2 - x1) / ln, (y2 - y1) / ln)
        side = (towards[0] - x1) * -d[1] + (towards[1] - y1) * d[0]
        y0, y1_ = (y1, y1 + thick) if side > 0 else (y1 - thick, y1)
        return self.add(parent, name, [x1, y0, zspan[0]], [x1 + ln, y1_, zspan[1]], tex,
                        rot={"Z": round(math.degrees(math.atan2(d[1], d[0])), 4)}, origin=[x1, y1, zspan[0]])

    def mitre(self, parent, name, p0, c, p1, towards, thick, zspan, tex) -> dict:
        """Closes the joint at c (x, y) between two members of a curve, one laid on p0..c and the other on c..p1,
        `thick` = (the first's, the second's) thickness from those lines on the side of `towards`: a box turned
        about z to the bisecting angle whose face lies on the bisector's tangent through c and which covers the
        wedge the two members' square ends leave open. Where the curve turns towards its thick side the wedge
        opens from c and the box stays inside the members' outline. Returns the element."""
        c = [float(v) for v in c]
        d1 = [c[i] - p0[i] for i in (0, 1)]
        d2 = [p1[i] - c[i] for i in (0, 1)]
        d1, d2 = [[v / math.hypot(*d) for v in d] for d in (d1, d2)]
        db = [d1[0] + d2[0], d1[1] + d2[1]]
        db = [v / math.hypot(*db) for v in db]
        nb = [-db[1], db[0]]
        if (towards[0] - c[0]) * nb[0] + (towards[1] - c[1]) * nb[1] < 0:
            nb = [-nb[0], -nb[1]]
        us, vs = [0.0], [0.0]
        for d, t in ((d1, thick[0]), (d2, thick[1])):
            n = [-d[1], d[0]]
            if n[0] * nb[0] + n[1] * nb[1] < 0:
                n = [-n[0], -n[1]]
            us.append(t * (n[0] * db[0] + n[1] * db[1]))
            vs.append(t * (n[0] * nb[0] + n[1] * nb[1]))
        q1 = (c[0] + min(us) * db[0], c[1] + min(us) * db[1])
        q2 = (c[0] + max(us) * db[0], c[1] + max(us) * db[1])
        return self.strut(parent, name, q1, q2, towards, max(vs), zspan, tex)
