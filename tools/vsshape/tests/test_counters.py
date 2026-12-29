"""The stroke counter recipe against the horizontal engine's copy.

tests/data/counters_horizontal.json holds the horizontal's Counter group, its counterlidopen clip, the keys of
CounterLever in the clip cycle and the crosshead's z per frame; tests/data/counters_fixture.py regenerates it.
"""
import itertools
import json
import math
import re
from pathlib import Path

import numpy as np
import pytest

from vsshape.recipes.counters import lever_turns, lid_clip, lid_close_clip, stroke_counter

REF = json.loads((Path(__file__).parent / "data" / "counters_horizontal.json").read_text())
AT = (2.4, 5.8, 36.0)
HEADS = ((2.65, 35.7), (3.3, 35.7), (3.75, 36.5), (3.75, 38.5))
HEADS_OFF = tuple((x - AT[0], z - AT[2]) for x, z in HEADS)


def flat(group, skip_root=True):
    """Every descendant of `group` in depth-first order as (name, world from, world to, world origin, rotations,
    face textures), parents' froms summed."""
    out = []

    def walk(el, pw):
        wf = [pw[i] + el["from"][i] for i in range(3)]
        wt = [pw[i] + el["to"][i] for i in range(3)]
        wo = [pw[i] + el["rotationOrigin"][i] for i in range(3)]
        rot = {k: el[k] for k in ("rotationX", "rotationY", "rotationZ") if k in el}
        out.append((el["name"], wf, wt, wo, rot, {f: v["texture"] for f, v in el["faces"].items()}))
        for c in el.get("children", []):
            walk(c, wf)

    for c in group.get("children", []):
        walk(c, group["from"])
    return out


def counter(**kw):
    into = []
    kw.setdefault("at", AT)
    return stroke_counter(into, **kw)


def test_matches_the_horizontals_counter():
    """Regenerate with tests/data/counters_fixture.py."""
    mine = flat(counter(foot_depth=0.2, heads=HEADS_OFF))
    ref = flat(REF["counter"])
    assert len(mine) == len(ref) == 107
    for m, r in zip(mine, ref):
        if not re.fullmatch(r"Cube\d+", r[0]):
            assert m[0] == r[0]
        for k in (1, 2, 3):
            assert m[k] == pytest.approx(r[k], abs=1e-4), (m[0], k)
        assert m[4] == r[4], m[0]
        assert m[5] == r[5], m[0]


def test_group_is_pivoted_on_at_and_lever_on_the_pin():
    g = counter(yaw=90)
    assert g["from"] == g["to"] == g["rotationOrigin"] == [2.4, 5.8, 36.0]
    assert g["rotationY"] == 90.0
    assert "rotationY" not in counter()
    lever = next(c for c in g["children"] if c["name"] == "CounterLever")
    assert not any(k.startswith("rotation") and k != "rotationOrigin" for k in lever)
    assert lever["rotationOrigin"] == [2.4, 0.3, 1.5]


def turned(box, yaw):
    """A frame-from-`at` box (lo, hi) after rotationY `yaw`: +z toward +x."""
    c, s = round(math.cos(math.radians(yaw))), round(math.sin(math.radians(yaw)))
    pts = [((x * c + z * s), y, (-x * s + z * c)) for x, y, z in itertools.product(*zip(*box))]
    return np.min(pts, axis=0), np.max(pts, axis=0)


@pytest.mark.parametrize("yaw", [90, 180, 270])
def test_yaw_turns_the_whole_group(yaw):
    base = flat(counter())
    spun = counter(yaw=yaw)
    assert spun["rotationY"] == yaw
    got = flat(spun)
    assert [e[0] for e in got] == [e[0] for e in base]
    for b, g in zip(base, got):
        assert g[1:3] == b[1:3]
    lever = next(e for e in base if e[0] == "CounterLeverArm")
    lo, hi = turned(([v - a for v, a in zip(lever[1], AT)], [v - a for v, a in zip(lever[2], AT)]), yaw)
    expect = {90: (lambda lo, hi: hi[2] < 0 and lo[0] > -0.2), 180: (lambda lo, hi: hi[0] < 0),
              270: (lambda lo, hi: lo[2] > 1.4)}[yaw]
    assert expect(lo, hi), (lo, hi)


def overlaps(flat_els):
    """The pairs of names whose boxes overlap by more than 1e-6 on every axis."""
    pairs = set()
    for a, b in itertools.combinations(flat_els, 2):
        if all(min(a[2][i], b[2][i]) - max(a[1][i], b[1][i]) > 1e-6 for i in range(3)):
            pairs.add((a[0], b[0]))
    return pairs


def test_oak_case_overlaps_nothing_the_cast_one_does_not():
    cast = overlaps(flat(counter()))
    oak_g = counter(case_tex="oak", wall=0.25, lid=0.3)
    oak = flat(oak_g)
    assert overlaps(oak) <= cast
    walls = {e[0]: e for e in oak if e[0].startswith("CounterWall")}
    inner = (walls["CounterWallW"][2][0], walls["CounterWallE"][1][0], walls["CounterWallN"][2][2],
             walls["CounterWallS"][1][2])
    assert inner == pytest.approx((AT[0] + 0.25, AT[0] + 1.1 - 0.25, AT[2] + 0.25, AT[2] + 3.0 - 0.25))
    for e in oak:
        if e[0].startswith("CounterDial") or e[0].startswith("CounterNeedle") or e[0].startswith("CounterHub"):
            assert e[1][0] >= inner[0] - 1e-6 and e[2][0] <= inner[1] + 1e-6, e[0]
            assert e[1][2] >= inner[2] - 1e-6 and e[2][2] <= inner[3] + 1e-6, e[0]
    assert next(e for e in oak if e[0] == "CounterLid")[2][1] == pytest.approx(AT[1] + 0.6 + 0.3)


def test_oak_grain_runs_along_the_long_side_and_uvs_repeat():
    first = counter(case_tex="oak", wall=0.25, lid=0.3)
    assert first == counter(case_tex="oak", wall=0.25, lid=0.3)
    for el in first["children"]:
        if el["name"] in ("CounterWallW", "CounterWallN", "CounterLid"):
            size = [b - a for a, b in zip(el["from"], el["to"])]
            for f, face in el["faces"].items():
                u0, v0, u1, v1 = face["uv"]
                assert (u0, v0) == (0.0, 0.0)
                assert u1 >= v1 - 1e-9, (el["name"], f)
                assert face.get("rotation", 0) in (0, 90)
    wall_w = next(e for e in first["children"] if e["name"] == "CounterWallW")
    assert wall_w["faces"]["east"].get("rotation") is None
    assert wall_w["faces"]["north"]["rotation"] == 90


@pytest.mark.parametrize("kw", [{"wall": 0.31}, {"wall": 0.0}, {"lid": 0.09}, {"yaw": 45}])
def test_refuses_what_does_not_fit(kw):
    with pytest.raises(ValueError):
        counter(**kw)


def tappet_inside():
    t = REF["tappet"]
    arm = np.stack(np.meshgrid(np.linspace(t["arm"][0], t["arm"][1], 28), np.linspace(-t["thick"] / 2, t["thick"] / 2, 7),
                               indexing="ij"), -1).reshape(-1, 2) + np.array([0.0, t["pivot"][1]])
    zc = REF["crosshead_z"]

    def inside(deg, f):
        a = math.radians(deg)
        py, pz = t["pivot"]
        dy, dz = arm[:, 0] - py, arm[:, 1] - pz
        y, z = py + dy * math.cos(a) - dz * math.sin(a), pz + dy * math.sin(a) + dz * math.cos(a)
        u = np.abs(z - zc[f])
        low = np.interp(u, [0.0, t["knee"][0], t["end"][0]], [t["apex"], t["knee"][1], t["end"][1]])
        return bool(np.any((u < t["end"][0]) & (y > low) & (y < t["end"][1])))

    return inside


def test_lever_turns_reproduce_the_horizontals_keys():
    """Regenerate the keys with tests/data/counters_fixture.py."""
    zc, n = REF["crosshead_z"], len(REF["crosshead_z"])
    sense = lambda f: 1.0 if zc[(f + 1) % n] - zc[f - 1] >= 0 else -1.0
    got = lever_turns(tappet_inside(), sense, n, step=REF["step"], back=REF["back"])
    assert got == REF["lever_keys"]
    assert max(got) > 40 and min(got) < -40


def test_lever_turns_spring_returns_at_the_back_rate_and_stops_at_the_limit():
    assert lever_turns(lambda deg, f: False, lambda f: 1.0, 5) == [0.0] * 5
    push = lambda deg, f: f == 0
    assert lever_turns(push, lambda f: 1.0, 6, limit=30.0) == [30.0, 18.0, 6.0, 0.0, 0.0, 0.0]
    assert lever_turns(push, lambda f: -1.0, 3, limit=10.0, back=4.0) == [-10.0, -6.0, -2.0]


def test_lid_clip_matches_the_horizontals():
    assert lid_clip() == REF["lid_clip"]
    assert json.loads(json.dumps(lid_clip(80.0, 10, "lid")))["keyframes"][1] == {
        "frame": 9, "elements": {"CounterLid": {"rotationX": 0.0, "rotationY": 0.0, "rotationZ": 80.0}}}


# lid_close_clip: the shut clip starts at the open clip's last pose. Mutation: first key set to 0.0.
def test_lid_close_clip_starts_where_the_open_clip_ends_and_ends_where_it_starts():
    opened, shut = lid_clip(80.0, 12), lid_close_clip(80.0, 12)
    assert shut["keyframes"][0]["elements"] == opened["keyframes"][-1]["elements"]
    assert shut["keyframes"][-1]["elements"] == opened["keyframes"][0]["elements"]


# lid_close_clip: the open angle it is given is the angle it starts from. Mutation: open_deg ignored, 100 used.
def test_lid_close_clip_takes_the_open_angle_it_is_given():
    assert lid_close_clip(80.0)["keyframes"][0]["elements"]["CounterLid"]["rotationZ"] == 80.0


# lid_close_clip: the frame count matches the open clip's. Mutation: quantityframes given frames + 1.
def test_lid_close_clip_has_the_open_clips_frame_count():
    shut, opened = lid_close_clip(), lid_clip()
    assert shut["quantityframes"] == opened["quantityframes"] == 30
    assert shut["keyframes"][-1]["frame"] == 29


# lid_close_clip: the clip ends on Hold. Mutation: onAnimationEnd "Hold" changed to "Stop" in _lid_animation.
def test_lid_close_clip_ends_on_hold_and_keys_only_the_lid():
    shut = lid_close_clip()
    assert shut["onAnimationEnd"] == "Hold"
    assert all(set(kf["elements"]) == {"CounterLid"} for kf in shut["keyframes"])


def test_hanging_lever_mirrors_the_arm_through_the_pin_and_changes_nothing_else():
    stand, hung = flat(counter()), flat(counter(hang=True))
    assert [m[0] for m in hung] == [s[0] for s in stand]
    for m, s in zip(hung, stand):
        if m[0] == "CounterLeverArm":
            assert (m[1][1], m[2][1]) == pytest.approx((AT[1] - 0.85, AT[1] + 0.5), abs=1e-4)
            assert (m[1][0], m[1][2], m[2][0], m[2][2]) == pytest.approx((s[1][0], s[1][2], s[2][0], s[2][2]), abs=1e-4)
        else:
            assert m == s


def test_lever_hinge_moves_the_hinge_to_the_lever_wall_and_changes_nothing_else():
    base, hinged = flat(counter()), flat(counter(lever_hinge=True))
    drop = ("CounterBoss", "CounterLever", "CounterPin")
    along = {"CounterKnuckle0": -0.25, "CounterKnuckle1": -0.25, "CounterLeaf0": -0.25, "CounterLeaf1": -0.25,
             "CounterLidKnuckle0": -0.25, "CounterLidLeaf0": -0.25, "CounterKnuckle2": 0.25, "CounterKnuckle3": 0.25,
             "CounterLeaf2": 0.25, "CounterLeaf3": 0.25, "CounterLidKnuckle1": 0.25, "CounterLidLeaf1": 0.25}
    mirrored = set(along) | {"CounterLock", "CounterKeyhole"}
    got = {e[0]: e for e in hinged}
    assert [e[0] for e in hinged if e[0] != "CounterLidLip"] == [e[0] for e in base]
    x = lambda v: v - AT[0]
    for b in base:
        h = got[b[0]]
        name = b[0]
        if name == "CounterLid":
            assert h[3][0] - AT[0] == pytest.approx(1.21)
            assert h[1:3] == b[1:3] and h[3][1:] == b[3][1:]
        elif name in mirrored:
            assert (x(h[1][0]), x(h[2][0])) == pytest.approx((1.1 - x(b[2][0]), 1.1 - x(b[1][0])), abs=1e-4), name
            assert (h[1][2], h[2][2]) == pytest.approx((b[1][2] + along.get(name, 0.0), b[2][2] + along.get(name, 0.0)),
                                                       abs=1e-4), name
            assert (h[1][1], h[2][1]) == pytest.approx((b[1][1], b[2][1]), abs=1e-4), name
        elif re.fullmatch(r"(Counter(?:Lid)?Knuckle\d)(?:Cross|Chamfer\d)", name):
            dz = along[re.match(r"Counter(?:Lid)?Knuckle\d", name).group()]
            assert (h[1][2], h[2][2]) == pytest.approx((b[1][2] + dz, b[2][2] + dz), abs=1e-4), name
            assert h[1][1:2] == b[1][1:2] and h[2][1:2] == b[2][1:2]
        elif name == "CounterWallW":
            assert h[2][1] - AT[1] == pytest.approx(0.54, abs=1e-4)
            assert h[1] == b[1]
            assert (h[2][0], h[2][2]) == pytest.approx((b[2][0], b[2][2]), abs=1e-4)
        elif name.startswith(drop):
            assert [v - 0.2 for v in (b[1][1], b[2][1], b[3][1])] == pytest.approx((h[1][1], h[2][1], h[3][1]), abs=1e-4)
            assert (h[1][0], h[1][2], h[2][0], h[2][2]) == pytest.approx((b[1][0], b[1][2], b[2][0], b[2][2]), abs=1e-4)
        else:
            assert h == b, name
    lip = got["CounterLidLip"]
    assert [v - a for v, a in zip(lip[1], AT)] == pytest.approx([0.0, 0.54, 0.0], abs=1e-4)
    assert [v - a for v, a in zip(lip[2], AT)] == pytest.approx([0.12, 0.6, 3.0], abs=1e-4)
    assert len(hinged) == len(base) + 1
