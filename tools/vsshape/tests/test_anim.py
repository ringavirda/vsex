import json

import numpy as np
import pytest

from vsshape import anim
from vsshape.shape import Shape

from conftest import shape_fixture


WATT = shape_fixture("machine-pipe-megablock-engine-watt-improved.json")


def _piston_keyframes(shape: Shape, clip_name: str) -> list[dict]:
    """Raw keyframe entries of `clip_name` that name the Piston element, in file order."""
    kfs = anim.clip(shape, clip_name)["keyframes"]
    return [kf for kf in kfs if "Piston" in kf.get("elements", {})]


def test_pose_at_reproduces_authored_offsets():
    shape = Shape.load(WATT)
    kfs = _piston_keyframes(shape, "cyclepump")
    assert len(kfs) >= 2
    first, second = kfs[0], kfs[1]
    first_y = first["elements"]["Piston"].get("offsetY", 0.0)
    second_y = second["elements"]["Piston"].get("offsetY", 0.0)

    pose_first = anim.pose_at(shape, "cyclepump", first["frame"])["Piston"]
    np.testing.assert_allclose(pose_first.offset[1], first_y, atol=1e-6)

    pose_second = anim.pose_at(shape, "cyclepump", second["frame"])["Piston"]
    np.testing.assert_allclose(pose_second.offset[1], second_y, atol=1e-6)

    mid_frame = (first["frame"] + second["frame"]) / 2
    pose_mid = anim.pose_at(shape, "cyclepump", mid_frame)["Piston"]
    np.testing.assert_allclose(pose_mid.offset[1], (first_y + second_y) / 2, atol=1e-6)


def test_keyframed_names_contains_piston():
    shape = Shape.load(WATT)
    assert "Piston" in anim.keyframed_names(shape, "cyclepump")


def test_missing_clip_raises_with_available_names():
    shape = Shape.load(WATT)
    with pytest.raises(KeyError) as exc:
        anim.clip(shape, "no-such-clip")
    message = str(exc.value)
    assert "cyclepump" in message


def test_wraparound_interpolation():
    # Two keyframes on a 60-frame clip: frame 45 is halfway between the frame-30 value
    # (wrapping forward past quantityframes) and the frame-0 value.
    raw = {
        "elements": [{"name": "Arm", "from": [0, 0, 0], "to": [1, 1, 1], "faces": {}}],
        "animations": [
            {
                "code": "spin",
                "quantityframes": 60,
                "onAnimationEnd": "Repeat",
                "keyframes": [
                    {"frame": 0, "elements": {"Arm": {"offsetY": 0.0}}},
                    {"frame": 30, "elements": {"Arm": {"offsetY": 10.0}}},
                ],
            }
        ],
    }
    shape = Shape(raw)
    pose = anim.pose_at(shape, "spin", 45)["Arm"]
    # prev = frame 30 (value 10), next = frame 0 wrapped to 60 (value 0), span 30, t = 0.5
    np.testing.assert_allclose(pose.offset[1], 5.0, atol=1e-6)


def test_resolved_raises_on_a_group_with_a_missing_component(strict_groups):
    """Mutation: fill the omitted component with the rest value again in anim.resolved."""
    keys = [{"frame": 0, "elements": {"A": {"stretchZ": 1.0}}}, {"frame": 2, "elements": {"A": {"stretchZ": 1.5}}}]
    with pytest.raises(ValueError, match="stretchZ"):
        anim.resolved(keys, 4, "A", 1)
