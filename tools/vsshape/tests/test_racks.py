import json
import math

import pytest

from vsshape.recipes.gears import PITCH, SPUR_TOOTH, spur_wheel, teeth_collisions
from vsshape.recipes.racks import pitch_line, rack, rack_travel
from vsshape.recipes.uvmap import UvMap
from vsshape.shape import Shape

# A 12-tooth pinion at the default pitch on the z axis through (20, 10), a rack under it along x.
PIN_AT = (20.0, 10.0)
LONG = dict(teeth=12, length=14.0 * PITCH)


def _rack(**kw):
    els: list = []
    rack(els, **{"teeth": 5, **kw})
    return Shape({"textures": {}, "elements": els})


def _leaf_boxes(sh, word):
    """The (from, to) world boxes of the leaves named starting `word`, in element order; a rack's group is at its origin
    and nothing is rotated, so a child's world box is its box moved by that origin."""
    org = sh.elements[0].frm
    return [(e.frm + org, e.to + org) for e in sh.leaves() if e.name.startswith(word)]


def _pair(theta, shift=0.0, pitch=None):
    """A 12-tooth pinion turned `theta` degrees, rolling on a rack whose pitch line touches its pitch circle, the rack
    moved rack_travel(12, theta) plus `shift` voxels from a gap under the pinion's lowest tooth."""
    p = PITCH if pitch is None else pitch
    pin: list = []
    spur_wheel(pin, teeth=12, pitch=pitch, phase=theta, axis=(0.0, 0.0), hub=(3.0, 2.4))
    els = [{"name": "Pin", "from": [*PIN_AT, 0.0], "to": [*PIN_AT, 0.0], "rotationOrigin": [*PIN_AT, 0.0],
            "children": pin}]
    rack(els, teeth=12, pitch=pitch, phase=rack_travel(12, theta, pitch) + p + shift, length=14.0 * p,
         origin=(PIN_AT[0] - 8.0 * p, pitch_line(PIN_AT[1], 12, pitch), 0.0))
    return Shape({"textures": {}, "elements": els})


def test_rack_teeth_stand_a_pitch_apart_along_the_bar():
    """On the z axis with the teeth toward -x, phase 0.3 and pitch 2.4 the five teeth's centres are 2.4 apart along z,
    the first 1.2 + 0.3 from the origin. Fails when a tooth's centre is placed at k * (pitch + 0.1) or when phase is
    not added."""
    sh = _rack(pitch=2.4, phase=0.3, axis="z", toward="-x", length=14.0, tooth_z=(0.6, 3.4), bar_z=(0.5, 3.5),
               origin=(1.0, 2.0, 3.0))
    centres = [(lo[2] + hi[2]) / 2.0 for lo, hi in _leaf_boxes(sh, "Tooth")]
    assert [round(c - 3.0, 4) for c in centres] == [round(1.2 + 0.3 + 2.4 * k, 4) for k in range(5)]


def test_rack_default_tooth_is_the_spurs_scaled_by_pitch():
    """At pitch 1.2 a tooth is 1.2 / PITCH of SPUR_TOOTH's width along the bar and stands that scaled addendum beyond
    the pitch line and dedendum behind it (the bar's face), the foot 0.1 into the bar. Fails when the default tooth
    is the unscaled SPUR_TOOTH."""
    sh = _rack(pitch=1.2, toward="+y", origin=(0.0, 5.0, 0.0))
    k = 1.2 / PITCH
    lo, hi = _leaf_boxes(sh, "Tooth01")[0]
    assert hi[0] - lo[0] == pytest.approx(SPUR_TOOTH["tooth_w"] * k, abs=1e-3)
    assert hi[1] == pytest.approx(5.0 + SPUR_TOOTH["addendum"] * k, abs=1e-3)
    assert lo[1] == pytest.approx(5.0 - SPUR_TOOTH["dedendum"] * k - 0.1, abs=1e-3)
    bar_lo, bar_hi = _leaf_boxes(sh, "Bar")[0]
    assert bar_hi[1] == pytest.approx(5.0 - SPUR_TOOTH["dedendum"] * k, abs=1e-3)


@pytest.mark.parametrize("side", (-1, 1))
def test_pitch_line_is_the_pinions_pitch_radius_from_its_axis(side):
    """pitch_line(10, 12, 2.0, side) is 10 + side * 12 * 2.0 / (2 pi), 3.82 from the axis, and a rack drawn there
    with its teeth toward the pinion has its tips that line's addendum, 0.4 * 2.0 / PITCH, nearer the axis. Fails when
    the helper returns the pitch diameter or the tip radius, or takes the wrong side."""
    r_p = 12 * 2.0 / (2.0 * math.pi)
    line = pitch_line(10.0, 12, 2.0, side=side)
    assert line == pytest.approx(10.0 + side * r_p)
    sh = _rack(pitch=2.0, toward="+y" if side < 0 else "-y", origin=(0.0, line, 0.0))
    boxes = _leaf_boxes(sh, "Tooth")
    tip = max(hi[1] for lo, hi in boxes) if side < 0 else min(lo[1] for lo, hi in boxes)
    assert abs(tip - 10.0) == pytest.approx(r_p - 0.4 * 2.0 / PITCH, abs=1e-3)


def test_rack_rolls_with_a_12_tooth_pinion_over_one_pitch():
    """The 12-tooth spur_wheel turned by theta and the rack moved rack_travel(12, theta), theta 0 to 30 degrees (one
    pitch) in 1.5 degree steps, never has a tooth of one inside a tooth of the other. Fails when rack_travel moves
    the rack half as far as the pinion's rim does (the teeth meet)."""
    for i in range(21):
        assert teeth_collisions(_pair(1.5 * i), "Pin", "Rack") == [], i * 1.5


def test_rack_half_a_pitch_out_of_phase_collides():
    """At the lowest-tooth gap of the roll, a rack slid half a pitch has its tooth under the pinion's tooth and the
    teeth intersect. Fails when the rack's teeth are drawn 1.0 shorter (the tips stop short of the pinion's)."""
    assert teeth_collisions(_pair(0.0, shift=0.5 * PITCH), "Pin", "Rack") != []


def test_rack_travel_is_the_arc_of_the_pitch_circle():
    """A pinion of 12 teeth at pitch 2.0 turned 30 degrees, one tooth, moves the rack one pitch, 2.0. Fails when
    the travel is taken from the teeth's count alone, or in degrees."""
    assert rack_travel(12, 30.0, 2.0) == pytest.approx(2.0)
    assert rack_travel(12, 30.0) == pytest.approx(PITCH)


@pytest.mark.parametrize("kw,match", (
    (dict(teeth=0), "teeth must be"),
    (dict(pitch=-1.0), "pitch must be"),
    (dict(addendum=0.0), "tooth_w, addendum"),
    (dict(tooth_w=2.0), "touch at their feet"),
    (dict(bar_thick=0.1), "bar_thick"),
    (dict(tooth_z=(3.4, 0.6)), "back < front"),
    (dict(tooth_z=(0.2, 3.4)), "outside bar_z"),
    (dict(phase=-0.9), "overhang"),
    (dict(length=9.0), "overhang"),
    (dict(toward="+x"), "along the bar"),
    (dict(axis="w"), "unknown axis"),
), ids=("teeth", "pitch", "addendum", "wide-teeth", "bar", "z", "tooth-z", "start", "end", "toward",
        "axis"))
def test_rack_refuses_each_bad_size(kw, match):
    """Each guard raises ValueError on an input only it rejects. Fails when
    that guard is removed (the rack is drawn, or a later guard raises instead)."""
    with pytest.raises(ValueError, match=match):
        _rack(**kw)


def test_rack_bar_z_back_before_front_is_its_own_guard():
    """bar_z=(3.5, 0.5) with tooth_z inside the other way round is refused for the bar's span, not the teeth's.
    Fails when the bar's span is not checked."""
    with pytest.raises(ValueError, match="back < front"):
        _rack(bar_z=(3.5, 0.5), tooth_z=(1.0, 2.0))


def test_pitch_line_refuses_a_bad_side_and_a_bad_count():
    """side 0 and teeth 0 are each a ValueError for their own message. Fails when the side check is removed (side 0
    returns the axis) and when the count check is removed."""
    with pytest.raises(ValueError, match="side must be"):
        pitch_line(0.0, 12, side=0)
    with pytest.raises(ValueError, match="teeth must be"):
        pitch_line(0.0, 0)
    with pytest.raises(ValueError, match="pitch over 0|teeth must be"):
        pitch_line(0.0, 12, pitch=0.0)


def test_rack_writes_the_same_bytes_twice():
    """Two runs with a UvMap of the fixed seed write the same bytes, every face of the bar, the teeth and their groups carrying uv. Fails when a tooth's uv is
    drawn from random.random()."""
    def draw():
        els: list = []
        rack(els, teeth=7, pitch=2.0, place=UvMap({"cast-iron1": "random"}).place)
        return json.dumps(els, indent=1)
    first = draw()
    assert draw() == first
    assert first.count('"uv"') == 6 * (7 + 3)
