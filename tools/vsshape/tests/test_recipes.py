import math
from pathlib import Path

import numpy as np
import pytest

from vsshape import geom
from vsshape.shape import Shape
from vsshape.recipes.core import Builder, split_oversize
from vsshape.recipes.plates import rotated_plate
from vsshape.recipes.rings import ring
from vsshape.recipes.pipes import tube, flange, AXES, axis_letter, _plane_axes
from vsshape.recipes.shafts import shaft, socket
from vsshape.recipes.gears import gear
from vsshape.recipes.cranks import crank

AXIS_LETTERS = ("x", "y", "z")


def _axis_index(axis: str) -> int:
    return AXES.index(axis_letter(axis))


def _all_leaf_boxes(builder: Builder):
    shape = builder.to_shape()
    return shape, geom.element_boxes(shape)


def _long_edge_and_midpoint(shape, path, size):
    """The long in-plane edge of a rotated plate: the edge not parallel to the plate's rotation
    axis (the depth dimension), together with its midpoint."""
    mats = geom.world_matrices(shape)
    c = geom.corners(mats[path], size)
    best = None
    for i in range(8):
        for j in range(i + 1, 8):
            if bin(i ^ j).count("1") != 1:
                continue  # only edges (single-bit corner index difference)
            length = np.linalg.norm(c[i] - c[j])
            if best is None or length > best[0]:
                best = (length, c[i], c[j])
    return best[1], best[2]


# ---------------------------------------------------------------------------
# ring
# ---------------------------------------------------------------------------

@pytest.mark.parametrize("axis", AXIS_LETTERS)
def test_ring_is_tangent_hollow_and_closed(axis):
    b = Builder({"a": "x"})
    g = b.group("G")
    centre = np.array([8.0, 8.0, 8.0])
    diameter, length, wall = 8.0, 6.0, 1.0
    ring(g, "R", centre, axis, diameter, length, "a", wall=wall)
    shape, boxes = _all_leaf_boxes(b)
    leaves = shape.leaves()
    assert len(leaves) == 8
    for e in leaves:
        assert np.all(e.size <= 16.0 + 1e-9)

    d = _axis_index(axis)
    p, q = _plane_axes(axis)
    r = diameter / 2.0
    flat = diameter * math.tan(math.radians(22.5))
    for e in leaves:
        if not e.is_rotated():
            continue
        p1, p2 = _long_edge_and_midpoint(shape, e.path, e.size)
        edge = p2 - p1
        # drop the component along the drum axis: that dimension is the plate's length, not width
        edge2 = edge.copy()
        edge2[d] = 0.0
        if np.linalg.norm(edge2) < 1e-6:
            continue
        mid = (p1 + p2) / 2.0
        radial = mid - centre
        radial[d] = 0.0
        radial_n = radial / np.linalg.norm(radial)
        edge_n = edge2 / np.linalg.norm(edge2)
        angle = math.degrees(math.acos(np.clip(abs(np.dot(edge_n, radial_n)), -1.0, 1.0)))
        assert angle > 85.0, f"{e.name} not tangent: {angle}"

    # bore is hollow: sample points along the axis line hit nothing
    lo_ax, hi_ax = centre[d] - length / 2.0 + 0.1, centre[d] + length / 2.0 - 0.1
    for t in np.linspace(lo_ax, hi_ax, 8):
        pt = centre.copy()
        pt[d] = t
        assert not any(np.all(pt >= lo - 1e-6) and np.all(pt <= hi + 1e-6) for lo, hi in boxes.values())


# ---------------------------------------------------------------------------
# gear
# ---------------------------------------------------------------------------

@pytest.mark.parametrize("axis", AXIS_LETTERS)
@pytest.mark.parametrize("teeth", (12, 24))
def test_gear_teeth_touch_their_rims(axis, teeth):
    b = Builder({"a": "x"})
    g = b.group("G")
    centre = np.array([8.0, 8.0, 8.0])
    elements, keyframes = gear(g, "Gr", centre, axis, teeth, "a")
    shape, boxes = _all_leaf_boxes(b)
    leaves = shape.leaves()
    rims = [e for e in leaves if "Rim" in e.name]
    teeth_els = [e for e in leaves if "Tooth" in e.name]
    assert len(rims) == 8
    assert len(teeth_els) == teeth

    for tooth in teeth_els:
        rim = tooth.parent
        assert geom.touching(boxes[tooth.path], boxes[rim.path])

    d = _axis_index(axis)
    p, q = _plane_axes(axis)
    lo = np.min([b[0] for b in boxes.values()], axis=0)
    hi = np.max([b[1] for b in boxes.values()], axis=0)
    mid = (lo + hi) / 2.0
    assert abs(mid[p] - centre[p]) < 0.05
    assert abs(mid[q] - centre[q]) < 0.05


# ---------------------------------------------------------------------------
# tube + flange
# ---------------------------------------------------------------------------

@pytest.mark.parametrize("axis", AXIS_LETTERS)
def test_tube_and_flange_join_cleanly(axis):
    b = Builder({"a": "x"})
    g = b.group("G")
    face_centre = np.array([8.0, 8.0, 8.0])
    tube_els = tube(g, "T", face_centre, axis, 12.0, "a", outer=6.0, wall=1.0)
    flange_els = flange(g, "F", face_centre, axis, "a", outer=8.0, opening=6.0)
    shape, boxes = _all_leaf_boxes(b)

    tube_boxes = [boxes[e.path] for e in tube_els]
    flange_boxes = [boxes[e.path] for e in flange_els]
    # the flange's opening (6) equals the tube's outer (6): every tube wall touches some flange bar
    for tb in tube_boxes:
        assert any(geom.touching(tb, fb) for fb in flange_boxes)

    d = _axis_index(axis)
    for t in np.linspace(face_centre[d] + 0.5, face_centre[d] + 11.5, 6):
        pt = face_centre.copy()
        pt[d] = t
        assert not any(np.all(pt >= lo - 1e-6) and np.all(pt <= hi + 1e-6) for lo, hi in boxes.values())


# ---------------------------------------------------------------------------
# socket
# ---------------------------------------------------------------------------

@pytest.mark.parametrize("axis", ["x", "z"])
def test_socket_is_the_owner_housing_around_the_shaft(axis):
    b = Builder({"a": "x", "w": "y"})
    g = b.group("G")
    centre = np.array([8.0, 8.0, 8.0])
    elements = socket(g, "Sock", centre, axis, "a", "w")
    shape, boxes = _all_leaf_boxes(b)
    leaves = shape.leaves()
    assert len(leaves) == 14 and len(elements) == 14

    for e in leaves:
        eb = boxes[e.path]
        assert any(geom.touching(eb, ob) for other, ob in boxes.items() if other != e.path)

    lo = np.min([bx[0] for bx in boxes.values()], axis=0)
    hi = np.max([bx[1] for bx in boxes.values()], axis=0)
    d = _axis_index(axis)
    # 5 deep along the axis, centred on the shaft; base 8 below and cap 4 above the shaft centre
    assert abs((hi[d] - lo[d]) - 5.0) < 1e-6 and abs((lo[d] + hi[d]) / 2 - centre[d]) < 1e-6
    assert abs(lo[1] - (centre[1] - 8.0)) < 1e-6 and abs(hi[1] - (centre[1] + 4.0)) < 1e-6
    front = next(e for e in leaves if e.name.endswith("Cube13"))
    assert np.all(boxes[front.path][0] <= centre + 1e-6) and np.all(boxes[front.path][1] >= centre - 1e-6)
    # the two straps keep their slope: rotated about the shaft axis by the template's angles
    straps = [e for e in leaves if e.name.endswith(("Cube10", "Cube11"))]
    assert all(abs(abs(e.rot[d]) - 112.5) < 1e-6 or abs(abs(e.rot[d]) - 67.5) < 1e-6 for e in straps)


def test_socket_refuses_a_vertical_axis():
    b = Builder({"a": "x", "w": "y"})
    with pytest.raises(ValueError):
        socket(b.group("G"), "Sock", (8, 8, 8), "y", "a", "w")

# ---------------------------------------------------------------------------
# crank
# ---------------------------------------------------------------------------

@pytest.mark.parametrize("axis", AXIS_LETTERS)
def test_crank_pin_sits_between_the_webs(axis):
    b = Builder({"a": "x"})
    g = b.group("G")
    result = crank(g, "Ck", (8.0, 8.0, 8.0), axis, 3.0, 2.0, 4.0, 1.5, "a")
    shape, boxes = _all_leaf_boxes(b)
    leaves = shape.leaves()
    d = _axis_index(axis)

    web1_boxes = [boxes[e.path] for e in leaves if "Web1" in e.name]
    web2_boxes = [boxes[e.path] for e in leaves if "Web2" in e.name]
    web1_hi = max(box[1][d] for box in web1_boxes)
    web2_lo = min(box[0][d] for box in web2_boxes)
    web1_lo = min(box[0][d] for box in web1_boxes)
    web2_hi = max(box[1][d] for box in web2_boxes)

    lo, hi = result["rod_range"]
    assert lo >= web1_lo and hi <= web2_hi
    assert lo >= web1_hi - 0.05
    assert hi <= web2_lo + 0.05

    pin_box = boxes[[e for e in leaves if "Pin" in e.name][0].path]
    assert any(geom.touching(pin_box, wb) for wb in web1_boxes)
    assert any(geom.touching(pin_box, wb) for wb in web2_boxes)


# ---------------------------------------------------------------------------
# split_oversize
# ---------------------------------------------------------------------------

def test_split_oversize_cuts_every_axis_that_needs_it():
    b = Builder({"a": "x"})
    g = b.group("G")
    el = g.cube("Slab", [0.0, 0.0, 0.0], [47.0, 47.0, 2.0], "a")
    split_oversize([el])
    shape = b.to_shape()
    leaves = shape.leaves()
    assert len(leaves) > 1
    names = [e.name for e in leaves]
    assert len(names) == len(set(names))
    for e in leaves:
        assert np.all(e.size <= 16.0 + 1e-9)
        for face, spec in e.raw["faces"].items():
            ua, va = geom.FACE_UV_AXES[face]
            expected = (float(e.size[ua]), float(e.size[va]))
            got = tuple(spec["uv"][2:])
            assert abs(expected[0] - got[0]) < 0.01
            assert abs(expected[1] - got[1]) < 0.01


# ---------------------------------------------------------------------------
# Builder.write / round trip
# ---------------------------------------------------------------------------

def test_builder_write_round_trips_through_shape_load(tmp_path):
    b = Builder({"a": "x"})
    g = b.group("G")
    g.cube("C1", [0.0, 0.0, 0.0], [1.0, 1.0, 1.0], "a")
    g.cube("C2", [1.0, 0.0, 0.0], [2.0, 1.0, 1.0], "a")
    path = tmp_path / "out.json"
    b.write(path)

    text = path.read_text()
    assert "\t" in text

    loaded = Shape.load(path)
    leaves = loaded.leaves()
    names = [e.name for e in leaves]
    assert len(leaves) == 2
    assert len(names) == len(set(names))


def test_duplicate_name_raises():
    b = Builder({"a": "x"})
    g = b.group("G")
    g.cube("C1", [0.0, 0.0, 0.0], [1.0, 1.0, 1.0], "a")
    with pytest.raises(ValueError):
        g.cube("C1", [1.0, 0.0, 0.0], [2.0, 1.0, 1.0], "a")


def test_rotated_cube_without_origin_raises():
    b = Builder({"a": "x"})
    g = b.group("G")
    with pytest.raises(ValueError):
        g.cube("C1", [0.0, 0.0, 0.0], [1.0, 1.0, 1.0], "a", rotation=(0.0, 45.0, 0.0))


def test_rotated_plate_matches_the_known_geom_case():
    # from test_geom.test_rotation_about_origin_pivots_the_far_edge
    b = Builder({"a": "x"})
    g = b.group("G")
    el = rotated_plate(g, "P", (4.0, 0.0, 5.0), (1.0, 0.0, -1.0), (1.0, 0.0, 1.0), 1.4, 1.0, 0.0, 12.0, "y", "a")
    np.testing.assert_allclose(el.raw["from"], [4.0, 0.0, 5.0], atol=1e-6)
    np.testing.assert_allclose(el.raw["to"], [5.4, 12.0, 6.0], atol=1e-6)
    assert abs(el.raw["rotationY"] - 45.0) < 1e-6


def test_template_parts_under_an_offset_parent_land_where_asked():
    b = Builder({"a": "x", "w": "y"})
    g = b.group("Drive")
    root = g.cube("CrankShaft", (0.0, 17.0, 8.0), (0.0, 17.0, 8.0), "a", faces=(), origin=(0.0, 17.0, 8.0))
    gear(g, "Spur", (3.0, 17.0, 8.0), "x", 24, "a", parent=root)
    socket(g, "Sock", (10.0, 17.0, 8.0), "x", "a", "w", parent=root)
    shape, boxes = _all_leaf_boxes(b)
    spur = [bx for p, bx in boxes.items() if "Spur" in p]
    lo = np.min([bx[0] for bx in spur], axis=0)
    hi = np.max([bx[1] for bx in spur], axis=0)
    np.testing.assert_allclose((lo + hi) / 2, (3.0, 17.0, 8.0), atol=0.05)
    sock = [bx for p, bx in boxes.items() if "Sock" in p]
    lo = np.min([bx[0] for bx in sock], axis=0)
    hi = np.max([bx[1] for bx in sock], axis=0)
    assert abs((lo[0] + hi[0]) / 2 - 10.0) < 1e-6 and abs(lo[1] - 9.0) < 1e-6


# ---------------------------------------------------------------------------
# elbow, tee, sleeve, standard, gear mesh
# ---------------------------------------------------------------------------

def _open_faces(b: Builder, prefix: str, lo, hi):
    """Which of the six faces of the box lo..hi carry no wall from elements named with `prefix`."""
    shape, boxes = _all_leaf_boxes(b)
    walls = [bx for p, bx in boxes.items() if prefix in p]
    open_ = set()
    for axis in range(3):
        for sign, at in ((-1, lo[axis]), (1, hi[axis])):
            covered = any(abs((bx[0][axis] if sign < 0 else bx[1][axis]) - at) < 1e-6 and
                          (bx[1][axis] - bx[0][axis]) <= 1.0 + 1e-6 for bx in walls)
            if not covered:
                open_.add(("xyz"[axis], sign))
    return open_


def test_elbow_opens_exactly_the_two_signed_faces():
    from vsshape.recipes.pipes import elbow
    b = Builder({"a": "x"})
    g = b.group("G")
    elbow(g, "E", (8, 8, 8), "-y", "-z", "a")
    assert _open_faces(b, "E", (5, 5, 5), (11, 11, 11)) == {("y", -1), ("z", -1)}
    from vsshape.lints import run
    assert not [f for f in run(b.to_shape(), only={"zfight", "contacts"}) if f.level != "info"]


def test_tee_opens_the_run_and_the_branch_side():
    from vsshape.recipes.pipes import tee
    b = Builder({"a": "x"})
    g = b.group("G")
    tee(g, "T", (8, 8, 8), "y", "-x", "a")
    assert _open_faces(b, "T", (5, 5, 5), (11, 11, 11)) == {("y", -1), ("y", 1), ("x", -1)}
    from vsshape.lints import run
    assert not [f for f in run(b.to_shape(), only={"zfight"}) if f.level != "info"]


def test_sleeve_is_the_owner_port_dressing():
    from vsshape.recipes.pipes import sleeve, tube
    b = Builder({"c": "x", "w": "y"})
    g = b.group("G")
    tube(g, "Pipe", (16, 8, 8), "-x", 6, "c")
    sleeve(g, "Dress", (16, 8, 8), "-x", 4, "w")
    shape, boxes = _all_leaf_boxes(b)
    dress = [bx for p, bx in boxes.items() if "Dress" in p]
    lo = np.min([bx[0] for bx in dress], axis=0)
    hi = np.max([bx[1] for bx in dress], axis=0)
    np.testing.assert_allclose(lo, (12, 4, 4))
    np.testing.assert_allclose(hi, (16, 12, 12))


def test_standard_carries_two_shafts_without_flush_faces():
    from vsshape.recipes.standards import standard
    from vsshape.recipes.shafts import shaft
    from vsshape.lints import run
    b = Builder({"c": "x", "b": "y"})
    g = b.group("G")
    standard(g, "Std", (4.7, 7.7), (4.3, 12.7), 1.6, [(8.0, 8.0, 4.0), (17.8, 8.5, 4.0)], "c", "b", boss_out=(0.0, 1.0))
    shaft(g, "In", (0, 8, 8), "x", 10, "c")
    shaft(g, "Crank", (2, 17.8, 8.5), "x", 10, "c")
    shape, boxes = _all_leaf_boxes(b)
    findings = [f for f in run(shape, only={"zfight", "contacts", "sizes"}) if f.level != "info"]
    assert findings == []
    # every boss ring surrounds its shaft: the shaft centreline passes through the boss opening
    mats = geom.world_matrices(shape)
    for y, z in ((8.0, 8.0), (17.8, 8.5)):
        for x in np.linspace(4.8, 8.6, 5):
            hit = [e.path for e in shape.leaves() if "Boss" in e.name and geom.point_in_element((x, y, z), e, mats[e.path])]
            assert hit == []


def test_mesh_phase_leaves_no_tooth_collision():
    from vsshape.recipes.gears import gear, mesh_distance, mesh_phase, teeth_collisions
    import math
    b = Builder({"c": "x"})
    g = b.group("G")
    pinion_c = (3.0, 8.0, 8.0)
    d = mesh_distance(12, 24, 0.92)
    spur_c = (3.0, 8.0 + math.sqrt(d * d - 0.25), 8.5)   # a little off-axis, as in the pump
    gear(g, "Pin", pinion_c, "x", 12, "c", scale=0.92)
    phase = mesh_phase(pinion_c, 12, 0.0, spur_c, 24, "x", scale=0.92)
    gear(g, "Spur", spur_c, "x", 24, "c", scale=0.92, phase=phase)
    shape = b.to_shape()
    assert teeth_collisions(shape, "G/Pin", "G/Spur") == []
    # the unphased pair collides, which is what the phase exists to prevent
    b2 = Builder({"c": "x"})
    g2 = b2.group("G")
    gear(g2, "Pin", pinion_c, "x", 12, "c", scale=0.92)
    gear(g2, "Spur", spur_c, "x", 24, "c", scale=0.92)
    assert teeth_collisions(b2.to_shape(), "G/Pin", "G/Spur") != []


def test_wall_with_hole_flush_with_an_edge_leaves_no_degenerate_strip():
    from vsshape.recipes import core, pipes
    b = core.Builder({"t": "x"})
    g = b.group("G")
    # a 6-hole whose north edge lies on the plate's north edge: three strips, none of zero size
    out = pipes.wall_with_hole(g, "W", (12.0, 3.0, -30.4), (13.0, 13.0, -16.0), (12.5, 8.0, -27.4), 6.0, "x", "t")
    assert len(out) == 3
    for el in out:
        assert np.all(el.to - el.frm > 1e-9), el.name
    names = {el.name for el in out}
    assert "WN" not in names and {"WS", "WD", "WU"} <= names


def test_elbow_accepts_signed_plus_faces():
    from vsshape.recipes import core, pipes
    b = core.Builder({"t": "x"})
    g = b.group("G")
    out = pipes.elbow(g, "E", (8.0, 8.0, 8.0), "+x", "-y", "t", outer=4.0)
    names = {el.name for el in out}
    assert "EXHi" not in names and "EYLo" not in names, names      # the two named faces are open
    assert {"EXLo", "EYHi", "EZLo", "EZHi"} <= names
    import pytest
    with pytest.raises(ValueError):
        pipes.axis_letter("q")


def test_ring_hole_opens_one_flat_for_a_pipe():
    from vsshape.recipes import core, rings
    b = core.Builder({"t": "x"})
    g = b.group("G")
    out = rings.ring(g, "Tub", (24.0, 5.0, -18.7), "y", 10.0, 6.0, "t", holes=[("x", -1, 6.0, 4.0)])
    names = [el.name for el in out]
    # the west flat became strips around the opening; the other flats and the chords are unchanged
    assert not any(n == "TubW" for n in names)
    assert sum(1 for n in names if n.startswith("TubW")) >= 2
    assert {"TubE", "TubN", "TubS"} <= set(names)
    lo = min(el.frm[0] for el in out if el.name.startswith("TubW"))
    assert abs(lo - 19.0) < 1e-9
    import pytest
    with pytest.raises(ValueError):
        rings.ring(g, "Tub2", (24.0, 5.0, -6.0), "y", 10.0, 6.0, "t", holes=[("x", -1, 6.0, 6.0)])


# ---------------------------------------------------------------------------
# mitre wheel
# ---------------------------------------------------------------------------

FIXTURES = Path(__file__).with_name("fixtures")
# The bevel block's wheel (shape-review/mpenergy) and the planer's smallest, a wheel of pitch radius 1.2 on a 1.5
# screw.
MITRE_BLOCK = dict(teeth=24, pitch_r=7.05, face=1.5, apex=7.9, hub=(6.0, 4.8), eye=4.0, phase=3.75, addendum=0.75,
                   dedendum=0.85)
MITRE_SMALL = dict(teeth=8, pitch_r=1.2, face=0.5, apex=1.5, hub=(2.5, 2.0), hub_z=(-1.0, 0.3), eye=1.5, phase=11.25,
                   addendum=0.25, dedendum=0.3, arms=0, root_thick=0.4)


def _world_leaves(shape):
    mats = geom.world_matrices(shape)
    return [(e.path, geom.corners(mats[e.path], e.size)) for e in shape.leaves()]


def test_mitre_wheel_regenerates_the_proposed_block_wheel():
    """Fails when the recipe moves any box of the wheel drawn for the bevel block (e.g. the small tooth half's 0.05
    run into the large one dropped)."""
    from vsshape.recipes.gears import mitre_wheel
    els: list = []
    mitre_wheel(els, **MITRE_BLOCK)
    got = _world_leaves(Shape({"textures": {}, "elements": els}))
    want = _world_leaves(Shape.load(FIXTURES / "gearbevel-mitre-proposed.json"))
    assert len(got) == len(want) == 90
    for (gp, gc), (wp, wc) in zip(got, want):
        assert np.abs(gc - wc).max() < 1e-6, (gp, wp)


def test_mitre_wheel_spokes_reach_the_rim_inside_the_root_cone():
    """Fails when an arm stops short of the rim plates' inner face (e.g. arm_out None read as root_c - arm_z[1] -
    0.25 again, one box an arm, leaving each 0.94 to 1.04 short) or stands out through the root cone."""
    from vsshape.checks.barcheck import GAP, judge
    from vsshape.recipes.gears import mitre_wheel
    els: list = []
    mitre_wheel(els, **MITRE_BLOCK)
    sh = Shape({"textures": {}, "elements": els})
    ends = judge(sh)
    assert len(ends) == 2 * 18
    assert [(el.path, which) for el, _, which, gap, _, over, _ in ends if gap > GAP or over > GAP] == []
    mats = geom.world_matrices(sh)
    root_c = MITRE_BLOCK["apex"] - MITRE_BLOCK["dedendum"]
    for el in sh.leaves():
        if "Spoke" in el.name:
            c = geom.corners(mats[el.path], el.size)
            assert (np.hypot(c[:, 0] - 8.0, c[:, 1] - 8.0) + c[:, 2]).max() < root_c, el.path


def _mitre_pair(kw, turn_s, turn_e, c=8.0):
    """Two wheels as the bevel block sets them: the south face's and the east face's, apexes on the cell centre, each
    turned about its own axis by its angle."""
    from vsshape.recipes.gears import mitre_wheel

    def group(name, children, origin, rot):
        g = {"name": name, "from": [0.0] * 3, "to": [0.0] * 3, "rotationOrigin": list(origin), "children": children}
        g.update({"rotation" + k: v for k, v in rot.items()})
        return g
    faces = []
    for f, rot, turn in (("S", {}, turn_s), ("E", {"Y": 90.0}, turn_e)):
        els: list = []
        mitre_wheel(els, name=f, **kw)
        spin = group(f + "Spin", els, (c, c, 0.0), {"Z": turn})
        hub = group(f + "Hub", [spin], (c, c, (c + kw["apex"]) / 2.0), {"Y": 180.0})
        faces.append(group("Face" + f, [hub], (c, c, c), rot))
    return Shape({"textures": {}, "elements": faces})


@pytest.mark.parametrize("kw", (MITRE_BLOCK, MITRE_SMALL), ids=("block", "small"))
def test_mitre_pair_meshes_turning_at_the_mitre_sense(kw):
    """Fails when a pair at right angles jams: the teeth laid off the pitch cone (e.g. the band's back set 0.3 nearer
    the apex than apex - pitch_r)."""
    from vsshape.recipes.gears import teeth_collisions
    pitch = 360.0 / kw["teeth"]
    steps = [pitch * i / 12.0 for i in range(24)]
    assert all(teeth_collisions(_mitre_pair(kw, a, -a), "FaceS", "FaceE") == [] for a in steps)
    # both the other sense and the unphased pair jam, which is what the sense and the phase exist to prevent
    assert any(teeth_collisions(_mitre_pair(kw, a, a), "FaceS", "FaceE") for a in steps)
    assert teeth_collisions(_mitre_pair(dict(kw, phase=0.0), 0.0, 0.0), "FaceS", "FaceE") != []


def test_mitre_wheel_refuses_an_eye_as_wide_as_its_hub():
    """Fails when the eye's guard admits an eye as wide as the hub's short arm (eye <= wide)."""
    from vsshape.recipes.gears import mitre_wheel
    with pytest.raises(ValueError):
        mitre_wheel([], **dict(MITRE_BLOCK, eye=4.8))


BEVEL_32 = dict(teeth=32, mate_teeth=8, pitch_r=8.0, face=1.0, apex=2.85, hub=(3.2, 2.4), eye=0.0, phase=0.0,
                addendum=0.5, dedendum=0.6, arms=0, root_thick=0.5, hub_z=(0.0, 0.8))


def _teeth_of(els):
    return next(e for e in els if e["name"].endswith("Teeth"))


def test_bevel_wheel_teeth_count_and_back_radius_follow_the_arguments():
    """A 32:8 wheel draws 32 teeth, the band's back at z apex - pitch_r / 4 and its tips pitch_r + addendum out
    there, its front pitch radius pitch_r - face * 4 inside the cone. Fails when the tooth loop runs over mate_teeth,
    when the band's back is placed at apex - pitch_r, and when the tooth halves lean at 45 degrees."""
    from vsshape.recipes.gears import bevel_wheel
    els: list = []
    bevel_wheel(els, **BEVEL_32)
    teeth = _teeth_of(els)
    assert len(teeth["children"]) == 32
    assert teeth["from"][2] == pytest.approx(2.85 - 8.0 / 4.0)
    first = teeth["children"][0]["children"]
    assert first[0]["to"][1] == pytest.approx(8.5)
    lean = math.degrees(math.atan(1.0 / 4.0))
    assert first[0]["rotationX"] == pytest.approx(-lean)
    drop = (first[1]["from"][1] - 8.5) * math.cos(math.radians(lean))
    assert 8.5 + drop == pytest.approx(8.5 - 1.0 * 4.0, abs=2e-3)


def test_bevel_wheel_with_equal_teeth_is_the_mitre_wheel():
    """bevel_wheel at mate_teeth = teeth writes what mitre_wheel writes. Fails when mitre_wheel passes any other
    mate_teeth than its own teeth."""
    from vsshape.recipes.gears import bevel_wheel, mitre_wheel
    for kw in (MITRE_BLOCK, MITRE_SMALL):
        a, b = [], []
        mitre_wheel(a, **kw)
        bevel_wheel(b, mate_teeth=kw["teeth"], **kw)
        assert a == b and a


def test_mitre_wheel_writes_the_same_bytes_for_two_callers():
    """mitre_wheel at the bending worm pair's BEVEL numbers and at the flywheel junction's MITRE numbers (shape-review
    bending and p7, with a uv place that records each face's rect) writes the elements saved in
    fixtures/mitre-callers.json, byte for byte. Fails when any box of the wheel moves by 0.0001: the root cone's
    constant, the plates' lean or lap, a tooth half's depth or run, or a spoke band's end."""
    import json
    from vsshape.recipes.gears import mitre_wheel

    def place(face, u, v):
        face["uv"] = [0, 0, round(u, 4), round(v, 4)]

    bending = dict(teeth=8, pitch_r=2.3, face=1.0, apex=2.9, hub=(2.4, 2.2), hub_z=(-0.4, 0.6), eye=1.96, addendum=0.5,
                   dedendum=0.6, arms=0, root_thick=0.5)
    a, b = [], []
    mitre_wheel(a, name="BevelA", axis=(0.0, 0.0), phase=22.5, place=place, **bending)
    mitre_wheel(b, place=place, **MITRE_BLOCK)
    saved = (FIXTURES / "mitre-callers.json").read_text()
    assert json.dumps({"bending": a, "p7": b}, indent=1) == saved


def test_bevel_wheel_refuses_a_mate_of_no_teeth_and_a_band_past_the_apex():
    """mate_teeth of 0 is a ValueError, and so is a face of 2.5 on the 32:8 wheel, under its pitch_r of 8 (the mitre
    rule) but past the 2.0 its back stands from the apex. Fails when the mate_teeth guard is removed (the division
    raises ZeroDivisionError) and when the face is held to pitch_r instead of pitch_r / tan(delta)."""
    from vsshape.recipes.gears import bevel_wheel
    with pytest.raises(ValueError, match="mate_teeth"):
        bevel_wheel([], **dict(BEVEL_32, mate_teeth=0))
    with pytest.raises(ValueError, match="face"):
        bevel_wheel([], **dict(BEVEL_32, face=2.5))
    bevel_wheel([], **dict(BEVEL_32, face=1.5))


# ---------------------------------------------------------------------------
# spur wheel
# ---------------------------------------------------------------------------

# A rim too thin for one box an arm, and a 12-tooth wheel at pitch 1 whose rim is under 6 across, with a web.
SPUR_THIN = dict(rim_thick=0.3, arm_w=2.4)
SPUR_SMALL = dict(teeth=12, pitch=1.0, hub=(1.4, 1.1), hub_z=(0.0, 1.0), eye=0.6, arms=0, rim_thick=0.4,
                  rim_z=(0.0, 1.0), tooth_z=(0.1, 0.9), arm_z=(0.2, 0.8))
OWNER_SPUR = Path(__file__).resolve().parents[1] / "vsshape" / "recipes" / "data" / "gearspur.json"
# fallen's 12-tooth pinion (data/gearpinion.json) by the recipe: his radial sizes and spans along the axis, the rim 6.00
# across on 16 plates, no arms (the web as hub), bored 4 across.
PINION = dict(teeth=12, addendum=0.2, dedendum=0.8, rim_thick=0.6, arms=0, eye=4.0, tooth_z=(0.09, 2.89),
              rim_z=(-0.01, 2.99), hub_z=(-0.005, 2.995))
OWNER_PINION = OWNER_SPUR.with_name("gearpinion.json")


def _spur(**kw):
    from vsshape.recipes.gears import spur_wheel
    els: list = []
    spur_wheel(els, **{"teeth": 24, **kw})
    return Shape({"textures": {}, "elements": els})


def _local_points(sh, word, pick):
    """{name: world points} of the leaves named starting `word`, each at the local corners `pick(size)` gives."""
    mats = geom.world_matrices(sh)
    out = {}
    for e in sh.leaves():
        if e.name.startswith(word):
            pts = np.array([[*p, 1.0] for p in pick(e.size)])
            out[e.name] = (mats[e.path] @ pts.T).T[:, :3]
    return out


def _in_some(sh, word, p, sink):
    """Whether world point p lies in a leaf named starting `word`, `sink` inside its local y faces (a plate's radial
    faces) and within its other faces."""
    mats = geom.world_matrices(sh)
    for e in sh.leaves():
        if e.name.startswith(word):
            q = (np.linalg.inv(mats[e.path]) @ np.array([*p, 1.0]))[:3]
            if (-1e-6 <= q[0] <= e.size[0] + 1e-6 and sink <= q[1] <= e.size[1] - sink
                    and -1e-6 <= q[2] <= e.size[2] + 1e-6):
                return True
    return False


def test_spur_wheel_puts_each_tooth_where_the_owners_is():
    """At teeth 24 every tooth's eight corners stand within 0.01 of the same-numbered tooth of gearspur.json. Fails
    when a tooth's foot stands on the rim face (TOOTH_EMBED left out of the foot), 0.1 out from the owner's."""
    got = _local_points(_spur(eye=4.0), "Tooth", lambda s: [(x, y, z) for x in (0, s[0]) for y in (0, s[1])
                                                            for z in (0, s[2])])
    want = _local_points(Shape.load(OWNER_SPUR), "Tooth", lambda s: [(x, y, z) for x in (0, s[0])
                                                                     for y in (0, s[1]) for z in (0, s[2])])
    assert len(got) == len(want) == 24
    assert max(np.abs(got[k] - want[k]).max() for k in want) < 0.01


def test_spur_wheel_rim_is_a_16_gon_13_across_that_facetcheck_passes(tmp_path):
    """facetcheck reads the rim as 16 facets 13.00 across, no fault and no open set. Fails when the rim is drawn
    8-sided at 6 or more across (_sides returning 8)."""
    import json
    from vsshape.checks import facetcheck
    sh = _spur(eye=4.0)
    found = [(p, n, round(a, 2), skew) for p, _, n, a, skew in facetcheck.parts(sh)]
    assert ("Rim", 16, 13.0, []) in found
    path = tmp_path / "spur.json"
    path.write_text(json.dumps(sh.raw))
    assert facetcheck.cli([str(path)]) == 0


def test_spur_wheel_under_6_across_gets_8_plates_and_is_not_judged(tmp_path):
    """A 12-tooth wheel at pitch 1 (rim flats 2.71 across) draws 8 rim plates and 8 web plates; facetcheck reads both
    under 6 across and passes. Fails when every rim takes RIM_SIDES plates (_sides returning 16)."""
    import json
    from vsshape.checks import facetcheck
    sh = _spur(**SPUR_SMALL)
    found = {p: (n, round(a, 2)) for p, _, n, a, _ in facetcheck.parts(sh)}
    assert found["Rim"] == (8, 2.71) and found["Arms"] == (8, 2.41)
    path = tmp_path / "small.json"
    path.write_text(json.dumps(sh.raw))
    assert facetcheck.cli([str(path)]) == 0


@pytest.mark.parametrize("kw", ({}, dict(phase=3.75), dict(phase=11.25), SPUR_SMALL),
                         ids=("0", "3.75", "11.25", "small"))
def test_spur_wheel_no_tooth_floats(kw):
    """Every corner of each tooth's foot lies inside a rim plate, at any phase, so no tooth stands off the rim between
    two plate centres. Fails when the foot stands 0.05 outside the rim face (foot = rim_out + 0.05)."""
    sh = _spur(**kw)
    feet = _local_points(sh, "Tooth", lambda s: [(x, 0.0, z) for x in (0, s[0]) for z in (0, s[2])])
    assert len(feet) == kw.get("teeth", 24)
    assert [k for k, pts in feet.items() if not all(_in_some(sh, "Rim", p, 0.0) for p in pts)] == []


@pytest.mark.parametrize("kw", ({}, SPUR_THIN), ids=("owner", "thin"))
def test_spur_wheel_arms_seat_in_the_rim_plates(kw):
    """Each corner of each arm's (each strip's) end lies SPOKE_SINK inside a rim plate's radial faces; on a rim 0.3
    thick the arms 2.4 wide are split into strips. Fails when the seat test is dropped from _arm_strips (one box an
    arm, its end corners out of the plates)."""
    from vsshape.recipes.gears import SPOKE_SINK
    sh = _spur(**kw)
    ends = _local_points(sh, "Spoke", lambda s: [(x, s[1], z) for x in (0, s[0]) for z in (0, s[2])])
    assert ("Spoke01b" in ends) == bool(kw) and len([k for k in ends if len(k) == 7]) == 6
    assert [k for k, pts in ends.items() if not all(_in_some(sh, "Rim", p, SPOKE_SINK - 1e-4) for p in pts)] == []


def test_spur_wheel_web_runs_from_the_hub_into_the_rim():
    """With arms 0 the web's 16 plates reach WEB_LAP into the rim plates and their bore lies inside the hub (every
    bore corner within the hub's flats, 3). Fails when the web stops WEB_LAP short of the rim (rim_in - WEB_LAP)."""
    from vsshape.recipes.gears import WEB_LAP
    sh = _spur(arms=0, eye=4.0)
    web = [e for e in sh.leaves() if e.name.startswith("Web")]
    assert len(web) == 16
    mats = geom.world_matrices(sh)
    for e in web:
        c = geom.corners(mats[e.path], e.size)
        r = np.hypot(c[:, 0] - 8.0, c[:, 1] - 8.0)
        assert r.min() < 3.0 and r.max() > 5.5 + WEB_LAP - 1e-3, e.name
        assert _in_some(sh, "Rim", c[np.argmax(r)] + (8.0 - c[np.argmax(r)]) * np.array([0.01, 0.01, 0.0]), 0.0)


def test_spur_wheel_round_hub_is_a_16_gon_round_its_eye_lining():
    """round_hub draws the hub as 16 plates 6 across round an octagonal lining, the lining's corners 0.02 inside the
    hub plates when the eye leaves less than EYE_WALL (eye 4.6); with no eye a square core covers the plates' bore.
    Fails when the lining is not held inside the hub (its wall fixed at EYE_WALL) and when the core's half is the
    bore's flats, not its corners."""
    from vsshape.checks import facetcheck
    sh = _spur(round_hub=True, eye=4.6)
    found = {p: (n, round(a, 2)) for p, _, n, a, _ in facetcheck.parts(sh)}
    assert found["Hub"] == (16, 6.0) and found["Hub/Eye"][0] == 8
    lining = _local_points(sh, "Eye", lambda s: [(x, s[1], 0.0) for x in (0, s[0])])
    assert len(lining) == 8
    for pts in lining.values():
        for p in pts:
            ang = math.atan2(p[1] - 8.0, p[0] - 8.0)
            proj = max(math.hypot(p[0] - 8.0, p[1] - 8.0) * math.cos(ang - math.pi / 2 - math.radians(22.5 * j))
                       for j in range(16))
            assert proj <= 3.0 - 0.02 + 1e-4
    sh = _spur(round_hub=True)
    core = next(e for e in sh.leaves() if e.name == "Core")
    plate = next(e for e in sh.leaves() if e.name == "Hub01")
    assert core.size[0] / 2.0 >= plate.frm[1] / math.cos(math.pi / 16.0)


def test_spur_wheel_meshes_with_the_owners_pinion(tmp_path, capsys):
    """spur_wheel(24) at the phase mesh_phase gives gear(24), 11.4 (spur_distance(12, 24), mesh_distance(12, 24)) from
    gear(12): no tooth pair collides and `mesh --engage` reads the pair meshing; half a pitch on, the teeth collide.
    Fails when PITCH is drawn at a pitch radius of 7.0 for 24 teeth (the tips 0.6 short of the pinion's)."""
    import json
    from vsshape.checks import mesh
    from vsshape.recipes.gears import gear, mesh_distance, mesh_phase, spur_distance, spur_wheel, teeth_collisions
    assert spur_distance(12, 24) == pytest.approx(mesh_distance(12, 24))
    spur_c, pin_c = (8.0, 8.0, 2.0), (8.0 + spur_distance(12, 24), 8.0, 2.0)
    phase = mesh_phase(pin_c, 12, 0.0, spur_c, 24, "z")

    def pair(ph):
        b = Builder({"t": "x"})
        gear(b.group("Pin"), "P", pin_c, "z", 12, "t")
        els: list = []
        spur_wheel(els, teeth=24, phase=ph, eye=4.0)
        raw = b.to_shape().raw
        raw["elements"].append({"name": "Spur", "from": [0.0] * 3, "to": [0.0] * 3, "rotationOrigin": [0.0] * 3,
                                "children": els})
        return raw

    raw = pair(phase)
    assert teeth_collisions(Shape(raw), "Pin", "Spur") == []
    assert teeth_collisions(Shape(pair(phase + 7.5)), "Pin", "Spur") != []
    p, spec = tmp_path / "pair.json", tmp_path / "spec.json"
    p.write_text(json.dumps(raw))
    spec.write_text(json.dumps({"meshes": [{"name": "pin/spur", "a": ["Pin"], "b": ["Spur"], "pitch": 15}]}))
    assert mesh.cli([str(p), "--spec", str(spec), "--run", "rest", "--engage"]) == 0
    assert "pin/spur" in capsys.readouterr().out


def test_spur_wheel_round_hub_is_the_default():
    """With no round_hub given the hub is 16 plates 6 across round an 8-plate eye lining, and no cross is drawn. Fails
    when round_hub defaults to False (the owner's cross, Hub1)."""
    from vsshape.checks import facetcheck
    sh = _spur(eye=4.0)
    found = {p: (n, round(a, 2)) for p, _, n, a, _ in facetcheck.parts(sh)}
    assert found["Hub"] == (16, 6.0) and found["Hub/Eye"] == (8, 5.0)
    assert [e["name"] for e in sh.raw["elements"]][0] == "Hub" and "Hub1" not in [e.name for e in sh.leaves()]


def test_spur_wheel_pinion_puts_each_tooth_within_0_1_of_his():
    """At PINION every tooth's eight corners stand within 0.1 of the same-numbered tooth of gearpinion.json (his teeth
    0.082 off their radii). Fails when tooth k is turned the other way (phase - 360 (k - 1) / teeth)."""
    pick = lambda s: [(x, y, z) for x in (0, s[0]) for y in (0, s[1]) for z in (0, s[2])]  # noqa: E731
    got = _local_points(_spur(**PINION), "Tooth", pick)
    want = _local_points(Shape.load(OWNER_PINION), "Tooth", pick)
    assert sorted(got) == sorted(want) and len(want) == 12
    worst = max(np.linalg.norm(got[k] - want[k], axis=1).max() for k in want)
    print("largest tooth corner offset from his: %.3f" % worst)
    assert worst < 0.1


def test_spur_wheel_pinion_rim_is_16_facets_6_across(tmp_path):
    """facetcheck reads the pinion's rim as 16 facets 6.00 across, no fault. Fails when a part exactly ROUND_ACROSS
    across is drawn 8-sided (_sides comparing across > ROUND_ACROSS)."""
    import json
    from vsshape.checks import facetcheck
    sh = _spur(**PINION)
    found = {p: (n, round(a, 2), skew) for p, _, n, a, skew in facetcheck.parts(sh)}
    assert found["Rim"] == (16, 6.0, [])
    path = tmp_path / "pinion.json"
    path.write_text(json.dumps(sh.raw))
    assert facetcheck.cli([str(path)]) == 0


def test_spur_wheel_pinion_body_is_the_web():
    """With arms 0 and the default hub wider than the pinion's rim (inner flats 4.8) no hub boss and no Arms group are
    drawn: Hub holds the 8-plate eye lining and 16 web plates over hub_z, their bore outside the eye's corners and
    inside the lining, their outer flats WEB_LAP inside the rim plates. Fails when that web stops WEB_LAP short of the
    rim (rim_in - WEB_LAP in the web-as-hub branch)."""
    from vsshape.recipes.gears import WEB_LAP
    sh = _spur(**PINION)
    assert [e["name"] for e in sh.raw["elements"]] == ["Hub", "Rim", "Teeth"]
    web = [e for e in sh.leaves() if e.name.startswith("Web")]
    assert len(web) == 16 and len([e for e in sh.leaves() if e.name.startswith("Eye")]) == 8
    mats = geom.world_matrices(sh)
    for e in web:
        assert e.frm[2] <= 0.01 and e.to[2] >= 2.98, e.name
        c = geom.corners(mats[e.path], e.size)
        r = np.hypot(c[:, 0] - 8.0, c[:, 1] - 8.0)
        assert 2.0 / math.cos(math.pi / 8.0) < r.min() < 2.5, e.name
        assert r.max() > 2.4 + WEB_LAP - 1e-3, e.name
        assert _in_some(sh, "Rim", c[np.argmax(r)] + (8.0 - c[np.argmax(r)]) * np.array([0.01, 0.01, 0.0]), 0.0)


def test_spur_wheel_solid_is_16_plates_bored_to_the_eye():
    """With solid a 4.8-across rim (under ROUND_ACROSS) is 16 plates, their inner flats at the eye's apothem, and
    nothing else but the teeth is drawn. Fails when the solid wheel's plate count comes from _sides (8 plates)."""
    eye = 3.659
    sh = _spur(teeth=12, pitch=1.5917, tooth_w=0.8, addendum=0.16, dedendum=0.64, arms=0, eye=eye, solid=True,
               rim_z=(0.0, 3.0), tooth_z=(0.1, 2.9))
    assert [e["name"] for e in sh.raw["elements"]] == ["Rim", "Teeth"]
    plates = [e for e in sh.leaves() if e.name.startswith("Rim")]
    assert len(plates) == 16
    assert all(abs(e.frm[1] - eye / 2.0) < 1e-6 for e in plates)
    assert all(abs(e.to[1] - (12 * 1.5917 / (2 * math.pi) - 0.64)) < 1e-3 for e in plates)


def test_spur_wheel_pinion_meshes_with_the_spur(tmp_path, capsys):
    """The pinion and spur_wheel(24), both by the recipe at PITCH, 11.4 apart along x (spur_distance(12, 24)): the
    pinion's tooth 4 points at the spur, so the spur turned half its tooth (7.5) points a gap back; no tooth pair
    collides and `mesh --engage` reads them meshing; half a pitch on, the teeth collide. Fails when spur_distance adds
    0.5 (the teeth out of engagement)."""
    import json
    from vsshape.checks import mesh
    from vsshape.recipes.gears import spur_distance, spur_wheel, teeth_collisions
    spur_c, pin_c = (8.0, 8.0, 0.0), (8.0 + spur_distance(12, 24), 8.0, 0.0)
    phase = 7.5

    def pair(ph):
        raw = {"textures": {}, "elements": []}
        for name, c, kw in (("Pin", pin_c, dict(PINION)), ("Spur", spur_c, dict(teeth=24, phase=ph, eye=4.0))):
            els: list = []
            spur_wheel(els, axis=c[:2], **kw)
            raw["elements"].append({"name": name, "from": [0.0] * 3, "to": [0.0] * 3, "rotationOrigin": [0.0] * 3,
                                    "children": els})
        return raw

    raw = pair(phase)
    assert teeth_collisions(Shape(raw), "Pin", "Spur") == []
    assert teeth_collisions(Shape(pair(phase + 7.5)), "Pin", "Spur") != []
    p, spec = tmp_path / "pair.json", tmp_path / "spec.json"
    p.write_text(json.dumps(raw))
    spec.write_text(json.dumps({"meshes": [{"name": "pin/spur", "a": ["Pin"], "b": ["Spur"], "pitch": 15}]}))
    assert mesh.cli([str(p), "--spec", str(spec), "--run", "rest", "--engage"]) == 0
    assert "pin/spur" in capsys.readouterr().out


def test_spur_wheel_writes_the_same_bytes_twice():
    """Two runs at the item's numbers, the cross hub, the web, the thin rim, the small wheel and the pinion, each with
    a UvMap of the fixed seed, write the same bytes, and those are fixtures/spur-callers.json. Fails when a plate's end
    inset is drawn from random.random() (and when any box moves by 0.0001)."""
    import json
    from vsshape.recipes.gears import spur_wheel
    from vsshape.recipes.uvmap import UvMap

    def draw():
        out = {}
        for key, kw in (("item", dict(eye=4.0)), ("cross", dict(round_hub=False, eye=4.0)), ("web", dict(arms=0)),
                        ("thin", SPUR_THIN), ("small", SPUR_SMALL), ("pinion", PINION)):
            els: list = []
            spur_wheel(els, **{"teeth": 24, **kw}, place=UvMap({"cast-iron1": "random"}).place)
            out[key] = els
        return json.dumps(out, indent=1)
    first = draw()
    assert draw() == first
    assert first == (FIXTURES / "spur-callers.json").read_text()


@pytest.mark.parametrize("kw,match", (
    (dict(teeth=2), "teeth must be"),
    (dict(pitch=2.0, pitch_r=7.6), "not both"),
    (dict(pitch=-1.0), "pitch and pitch_r must"),
    (dict(addendum=0.0), "tooth_w, addendum"),
    (dict(rim_thick=0.1), "rim_thick"),
    (dict(tooth_w=1.7), "touch at their feet"),
    (dict(round_hub=False, hub=(6.0, 6.0)), "eye < wide"),
    (dict(hub=(11.2, 4.8)), "wider than the rim"),
    (dict(tooth_z=(3.4, 0.6)), "back < front"),
    (dict(arm_in=6.2), "arms end inside"),
    (dict(rim_thick=0.15, arm_w=8.0), "no split of the arms"),
    (dict(round_hub=True, eye=5.4), "no lining"),
    (dict(round_hub=False, arms=0, hub=(4.0, 3.9), eye=3.8), "web.s bore"),
    (dict(PINION, eye=4.78), "web.s bore"),
), ids=("teeth", "both", "pitch", "addendum", "rim", "wide-teeth", "hub", "hub-wide", "z", "arm-in", "arms-seat",
        "lining", "web", "web-hub"))
def test_spur_wheel_refuses_each_bad_size(kw, match):
    """Each guard raises ValueError on an input only it rejects. Fails when that guard is removed (the wheel is drawn,
    or a later guard or a ZeroDivisionError raises instead)."""
    from vsshape.recipes.gears import spur_wheel
    with pytest.raises(ValueError, match=match):
        spur_wheel([], **{"teeth": 24, **kw})
