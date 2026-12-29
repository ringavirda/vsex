import json
from pathlib import Path

import numpy as np
import pytest

from vsshape.lints import Context, Finding, Port, Section, run, cli
from vsshape.shape import Shape

from conftest import shape_fixture

WATT = shape_fixture("machine-pipe-megablock-engine-watt-improved.json")

FIXTURE = Path(__file__).parent / "fixtures" / "mppump-sketch-defective.json"

GOLDENS = [
    "pipe-block-cast-straight.json",
    "mp-block-shaft.json",
    "mp-block-shaftsupport.json",
    "item-shaped-gearpinion.json",
    "item-shaped-gearspur.json",
    "item-lathed-cylinder.json",
    "machine-pipe-block-engine-fluidpump.json",
]


@pytest.fixture
def defective():
    return Shape.load(FIXTURE)


def _boxes(*spans):
    face = {"north": {"texture": "#x", "uv": [0, 0, 1, 1]}}
    return Shape({"textureWidth": 16, "textureHeight": 16, "textures": {},
                  "elements": [{"name": "B%d" % n, "from": f, "to": t, "faces": face}
                               for n, (f, t) in enumerate(spans)]})


def test_contacts_does_not_call_a_lone_box_floating():
    findings = run(_boxes(([4, 0, 1], [12, 1, 15])), only={"contacts"})
    assert not [f for f in findings if f.kind == "floating"]


def test_contacts_still_finds_two_apart_boxes_floating():
    findings = run(_boxes(([0, 0, 0], [2, 2, 2]), ([5, 0, 0], [7, 2, 2])), only={"contacts"})
    assert sorted(f.path for f in findings if f.kind == "floating") == ["B0", "B1"]


def test_rings_finds_the_twelve_radial_barrel_chords(defective):
    findings = [f for f in run(defective, only={"rings"}) if f.kind == "radial"]
    assert len(findings) == 12
    for f in findings:
        assert f.path.startswith("Throws/Barrel")
        assert f.path[-2] == "C"


def test_contacts_finds_the_detached_biggear_teeth(defective):
    findings = run(defective, only={"contacts"})
    detached = [f for f in findings if f.kind == "detached" and "BigGear" in f.path]
    assert len(detached) >= 12


def test_sizes_has_no_errors_on_defective_pump(defective):
    findings = run(defective, only={"sizes"})
    assert not [f for f in findings if f.level == "error"]


def test_grounding_finds_shaft_pedestal_overhang(defective):
    findings = run(defective, only={"grounding"})
    ped = [f for f in findings if f.path == "Bed/ShaftPed"]
    assert len(ped) == 1
    assert ped[0].kind == "overhang"
    assert "-x" in ped[0].data
    assert abs(ped[0].data["-x"] - 0.4) < 0.05


def test_pipes_finds_narrow_and_unfilled_flange_on_delivery_port(defective):
    ctx = Context(ports=[Port((8, 24, 32), (0, 0, -1)), Port((24, 8, 32), (0, 0, -1))])
    findings = run(defective, ctx, only={"pipes"})
    kinds = {f.kind for f in findings}
    assert "narrow" in kinds
    assert "unfilled_flange" in kinds


def test_footprint_finds_pipe_only_or_low_coverage_upper_cells(defective):
    cells = [(x, y, z) for x in (0, 1) for y in (0, 1) for z in (0, 1)]
    ctx = Context(footprint=cells, pipe_prefixes=("Suction", "Delivery"))
    findings = run(defective, ctx, only={"footprint"})
    upper = [f for f in findings if f.kind in ("pipe_only_cell", "low_coverage") and f.data.get("cell", (0, 0, 0))[2] == 1]
    assert len(upper) >= 2


def test_run_only_filters_to_the_named_lints(defective):
    findings = run(defective, only={"rings"})
    assert findings and all(f.code == "rings" for f in findings)


def test_cli_exit_code(tmp_path):
    dst = tmp_path / "defective.json"
    dst.write_bytes(FIXTURE.read_bytes())
    assert cli([str(dst)]) == 1

    good = shape_fixture("item-lathed-cylinder.json")
    assert cli([str(good)]) == 0


@pytest.mark.parametrize("rel", GOLDENS)
def test_owner_goldens_have_no_rings_contacts_sizes_errors(rel):
    shape = Shape.load(shape_fixture(rel))
    findings = run(shape, only={"rings", "contacts", "sizes"})
    errors = [f for f in findings if f.level == "error"]
    assert not errors, f"{rel}: {[(f.code, f.kind, f.path, f.message) for f in errors]}"


def test_pipes_clean_on_owner_straight_pipe():
    shape = Shape.load(shape_fixture("pipe-block-cast-straight.json"))
    ctx = Context(ports=[Port((8, 8, 0), (0, 0, 1))])
    findings = run(shape, ctx, only={"pipes"})
    errors = [f for f in findings if f.level == "error"]
    assert not errors, [(f.kind, f.message) for f in errors]


def test_animation_watt_improved_has_no_double_move():
    shape = Shape.load(WATT)
    findings = run(shape, only={"animation"})
    assert not [f for f in findings if f.kind == "double_move"]


def _synthetic_double_move_shape():
    raw = {
        "textureWidth": 16, "textureHeight": 16, "textures": {},
        "elements": [{
            "name": "Parent", "from": [0, 0, 0], "to": [4, 4, 4],
            "faces": {"north": {"texture": "#x", "uv": [0, 0, 4, 4]}},
            "children": [{
                "name": "Child", "from": [4, 0, 0], "to": [6, 2, 2],
                "faces": {"north": {"texture": "#x", "uv": [0, 0, 2, 2]}},
            }],
        }],
        "animations": [{
            "name": "test", "code": "test", "quantityframes": 10, "onAnimationEnd": "Stop",
            "keyframes": [
                {"frame": 0, "elements": {"Parent": {"offsetX": 0}, "Child": {"offsetX": 0}}},
                {"frame": 10, "elements": {"Parent": {"offsetX": 1}, "Child": {"offsetX": 1}}},
            ],
        }],
    }
    return Shape(raw)


def test_animation_double_move_on_synthetic_parent_and_child():
    shape = _synthetic_double_move_shape()
    findings = run(shape, only={"animation"})
    doubled = [f for f in findings if f.kind == "double_move"]
    assert len(doubled) == 1
    assert doubled[0].path == "Parent/Child"


def test_animation_nested_rotation_order_is_stable_across_hash_seeds(tmp_path):
    import os
    import subprocess
    import sys
    children = [{"name": f"Arm{k}", "from": [0, 0, 0], "to": [1, 1, 1], "faces": {}} for k in range(8)]
    names = ["Hub"] + [c["name"] for c in children]
    raw = {
        "textureWidth": 16, "textureHeight": 16, "textures": {},
        "elements": [{"name": "Hub", "from": [0, 0, 0], "to": [2, 2, 2], "faces": {}, "children": children}],
        "animations": [{
            "name": "spin", "code": "spin", "quantityframes": 20, "onAnimationEnd": "Repeat",
            "keyframes": [
                {"frame": 0, "elements": {n: {"rotationY": 0} for n in names}},
                {"frame": 10, "elements": {n: {"rotationY": 180} for n in names}},
            ],
        }],
    }
    src = tmp_path / "hub.json"
    src.write_text(json.dumps(raw))
    code = ("import sys; from vsshape.shape import Shape; from vsshape.lints import run; "
            "print([f.path for f in run(Shape.load(sys.argv[1]), only={'animation'}) if f.kind == 'nested_rotation'])")
    outs = set()
    for seed in range(6):
        env = dict(os.environ, PYTHONHASHSEED=str(seed))
        outs.add(subprocess.run([sys.executable, "-c", code, str(src)], capture_output=True, text=True, check=True,
                                env=env).stdout)
    assert len(outs) == 1
    assert outs.pop().count("Hub/Arm") == 8


def _synthetic_seam_shape():
    raw = {
        "textureWidth": 16, "textureHeight": 16, "textures": {},
        "elements": [{
            "name": "Wheel", "from": [0, 0, 0], "to": [4, 4, 4],
            "faces": {"north": {"texture": "#x", "uv": [0, 0, 4, 4]}},
        }],
        "animations": [{
            "name": "spin", "code": "spin", "quantityframes": 20, "onAnimationEnd": "Repeat",
            "keyframes": [
                {"frame": 0, "elements": {"Wheel": {"rotationY": 0}}},
                {"frame": 20, "elements": {"Wheel": {"rotationY": 350}}},
            ],
        }],
    }
    return Shape(raw)


def test_animation_seam_on_synthetic_repeat_clip():
    shape = _synthetic_seam_shape()
    findings = run(shape, only={"animation"})
    seams = [f for f in findings if f.kind == "seam"]
    assert len(seams) == 1
    assert seams[0].path == "Wheel"


def test_sweep_tests_each_mover_leaf_not_the_subtree_box():
    """A crosshead whose pin ends stick out sideways and whose body reaches a post in z: the union box
    of the subtree overlaps the post, no single part does, so the sweep stays quiet."""
    from vsshape.recipes import core
    b = core.Builder({"t": "x"})
    g = b.group("G")
    body = g.cube("Body", (2.0, 2.0, 0.0), (6.0, 6.0, 4.0), "t")
    g.cube_abs_child(body, "PinEnd", (1.0, 3.5, 1.5), (2.0, 4.5, 2.5), "t")     # sticks out west, low in z
    g.cube("Post", (1.0, 2.0, 5.0), (2.0, 6.0, 6.0), "t")                          # west of the body, beyond the pin's reach
    g.cube("Blocker", (2.5, 2.5, 5.0), (5.5, 5.5, 6.0), "t")                       # in the body's path
    b.add_animation({"name": "cycle", "code": "cycle", "quantityframes": 4, "onAnimationEnd": "Repeat",
                     "keyframes": [{"frame": 0, "elements": {"Body": {"offsetX": 0.0, "offsetY": 0.0, "offsetZ": 0.0}}},
                                   {"frame": 2, "elements": {"Body": {"offsetX": 0.0, "offsetY": 0.0, "offsetZ": 1.5}}}]})
    shape = b.to_shape()
    findings = run(shape, Context(clip="cycle", movers={"Body": []}), only={"sweep"})
    hit = {f.path for f in findings}
    assert "G/Blocker" in hit
    assert "G/Post" not in hit


def test_rings_groups_holed_flats_and_keeps_lettered_rings_apart():
    from vsshape.recipes import core, rings
    b = core.Builder({"t": "x"})
    g = b.group("Tubs")
    rings.ring(g, "TubA", (24.0, 5.5, -18.7), "y", 11.0, 7.0, "t", holes=[("x", -1, 5.5, 4.0)])
    rings.ring(g, "BandA0", (24.0, 2.7, -18.7), "y", 11.6, 1.4, "t", wall=0.8)
    rings.ring(g, "BandB0", (24.0, 2.7, -4.7), "y", 11.6, 1.4, "t", wall=0.8)
    findings = run(b.to_shape(), Context(), only={"rings"})
    assert [f for f in findings if f.level == "error"] == []


def test_grounding_skips_parts_riding_on_rotated_or_keyframed_parents():
    from vsshape.recipes import core
    b = core.Builder({"t": "x"})
    g = b.group("G")
    g.cube("Bed", (0.0, 0.0, 0.0), (16.0, 2.0, 16.0), "t")
    jaw = g.cube("Jaw", (4.0, 2.0, 6.0), (12.0, 14.0, 7.5), "t", rotation=(15.0, 0.0, 0.0), origin=(8.0, 14.0, 6.75))
    g.child(jaw, "Rib", (2.0, 0.5, -0.5), (3.0, 11.0, 0.0), "t")             # a tall rib on the tilted jaw
    arm = g.cube("Arm", (6.0, 2.0, 10.0), (10.0, 12.0, 11.0), "t")            # keyframed: its bar hangs in the air by design
    g.cube_abs_child(arm, "Bar", (7.0, 4.0, 11.0), (9.0, 10.0, 11.5), "t")
    b.add_animation({"name": "cycle", "code": "cycle", "quantityframes": 2, "onAnimationEnd": "Repeat",
                     "keyframes": [{"frame": 0, "elements": {"Arm": {"offsetX": 0.0, "offsetY": 0.0, "offsetZ": 0.0}}}]})
    findings = run(b.to_shape(), Context(clip="cycle"), only={"grounding"})
    assert findings == []


def test_grounding_ignores_the_tall_thin_wall_of_a_duct():
    """A square tube's side wall is tall, long and 1 thick; it hangs past whatever is under it by design."""
    from vsshape.recipes import core, pipes
    b = core.Builder({"t": "x"})
    g = b.group("G")
    pipes.tube(g, "Drop", (8.0, 4.0, 8.0), "y", -4.0, "t", outer=8.0, wall=1.0)
    pipes.tube(g, "Outlet", (4.0, 8.0, 8.0), "x", -4.0, "t", outer=8.0, wall=1.0)
    assert run(b.to_shape(), Context(), only={"grounding"}) == []


def _drum_turned_about_world_x():
    from vsshape.recipes import core, rings
    b = core.Builder({"t": "x"})
    g = b.group("G")
    carrier = g.cube("Carrier", (8.0, 8.0, 8.0), (8.0, 8.0, 8.0), "t", rotation=(0.0, 90.0, 0.0), origin=(8.0, 8.0, 8.0))
    rings.ring(g, "Drum", (0.0, 0.0, 0.0), "z", 8.0, 2.0, "t", parent=carrier)
    return b.to_shape()


def test_rings_measures_a_ring_turned_about_world_x_in_its_own_plane():
    findings = run(_drum_turned_about_world_x(), Context(), only={"rings"})
    assert [f for f in findings if f.level == "error"] == []


def test_rings_still_finds_a_gap_in_a_ring_turned_about_world_x():
    shape = _drum_turned_about_world_x()
    chord = next(e for e in shape.walk() if e.name.startswith("Drum") and abs(e.rot[2]) > 1e-6)
    chord.frm = chord.frm + np.array([0.4, 0.4, 0.0])
    chord.to = chord.to + np.array([0.4, 0.4, 0.0])
    gaps = [f for f in run(shape, Context(), only={"rings"}) if f.kind == "gap"]
    assert gaps
    assert all(chord.path in (f.path, f.data["other"]) for f in gaps)


def _drum_with_a_radial_corner_plate(chord: float):
    """A recipe drum whose NE corner plate is swung a quarter turn about its hinge to run radially, cut to
    `chord` by 1.0 in the ring plane."""
    from vsshape.recipes import core, rings
    b = core.Builder({"t": "x"})
    g = b.group("G")
    rings.ring(g, "Drum", (8.0, 8.0, 8.0), "y", 8.0, 2.0, "t")
    shape = b.to_shape()
    plate = next(e for e in shape.walk() if e.name == "DrumNE")
    plate.rot = np.array([0.0, 45.0, 0.0])
    plate.to = plate.frm + np.array([chord, plate.to[1] - plate.frm[1], 1.0])
    return shape, plate.path


def test_rings_does_not_judge_a_corner_plate_squarer_than_the_aspect_cut():
    shape, _ = _drum_with_a_radial_corner_plate(1.4)
    judged = [f for f in run(shape, Context(), only={"rings"}) if f.kind in ("radial", "skew")]
    assert judged == []


def test_rings_still_judges_a_radial_corner_plate_just_past_the_aspect_cut():
    shape, path = _drum_with_a_radial_corner_plate(1.6)
    radial = [f for f in run(shape, Context(), only={"rings"}) if f.kind == "radial"]
    assert [f.path for f in radial] == [path]
    assert radial[0].data["angle"] < 30
    assert radial[0].message.endswith(f"runs {radial[0].data['angle']:.1f} degrees off radial in its ring (tangent is 90)")


def _plate_ring(name, plates, frm, to, extra=()):
    """A zero-size group `name` about the x axis holding `plates` plates Cube0.. of box frm..to, plate k turned
    360k/plates about x on the group origin, fallen's way, and the `extra` raw elements beside them."""
    face = {"texture": "#t", "uv": [0, 0, 1, 1]}
    kids = [{"name": f"Cube{k}", "from": list(frm), "to": list(to), "rotationOrigin": [0, 0, 0],
             "rotationX": 360.0 * k / plates, "faces": {"north": face}} for k in range(plates)]
    kids += [dict(e, faces={"north": face}) for e in extra]
    return Shape({"textures": {"t": "x"}, "elements": [
        {"name": name, "from": [0, 8, 8], "to": [0, 8, 8], "children": kids}]})


# lint rings: a leg cast on with a ring is not one of its plates. Mutation: _segments() returning its input.
def test_rings_leaves_a_leg_out_of_its_ring():
    leg = {"name": "Cube99", "from": [0.0, -9.0, -5.0], "to": [2.0, -1.9, -3.0], "rotationOrigin": [0, -9, -5],
           "rotationX": 15.0}
    shape = _plate_ring("Ring", 16, (0.0, 2.4, -0.5967), (2.0, 3.0, 0.5967), [leg])
    assert run(shape, Context(), only={"rings"}) == []


# lint rings: the plate a mitre cuts shorter than its neighbours has no twin and still closes the ring; one cut
# shorter by more than its widest side across the axis is no plate of it and leaves a gap. Mutations: _segments()
# comparing the length along the axis within SAME_SIZE; the length bound removed; the cut plates left out of the
# closure.
def test_rings_closes_a_ring_over_a_plate_cut_short_by_a_mitre():
    def gaps(x):
        shape = _plate_ring("Ring", 16, (0.0, 2.4, -0.5967), (2.0, 3.0, 0.5967))
        shape.elements[0].children[4].to = np.array([x, 3.0, 0.5967])
        return [f for f in run(shape, Context(), only={"rings"}) if f.kind == "gap"]

    assert gaps(2.0) == []
    assert gaps(1.8) == []
    assert gaps(0.3)


# lint rings: a block of the same section as the slabs of a chamfered box, longer along its axis, does not make the
# slabs read as sectors, so the chamfer plates are still judged. Mutation: flats = _segments(plain, cut=True).
def test_rings_keeps_judging_the_chamfers_of_a_box_with_a_long_block():
    shape = Shape.load(Path(__file__).parent / "fixtures" / "throttlebox-chamfered.json")
    found = {(f.kind, f.path) for f in run(shape, Context(), only={"rings"})}
    assert found == {("radial", "ThrottleBoxA/Cube655"), ("skew", "ThrottleBoxA/Cube656")}


# lint rings: a brace one of a kind among castings is not a ring chord. Mutation: _segments() returning its input.
def test_rings_does_not_judge_a_lone_brace_among_castings():
    face = {"texture": "#t", "uv": [0, 0, 1, 1]}
    els = [{"name": n, "from": f, "to": t, "faces": {"north": face}} for n, f, t in (
        ("Cube82", [4, 2, 0], [15, 8, 4]), ("Cube136", [4.5, 0, 0], [10, 2, 6]),
        ("Cube137", [2.5, 0, 0], [4.5, 2, 3.5]), ("Cube138", [2.5, 0, 5.5], [4.5, 2, 6]))]
    els.append({"name": "Cube83", "from": [0, 2, 0.01], "to": [3, 8, 3.8], "rotationOrigin": [0, 2, 0],
                "rotationZ": -45.0, "faces": {"north": face}})
    shape = Shape({"textures": {"t": "x"}, "elements": [
        {"name": "Cube70", "from": [0, 0, 0], "to": [0, 0, 0], "children": els}]})
    assert run(shape, Context(), only={"rings"}) == []


# lint rings: a boss of radial sectors runs radial by design, its square plates as well as its 45 deg ones.
# Mutation: sectors = False.
def test_rings_passes_a_boss_of_radial_sectors():
    shape = _plate_ring("ScrewBoss", 16, (0.0, 0.4708, -0.358), (1.15, 1.8, 0.358))
    assert run(shape, Context(), only={"rings"}) == []


# lint rings: spokes round no hub do not meet and are not held to. Mutation: the sectors test before the closure
# removed.
def test_rings_does_not_close_spokes():
    shape = _plate_ring("Spokes", 8, (0.0, 1.0, -1.0), (1.0, 9.0, 1.0))
    assert run(shape, Context(), only={"rings"}) == []


# lint rings: a drum round a core of its own family is a disc, not a hollow ring whose plates must meet.
# Mutation: the centre tested against the segments only, not the whole component.
def test_rings_does_not_close_a_drum_round_its_core():
    from vsshape.recipes import core, rings
    b = core.Builder({"t": "x"})
    g = b.group("G")
    rings.ring(g, "Drum", (8.0, 8.0, 8.0), "y", 8.0, 2.0, "t")
    g.cube("Drum0", (5.0, 7.0, 5.0), (11.0, 9.0, 11.0), "t")
    shape = b.to_shape()
    chord = next(e for e in shape.walk() if e.name.startswith("Drum") and abs(e.rot[1]) > 1e-6)
    chord.frm = chord.frm + np.array([0.4, 0.0, 0.4])
    chord.to = chord.to + np.array([0.4, 0.0, 0.4])
    assert [f for f in run(shape, Context(), only={"rings"}) if f.kind == "gap"] == []
    shape.elements[0].children = [e for e in shape.elements[0].children if e.name != "Drum0"]
    assert [f for f in run(shape, Context(), only={"rings"}) if f.kind == "gap"]


def _notched_shell():
    """A 16-gon shell about z, bore 15, outer 16, its plates on the axes unturned (ShE, ShU, ShW, ShD), the others
    the E plate turned (ShT1 ..), and its U plate notched at the front as shape-review's carve leaves it: the
    plate's name on the west piece and s1, s1x, s2, s1s1 on the others, each a size of its own."""
    w = 16 * np.tan(np.pi / 16)
    face = {"texture": "#t", "uv": [0, 0, 1, 1]}
    kids = [{"name": f"ShT{k}", "from": [15, -w, 0], "to": [16, w, 16], "rotationOrigin": [0, 0, 0],
             "rotationZ": 22.5 * k, "faces": {"north": face}} for k in range(16) if k % 4]
    for n, f, t in (("ShE", [15, -w, 0], [16, w, 16]), ("ShW", [-16, -w, 0], [-15, w, 16]),
                    ("ShD", [-w, -16, 0], [w, -15, 16]), ("ShU", [-w, 15, 0], [-1.73, 16, 16]),
                    ("ShUs1", [1.73, 15, 0], [w, 16, 15.95]), ("ShUs1x", [-1.73, 15, 0], [-0.95, 16, 15.25]),
                    ("ShUs2", [-0.95, 15, 0], [0.95, 16, 14.52]), ("ShUs1s1", [0.95, 15, 0], [1.73, 16, 15.2])):
        kids.append({"name": n, "from": f, "to": t, "faces": {"north": face}})
    return Shape({"textures": {"t": "x"}, "elements": [
        {"name": "Shell", "from": [8, 8, 0], "to": [8, 8, 0], "children": kids}]})


# lint rings: the pieces of a plate notched by a cut, each of its own size, are ring plates and close the ring.
# Mutations: _prefix() not stripping the split suffixes first (ShUs1x and ShUs1s1 out of the family); the pieces
# clause dropped from _segments().
def test_rings_closes_a_ring_over_a_notched_plates_pieces():
    assert [f for f in run(_notched_shell(), Context(), only={"rings"}) if f.level == "error"] == []


def _bars_at_a_pitch(rise: float):
    """Two bars 1 x 1 turned 45 deg about z side by side, their north faces in one plane, the second `rise` above the
    first."""
    from vsshape.recipes import core
    b = core.Builder({"t": "x"})
    g = b.group("G")
    for name, y in (("Low", 4.0), ("High", 4.0 + rise)):
        g.cube(name, (2.0, y, 2.0), (12.0, y + 1.0, 3.0), "t", rotation=(0.0, 0.0, 45.0), origin=(2.0, y, 2.0))
    return b.to_shape()


def test_zfight_holds_faces_turned_in_their_plane_to_their_exact_overlap():
    assert run(_bars_at_a_pitch(3.0), Context(), only={"zfight"}) == []


def test_zfight_still_finds_faces_turned_in_their_plane_that_overlap():
    findings = run(_bars_at_a_pitch(0.5), Context(), only={"zfight"})
    assert {f.kind for f in findings} == {"flush"}


CONE = Path(__file__).parent / "fixtures" / "castclutchcone-female-eye.json"


def test_rings_counts_a_sized_head_among_its_childrens_ring():
    findings = run(Shape.load(CONE), Context(), only={"rings"})
    assert [f for f in findings if f.level == "error"] == []


def test_rings_finds_a_gap_beside_a_sized_head():
    shape = Shape.load(CONE)
    plate = next(e for e in shape.walk() if e.name == "ConeFemale102")
    plate.frm = plate.frm + np.array([0.0, 0.0, 0.5])
    plate.to = plate.to + np.array([0.0, 0.0, 0.5])
    gaps = [f for f in run(shape, Context(), only={"rings"}) if f.kind == "gap"]
    assert any(f.path == "ConeFemale1" or f.data["other"] == "ConeFemale1" for f in gaps)


CONDENSATE = Path(__file__).parent / "fixtures" / "watt-condensate-elbow.json"
EXHAUST = Path(__file__).parent / "fixtures" / "enginehorizontal-exhaust.json"
SMALL = Section(outer=2.0, bore=1.0, flange=3.5)


def _with(path, *elements):
    raw = json.loads(path.read_text())
    raw["elements"] += list(elements)
    return Shape(raw)


# pipes: the Watt's condensate port turns 2.1 in through a round cast elbow; the walk ends where the first mitred
# piece reaches. Mutation: _mitre_cut returning MAX_DIST (the old straight walk).
def test_pipes_ends_its_walk_at_a_round_elbows_first_mitre():
    ctx = Context(ports=[Port((0, 2, 8), (1, 0, 0))], section=SMALL)
    findings = run(Shape.load(CONDENSATE), ctx, only={"pipes"})
    assert [f for f in findings if f.level == "error"] == []


# pipes: a plug in the straight bore before the elbow stays red. Mutation: _mitre_cut returning 0.
def test_pipes_still_finds_a_plug_before_the_elbow():
    plug = {"name": "Plug", "from": [1.0, 1.5, 7.5], "to": [1.5, 2.5, 8.5], "faces": {"north": {"texture": "#x"}}}
    ctx = Context(ports=[Port((0, 2, 8), (1, 0, 0))], section=SMALL)
    findings = run(_with(CONDENSATE, plug), ctx, only={"pipes"})
    assert {"blocked_bore", "dead_end"} <= {f.kind for f in findings if f.level == "error"}
    assert any(f.message.endswith("blocked at Plug") for f in findings)


# zfight: the plates of neighbouring elbow pieces run past their mitre and meet coplanar inside the next piece.
# Mutation: the shown-area test removed from zfight.check (16 pairs on the exhaust, 8 on the condensate).
@pytest.mark.parametrize("path", [CONDENSATE, EXHAUST])
def test_zfight_passes_the_buried_overlaps_of_elbow_pieces(path, monkeypatch):
    from vsshape.lints import zfight
    monkeypatch.setattr(zfight, "COPLANAR", 0.001)
    assert run(Shape.load(path), Context(), only={"zfight"}) == []


def _tops_and_lid(lid: bool):
    spans = [((0, 0, 0), (4, 2, 4)), ((2, 1, 1), (6, 2, 3))]
    if lid:
        spans.append(((1, 2, 0), (5, 3, 4)))
    face = {f: {"texture": "#x"} for f in ("north", "east", "south", "west", "up", "down")}
    return Shape({"textures": {}, "elements": [{"name": "B%d" % n, "from": f, "to": t, "faces": face}
                                               for n, (f, t) in enumerate(spans)]})


# zfight: two boxes' tops coplanar over 2 x 2 fight when seen and not under a lid. Mutations: uncovered() finding
# every point held (the visible pair dropped); the shown-area test removed (the lidded pair reported).
def test_zfight_holds_a_visible_coplanar_pair_and_passes_a_covered_one():
    seen = run(_tops_and_lid(False), Context(), only={"zfight"})
    assert [(f.path, f.data["other"], "up face" in f.message) for f in seen] == [("B0", "B1", True)]
    assert seen[0].data["area"] == pytest.approx(4.0, abs=0.1)
    assert run(_tops_and_lid(True), Context(), only={"zfight"}) == []


def _turned_tops(lid: bool, groups=(("G", ("B0", "B1")),), lid_group: str = "G", rise: float = 0.0):
    """Boxes B0 (0..4 x 0..2) and B1 (2..6 x 1..2, raised by `rise`) with tops sharing a plane over 2 x 2, all turned
    30 deg about z; each (group, names) holds the named boxes; with `lid`, a third box over both."""
    spans = {"B0": ([0, 0, 0], [4, 2, 4]), "B1": ([2, 1 + rise, 1], [6, 2 + rise, 3]), "Lid": ([1, 2, 0], [5, 3, 4])}

    def holder(name, names):
        children = []
        for n in names:
            face = {k: {"texture": "#x"} for k in ("north", "east", "south", "west", "up", "down")}
            children.append({"name": n, "from": spans[n][0], "to": spans[n][1], "rotationOrigin": [0, 0, 0],
                             "rotationZ": 30, "faces": face})
        return {"name": name, "from": [0, 0, 0], "to": [0, 0, 0], "children": children}
    elements = [holder(g, names) for g, names in groups]
    if lid:
        elements.append(holder(lid_group, ("Lid",)))
    return Shape({"textures": {}, "elements": elements})


# zfight: tops turned about z overlap over 2 x 2. Mutation: the rotated faces skipped (the first fails); the shown-area
# test removed (the second, with its lid, reports the pair).
def test_zfight_finds_a_turned_pair_and_passes_a_buried_one():
    seen = run(_turned_tops(False), Context(), only={"zfight"})
    assert [(f.level, f.path, f.data["other"]) for f in seen] == [("error", "G/B0", "G/B1")]
    assert seen[0].data["area"] == pytest.approx(4.0, abs=0.1)
    assert run(_turned_tops(True), Context(), only={"zfight"}) == []


def _with_sets(tmp_path, sets: dict, **kw):
    """The turned tops saved as t.json in `tmp_path` with a sidecar of `sets` (a name to its patterns)."""
    shape = _turned_tops(**kw)
    (tmp_path / "t.variants.json").write_text(json.dumps({"sets": sets}), encoding="utf-8")
    return Shape(shape.raw, tmp_path / "t.json")


# zfight: two leaves are paired only where a set keeps both. Mutation: `both` ignored, every pair kept (the apart
# sets report the pair).
def test_zfight_pairs_two_leaves_only_where_a_set_keeps_both(tmp_path):
    apart = _with_sets(tmp_path, {"cast": ["G/B0"], "plated": ["G/B1"]}, lid=False)
    assert run(apart, Context(), only={"zfight"}) == []
    together = _with_sets(tmp_path, {"cast": ["G/B0"], "both": ["G/*"]}, lid=False)
    assert [(f.path, f.data["other"]) for f in run(together, Context(), only={"zfight"})] == [("G/B0", "G/B1")]


# zfight: a face covered in one set that draws both leaves and bare in another is found. Mutation: one cover set of
# every leaf in the shape (the bare set's pair is reported covered by the lid and none is found).
def test_zfight_finds_a_face_buried_in_one_set_only(tmp_path):
    sets = {"bare": ["G/B0", "G/B1"], "lidded": ["G/B0", "G/B1", "L/*"]}
    lidded = _with_sets(tmp_path, sets, lid=True, groups=(("G", ("B0", "B1")),), lid_group="L")
    assert [(f.path, f.data["other"]) for f in run(lidded, Context(), only={"zfight"})] == [("G/B0", "G/B1")]
    covered = _with_sets(tmp_path, {"lidded": sets["lidded"]}, lid=True, lid_group="L")
    assert run(covered, Context(), only={"zfight"}) == []


# zfight: faces 0.02 apart fight, 0.04 apart do not. Mutation: COPLANAR back to 0.001 (the first finds none).
def test_zfight_counts_faces_within_a_tolerance_of_coplanar():
    assert len(run(_turned_tops(False, rise=0.02), Context(), only={"zfight"})) == 1
    assert run(_turned_tops(False, rise=0.04), Context(), only={"zfight"}) == []


# keeps: a pattern reads as selectiveElements does. Mutation: a trailing `*` kept to the named element alone.
def test_zfight_keeps_reads_selective_element_patterns():
    from vsshape.lints.zfight import keeps
    assert keeps(["A/*"], "A/B/C") and keeps(["A/*"], "A") and not keeps(["A/*"], "B/C")
    assert keeps(["A/B"], "A") and keeps(["A/B"], "A/B") and not keeps(["A/B"], "A/B/C")
    assert keeps(["Roll*/*"], "RollersFlat/X#2/Y") and not keeps(["Roll*"], "Other")


# zfight: a finding is a warning only where the shape's file name and the pair stand in the allowlist. Mutation:
# level always "error" (the listed pair is an error); always "warn" (the unlisted pair is a warning).
def test_zfight_warns_on_an_allowed_pair_and_errors_on_another(monkeypatch):
    from vsshape.lints import zfight
    raw = _turned_tops(False).raw
    monkeypatch.setattr(zfight, "allowed", lambda: frozenset({("a.json", ("G/B0", "G/B1"))}))
    assert [f.level for f in run(Shape(raw, Path("a.json")), Context(), only={"zfight"})] == ["warn"]
    assert [f.level for f in run(Shape(raw, Path("b.json")), Context(), only={"zfight"})] == ["error"]


# grounding: the horizontal's ExhBendA3 plate stands on the tilted pieces of its elbow past its axis-aligned
# carriers' edge. Mutation: _stands_on returning False (tilted leaves never carry).
def test_grounding_counts_a_tilted_elbow_piece_under_a_rise():
    assert run(Shape.load(EXHAUST), Context(), only={"grounding"}) == []


def _column_over_wedge(drop: float):
    from vsshape.recipes import core
    b = core.Builder({"t": "x"})
    g = b.group("G")
    g.cube("Bed", (0.0, 0.0, 0.0), (4.0, 4.0, 4.0), "t")
    g.cube("Wedge", (4.0, 2.0 - drop, 0.0), (8.0, 4.0 - drop, 4.0), "t", rotation=(0.0, 0.0, 10.0),
           origin=(4.0, 4.0 - drop, 2.0))
    g.cube("Column", (2.0, 4.0, 1.0), (5.0, 10.0, 3.0), "t")
    return b.to_shape()


# grounding: a column past its bed's edge stands where a tilted block is under it and hangs where the block is not.
# Mutations: _stands_on returning False (the first finds an overhang); _stands_on returning True (the second
# finds none).
def test_grounding_tilted_support_holds_only_where_it_is_under():
    assert run(_column_over_wedge(0.0), Context(), only={"grounding"}) == []
    found = run(_column_over_wedge(1.0), Context(), only={"grounding"})
    assert [(f.path, f.data) for f in found] == [("G/Column", {"+x": pytest.approx(1.0)})]


def _square_port(dx: float):
    """A small pipe along z from the port at (8, 8, 0): walls 0.5 thick round a 1 bore, a 3.5 flange 0.5 thick at
    the face round the same hole; every box set dx along x."""
    spans = [((7.0, 7.0, 0.0), (7.5, 9.0, 4.0)), ((8.5, 7.0, 0.0), (9.0, 9.0, 4.0)),
             ((7.5, 7.0, 0.0), (8.5, 7.5, 4.0)), ((7.5, 8.5, 0.0), (8.5, 9.0, 4.0)),
             ((6.25, 6.25, 0.0), (7.5, 9.75, 0.5)), ((8.5, 6.25, 0.0), (9.75, 9.75, 0.5)),
             ((7.5, 6.25, 0.0), (8.5, 7.5, 0.5)), ((7.5, 8.5, 0.0), (8.5, 9.75, 0.5))]
    return _boxes(*[((f[0] + dx, f[1], f[2]), (t[0] + dx, t[1], t[2])) for f, t in spans])


# pipes.face: a port's face is probed across its bore and flange; a run set 0.49 off its port leaves the centre
# clear, so one point at the centre passes it. Mutation: face() probing the centre point alone (the bore and flange
# circles dropped).
def test_pipes_face_probes_across_the_bore_and_flange():
    from vsshape.lints import pipes
    port = Port((8, 8, 0), (0, 0, 1))
    assert pipes.face(_square_port(0.0), port, SMALL) == []
    found = pipes.face(_square_port(0.49), port, SMALL)
    assert {f.kind for f in found} == {"face_bore", "face_flange"}
    assert all(f.level == "error" for f in found)


def test_duplicates_warns_on_same_named_siblings():
    raw = _boxes(([0, 0, 0], [4, 4, 4]), ([8, 0, 0], [12, 4, 4])).raw
    raw["elements"][1]["name"] = "B0"
    found = run(Shape(raw), only={"duplicates"})
    assert [(f.level, f.kind, f.path) for f in found] == [("warn", "duplicate_path", "B0#2")]
    assert "B0 " in found[0].message and "B0#2" in found[0].message
    assert run(_boxes(([0, 0, 0], [4, 4, 4]), ([8, 0, 0], [12, 4, 4])), only={"duplicates"}) == []


def _lip_beside_leaf(plate_z: tuple, keyframed: bool = True, clip: bool = True):
    """A 0.5-wide lip at z 1-2 on a plate spanning plate_z; a leaf at z 0-1 beside it, its top at the lip's foot."""
    from vsshape.recipes import core
    b = core.Builder({"t": "x"})
    g = b.group("Frame")
    g.cube("Plate", (0.0, 7.0, plate_z[0]), (8.0, 9.0, plate_z[1]), "t")
    g.cube("Lip", (3.5, 9.0, 1.0), (4.0, 11.0, 2.0), "t")
    g.cube("Leaf", (0.0, 0.0, 0.0), (16.0, 9.0, 1.0), "t")
    if keyframed:
        b.add_animation({"name": "open", "code": "open", "quantityframes": 2, "onAnimationEnd": "Repeat",
                         "keyframes": [{"frame": 0, "elements": {"Leaf": {"offsetX": 0.0}}}]})
    return b.to_shape()


# grounding: a static lip on its plate is not judged against the keyframed leaf touching its edge.
# Mutation: the movers left in `carriers` (the leaf joins the union of carriers).
def test_grounding_reports_a_static_column_resting_on_a_moving_part():
    found = run(_lip_beside_leaf((3.0, 4.0)), Context(), only={"grounding"})
    assert [(f.level, f.kind, f.path, f.data) for f in found] == [
        ("warn", "on_mover", "Frame/Lip", {"movers": ["Frame/Leaf"]})]
    assert found[0].message == "Frame/Lip rests on a moving part (Frame/Leaf)"


# grounding: with no keyframed part nothing moves, so the same drawing is measured as before.
# Mutation: every leaf counted as moving (no overhang is found).
def test_grounding_without_clips_measures_against_every_leaf():
    found = run(_lip_beside_leaf((3.0, 4.0), keyframed=False), Context(), only={"grounding"})
    assert [(f.kind, f.path, f.data) for f in found] == [("overhang", "Frame/Lip", {"+z": pytest.approx(1.0)})]


# grounding: the defective pump fixture, whose clips key none of its supports or their carriers, keeps its findings.
# Mutation: every leaf counted as moving (the three overhangs vanish).
def test_grounding_findings_on_the_defective_fixture_are_unchanged(defective):
    found = run(defective, Context(), only={"grounding"})
    assert [(f.kind, f.path) for f in found] == [
        ("overhang", "Bed/ShaftPed"), ("overhang", "Delivery/OnionB1"), ("overhang", "Delivery/OnionB2")]


def test_animation_refuses_a_stretch_key_that_sets_only_one_component():
    """Mutation: drop _STRETCH from the partial_triplet loop in lints/animation.py."""
    from vsshape.recipes import core
    b = core.Builder({"t": "x"})
    g = b.group("G")
    g.cube("Spring", (0.0, 0.0, 0.0), (2.0, 2.0, 2.0), "t")
    b.add_animation({"name": "cycle", "code": "cycle", "quantityframes": 4, "onAnimationEnd": "Repeat",
                     "keyframes": [{"frame": 0, "elements": {"Spring": {"stretchZ": 1.0}}},
                                   {"frame": 2, "elements": {"Spring": {"stretchZ": 1.5}}}]})
    findings = run(b.to_shape(), Context(clip="cycle"), only={"animation"})
    partial = [f for f in findings if f.kind == "partial_triplet"]
    assert partial and all(f.level == "error" for f in partial)
    assert "stretchZ" in partial[0].message
