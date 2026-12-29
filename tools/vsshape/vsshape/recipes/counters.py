"""The stroke counter of the horizontal engine (enginehorizontal/proposed/horizontal.json, group Counter), as a recipe.

Works on the raw dicts of an editable shape, as a propose script holds them. A foot plate with four iron heads
carries a case of four walls under a hinged lid (brass knuckles and leaves, a lock plate and its keyhole); under the
lid a brass bezel carries four iron dials, each with a needle at its zero and a brass hub; a boss on the east wall
carries the pin of the lever, a hub and an arm (standing, or hanging from it) in the plane of a tappet on a moving
part, which rocks it once a stroke. The code turns the needles and keys the lever from `lever_turns`; `lid_clip` opens
the lid and `lid_close_clip` shuts it.

Every size is the horizontal's, in voxels. The group is built in a frame whose origin is the case's west wall's outer
face, the floor and the north wall's outer face, the three meeting at the point `at` is given: the foot reaches 0.1
west and 0.6 north of it, the case is 1.1 along x by 3.0 along z and 0.6 high, the dials stand on its middle x from
z 0.525 to 2.475, and the lever stands 2.4 to 2.55 east of the west wall.
"""
from __future__ import annotations

import math
from collections import OrderedDict as OD

from .uvmap import rect

SENSE = (1.0, -1.0, 1.0)  # per axis, the sign the octagon's chamfer turns take for RotateByXYZ
FOOT_DEPTH = 0.2
HEADS = ((0.25, -0.3), (0.9, -0.3), (1.35, 0.5), (1.35, 2.5))  # (x, z) from `at`
FOOT = ((-0.1, 1.55), (-0.6, 3.1))
CASE_X, CASE_Z, RIM = (0.0, 1.1), (0.0, 3.0), 0.6
AXIS = (-0.11, 0.6)  # the hinge's (x, y)
KNUCKLE, KNUCKLE_L, HINGES = 0.18, 0.3, (0.3, 1.8)
LOCK_Z = 2.45
BEZEL_Y, DIAL, DIAL_Y = (0.38, 0.47), 0.6, (0.46, 0.54)
DIALS = tuple(1.5 + 0.65 * (k - 1.5) for k in range(4))
PIVOT, PIN, BOSS, BOSS_GAP, HUB = (0.3, 1.5), 0.4, 0.96, 0.1, 0.8  # PIVOT is the lever's (y, z)
LEVER_X, ARM, THICK = (2.4, 2.55), (0.1, 1.45), 0.3
LEVER_DROP, HINGE_SHIFT = 0.2, (-0.25, 0.25)  # lever_hinge: the boss and lever's drop, each hinge's move along z
MAX_WALL = 0.3
BEZEL_IN = 0.02  # voxels the bezel stands into the walls
OCTAGON_REACH = 0.6  # the octagon's longest box half-extent, in its across
FACES = ("north", "east", "south", "west", "up", "down")


def _r4(v) -> list[float]:
    return [round(float(x), 4) for x in v]


def _faces(size, tex: str, grain: bool) -> dict:
    out = {}
    for f in FACES:
        u, v = rect(f, size)
        face = {"texture": "#" + tex}
        if grain and v > u:
            face["rotation"] = 90
            u, v = v, u
        face["uv"] = _r4([0.0, 0.0, u, v])
        out[f] = face
    return out


def stroke_counter(into: list, *, at, yaw: int = 0, foot_depth: float = FOOT_DEPTH, heads=HEADS,
                   case_tex: str = "cast-iron1", wall: float = 0.12, lid: float = 0.2, brass: str = "brass",
                   dial: str = "iron", iron: str = "iron5", name: str = "Counter", hang: bool = False,
                   lever_hinge: bool = False) -> dict:
    """Appends the horizontal engine's stroke counter to `into` as the group `name`, and returns the group.

    into: the list the group is appended to: a shape's elements, or an element's children, in which case `at` is
        relative to that element's from.
    at: (x, y, z) in voxels, where the case's west wall's outer face, the floor and the north wall's outer face meet
        at yaw 0.
    yaw: 0, 90, 180 or 270 degrees; the group is turned by rotationY about `at`. A positive rotationY carries +z
        toward +x, so +90 carries the lever, east of the case at yaw 0, to the north (-z), 180 to the west and 270
        to the south.
    foot_depth: the foot plate's thickness under the floor, over 0; the horizontal's sits on a girder's flange 0.2
        thick.
    heads: the four (x, z) of the foot's heads, from `at`, the horizontal's by default.
    case_tex: texture key painting the foot, walls, boss and lid. A key starting with "oak" lays the grain along
        the long side of every face (the texture's u is taken to run along the grain, a face longer in v turned 90).
    wall: the walls' thickness, over 0 and at most MAX_WALL (0.3); the case's outside size stays. The dials are
        drawn at 0.6 across where the walls leave room, smaller where they do not, so the dials, bezel and needles
        stand inside the walls.
    lid: the lid's thickness, 0.1 or more; it stands on the walls' top.
    brass, dial, iron: texture keys of the knuckles, leaves, lock plate, bezel and hubs; of the dials; of the heads,
        keyhole, needles and lever.
    hang: the lever's arm hangs from the pin, its standing span mirrored through the pin's axis, for a driver below
        the pin; the hub, pin and every other part are unchanged.
    lever_hinge: the lid hinges on the lever's wall (east, at yaw 0) instead of the west wall, for a counter read from
        the west. The hinge parts, lock plate and keyhole are mirrored through the case's middle x and the two hinges
        move along z off the boss (to 0.05..0.95 and 2.05..2.95); CounterWallW stands only to the dials' top, with
        CounterLidLip, a child of the lid, filling the slot over it when the lid is shut; the boss and the lever's
        pin, hub and arm lie 0.2 lower, the boss's underside 0.38 below the floor, so `foot_depth` 0.4 or more keeps
        the boss above the foot's underside. The lid's free edge lies -x of its hinge, so the caller opens it with
        `lid_clip()`.
    name: the group's name; every part is named as the horizontal names it: CounterFoot, CounterWallW/E/N/S,
        CounterBoss, CounterLid with CounterLidKnuckle0/1, CounterLidLeaf0/1, CounterLock and CounterKeyhole,
        CounterKnuckle0..3, CounterLeaf0..3, CounterBezel, CounterDial0..3, CounterNeedle0..3, CounterHub0..3 and
        CounterLever with CounterLeverHub, CounterLeverArm and CounterPin. A part without a name in the horizontal
        is named after its parent (CounterFoot's heads CounterHead0..3, an octagon's CounterBossCross and
        CounterBossChamfer0..3).

    CounterNeedle0..3 are pivoted on their dial's centre and drawn at their zero, pointing east; CounterLever is
    pivoted on the pin's axis (rotationOrigin) and carries no rotation, the caller keys its rotationX from
    `lever_turns`. The lid turns about rotationZ, opened by `lid_clip` and shut by `lid_close_clip`.

    Raises ValueError for a yaw other than 0, 90, 180 or 270, a wall over MAX_WALL or not over 0, and a lid under 0.1.
    """
    if yaw not in (0, 90, 180, 270):
        raise ValueError("yaw %r is not 0, 90, 180 or 270" % (yaw,))
    if not 0.0 < wall <= MAX_WALL:
        raise ValueError("wall %r is not over 0 and at most %s" % (wall, MAX_WALL))
    if lid < 0.1:
        raise ValueError("lid %r is under 0.1" % (lid,))
    grain = case_tex.startswith("oak")
    drop = LEVER_DROP if lever_hinge else 0.0

    def add(parent, wf, wt, tex, nm, origin=None, rot=None, index=None):
        """Adds an element at the frame box wf..wt; `parent` is (element, its frame from)."""
        pel, pw = parent
        size = [b - a for a, b in zip(wf, wt)]
        loc = lambda w: _r4([w[i] - pw[i] for i in range(3)])
        el = OD([("name", nm), ("from", loc(wf)), ("to", loc(wt)), ("rotationOrigin", loc(origin or wf))])
        for axis, deg in (rot or {}).items():
            el["rotation" + axis] = float(deg)
        el["faces"] = _faces(size, tex, grain and tex == case_tex)
        kids = pel.setdefault("children", [])
        kids.insert(len(kids) if index is None else index, el)
        return el, tuple(wf)

    def octagon(parent, axis, centre, span, across, tex, nm, origin=None):
        """fallen's cross-and-chamfer octagon along `axis`, as the horizontal's builds it."""
        a, b = [i for i in range(3) if i != axis]
        ca, cb = centre
        h, s = across / 2.0, across / 4.0
        n = h - s

        def bx(lo_a, hi_a, lo_b, hi_b, k):
            f, t = [0.0] * 3, [0.0] * 3
            f[axis], t[axis] = span[0] + 0.01 * k, span[1] - 0.01 * k
            f[a], t[a], f[b], t[b] = lo_a, hi_a, lo_b, hi_b
            return f, t
        o = [0.0] * 3
        o[axis], o[a], o[b] = span[0], ca, cb
        head = add(parent, *bx(ca - h, ca + h, cb - s, cb + s, 0), tex, nm, origin=origin or o)
        add(head, *bx(ca - s, ca + s, cb - h, cb + h, 1), tex, nm + "Cross")
        for i, (sa, sb) in enumerate(((-1, 1), (-1, -1), (1, 1), (1, -1))):
            pa, pb = ca + sa * h, cb + sb * s
            f, t = bx(min(pa, pa - sa * n), max(pa, pa - sa * n), min(pb, pb + sb * 1.4 * n),
                      max(pb, pb + sb * 1.4 * n), 2)
            p = [0.0] * 3
            p[axis], p[a], p[b] = span[0], pa, pb
            add(head, f, t, tex, "%sChamfer%d" % (nm, i), origin=p,
                rot={"XYZ"[axis]: 45.0 * sa * sb * SENSE[axis]})
        return head

    g = OD([("name", name), ("from", _r4(at)), ("to", _r4(at)), ("rotationOrigin", _r4(at))])
    if yaw:
        g["rotationY"] = float(yaw)
    g["faces"] = _faces([0.0] * 3, case_tex, False)
    into.append(g)
    root = (g, (0.0, 0.0, 0.0))

    foot = add(root, [FOOT[0][0], -foot_depth, FOOT[1][0]], [FOOT[0][1], 0.0, FOOT[1][1]], case_tex, "CounterFoot")
    for j, (x, z) in enumerate(heads):
        add(foot, [x - 0.15, 0.0, z - 0.15], [x + 0.15, 0.2, z + 0.15], iron, "CounterHead%d" % j)
    (x0, x1), (z0, z1) = CASE_X, CASE_Z
    w, y0, y1 = wall, 0.0, RIM
    for tag, f, t in (("W", [x0, y0, z0], [x0 + w, DIAL_Y[1] if lever_hinge else y1, z1]), ("E", [x1 - w, y0, z0], [x1, y1, z1]),
                      ("N", [x0 + w, y0, z0], [x1 - w, y1, z0 + w]), ("S", [x0 + w, y0, z1 - w], [x1 - w, y1, z1])):
        add(root, f, t, case_tex, "CounterWall" + tag)
    py, pz = PIVOT[0] - drop, PIVOT[1]
    octagon(root, 0, (py, pz), (x1 - 0.02, LEVER_X[0] - BOSS_GAP), BOSS, case_tex, "CounterBoss")

    ax, ay = AXIS
    hinges, leaf_x, lock_x, key_x = HINGES, (ax + 0.04, x0 + 0.02), (x1, x1 + 0.07), (x1 + 0.06, x1 + 0.08)
    if lever_hinge:
        ax = x0 + x1 - ax
        hinges = tuple(h + d for h, d in zip(HINGES, HINGE_SHIFT))
        leaf_x, lock_x, key_x = (x1 - 0.02, ax - 0.04), (x0 - 0.07, x0), (x0 - 0.08, x0 - 0.06)
    lid_el = add(root, [x0, y1, z0], [x1, y1 + lid, z1], case_tex, "CounterLid", origin=[ax, ay, z0])
    n = 0
    for j, h in enumerate(hinges):
        for i in range(3):
            span = (h + KNUCKLE_L * i, h + KNUCKLE_L * (i + 1))
            on_lid = i == 1
            parent = lid_el if on_lid else root
            octagon(parent, 2, (ax, ay), span, KNUCKLE, brass,
                    "CounterLidKnuckle%d" % j if on_lid else "CounterKnuckle%d" % n)
            ys = (ay + 0.06, y1 + lid - 0.02) if on_lid else (ay - 0.28, ay - 0.06)
            add(parent, [leaf_x[0], ys[0], span[0]], [leaf_x[1], ys[1], span[1]], brass,
                "CounterLidLeaf%d" % j if on_lid else "CounterLeaf%d" % n)
            n += 0 if on_lid else 1
    add(lid_el, [lock_x[0], y1 - 0.35, LOCK_Z - 0.3], [lock_x[1], y1 + lid - 0.02, LOCK_Z + 0.3], brass, "CounterLock")
    add(lid_el, [key_x[0], y1 - 0.2, LOCK_Z - 0.04], [key_x[1], y1 - 0.05, LOCK_Z + 0.04], iron, "CounterKeyhole")
    if lever_hinge:
        add(lid_el, [x0, DIAL_Y[1], z0], [x0 + w, y1, z1], case_tex, "CounterLidLip")

    add(root, [x0 + w - BEZEL_IN, BEZEL_Y[0], z0 + w - BEZEL_IN], [x1 - w + BEZEL_IN, BEZEL_Y[1], z1 - w + BEZEL_IN],
        brass, "CounterBezel")
    cx = (x0 + x1) / 2.0
    d1 = DIAL_Y[1]
    across = min(DIAL, (DIALS[0] - z0 - w) / OCTAGON_REACH, 2.0 * (cx - x0 - w))
    for j, z in enumerate(DIALS):
        octagon(root, 1, (cx, z), DIAL_Y, across, dial, "CounterDial%d" % j)
        add(root, [cx - 0.03, d1 - 0.01, z - 0.03], [cx + 0.24, d1 + 0.025, z + 0.03], iron, "CounterNeedle%d" % j,
            origin=[cx, d1 - 0.01, z])
        add(root, [cx - 0.05, d1 + 0.01, z - 0.05], [cx + 0.05, d1 + 0.04, z + 0.05], brass, "CounterHub%d" % j)

    lx0, lx1 = LEVER_X
    lever = add(root, [lx0, py, pz], [lx0, py, pz], iron, "CounterLever")
    octagon(lever, 0, (py, pz), LEVER_X, HUB, iron, "CounterLeverHub")
    arm = (ARM[0] - drop, ARM[1] - drop)
    if hang:
        arm = (2 * py - arm[1], 2 * py - arm[0])
    add(lever, [lx0 + 0.03, arm[0], pz - THICK / 2], [lx1 - 0.03, arm[1], pz + THICK / 2], iron, "CounterLeverArm")
    octagon(lever, 0, (py, pz), (x1 - 0.08, lx1 - 0.05), PIN, iron, "CounterPin")
    return g


def _lid_animation(code: str, frames: int, first: float, last: float) -> dict:
    keys = [OD([("frame", f), ("elements", OD([("CounterLid", OD([("rotationX", 0.0), ("rotationY", 0.0),
                                                                  ("rotationZ", deg)]))]))])
            for f, deg in ((0, first), (frames - 1, last))]
    return OD([("name", code), ("code", code), ("quantityframes", frames), ("onActivityStopped", "Stop"),
               ("onAnimationEnd", "Hold"), ("keyframes", keys)])


def lid_clip(open_deg: float = 100.0, frames: int = 30, code: str = "counterlidopen") -> dict:
    """The animation that opens the counter's lid: CounterLid's rotationZ from 0 at frame 0 to `open_deg` degrees
    at the last frame of `frames`, stopped on Hold; no other element is keyed. Returns the dict for a shape's
    "animations"."""
    return _lid_animation(code, frames, 0.0, open_deg)


def lid_close_clip(open_deg: float = 100.0, frames: int = 30, code: str = "counterlidclosed") -> dict:
    """The animation that shuts the counter's lid: CounterLid's rotationZ from `open_deg` degrees at frame 0 to 0 at
    the last frame of `frames`, stopped on Hold; no other element is keyed. Returns the dict for a shape's
    "animations"."""
    return _lid_animation(code, frames, open_deg, 0.0)


def lever_turns(inside, sense, frames: int, step: float = 0.25, back: float = 12.0, limit: float = 120.0
                ) -> list[float]:
    """The counter lever's turn (degrees, the sense of its rotationX) at each of `frames` frames of a looping clip.

    inside: inside(deg, f) is True when the lever, turned `deg` from its rest (upright, or hanging), stands in the driving part at frame f.
    sense: sense(f) is +1.0 or -1.0, the way the driver pushes the lever at frame f.
    frames: the clip's frame count.
    step: the degrees the lever is advanced by a push, and the grain of every turn returned.
    back: the most degrees a frame the lever's spring brings it back toward 0.
    limit: the turn (degrees, either way) a push stops at.

    From upright the lever is pushed by `step` while `inside` holds at its turn, in the frame's `sense`; otherwise it
    returns toward 0 by at most `back` degrees and stops short of a turn at which `inside` holds. Two passes of the
    clip are walked and the second returned, so the turn at frame 0 follows from the last frame's. Returns a list of
    `frames` turns, 0.0 where the driver does not reach the lever.
    """
    deg, out = 0.0, []
    for k in list(range(frames)) * 2:
        sign = sense(k)
        if inside(deg, k):
            while abs(deg) < limit and inside(deg, k):
                deg += sign * step
        else:
            gone = 0.0
            while deg and gone < back:
                nxt = deg - math.copysign(min(step, abs(deg)), deg)
                if inside(nxt, k):
                    break
                deg, gone = nxt, gone + step
        out.append(deg)
    return out[frames:]
