import json
import math

import numpy as np
import pytest

from vsshape import geom
from vsshape.recipes.gears import teeth_collisions
from vsshape.recipes.uvmap import UvMap
from vsshape.recipes.worms import worm, worm_mesh, worm_pitch_r, worm_wheel
from vsshape.shape import Shape

# The ladle's tilt drive: a 48-tooth wheel at an axial pitch of 1.5 and its worm, 3.7 across the root, 0.95 deep.
LADLE = dict(pitch=1.5, root_across=3.7, depth=0.95)


def _worm(**kw):
    els: list = []
    worm(els, **{"length": 9.0, **LADLE, **kw})
    return Shape({"textures": {}, "elements": els})


def _plates(sh):
    """(world matrix, element) of each thread plate."""
    mats = geom.world_matrices(sh)
    return [(mats[e.path], e) for e in sh.leaves() if "/Thread/" in e.path]


def _centre(m, el):
    return (m @ np.array([*(el.size / 2.0), 1.0]))[:3]


def _pair(theta, teeth=48, starts=1, shift=0.0):
    """A worm along x over a wheel on the z axis through (0, 0), its axis worm_mesh's distance up y in the plane of the
    wheel's teeth's middle (z 2.0). The worm is turned `theta` and the wheel theta * starts / teeth; at theta 0 the
    thread's gap faces the wheel's first tooth, unless the worm is slid `shift` along its axis."""
    lead = starts * LADLE["pitch"]
    dist, turn = worm_mesh(teeth, LADLE["pitch"], root_across=LADLE["root_across"], depth=LADLE["depth"],
                           starts=starts, degrees=theta)
    # the radial at 90 deg about +x points down -y, to the wheel; the thread crosses it lead / 4 along the axis
    x0 = -lead / 4.0 - LADLE["pitch"] / 2.0 - 3.0 * LADLE["pitch"] + shift
    els: list = []
    worm_wheel(els, teeth=teeth, starts=starts, phase=turn, axis=(0.0, 0.0), arms=0, hub=(4.0, 3.0), name="Wheel",
               **LADLE)
    worm(els, length=6.0 * LADLE["pitch"], starts=starts, phase=theta, axis="x", origin=(x0, dist, 2.0), **LADLE)
    return Shape({"textures": {}, "elements": els})


@pytest.mark.parametrize("axis", ("x", "y", "z"))
def test_worm_thread_crosses_a_line_along_its_axis_once_a_pitch(axis):
    """A two-start worm at pitch 1.5 on each axis: the plates whose middles share an angle about the axis stand
    exactly 1.5 apart along it. Fails when start s
    stands s * pitch * 0.9 along, or when the lead is taken as the pitch alone (the starts coincide)."""
    sh = _worm(starts=2, axis=axis, origin=(1.0, 2.0, 3.0), phase=10.0)
    ai = "xyz".index(axis)
    by_angle: dict = {}
    for m, el in _plates(sh):
        c = _centre(m, el) - np.array([1.0, 2.0, 3.0])
        radial = np.delete(c, ai)
        by_angle.setdefault(round(math.degrees(math.atan2(*radial)) % 360.0, 1), []).append(c[ai])
    gaps = [b - a for zs in by_angle.values() for a, b in zip(sorted(zs), sorted(zs)[1:])]
    assert len(gaps) > 8
    assert gaps == pytest.approx([1.5] * len(gaps), abs=2e-4)


@pytest.mark.parametrize("kw", (dict(), dict(starts=2), dict(pitch=1.944, root_across=2.0, depth=0.7)),
                         ids=("ladle", "two-start", "bending"))
def test_worm_thread_has_no_gap_along_its_helix(kw):
    """Points 0.01 apart along the helix of start 0 at the root, the pitch radius and the crest, at the thread's
    middle and 0.4 of its thickness either side, from a pitch past the first plate's middle to a pitch short of the
    last's, are each inside a plate, but for runs no longer than 0.02. Fails when a plate's width reaches the arc to its neighbour at the root
    instead of the crest, and when it reaches half that arc."""
    p = {**LADLE, **kw}
    starts = p.pop("starts", 1)
    sh = _worm(starts=starts, phase=17.0, **p)
    lead, r_root = starts * p["pitch"], p["root_across"] / 2.0
    plates = _plates(sh)
    invs = np.array([np.linalg.inv(m) for m, _ in plates])
    sizes = np.array([el.size for _, el in plates])
    zs = [_centre(m, el)[2] for m, el in plates]
    lo, hi = min(zs) + p["pitch"], max(zs) - p["pitch"]
    assert hi - lo > lead
    thick = 0.4 * p["pitch"]
    for r in (r_root + 0.02, worm_pitch_r(p["root_across"], p["depth"]), r_root + p["depth"] - 0.02):
        step = 0.01 / math.hypot(r, lead / (2.0 * math.pi))
        a = np.arange(lo, hi, step * lead / (2.0 * math.pi)) * 2.0 * math.pi / lead + math.radians(17.0)
        for dz in (-0.4 * thick, 0.0, 0.4 * thick):
            pts = np.stack([-r * np.sin(a), r * np.cos(a), (a - math.radians(17.0)) * lead / (2.0 * math.pi) + dz,
                            np.ones_like(a)], axis=1)
            local = np.einsum("pij,nj->pni", invs, pts)[:, :, :3]
            inside = np.any(np.all((local >= -1e-9) & (local <= sizes[:, None, :] + 1e-9), axis=2), axis=0)
            run = longest = 0
            for hit in inside:
                run = 0 if hit else run + 1
                longest = max(longest, run)
            assert longest * 0.01 <= 0.02, (r, dz, longest)


@pytest.mark.parametrize("across,bars", ((6.0, 8), (12.0, 8), (5.99, 4), (2.0, 4)))
def test_worm_core_is_16_sided_at_6_across_and_8_under(across, bars):
    """A core 6 or more across its flats is half of 16 bars, turned 22.5 deg apart; under 6, half of 8, 45 apart;
    each bar reaches the flats, root_across / 2 from the axis. Fails when the side count is read from the crest's
    width (5.99 across the root has a crest over 6), and when every core is drawn 8-sided."""
    sh = _worm(root_across=across, depth=0.7, pitch=1.944, plates=24)
    core = [e for e in sh.leaves() if "/Core/" in e.path]
    assert len(core) == bars
    assert sorted(abs(e.rot[2]) for e in core) == pytest.approx(sorted(180.0 * k / bars for k in range(bars)))
    assert all(e.size[0] == pytest.approx(across, abs=1e-3) for e in core)
    assert all(e.size[1] == pytest.approx(across * math.tan(math.pi / (2 * bars)), abs=1e-3) for e in core)


def test_worm_core_false_draws_the_thread_alone():
    """core=False leaves no Core group and the same plates. Fails when the flag is not read."""
    with_core, alone = _worm(), _worm(core=False)
    assert not [e for e in alone.leaves() if "/Core/" in e.path]
    assert len(_plates(alone)) == len(_plates(with_core)) > 0


@pytest.mark.parametrize("starts", (1, 2))
def test_worm_and_wheel_turn_together_without_collision_over_one_tooth(starts):
    """The ladle's 48-tooth wheel and its worm (and a two-start pair), the worm turned theta and the wheel
    theta * starts / teeth, over one tooth (360 / starts of the worm) in 24 steps: no tooth of the wheel lies inside
    a thread plate. Fails when the wheel turns theta / teeth whatever the starts, when its teeth are tilted the
    other hand, and when worm_mesh's distance drops the worm's pitch radius for its root."""
    for i in range(25):
        assert teeth_collisions(_pair(360.0 / starts * i / 24.0, starts=starts), "Wheel", "Worm", samples=5) == [], i


def test_worm_half_a_pitch_out_of_phase_collides():
    """The same pair with the worm slid half a pitch along its axis has a thread plate inside the wheel's first
    tooth. Fails when the plates stop at the root (the thread stands no depth proud of it)."""
    hits = teeth_collisions(_pair(0.0, shift=0.5 * LADLE["pitch"]), "Wheel", "Worm", samples=5)
    assert any(a.endswith("WheelTooth01") for a, _ in hits)


def test_worm_mesh_is_the_pitch_radii_and_the_starts_over_the_teeth():
    """worm_mesh(48, 1.5, root 3.7, depth 0.95, 2 starts, 90 deg) is (2.325 + 48 * 1.5 / 2 pi, 3.75). Fails when the
    turn ignores the starts or the distance takes the crest for the pitch radius."""
    dist, turn = worm_mesh(48, 1.5, root_across=3.7, depth=0.95, starts=2, degrees=90.0)
    assert dist == pytest.approx(2.325 + 72.0 / (2.0 * math.pi))
    assert turn == pytest.approx(3.75)


def test_worm_wheel_teeth_lean_at_the_lead_angle():
    """Each wheel tooth's long side across the face leans atan(lead / (2 pi r_pitch)) off the wheel's axis, along the
    tooth's turn, and its middle stays where the spur's is. Fails when the tilt is taken at the root."""
    els: list = []
    worm_wheel(els, teeth=48, starts=2, axis=(0.0, 0.0), **LADLE)
    sh = Shape({"textures": {}, "elements": els})
    mats = geom.world_matrices(sh)
    lean = math.atan2(3.0, 2.0 * math.pi * 2.325)
    for e in [e for e in sh.leaves() if "Tooth" in e.name][:5]:
        face = mats[e.path][:3, 2]
        assert math.acos(abs(face[2])) == pytest.approx(lean, abs=1e-4)


@pytest.mark.parametrize("call,match", (
    (lambda: _worm(starts=0), "starts must be"),
    (lambda: _worm(pitch=0.0), "pitch must be"),
    (lambda: _worm(root_across=0.0), "root_across must be"),
    (lambda: _worm(depth=-0.1), "depth must be"),
    (lambda: _worm(length=-1.0), "length must be"),
    (lambda: _worm(thread=0.0), "thread must be"),
    (lambda: _worm(thread=1.5), "fills the pitch"),
    (lambda: _worm(plates=2), "plates must be"),
    (lambda: _worm(plates=3), "too few to seat"),
    (lambda: _worm(length=0.7), "holds no plate"),
    (lambda: _worm(axis="w"), "unknown axis"),
    (lambda: worm_mesh(2, 1.5, root_across=3.7, depth=0.95), "teeth must be"),
    (lambda: worm_mesh(48, 1.5, root_across=3.7, depth=0.95, starts=0), "starts must be"),
    (lambda: worm_wheel([], teeth=48, starts=0, **LADLE), "starts must be"),
    (lambda: worm_wheel([], teeth=48, pitch_r=11.0, **LADLE), "pitch_r is not taken"),
    (lambda: worm_wheel([], teeth=48, addendum=0.48, **LADLE), "reach the worm's root"),
    (lambda: worm_wheel([], teeth=48, dedendum=0.47, **LADLE), "meets the worm's crest"),
), ids=("starts", "pitch", "root", "depth", "length", "thread", "thread-pitch", "plates", "seat", "short", "axis",
        "mesh-teeth", "mesh-starts", "wheel-starts", "wheel-pitch-r", "wheel-tips", "wheel-rim"))
def test_worm_refuses_each_bad_size(call, match):
    """Each guard raises ValueError on an input only it rejects. Fails when that guard is removed (the part is
    drawn, or a later guard raises instead)."""
    with pytest.raises(ValueError, match=match):
        call()


def test_worm_and_wheel_write_the_same_bytes_twice():
    """Two runs with UvMaps of the fixed seed write the same bytes, every face carrying uv. Fails when a plate's uv
    is drawn from random.random()."""
    def draw():
        els: list = []
        uv = UvMap({"cast-iron1": "random"})
        worm(els, length=9.0, place=uv.place, **LADLE)
        worm_wheel(els, teeth=12, arms=0, hub=(2.0, 1.6), place=uv.place, name="Wheel", **LADLE)
        return json.dumps(els, indent=1)
    first = draw()
    assert draw() == first
    assert first.count('"uv"') == first.count('"texture"') > 0
