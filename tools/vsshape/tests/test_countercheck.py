import json

import numpy as np
import pytest

from vsshape import anim, geom
from vsshape.checks import cli as check
from vsshape.recipes.counters import lid_clip, lid_close_clip, stroke_counter
from vsshape.shape import Shape

AT = (2.4, 5.8, 36.0)
FACES = ("north", "south", "east", "west", "up", "down")


def run(capsys, *argv):
    """Runs `vsshape check countercheck ARGV` and returns (exit code, printed text)."""
    code = check(["countercheck", *[str(a) for a in argv]])
    return code, capsys.readouterr().out


def cycle(keys, q=4):
    """A cycle clip keying CounterLever's turn: `keys` is (frame, rotationX degrees) pairs."""
    return {"code": "cycle", "name": "cycle", "quantityframes": q, "onAnimationEnd": "Repeat", "keyframes": [
        {"frame": f, "elements": {"CounterLever": {"rotationX": v, "rotationY": 0.0, "rotationZ": 0.0}}}
        for f, v in keys]}


def standard(keys=((0, 0.0),)):
    return [lid_clip(), lid_close_clip(), cycle(keys)]


def box(name, lo, hi):
    faces = {f: {"texture": "#iron", "uv": [0, 0, 1, 1]} for f in FACES}
    return {"name": name, "from": [float(v) for v in lo], "to": [float(v) for v in hi], "faces": faces}


def build(tmp_path, clips, drivers=()):
    """The horizontal's counter at AT with `drivers` appended to its elements and `clips` as its animations."""
    into = []
    stroke_counter(into, at=AT, lid=0.2)
    path = tmp_path / "counter.json"
    path.write_text(json.dumps({"textures": {}, "elements": into + list(drivers), "animations": list(clips)}))
    return path


def add(path, *elements):
    """Appends `elements` to the shape file at `path`, which is returned."""
    raw = json.loads(path.read_text())
    raw["elements"] += list(elements)
    path.write_text(json.dumps(raw))
    return path


def world_box(path, name):
    return geom.element_boxes(Shape.load(path))[name]


def lever_extent(path):
    """The world corners of every leaf of the lever, least and greatest."""
    boxes = [b for p, b in geom.element_boxes(Shape.load(path)).items() if p.startswith("Counter/CounterLever")]
    return np.min([lo for lo, _ in boxes], axis=0), np.max([hi for _, hi in boxes], axis=0)


def beside_lever(path, gap):
    """A driver cube of 0.5 voxels across x and 1.0 across y and z, its west face `gap` voxels past the lever's
    east face and centred on the lever's middle y and z."""
    lo, hi = lever_extent(path)
    y, z = (lo[1] + hi[1]) / 2, (lo[2] + hi[2]) / 2
    return box("CounterCam", (hi[0] + gap, y - 0.5, z - 0.5), (hi[0] + gap + 0.5, y + 0.5, z + 0.5))


def far():
    return box("CounterCam", (AT[0] + 6, AT[1], AT[2]), (AT[0] + 6.5, AT[1] + 0.5, AT[2] + 0.5))


def centred_in(path, name, size=0.5):
    lo, hi = world_box(path, name)
    c = [(a + b) / 2 for a, b in zip(lo, hi)]
    return box("CounterCam", [v - size / 2 for v in c], [v + size / 2 for v in c])


def lid_centre_open(path):
    sh = Shape.load(path)
    clip = anim.Clip(anim.clip(sh, "counterlidopen"))
    wm = geom.world_matrices(sh, clip.pose(clip.q - 1.0))
    size = next(e.size for e in sh.walk() if e.path == "Counter/CounterLid")
    c = geom.corners(wm["Counter/CounterLid"], size).mean(axis=0)
    return box("CounterCam", (c - 0.25).tolist(), (c + 0.25).tolist())


# steps: a smooth lever passes. Mutation: the limit path returns True (steps always fault).
def test_steps_passes_a_smooth_lever(capsys, tmp_path):
    code, out = run(capsys, build(tmp_path, standard([(0, 0.0), (2, 10.0)])), "steps")
    assert code == 0, out
    assert "largest step 10.00 deg f2..f0, limit 15.0" in out


# steps: a key 40 deg from the last one faults. Mutation: STEP raised to 1000.
def test_steps_faults_a_step_over_the_limit(capsys, tmp_path):
    code, out = run(capsys, build(tmp_path, standard([(0, 0.0), (1, 40.0)])), "steps")
    assert code == 1 and "largest step 40.00 deg f1..f0, limit 15.0" in out, out


# steps: a step only across the wrap from the last key to the first faults. Mutation: the pair index taken
# as min(i + 1, last), so the wrap pair is dropped.
def test_steps_faults_a_step_only_across_the_wrap(capsys, tmp_path):
    code, out = run(capsys, build(tmp_path, standard([(0, 0.0), (1, 5.0), (2, 20.0)])), "steps")
    assert code == 1 and "largest step 20.00 deg f2..f0" in out, out


# depth: a lever clear of its driver passes. Mutation: the limit path returns True (depth always faults).
def test_depth_passes_a_driver_clear_of_the_lever(capsys, tmp_path):
    path = build(tmp_path, standard())
    add(path, beside_lever(path, 0.5))
    code, out = run(capsys, path, "depth", "--driver", "CounterCam")
    assert code == 0 and "0 past" in out, out


# depth: a driver pushed 0.1 into the arm faults. Mutation: DEPTH raised to 1000.
def test_depth_faults_a_driver_inside_the_lever(capsys, tmp_path):
    path = build(tmp_path, standard())
    add(path, beside_lever(path, -0.1))
    code, out = run(capsys, path, "depth", "--driver", "CounterCam")
    assert code == 1 and "CounterCam" in out and "deep" in out, out


# depth: with no --driver the leaves named Counter* outside Counter/ drive. Mutation: the default rule's
# not-under-Counter test made False, so no leaf drives.
def test_depth_without_a_driver_takes_the_counter_named_leaf(capsys, tmp_path):
    path = build(tmp_path, standard())
    add(path, beside_lever(path, -0.1))
    code, out = run(capsys, path, "depth")
    assert code == 1 and "deep" in out, out


# depth: --driver names a path, and only leaves under it drive. Mutation: under(path, d) replaced by path == d.
def test_depth_driver_path_takes_the_leaves_below_it(capsys, tmp_path):
    path = build(tmp_path, standard())
    add(path, {"name": "Motion", "from": [0, 0, 0], "to": [0, 0, 0], "children": [beside_lever(path, -0.1)]})
    code, out = run(capsys, path, "depth", "--driver", "Motion")
    assert code == 1 and "Motion/CounterCam" in out, out


# rest: a driver 0.5 clear of the arm passes. Mutation: the limit path returns True (rest always faults).
def test_rest_passes_a_driver_clear_of_the_lever(capsys, tmp_path):
    path = build(tmp_path, standard())
    add(path, beside_lever(path, 0.5))
    code, out = run(capsys, path, "rest", "--driver", "CounterCam")
    assert code == 0 and "0 under" in out, out


# rest: a driver 0.01 off the arm is under REST. Mutation: REST set to 0.0.
def test_rest_faults_a_driver_nearly_touching_the_lever(capsys, tmp_path):
    path = build(tmp_path, standard())
    add(path, beside_lever(path, 0.01))
    code, out = run(capsys, path, "rest", "--driver", "CounterCam")
    assert code == 1 and "1 under" in out, out


# standing: the counter at rest with nothing in it passes. Mutation: the return made True.
def test_standing_passes_a_counter_with_no_part_inside_it(capsys, tmp_path):
    path = add(build(tmp_path, standard()), far())
    code, out = run(capsys, path, "standing")
    assert code == 0 and "0 inside" in out, out


# standing: a cube inside the south wall stands inside the counter. Mutation: the inside threshold v < -1e9.
def test_standing_faults_a_part_inside_the_case(capsys, tmp_path):
    path = build(tmp_path, standard())
    add(path, centred_in(path, "Counter/CounterWallS"))
    code, out = run(capsys, path, "standing")
    assert code == 1 and "Counter/CounterWallS x CounterCam 0.190 deep" in out, out


# lid: the lid opened clear of a far driver passes. Mutation: the return made True.
def test_lid_passes_a_lid_that_opens_clear(capsys, tmp_path):
    path = add(build(tmp_path, standard()), far())
    code, out = run(capsys, path, "lid")
    assert code == 0 and "0 past" in out, out


# lid: a cube at the open lid's middle is cut through by the lid. Mutation: DEPTH raised to 1000.
def test_lid_faults_a_part_the_open_lid_runs_into(capsys, tmp_path):
    path = build(tmp_path, standard())
    add(path, lid_centre_open(path))
    code, out = run(capsys, path, "lid")
    assert code == 1 and "CounterCam" in out and "deep" in out, out


# closed: the shut clip mirrors the open clip and passes. Mutation: the return made True.
def test_closed_passes_the_mirrored_clip(capsys, tmp_path):
    code, out = run(capsys, build(tmp_path, standard()), "closed")
    assert code == 0, out
    assert "counterlidclosed: keys CounterLid alone, 30 frames" in out and "no fault" in out, out


# closed: no counterlidclosed clip faults. Mutation: the missing-clip branch returns False.
def test_closed_faults_a_copy_with_no_shut_clip(capsys, tmp_path):
    code, out = run(capsys, build(tmp_path, [lid_clip()]), "closed")
    assert code == 1 and "no such clip" in out, out


# closed: a key on another part faults. Mutation: the keys-only-CounterLid guard removed.
def test_closed_faults_a_clip_keying_another_part(capsys, tmp_path):
    shut = lid_close_clip()
    shut["keyframes"][0]["elements"]["CounterBoss"] = {"rotationX": 0.0}
    code, out = run(capsys, build(tmp_path, [lid_clip(), shut]), "closed")
    assert code == 1 and "keys other than CounterLid" in out and out.count(";") == 0, out


# closed: 31 frames against counterlidopen's 30 faults. Mutation: the frame-count guard removed.
def test_closed_faults_a_frame_count_that_differs(capsys, tmp_path):
    shut = lid_close_clip()
    shut["quantityframes"] = 31
    code, out = run(capsys, build(tmp_path, [lid_clip(), shut]), "closed")
    assert code == 1 and "31 frames, counterlidopen has 30" in out and out.count(";") == 0, out


# closed: a first pose other than counterlidopen's last faults. Mutation: the first-pose guard disabled.
def test_closed_faults_a_first_pose_that_is_not_the_open_last(capsys, tmp_path):
    shut = lid_close_clip(90.0)
    code, out = run(capsys, build(tmp_path, [lid_clip(), shut]), "closed")
    assert code == 1 and "first pose is not counterlidopen's last" in out and out.count(";") == 0, out


# closed: a last pose other than counterlidopen's first faults. Mutation: the last-pose guard disabled.
def test_closed_faults_a_last_pose_that_is_not_the_open_first(capsys, tmp_path):
    shut = lid_close_clip()
    shut["keyframes"][-1]["elements"]["CounterLid"]["rotationZ"] = 5.0
    code, out = run(capsys, build(tmp_path, [lid_clip(), shut]), "closed")
    assert code == 1 and "last pose is not counterlidopen's first" in out and out.count(";") == 0, out


# closed: a clip that stops rather than holds faults. Mutation: the Hold guard disabled.
def test_closed_faults_a_clip_that_does_not_hold(capsys, tmp_path):
    shut = lid_close_clip()
    shut["onAnimationEnd"] = "Stop"
    code, out = run(capsys, build(tmp_path, [lid_clip(), shut]), "closed")
    assert code == 1 and "does not end on Hold" in out and out.count(";") == 0, out
