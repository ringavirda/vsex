import numpy as np
import pytest

from vsshape import geom
from vsshape.shape import Shape

from conftest import shape_fixture


def rot_vec(rx, ry, rz, v):
    return (geom.rotate_by_xyz(rx, ry, rz) @ np.array([*v, 1.0]))[:3]


def test_rotation_convention_is_right_handed():
    np.testing.assert_allclose(rot_vec(0, 45, 0, (1, 0, 0)), (0.7071, 0, -0.7071), atol=1e-3)
    np.testing.assert_allclose(rot_vec(0, 0, -45, (0, 1, 0)), (0.7071, 0.7071, 0), atol=1e-3)
    np.testing.assert_allclose(rot_vec(45, 0, 0, (0, 1, 0)), (0, 0.7071, 0.7071), atol=1e-3)


def test_rotate_by_xyz_composes_x_after_y_after_z():
    m = geom.rotate_by_xyz(30, 40, 50)
    expected = geom.rotate_by_xyz(30, 0, 0) @ geom.rotate_by_xyz(0, 40, 0) @ geom.rotate_by_xyz(0, 0, 50)
    np.testing.assert_allclose(m, expected, atol=1e-9)


def test_child_coordinates_are_relative_to_parent_from():
    raw = {"elements": [{"name": "Lid", "from": [-12, 17, -12], "to": [4, 18, 4], "faces": {},
                         "children": [{"name": "Cube53", "from": [29, 0, 0], "to": [40, 1, 4],
                                       "faces": {"up": {"texture": "#a", "uv": [0, 0, 11, 4]}}}]}]}
    shape = Shape(raw)
    boxes = geom.element_boxes(shape)
    lo, hi = boxes["Lid/Cube53"]
    assert (round(lo[0]), round(hi[0])) == (17, 28)
    assert (round(lo[1]), round(hi[1])) == (17, 18)


def test_rotation_about_origin_pivots_the_far_edge():
    # a 1.4-long plate pivoted at (4,0,5) by +45 about y runs toward (5,0,4)
    raw = {"elements": [{"name": "P", "from": [4, 0, 5], "to": [5.4, 12, 6], "rotationOrigin": [4, 0, 5],
                         "rotationY": 45, "faces": {"up": {"texture": "#a", "uv": [0, 0, 1.4, 1]}}}]}
    shape = Shape(raw)
    m = geom.world_matrices(shape)["P"]
    c = geom.corners(m, shape.elements[0].size)
    far = c[4]  # x=size, y=0, z=0 corner
    np.testing.assert_allclose(far, (4 + 1.4 * 0.7071, 0, 5 - 1.4 * 0.7071), atol=1e-3)


def test_corner_index_bits():
    c = geom.corners(np.eye(4), np.array([2.0, 3.0, 5.0]))
    np.testing.assert_allclose(c[4], (2, 0, 0))
    np.testing.assert_allclose(c[2], (0, 3, 0))
    np.testing.assert_allclose(c[1], (0, 0, 5))


def test_touching_tolerance():
    a = (np.zeros(3), np.ones(3))
    assert geom.touching(a, (np.array([1.04, 0, 0]), np.array([2, 1, 1])))
    assert not geom.touching(a, (np.array([1.06, 0, 0]), np.array([2, 1, 1])))


def test_face_quads_of_a_unit_cube_have_outward_normals():
    raw = {"elements": [{"name": "C", "from": [0, 0, 0], "to": [1, 1, 1],
                         "faces": {f: {"texture": "#a", "uv": [0, 0, 1, 1]} for f in geom.FACES}}]}
    shape = Shape(raw)
    el = shape.elements[0]
    quads = geom.face_quads(el, np.eye(4))
    assert len(quads) == 6
    for q in quads:
        centre = q.pts.mean(axis=0)
        assert np.dot(q.normal, centre - 0.5) > 0.49


def test_owner_lathed_cylinder_chords_land_on_the_flats():
    shape = Shape.load(shape_fixture("item-lathed-cylinder.json"))
    boxes = geom.element_boxes(shape)
    lo, hi = boxes["Cylinder/Cube4/Cube2"]
    # the north-west chord spans from the west flat (x 4) to the north flat (z 4)
    assert abs(lo[0] - 4) < 0.05 and abs(lo[2] - 4) < 0.05


# position_uv: faces take their place in the block, u left to right as seen from outside, v down from the top, so
# two boxes' faces and a box's two sides at a corner run on. Mutation: the reversed axes read forward (-hi as lo).
def test_position_uv_runs_on_across_boxes_and_round_corners():
    assert [geom.position_uv(f, [0, 0, 0], [16, 16, 16]) for f in geom.FACES] == [[0, 0, 16, 16]] * 6
    assert geom.position_uv("north", [8, 13, 0], [16, 16, 16]) == [0, 0, 8, 3]
    assert geom.position_uv("north", [0, 13, 0], [8, 16, 16]) == [8, 0, 16, 3]
    assert geom.position_uv("south", [0, 3, 0], [8, 13, 16]) == [0, 3, 8, 13]
    assert geom.position_uv("east", [0, 0, 0], [16, 16, 4]) == [12, 0, 16, 16]
    assert geom.position_uv("west", [0, 0, 0], [16, 16, 4]) == [0, 0, 4, 16]
    assert geom.position_uv("up", [3, 0, 6], [13, 16, 16]) == [3, 6, 13, 16]
    assert geom.position_uv("down", [3, 0, 6], [13, 16, 16]) == [3, 6, 13, 16]
    assert geom.position_uv("north", [16, 16, 0], [20, 20, 16]) == [12, 12, 16, 16]


# position_uv: a face across a tile's edge has no rect inside the texture. Mutation: the ValueError removed.
def test_position_uv_refuses_a_face_across_a_tile():
    import pytest
    with pytest.raises(ValueError, match="north face 8..24 on axis x crosses a 16 tile"):
        geom.position_uv("north", [8, 0, 0], [24, 4, 4])


def _twins():
    face = {"up": {"texture": "#a", "uv": [0, 0, 4, 4]}}
    return Shape({"elements": [{"name": "Body", "from": [0, 0, 0], "to": [16, 1, 16], "faces": face, "children": [
        {"name": "Bulb", "from": [0, 0, 0], "to": [4, 1, 4], "faces": face},
        {"name": "Bulb", "from": [0, 0, 0], "to": [4, 1, 4], "rotationOrigin": [0, 0, 0], "rotationY": 45, "faces": face},
    ]}]})


def test_same_named_siblings_get_their_own_world_boxes():
    shape = _twins()
    flat, turned = [e for e in shape.walk() if e.name == "Bulb"]
    assert flat.path == "Body/Bulb" and turned.path == "Body/Bulb#2"
    boxes = geom.element_boxes(shape)
    assert boxes[flat.path][1][0] == pytest.approx(4)
    assert boxes[turned.path][1][0] == pytest.approx(4 * 1.4142, abs=1e-2)
