import json
import math
import re
from pathlib import Path

import numpy as np
import pytest

from vsshape import anim, geom, poses
from vsshape.checks import cli as check
from vsshape.checks import uvwrapcheck
from vsshape.checks.uvwrapcheck import round_runs
from vsshape.recipes import uvmap
from vsshape.recipes.uvmap import Directed, unroll
from vsshape.cli import main as vsshape_main
from vsshape.uvunroll import cli as uvunroll_cli
from vsshape.shape import Shape

FIX = Path(__file__).parent / "fixtures" / "checks"
SPEC = str(FIX / "spec.json")


def run(capsys, *argv):
    """Runs `vsshape check ARGV` and returns (exit code, printed text)."""
    code = check([str(a) for a in argv])
    return code, capsys.readouterr().out


def variant(tmp_path, name, edit):
    """A copy of fixture `name` with `edit(raw)` applied, written under tmp_path."""
    raw = json.loads((FIX / name).read_text())
    edit(raw)
    out = tmp_path / name
    out.write_text(json.dumps(raw))
    return out


def element(raw, name):
    stack = list(raw["elements"])
    while stack:
        e = stack.pop()
        if e["name"] == name:
            return e
        stack += e.get("children", [])
    raise KeyError(name)


# Poses: layers add. Mutation: merge() taking the later layer's rotation alone.
def test_layered_run_adds_turns():
    sh = Shape({"elements": [{"name": "A", "from": [0, 0, 0], "to": [1, 1, 1]}], "animations": [
        {"code": "spin", "quantityframes": 10, "keyframes": [
            {"frame": 0, "elements": {"A": {"rotationY": 0}}}, {"frame": 5, "elements": {"A": {"rotationY": 50}}}]},
        {"code": "set", "quantityframes": 1, "keyframes": [{"frame": 0, "elements": {"A": {"rotationY": 7}}}]}]})
    (label, p), = [r for r in poses.run(sh, "spin+set@0", 1.0) if r[0].endswith("f5")]
    assert label == "spin+set@0 f5"
    assert p["A"].rot[1] == pytest.approx(57.0)


# Poses: a ramp scales one held pose. Mutation: ramp poses not scaled by t.
def test_ramp_scales_from_rest_to_the_held_pose():
    sh = Shape({"elements": [{"name": "A", "from": [0, 0, 0], "to": [1, 1, 1]}], "animations": [
        {"code": "set", "quantityframes": 1, "keyframes": [{"frame": 0, "elements": {"A": {"offsetX": 4}}}]}]})
    run_ = poses.run(sh, "set@0~4", 1.0)
    assert [p["A"].offset[0] for _, p in run_] == pytest.approx([0, 1, 2, 3, 4])


def turn(keys, q, end=None):
    """A shape of elements A and B and one clip `c` of q frames, keyed by (frame, {name: channels})."""
    clip = {"code": "c", "quantityframes": q, "keyframes": [{"frame": f, "elements": e} for f, e in keys]}
    if end:
        clip["onAnimationEnd"] = end
    return Shape({"elements": [{"name": n, "from": [0, 0, 0], "to": [1, 1, 1]} for n in "AB"], "animations": [clip]})


# anim: A turns 400 deg from f0 (flagged) to f20 while B is keyed at f10. The game resolves A at f10 by a raw lerp
# (200) and takes the short way only between resolved keyframes, with the flag of A's key left of each: 0 to 200
# and 200 to 400 are each -160, so f5 reads -80 and f15 120 (a raw lerp reads 100 and 300, the short way between
# A's own keys 10 and 30). Mutation: resolved() taking the short way between the element's own flagged keys.
def test_pose_resolves_each_keyframe_raw_then_turns_between_them():
    sh = turn([(0, {"A": {"rotationY": 0, "rotShortestDistanceY": True}, "B": {"offsetX": 0}}),
               (10, {"B": {"offsetX": 1}}), (20, {"A": {"rotationY": 400}})], 30)
    assert anim.pose_at(sh, "c", 10)["A"].rot[1] == pytest.approx(200.0)
    assert anim.pose_at(sh, "c", 5)["A"].rot[1] == pytest.approx(-80.0)
    assert anim.pose_at(sh, "c", 15)["A"].rot[1] == pytest.approx(120.0)


# anim: 0 at f0 with the flag, 270 at f10 without it, on 20 frames: f0 to f10 turns the short way (-45 at f5),
# f10 back to f0 across the clip's end the long way (135 at f15). Mutations: the flags ignored in Clip.pose; the
# flags read from the right pose instead of the left.
def test_flagged_key_turns_short_and_unflagged_key_long():
    sh = turn([(0, {"A": {"rotationY": 0, "rotShortestDistanceY": True}}), (10, {"A": {"rotationY": 270}})], 20)
    assert anim.pose_at(sh, "c", 5)["A"].rot[1] == pytest.approx(-45.0)
    assert anim.pose_at(sh, "c", 15)["A"].rot[1] == pytest.approx(135.0)


# anim: A turns 0 (flagged) at f0 to 400 at f10 and is stretched at f5 by a key without the flag. The game takes a
# pose's flags from the left key of the last channel group the element keys, stretch after rotation, so f0 to f5
# (0 to 200) lerps raw: 100 at f2.5, not -80. Mutation: resolved() reading the flags of the rotation group alone.
def test_flags_come_from_the_last_keyed_group():
    sh = turn([(0, {"A": {"rotationY": 0, "rotShortestDistanceY": True}}), (5, {"A": {"stretchX": 1}}),
               (10, {"A": {"rotationY": 400}})], 20)
    assert anim.pose_at(sh, "c", 2.5)["A"].rot[1] == pytest.approx(100.0)


# anim: a Hold clip keyed to f10 of 20 lerps back toward its first key after f10 and holds f10's pose in its final
# frame, as ClientAnimator draws it. Mutation: the Hold branch removed from Clip.pose.
def test_hold_clip_holds_its_left_pose_in_the_final_frame():
    sh = turn([(0, {"A": {"offsetX": 0}}), (10, {"A": {"offsetX": 10}})], 20, "Hold")
    assert anim.pose_at(sh, "c", 18)["A"].offset[0] == pytest.approx(2.0)
    assert anim.pose_at(sh, "c", 19.5)["A"].offset[0] == pytest.approx(10.0)


# anim: a keyframe at quantityframes is refused as the game refuses it; a clip without keyframes poses nothing.
# Mutations: the ValueError removed from Clip; the empty guard removed from Clip.pose.
def test_clip_refuses_a_key_past_its_frames_and_poses_an_empty_clip_empty():
    with pytest.raises(ValueError, match="not below quantityframes 10"):
        anim.pose_at(turn([(0, {"A": {"offsetX": 0}}), (10, {"A": {"offsetX": 1}})], 10), "c", 0)
    assert anim.pose_at(turn([], 10), "c", 3) == {}


# facecheck: a visible face with no texture. Mutation: visible() returning False.
def test_facecheck_reports_a_visible_untextured_face(capsys, tmp_path):
    path = variant(tmp_path, "flush.json", lambda r: element(r, "A")["faces"]["west"].update(texture="#none"))
    code, out = run(capsys, "facecheck", path)
    assert code == 1
    assert "A west: texture '#none'" in out


# facecheck: a face hidden inside another box is not reported. Mutation: visible() returning True.
def test_facecheck_skips_a_hidden_face(capsys, tmp_path):
    path = variant(tmp_path, "flush.json", lambda r: element(r, "B")["faces"]["west"].update(texture="#none"))
    code, out = run(capsys, "facecheck", path)
    assert code == 0
    assert "1 at fault, 0 of them visible" in out


# facecheck: a created face of a plain texture at 0,0. Mutation: cornered() returning False.
def test_facecheck_holds_a_created_random_face_off_the_corner(capsys, tmp_path):
    def add(r):
        r["elements"].append({"name": "New", "from": [8, 0, 0], "to": [9, 1, 1], "faces": {
            f: {"texture": "#iron", "uv": [0, 0, 1, 1]} for f in ("north", "east", "south", "west", "up", "down")}})
    path = variant(tmp_path, "flush.json", add)
    code, out = run(capsys, "facecheck", path, FIX / "flush.json", "--table", SPEC)
    assert code == 1
    assert out.count("created, origin 0,0 on random texture 'iron'") == 6
    assert "6 faces created" in out


# facecheck: a patterned face may take any rotation its row lists. Mutation: the rotation list read as one value.
def test_facecheck_takes_any_listed_rotation(capsys, tmp_path):
    def add(r):
        r["elements"].append({"name": "Strap", "from": [8, 0, 0], "to": [9, 1, 1], "faces": {
            f: {"texture": "#leather", "uv": [0, 0, 1, 1], "rotation": 90}
            for f in ("north", "east", "south", "west", "up", "down")}})
    path = variant(tmp_path, "flush.json", add)
    code, out = run(capsys, "facecheck", path, FIX / "flush.json", "--table", SPEC)
    assert code == 0, out


def moved_faces(tmp_path, *names):
    """flush.json with the north face of each named element moved to uv 2,2..6,6, its size kept."""
    def edit(r):
        for n in names:
            element(r, n)["faces"]["north"]["uv"] = [2, 2, 6, 6]
    return variant(tmp_path, "flush.json", edit)


def changes_spec(tmp_path, changes):
    spec = json.loads(Path(SPEC).read_text())
    spec["changes"] = changes
    out = tmp_path / "changes.json"
    out.write_text(json.dumps(spec))
    return out


# facecheck: a listed shipped-face change passes with its reason printed, an unlisted one fails.
# Mutation: the changes entry never looked up (entry = None).
def test_facecheck_allows_a_listed_shipped_face_change(capsys, tmp_path):
    spec = changes_spec(tmp_path, [{"element": "A", "face": "north", "reason": "uv ran past its texture"}])
    code, out = run(capsys, "facecheck", moved_faces(tmp_path, "A"), FIX / "flush.json", "--table", SPEC)
    assert code == 1
    assert "A north: shipped face changed: uv [1, 1, 5, 5] rotation 0 now [2, 2, 6, 6] rotation 0" in out
    code, out = run(capsys, "facecheck", moved_faces(tmp_path, "A"), FIX / "flush.json", "--table", spec)
    assert code == 0
    assert "A north: shipped face changed: uv [1, 1, 5, 5] rotation 0 now [2, 2, 6, 6] rotation 0; allowed: uv ran " \
           "past its texture" in out
    code, out = run(capsys, "facecheck", moved_faces(tmp_path, "A", "B"), FIX / "flush.json", "--table", spec)
    assert code == 1
    assert "B north: shipped face changed" in out and "1 at fault" in out


# facecheck: a face retextured from the shipped one may take a new uv of its size; the same move with the texture
# kept is a shipped-face change. Mutation: the texture comparison dropped.
def test_facecheck_frees_the_uv_of_a_retextured_face(capsys, tmp_path):
    def edit(r):
        face = element(r, "A")["faces"]["north"]
        face["uv"] = [2, 2, 6, 6]
        face["texture"] = "#leather"
    code, out = run(capsys, "facecheck", variant(tmp_path, "flush.json", edit), FIX / "flush.json", "--table", SPEC)
    assert code == 0 and "shipped face changed" not in out
    code, out = run(capsys, "facecheck", moved_faces(tmp_path, "A"), FIX / "flush.json", "--table", SPEC)
    assert code == 1 and "A north: shipped face changed" in out


# facecheck: an entry whose face is as shipped is printed as unused. Mutation: the unused loop removed.
def test_facecheck_names_an_unused_change(capsys, tmp_path):
    spec = changes_spec(tmp_path, [{"element": "B", "face": "north", "reason": "r"}])
    code, out = run(capsys, "facecheck", moved_faces(tmp_path), FIX / "flush.json", "--table", spec)
    assert code == 0
    assert "changes: B north unused, the face is as shipped" in out


# facecheck: an entry naming an element the copy lacks is a usage error. Mutation: the missing-element return removed.
def test_facecheck_change_naming_a_missing_element_is_a_usage_error(capsys, tmp_path):
    spec = changes_spec(tmp_path, [{"element": "Nope", "face": "north", "reason": "r"}])
    code, out = run(capsys, "facecheck", moved_faces(tmp_path), FIX / "flush.json", "--table", spec)
    assert (code, out.strip()) == (2, "changes: no element Nope")


def octagon(drop=None, arms=2.0):
    """fallen's octagon along y as raw elements, Shaft2's 4 x 2: the cross, its transposed box and four chamfers
    1.414 x 1, each pivoted on its own outer corner of the cross. `arms` is the cross's width on z; 4 tan 22.5 deg
    gives the regular octagon, its chamfers sized to close it."""
    L = 6.0
    w = (4 - arms) / 2
    c = w * 1.4142
    kids = [{"name": "X", "from": [w, 0.01, -w], "to": [4 - w, 6.01, arms + w]}]
    for i, (frm, to, org, rot) in enumerate((([0, -0.01, 0], [c, L - 0.01, w], [0, -0.01, 0], 45),
                                             ([4 - c, -0.01, 0], [4, L - 0.01, w], [4, -0.01, 0], -45),
                                             ([0, -0.01, arms - w], [c, L - 0.01, arms], [0, -0.01, arms], -45),
                                             ([4 - c, -0.01, arms - w], [4, L - 0.01, arms], [4, -0.01, arms], 45))):
        kids.append({"name": f"C{i}", "from": frm, "to": to, "rotationOrigin": org, "rotationY": rot})
    if drop is not None:
        kids.pop(drop)
    for k in kids:
        k["faces"] = {"north": {"texture": "#iron"}}
    return {"name": "Bar", "from": [0, 0, 0], "to": [4, L, arms], "faces": {"north": {"texture": "#iron"}},
            "children": kids}


# octcheck: counts fallen's construction. Mutation: the chamfer count test (len(chamfers) != 4) removed.
def test_octcheck_faults_a_missing_chamfer(capsys, tmp_path):
    good = tmp_path / "good.json"
    good.write_text(json.dumps({"textures": {"iron": "x"}, "elements": [octagon()]}))
    code, out = run(capsys, "octcheck", good)
    assert code == 0, out
    assert "across 4.0000 x 4.0000 on the axes" in out
    bad = tmp_path / "bad.json"
    bad.write_text(json.dumps({"textures": {"iron": "x"}, "elements": [octagon(drop=2)]}))
    code_bad, out_bad = run(capsys, "octcheck", bad)
    assert code_bad == 1
    assert "3 chamfers turned 45 deg, not 4" in out_bad


# octcheck: --regular takes globs. Mutation: the match put back to `el.path in regular`.
def test_octcheck_regular_glob_holds_every_bar_regular(capsys, tmp_path):
    regular = tmp_path / "regular.json"
    regular.write_text(json.dumps({"textures": {"iron": "x"}, "elements": [octagon(arms=4 * 0.4142)]}))
    code, out = run(capsys, "octcheck", regular, "--regular", "*")
    assert code == 0, out
    chamfered = tmp_path / "chamfered.json"
    chamfered.write_text(json.dumps({"textures": {"iron": "x"}, "elements": [octagon()]}))
    code, out = run(capsys, "octcheck", chamfered)
    assert code == 0, out
    code, out = run(capsys, "octcheck", chamfered, "--regular", "*")
    assert code == 1
    assert "not 1.6568 (regular)" in out


def rect_bar(n=0.5, drop=None, lift=None, wide_x=None):
    """A cast bar along y as raw elements, 4 x 2.4 across: the cross, a child n in along x and n out along z (centred,
    not the transpose), and four chamfers n by 1.4 n, each pivoted on its own outer corner of the cross.
    `lift` moves chamfer i's pivot (not its box) 0.3 along x; `wide_x` sets the box's inset along x."""
    L = 6.0
    ix = n if wide_x is None else wide_x
    kids = [{"name": "X", "from": [ix, 0.01, -n], "to": [4 - ix, L - 0.01, 2.4 + n]}]
    for i, (pa, pb, sa, sb, rot) in enumerate(((0, 0, 1, -1, -45), (4, 0, -1, -1, 45), (0, 2.4, 1, 1, 45),
                                              (4, 2.4, -1, 1, -45))):
        xs = sorted((pa, pa + sa * n))
        zs = sorted((pb, pb + sb * 1.4 * n))
        k = {"name": f"C{i}", "from": [xs[0], 0.02, zs[0]], "to": [xs[1], L - 0.02, zs[1]],
             "rotationOrigin": [pa, 0.02, pb], "rotationY": rot}
        if i == lift:
            k["rotationOrigin"][0] += 0.3
        kids.append(k)
    if drop is not None:
        kids.pop(drop)
    for k in kids:
        k["faces"] = {"north": {"texture": "#iron"}}
    return {"name": "Rod", "from": [0, 0, 0], "to": [4, L, 2.4], "faces": {"north": {"texture": "#iron"}},
            "children": kids}


def run_rect(capsys, tmp_path, bar, extra=()):
    f = tmp_path / "rect.json"
    f.write_text(json.dumps({"textures": {"iron": "x"}, "elements": [bar, *extra]}))
    return run(capsys, "octcheck", f)


# octcheck: a chamfered rectangular bar passes with no arms rule. Mutation: the `and not rect` removed from
# check()'s arms rule.
def test_octcheck_holds_a_chamfered_rectangular_bar_without_the_arms_rule(capsys, tmp_path):
    code, out = run_rect(capsys, tmp_path, rect_bar())
    assert code == 0, out
    assert "Rod  axis y" in out
    assert "across 4.0000 x 3.4000 on the axes" in out


# octcheck: the box must be inset and outset by the same n. Mutation: the `abs((size[a] - k.size[a]) - (k.size[b]
# - size[b])) < 2e-3` guard removed from the rectangle recogniser.
def test_octcheck_rectangle_recogniser_wants_equal_inset_and_outset(capsys, tmp_path):
    code, out = run_rect(capsys, tmp_path, rect_bar(wide_x=0.3))
    assert code == 1
    assert "0 transposed boxes, not 1" in out


# octcheck: a 45 deg child pivoted on no corner is not counted, and a parent with only such children is not read.
# Mutations: `and on_corner(head, k, ax)` removed from measure()'s chamfers; the on_corner skip removed from check().
def test_octcheck_does_not_count_a_fillet_off_the_corners(capsys, tmp_path):
    fillet = {"name": "Fillet", "from": [1, 0, 1], "to": [2, 6, 2], "rotationOrigin": [1.5, 0, 1.5], "rotationY": 45,
              "faces": {"north": {"texture": "#iron"}}}
    crown = {"name": "Crown", "from": [0, 0, 0], "to": [4, 6, 2], "faces": {"north": {"texture": "#iron"}},
             "children": [fillet]}
    code, out = run_rect(capsys, tmp_path, crown)
    assert code == 0, out
    assert "Crown" not in out
    bar = rect_bar()
    bar["children"].append(fillet)
    code, out = run_rect(capsys, tmp_path, bar)
    assert code == 0, out
    assert "4 chamfers" not in out and "Rod  axis y" in out


# octcheck: a chamfer moved off its corner faults, as a missing one. Mutation: the on-corner test in measure()'s
# chamfers removed (the moved one counts and the corner it left is shared or its fault differs).
@pytest.mark.parametrize("bar", (rect_bar, octagon))
def test_octcheck_faults_a_chamfer_moved_off_its_corner(capsys, tmp_path, bar):
    b = bar()
    b["children"][2]["rotationOrigin"][0] += 0.3
    code, out = run_rect(capsys, tmp_path, b)
    assert code == 1
    assert "3 chamfers turned 45 deg, not 4" in out


# octcheck: a bar with an X box and all four chamfers off the corners faults. Mutation: the `m is None and` removed
# from check()'s skip (the bar is not read and nothing is said).
@pytest.mark.parametrize("bar", (rect_bar, octagon))
def test_octcheck_faults_a_bar_whose_chamfers_are_all_off_the_corners(capsys, tmp_path, bar):
    b = bar()
    for k in b["children"][1:]:
        k["rotationOrigin"][0] += 0.3
    code, out = run_rect(capsys, tmp_path, b)
    assert code == 1
    assert "0 chamfers turned 45 deg, not 4" in out


# octcheck: the chamfers must close the section. Mutation: the hole test (`dev.min() < -tol`) removed.
def test_octcheck_faults_a_rectangular_bar_whose_chamfers_do_not_close(capsys, tmp_path):
    b = rect_bar()
    for k in b["children"][1:]:
        k["to"][0] = k["from"][0] + 0.2 if k["from"][0] < 2 else k["to"][0]
        k["from"][0] = k["to"][0] - 0.2 if k["from"][0] >= 2 else k["from"][0]
    code, out = run_rect(capsys, tmp_path, b)
    assert code == 1
    assert "a hole" in out


# octcheck: fallen's own octagons are reported, not held. Mutation: own octagons' faults kept.
def test_octcheck_does_not_hold_the_shipped_octagons(capsys, tmp_path):
    bad = tmp_path / "bad.json"
    bad.write_text(json.dumps({"textures": {"iron": "x"}, "elements": [octagon(drop=2)]}))
    code, out = run(capsys, "octcheck", bad, bad)
    assert code == 0
    assert "(fallen's, shipped)" in out


# octcheck: a mitre wheel's bored hub is not a bar. Mutation: is_eye made to return False.
def test_octcheck_passes_a_mitre_wheel_from_the_recipe(capsys, tmp_path):
    from vsshape.recipes.gears import mitre_wheel
    els: list = []
    mitre_wheel(els, teeth=24, pitch_r=7.05, face=1.5, apex=7.9, hub=(6.0, 4.8), eye=4.0, phase=3.75,
                addendum=0.75, dedendum=0.85)
    wheel = tmp_path / "wheel.json"
    wheel.write_text(json.dumps({"textures": {}, "elements": els}))
    code, out = run(capsys, "octcheck", wheel)
    assert code == 0, out
    assert "Hub1  bored gear hub (eye chamfers), not held" in out
    assert "0 octagons the copy builds; no fault" in out


# octcheck: a bar with a wrong transposed box still faults. Mutation: is_eye made to return True.
def test_octcheck_still_faults_a_bar_with_a_wrong_box(capsys, tmp_path):
    bar = octagon()
    bar["children"][0]["to"] = [3.5, 6.01, 3]
    bad = tmp_path / "bad.json"
    bad.write_text(json.dumps({"textures": {"iron": "x"}, "elements": [bar]}))
    code, out = run(capsys, "octcheck", bad)
    assert code == 1
    assert "0 transposed boxes, not 1" in out


def ring(missing=None, slabs=4):
    """steamhammer's octring: a bored octagon along y, 8 across, square hole 2 across, as WorldDoc builds it; the
    first `slabs` of its four diagonal leaves, (+x -z), (-x -z), (+x +z), (-x +z) in that order."""
    from vsshape.recipes.worlddoc import WorldDoc
    doc = WorldDoc(1)
    h, s_, k = 4.0, 2.0, 1.0
    g = doc.add(None, "Ring", [0, 0, 0], [0, 0, 0], "iron")
    for nm, f, t in (("West", [-h, 0, -s_], [-k, 2, s_]), ("East", [k, 0, -s_], [h, 2, s_]),
                     ("North", [-k, 0, -s_], [k, 2, -k]), ("South", [-k, 0, k], [k, 2, s_]),
                     ("ZN", [-s_, 0.005, -h], [s_, 1.995, -s_]), ("ZS", [-s_, 0.005, s_], [s_, 1.995, h])):
        if nm != missing:
            doc.add(g, nm, f, t, "iron")
    for sx, sz in ((1, -1), (-1, -1), (1, 1), (-1, 1))[:slabs]:
        doc.slab(g, None, (sx * h, sz * s_), (sx * s_, sz * h), (0, 0), (0, 2), (0.01, 1.99), "iron", thick=h - s_)
    return g


# ringcheck and WorldDoc.slab: a closed ring, and an arm left out of it as a hole. Mutation: holes counted as 0.
def test_ringcheck_finds_the_hole_of_a_missing_arm(capsys, tmp_path):
    p = tmp_path / "ring.json"
    p.write_text(json.dumps({"textures": {"iron": "x"}, "elements": [ring()]}))
    code, out = run(capsys, "ringcheck", p)
    assert code == 0, out
    assert "square hole 2.00  holes 0  bumps 0" in out
    p.write_text(json.dumps({"textures": {"iron": "x"}, "elements": [ring(missing="ZS")]}))
    code, out = run(capsys, "ringcheck", p)
    assert code == 1
    holes = int(out.split("holes ")[1].split()[0])
    assert holes > 50


# ringcheck: four bolt heads turned 45 deg about y with no unturned box are not a bored octagon. Mutation: the
# no-unturned-box test removed (max() of nothing raises).
def test_ringcheck_passes_over_a_ring_of_four_heads(capsys, tmp_path):
    heads = [{"name": f"Head{j}", "from": [1.0, 0, -0.2], "to": [1.4, 0.3, 0.2], "rotationOrigin": [0, 0, 0],
              "rotationY": 45.0 + 90.0 * j, "faces": {"north": {"texture": "#iron"}}} for j in range(4)]
    bolts = {"name": "Bolts", "from": [8, 8, 8], "to": [8, 8, 8], "rotationOrigin": [8, 8, 8], "children": heads}
    p = tmp_path / "bolts.json"
    p.write_text(json.dumps({"textures": {"iron": "x"}, "elements": [bolts]}))
    code, out = run(capsys, "ringcheck", p)
    assert code == 0, out
    assert "0 bored octagons, 0 plate rings; no fault" in out


# ringcheck: a complete bored octagon prints no OPEN line. Mutation: open_courses reading 4 turned leaves as open
# (len(turned) in (2, 3) made in (2, 3, 4)).
def test_ringcheck_complete_octagon_is_not_open(capsys, tmp_path):
    code, out = run(capsys, "ringcheck", write_ring(tmp_path, ring()))
    assert code == 0, out
    assert "OPEN" not in out and "0 open courses" in out and "1 bored octagons" in out


# ringcheck: a bored octagon with one diagonal leaf gone is open and named, as is one with two gone. Mutations:
# open_courses yielding nothing for bored octagons; the missing bearings not named (gone left empty).
def test_ringcheck_octagon_missing_a_diagonal_is_open(capsys, tmp_path):
    r = ring()
    r["children"].pop(-1)
    code, out = run(capsys, "ringcheck", write_ring(tmp_path, r))
    assert code == 1
    assert "OPEN Ring  bored octagon, 3 of 4 diagonal leaves, 1 missing: -x+z" in out and "1 open courses" in out
    r["children"].pop(-1)
    code, out = run(capsys, "ringcheck", write_ring(tmp_path, r))
    assert code == 1
    assert "2 of 4 diagonal leaves, 2 missing: +x+z, -x+z" in out


# ringcheck: the same octagon with its course declared in --arcs (by glob, by ref) passes and prints open on purpose.
# Mutations: --arcs ignored; the glob match removed (the ref still matches); the ref match removed (the glob still).
@pytest.mark.parametrize("arc", ["Ri*", "Ring/East="])
def test_ringcheck_arcs_declares_an_open_octagon(capsys, tmp_path, arc):
    r = ring()
    r["children"].pop(-1)
    code, out = run(capsys, "ringcheck", write_ring(tmp_path, r), "--arcs", "Nope", arc)
    assert code == 0, out
    assert "open on purpose (--arcs)" in out and "0 open courses" in out


# ringcheck: diagonal leaves two to a corner are no octagon's, so no open course. Mutation: the one-leaf-per-corner
# test removed from open_courses.
def test_ringcheck_two_leaves_on_one_corner_are_not_a_course(capsys, tmp_path):
    r = ring(slabs=1)
    r["children"].append(dict(r["children"][-1]))
    r["children"].append(dict(r["children"][-1]))
    code, out = run(capsys, "ringcheck", write_ring(tmp_path, r))
    assert code == 0, out
    assert "OPEN" not in out and "0 open courses" in out


# ringcheck: an octagon with a flat arm gone, its diagonals all there, is no open course but still holes, as before.
# Mutation: holes counted as 0 in check.
def test_ringcheck_octagon_missing_a_flat_still_faults(capsys, tmp_path):
    code, out = run(capsys, "ringcheck", write_ring(tmp_path, ring(missing="ZS")))
    assert code == 1
    assert "OPEN" not in out and "0 open courses" in out
    assert int(out.split("holes ")[1].split()[0]) > 50


# ringcheck: a plate ring of 7 is open naming its turn, and --arcs holds back its holes too. Mutations: the plate
# ring half of open_courses removed; the held list not filtered by on_purpose.
def test_ringcheck_plate_ring_missing_a_plate_is_open(capsys, tmp_path):
    p = write_ring(tmp_path, plate_ring("y", drop=3))
    code, out = run(capsys, "ringcheck", p)
    assert code == 1
    assert "OPEN Ring  plate ring of 7, 1 turns missing: 135 deg" in out
    code, out = run(capsys, "ringcheck", p, "--arcs", "Ring")
    assert code == 0 and "open on purpose (--arcs)" in out and "plate ring of 7" in out


def plate_ring(axis, drop=None, bore_in=None, regular=False):
    """fallen's hollow octagon along `axis` as a plate ring, 4 across with a 2 bore: a zero-size group at (8, 8, 8)
    holding 8 plates, plate k turned 45 k deg about the axis, the flats 2 wide, the diagonal plates 1.5 h / sqrt 2
    out; plate `drop` left out, plate 0's inner face at `bore_in` from the axis. `regular`: every plate the flats'
    reach and 4 tan 22.5 deg wide, the plated pipe's regular octagon."""
    h_in, h_out, c = 1.0, 2.0, 1.5 / np.sqrt(2)
    kids = []
    for k in range(8):
        lo, hi, w = (h_in, h_out, h_out) if k % 2 == 0 else (c * h_in, c * h_out, h_out / np.sqrt(2))
        if regular:
            lo, hi, w = h_in, h_out, 2 * h_out * np.tan(np.radians(22.5))
        if k == 0 and bore_in is not None:
            lo = bore_in
        s0, s1 = 0.01 * (k % 2), 4 - 0.01 * (k % 2)
        frm, to = {"x": ([s0, lo, -w / 2], [s1, hi, w / 2]), "y": ([-w / 2, s0, lo], [w / 2, s1, hi]),
                   "z": ([lo, -w / 2, s0], [hi, w / 2, s1])}[axis]
        kids.append({"name": f"P{k}", "from": frm, "to": to, "rotationOrigin": [0, 0, 0],
                     "rotation" + axis.upper(): 45.0 * k, "faces": {"north": {"texture": "#iron"}}})
    if drop is not None:
        kids.pop(drop)
    return {"name": "Ring", "from": [8, 8, 8], "to": [8, 8, 8], "children": kids}


def write_ring(tmp_path, ring_):
    p = tmp_path / "ring.json"
    p.write_text(json.dumps({"textures": {"iron": "x"}, "elements": [ring_]}))
    return p


# ringcheck and octcheck: a plate ring on each axis is fallen's octagon, closed, its bore found. Mutation: the
# section sampled across x and z whatever the ring's axis (a, b = 0, 2 in check_plate_rings and measure_ring).
@pytest.mark.parametrize("axis", ["x", "y", "z"])
def test_plate_ring_on_each_axis_is_read(capsys, tmp_path, axis):
    p = write_ring(tmp_path, plate_ring(axis))
    code, out = run(capsys, "ringcheck", p)
    assert code == 0, out
    assert f"Ring  plate ring of 8 on {axis} " in out
    assert "across 4.00  bore 2.00  holes 0  bumps 0" in out
    assert "0 bored octagons, 1 plate rings; no fault" in out
    code, out = run(capsys, "octcheck", p)
    assert code == 0, out
    assert "across 4.0000 on the flats, 4.2426 on the diagonals, bore 2.0000" in out
    assert "1 octagons the copy builds; no fault" in out


# ringcheck and octcheck: a plate ring of one plate eight times (the plated pipe's) is held regular. Mutation:
# is_regular returning False.
def test_regular_plate_ring_is_held_regular(capsys, tmp_path):
    p = write_ring(tmp_path, plate_ring("y", regular=True))
    code, out = run(capsys, "ringcheck", p)
    assert code == 0, out
    assert "Ring  regular plate ring of 8 on y " in out
    code, out = run(capsys, "octcheck", p)
    assert code == 0, out
    assert "across 4.0000 on the flats, 4.0000 on the diagonals, bore 2.0000" in out


# ringcheck: a set with two plates on one turn (a pinion's teeth) or plates on two pivots is not a plate ring.
# Mutations: the one-plate-per-turn test removed from plate_rings; the one-pivot test removed.
@pytest.mark.parametrize("edit", ["twice", "pivot"])
def test_plate_ring_guards(capsys, tmp_path, edit):
    r = plate_ring("y")
    if edit == "twice":
        r["children"].append(dict(r["children"][3], name="P8"))
    else:
        r["children"][3]["rotationOrigin"] = [0.5, 0, 0]
    code, out = run(capsys, "ringcheck", write_ring(tmp_path, r))
    assert code == 0, out
    assert "0 bored octagons, 0 plate rings; no fault" in out


# ringcheck and octcheck: a plate ring short of a plate is still a ring and shows its hole. Mutations: holes
# counted as 0 in check_plate_rings; the open-bearing fault removed from measure_ring.
def test_plate_ring_missing_a_plate_faults(capsys, tmp_path):
    p = write_ring(tmp_path, plate_ring("x", drop=2))
    code, out = run(capsys, "ringcheck", p)
    assert code == 1
    assert int(out.split("holes ")[1].split()[0]) > 50
    code, out = run(capsys, "octcheck", p)
    assert code == 1
    assert "Ring: open on " in out


# ringcheck and octcheck: a plate run into the bore. Mutations: bumps counted as 0 in check_plate_rings; the
# plate-in-the-bore fault (the bore's reach short of its octagon) removed from measure_ring.
def test_plate_ring_with_a_plate_in_the_bore_faults(capsys, tmp_path):
    p = write_ring(tmp_path, plate_ring("z", bore_in=0.5))
    code, out = run(capsys, "ringcheck", p)
    assert code == 1
    assert int(out.split("bumps ")[1].split()[0]) > 10
    code, out = run(capsys, "octcheck", p)
    assert code == 1
    assert "FAULT Ring: a plate 0.5" in out and "into the bore at" in out


def split_ring(boss=False):
    """The regular plate ring along y with each plate cut in two across its width, the second half a child of the
    first (recipes.core.split_oversize's remainder); `boss`: plate 0 also carries a child 1 wide, the plate's height,
    standing 0.5 proud of the flat."""
    r = plate_ring("y", regular=True)
    for p in r["children"]:
        lo, hi = p["from"], p["to"]
        half = (hi[0] - lo[0]) / 2
        p["to"] = [lo[0] + half, hi[1], hi[2]]
        p["children"] = [{"name": p["name"] + "b", "from": [half, 0, 0], "to": [2 * half, hi[1] - lo[1], hi[2] - lo[2]],
                          "faces": {"north": {"texture": "#iron"}}}]
    if boss:
        p0 = r["children"][0]
        depth = p0["to"][2] - p0["from"][2]
        p0["children"].append({"name": "Boss", "from": [0.5, 0, 0.5], "to": [1.5, 4, depth + 0.5],
                               "faces": {"north": {"texture": "#iron"}}})
    return r


# ringcheck and octcheck: a plate cut in two, its remainder a child, covers the ring with that child. Mutations:
# check_plate_rings and measure_ring each reading the plates alone (`kids` for `plate_pieces(kids)`).
def test_plate_ring_of_split_plates_is_closed(capsys, tmp_path):
    p = write_ring(tmp_path, split_ring())
    code, out = run(capsys, "ringcheck", p)
    assert code == 0, out
    assert "regular plate ring of 8 on y " in out and "holes 0  bumps 0" in out
    code, out = run(capsys, "octcheck", p)
    assert code == 0, out
    assert "across 4.0000 on the flats, 4.0000 on the diagonals, bore 2.0000" in out


# ringcheck and octcheck: a child of a plate that spans its box on one axis only (a boss) is not part of it, so a boss
# standing proud of the flat is no bump. Mutation: plate_pieces taking every child (the two-axis test removed).
def test_plate_ring_boss_is_no_piece(capsys, tmp_path):
    p = write_ring(tmp_path, split_ring(boss=True))
    code, out = run(capsys, "ringcheck", p)
    assert code == 0, out
    assert "holes 0  bumps 0" in out
    code, out = run(capsys, "octcheck", p)
    assert code == 0, out


# octcheck: a plate ring with one plate turned 30 deg off its 45 deg step is still held, and that plate faults.
# Mutation: octcheck reading plate_rings without STRAY (the ring is skipped and passes).
def test_octcheck_faults_a_plate_turned_off_the_45_deg_steps(capsys, tmp_path):
    r = plate_ring("y")
    r["children"][1]["rotationY"] = 75.0
    code, out = run(capsys, "octcheck", write_ring(tmp_path, r))
    assert code == 1, out
    assert "FAULT Ring/P1: a plate turned 75 deg, off the 45 deg steps" in out
    assert "1 octagons the copy builds; faults" in out


# octcheck: a group is no plate ring with more than STRAY plates off the steps, or under 4 on them. Mutations: the
# stray count test removed from plate_rings; the 4-on-the-steps test removed.
@pytest.mark.parametrize("turns", [[0, 45, 90, 135, 180, 200, 250, 290], [0, 45, 90, 120, 150]])
def test_octcheck_plate_ring_stray_guards(capsys, tmp_path, turns):
    r = plate_ring("y")
    r["children"] = r["children"][:len(turns)]
    for k, t in zip(r["children"], turns):
        k["rotationY"] = float(t)
    code, out = run(capsys, "octcheck", write_ring(tmp_path, r))
    assert code == 0, out
    assert "0 octagons the copy builds; no fault" in out


# bearingfit: a closed housing has no gap. Mutation (fixture): the top housing box raised 0.5.
def test_bearingfit_closed_and_opened_housing(capsys, tmp_path):
    code, out = run(capsys, "bearingfit", FIX / "bearing.json", "--spec", SPEC)
    assert code == 0
    assert "gaps 0" in out
    opened = variant(tmp_path, "bearing.json", lambda r: element(r, "HTop").update({"from": [4, 9.5, 6]}))
    code, out = run(capsys, "bearingfit", opened, "--spec", SPEC)
    assert code == 1
    assert int(out.split("gaps ")[1].split()[0]) > 0


# bearingfit: a `-REF` in turning leaves a part out of the shaft. Mutation: the shaft built with matches() over the
# turning refs, as before.
def test_bearingfit_turning_honours_minus_ref(capsys, tmp_path):
    def add(r):
        r["elements"].append(
            {"name": "Collar", "from": [0, 3, 3], "to": [12, 13, 13], "faces": {"north": {"texture": "#iron"}}})
    path = variant(tmp_path, "bearing.json", add)
    spec = json.loads(Path(SPEC).read_text())
    spec["bearings"][0]["turning"] = ["Shaft", "Collar"]
    sp = tmp_path / "spec.json"
    sp.write_text(json.dumps(spec))
    code, out = run(capsys, "bearingfit", path, "--spec", sp)
    assert code == 1
    spec["bearings"][0]["turning"] = ["Shaft", "Collar", "-Collar"]
    sp.write_text(json.dumps(spec))
    code, out = run(capsys, "bearingfit", path, "--spec", sp)
    assert code == 0
    assert "gaps 0" in out


# bearingfit: a bush proud of its housing. Mutation: the bush end test (min < 0) removed.
def test_bearingfit_faults_a_proud_bush(capsys, tmp_path):
    def add(r):
        element(r, "Housing")["children"].append(
            {"name": "Bush", "from": [3.5, 9, 7], "to": [8, 9.2, 9], "faces": {"north": {"texture": "#iron"}}})
    path = variant(tmp_path, "bearing.json", add)
    spec = json.loads(Path(SPEC).read_text())
    spec["bearings"][0].update(housing=["Housing", "-Housing/Bush"], bush=["Housing/Bush"])
    sp = tmp_path / "spec.json"
    sp.write_text(json.dumps(spec))
    code, out = run(capsys, "bearingfit", path, "--spec", sp)
    assert code == 1
    assert "bush ends in -0.50..-0.50" in out


# bearingfit: a bush flush-in with the boss it sits in, which stands proud of the housing, is measured against its
# seat. Mutation: the seat refs ignored (the housing used).
def test_bearingfit_measures_a_bush_against_its_seat(capsys, tmp_path):
    def add(r):
        r["elements"].append(
            {"name": "Boss", "from": [3.5, 11, 6], "to": [8.5, 11.5, 10], "faces": {"north": {"texture": "#iron"}}})
        element(r, "Housing")["children"].append(
            {"name": "Bush", "from": [3.75, 9, 7], "to": [8.25, 9.2, 9], "faces": {"north": {"texture": "#iron"}}})
    path = variant(tmp_path, "bearing.json", add)
    spec = json.loads(Path(SPEC).read_text())
    spec["bearings"][0].update(housing=["Housing", "-Housing/Bush"], bush=["Housing/Bush"])
    sp = tmp_path / "spec.json"
    sp.write_text(json.dumps(spec))
    code, out = run(capsys, "bearingfit", path, "--spec", sp)
    assert code == 1
    assert "bush ends in -0.25..-0.25 and -0.25..-0.25" in out
    spec["bearings"][0]["seat"] = ["Boss"]
    sp.write_text(json.dumps(spec))
    code, out = run(capsys, "bearingfit", path, "--spec", sp)
    assert code == 0
    assert "bush ends in 0.25..0.25 and 0.25..0.25" in out


# bearingfit: a shaft that stops short of a slice. Mutation: --through ignored.
def test_bearingfit_through_counts_a_missing_shaft(capsys, tmp_path):
    short = variant(tmp_path, "bearing.json", lambda r: element(r, "Shaft").update({"to": [5, 9, 9]}))
    code, _ = run(capsys, "bearingfit", short, "--spec", SPEC)
    assert code == 0
    code, out = run(capsys, "bearingfit", short, "--spec", SPEC, "--through")
    assert code == 1
    assert "(no shaft)" in out


# bearingfit: a shaft wholly out of its housing's span is a fault, not a crash. Mutation: the no-shaft branch removed.
def test_bearingfit_faults_a_housing_with_no_shaft(capsys, tmp_path):
    away = variant(tmp_path, "bearing.json",
                   lambda r: element(r, "Shaft").update({"from": [9, 7, 7], "to": [12, 9, 9]}))
    code, out = run(capsys, "bearingfit", away, "--spec", SPEC)
    assert code == 1
    assert "no turning part in any slice  FAULT" in out


# mesh: rate mode measures the overlap and holds it to --limit. Mutation: the limit test (v.max() > limit) removed.
def test_mesh_depth_and_limit(capsys):
    code, out = run(capsys, "mesh", FIX / "mesh.json", "--spec", SPEC, "--slide", "GearB:2,0,0")
    assert code == 1
    assert "worst 0.50 at t0.0000" in out
    code, out = run(capsys, "mesh", FIX / "mesh.json", "--spec", SPEC, "--slide", "GearB:2,0,0", "--limit", "0.6")
    assert code == 0


# mesh: a tooth wholly inside its mate is found from its own side only. Mutation: depth measured one way only.
def test_mesh_depth_both_ways(capsys, tmp_path):
    inner = variant(tmp_path, "mesh.json", lambda r: element(r, "ToothB").update({"from": [0.5, 0.5, 0.5],
                                                                                  "to": [1.5, 1.5, 1.5]}))
    code, out = run(capsys, "mesh", inner, "--spec", SPEC, "--slide", "GearB:0,0,0")
    assert code == 1
    assert "worst 0.50 at t0.0000" in out
    code, out = run(capsys, "mesh", inner, "--spec", SPEC, "--slide", "GearB:0,0,0", "--one-way")
    assert code == 0
    assert "worst 0.00 at t0.0000" in out


def engage_out(capsys, tmp_path, raw, pair, *argv, **keys):
    p = tmp_path / "gears.json"
    p.write_text(json.dumps(raw))
    spec = gears_spec(tmp_path, [{"name": "a/b", "a": pair[0], "b": pair[1], "pitch": 15, **keys}])
    return run(capsys, "mesh", p, "--spec", spec, "--run", "rest", "--engage", *argv)


def spur(name, at, turn=0.0, lo=2.0, hi=3.0):
    """tube()'s 16-gon ring with every other plate left out: eight teeth `lo`..`hi` out, turned `turn` deg."""
    g = tube(name, at, 0, 2, rot={"Z": turn}, lo=lo, hi=hi)
    g["children"] = g["children"][::2]
    return g


# mesh: two 8-tooth spur wheels 3.06 to their corners on axes 5.5 apart reach 0.61 past each other; 8 apart they do
# not mesh. Mutation: the engagement test (e < limit) removed.
def test_mesh_engagement_spur_pair_and_gears_apart(capsys, tmp_path):
    raw = raw_of(spur("A", [4, 8, 0]), spur("B", [9.5, 8, 0], 22.5))
    code, out = engage_out(capsys, tmp_path, raw, (["A"], ["B"]))
    assert code == 0 and "engagement a/b 0.61  meshes" in out
    raw = raw_of(spur("A", [4, 8, 0]), spur("B", [12, 8, 0], 22.5))
    code, out = engage_out(capsys, tmp_path, raw, (["A"], ["B"]))
    assert code == 1 and "engagement a/b 0.00  FAULT: does not mesh" in out


# mesh: a pinion (bore 2, tips 3.06) 2.5 off the axis of an internal ring (tips 5.0) reaches 0.56 past the ring's
# tips, the ring's tip read at its end nearer its axis. Mutation: `inner` never set in _tip().
def test_mesh_engagement_internal_ring(capsys, tmp_path):
    raw = raw_of(spur("Ring", [4, 8, 0], 22.5, lo=5.0, hi=6.5), spur("Pinion", [6.5, 8, 0]))
    code, out = engage_out(capsys, tmp_path, raw, (["Ring"], ["Pinion"]), "--limit", "0.5")
    assert code == 0 and "engagement a/b 0.56  meshes" in out


# mesh: a spur wheel on z and a 0.5 thick one turned onto x, their axes passing 5.5 apart, reach 0.61 past each other along the
# common perpendicular; 6.0 apart, 0.11, too shallow to mesh. Mutation: the skew branch removed (crossing axes read
# from their closest approach as a bevel's apex).
def test_mesh_engagement_skew_axes(capsys, tmp_path):
    def crossed(y):
        g = tube("B", [4, y, 1], -0.25, 0.25, rot={"Y": 90})
        g["children"] = g["children"][::2]
        return g
    code, out = engage_out(capsys, tmp_path, raw_of(spur("A", [4, 8, 0], 22.5), crossed(13.5)), (["A"], ["B"]))
    assert code == 0 and "engagement a/b 0.61  meshes" in out
    code, out = engage_out(capsys, tmp_path, raw_of(spur("A", [4, 8, 0], 22.5), crossed(14.0)), (["A"], ["B"]))
    assert code == 1 and "engagement a/b 0.11  FAULT: does not mesh" in out


# mesh: a gear named by single teeth, its wheel's last tooth left out and one plate of a far wheel D added, lies
# wholly inside no turned set; it takes its wheel's axis, the set holding seven of its eight leaves, and reads as the
# whole wheel does. Mutation: the axis taken from the set holding the fewest of its leaves.
def test_mesh_engagement_axis_of_the_set_holding_the_teeth(capsys, tmp_path):
    raw = raw_of(spur("A", [4, 8, 0]), spur("B", [9.5, 8, 0], 22.5), tube("D", [20, 20, 0], 0, 2))
    teeth = [f"A/A{k}" for k in range(0, 14, 2)] + ["D/D0"]
    code, out = engage_out(capsys, tmp_path, raw, (teeth, ["B"]))
    assert code == 0 and "engagement a/b 0.61  meshes" in out


# mesh: a gear with no turned set has no axis to read the working depth along. Mutation: the no-axis return removed.
def test_mesh_engagement_needs_each_gears_axis(capsys):
    code, out = run(capsys, "mesh", FIX / "mesh.json", "--spec", SPEC, "--run", "rest", "--engage")
    assert code == 2 and "a/b: gear a has no turned set to read an axis from" in out


# The P7 lane's mitre wheel (propose.py MITRE).
MITRE_P7 = dict(teeth=24, pitch_r=7.05, face=1.5, apex=7.9, hub=(6.0, 4.8), eye=4.0, phase=3.75, addendum=0.75,
                dedendum=0.85, tex="iron")


def mitre_pair(capsys, tmp_path, at=(0.0, 0.0, 0.0), *argv, **pinion):
    """mesh --engage --depth 1.06 on a mitre crown on z through (8, 8) and a pinion turned onto -x, both MITRE_P7,
    their pitch cones meeting at (8, 8, 7.9): 1.06 the working depth of two 0.75 addenda read square to the pitch
    element. The pinion is drawn `at` off that, its wheel's numbers overridden by `pinion`. The pair carries the
    lane's "turn" and "axis" as its checks file does."""
    from vsshape.recipes.gears import mitre_wheel
    crown, pin = [], []
    mitre_wheel(crown, **MITRE_P7, name="C")
    mitre_wheel(pin, **{**MITRE_P7, **pinion}, name="P")
    wheel = {"name": "Wheel", "from": [0, 0, 0], "to": [0, 0, 0], "children": pin}
    turned = {"name": "Pinion", "from": [0, 0, 0], "to": [0, 0, 0], "rotationOrigin": [8, 8, 7.9], "rotationY": 90,
              "children": [wheel]}
    raw = raw_of({"name": "Crown", "from": [0, 0, 0], "to": [0, 0, 0], "children": crown},
                 {"name": "At", "from": list(at), "to": list(at), "children": [turned]})
    return engage_out(capsys, tmp_path, raw, (["Crown/CTeeth"], ["At/Pinion/Wheel/PTeeth"]), "--depth", "1.06", *argv,
                      turn="Wheel", axis="z")


# mesh: a mitre pinion drawn 0.8 off the crown, along the crown's axis, reaches 0.49 (1.06 less 0.8 sin 45), short of
# the 1.06 the pair is drawn to. Mutation: the depth test (abs(e - depth) > depth_tol) removed.
def test_mesh_engagement_pinion_off_the_crown(capsys, tmp_path):
    code, out = mitre_pair(capsys, tmp_path)
    assert code == 0 and "engagement a/b 1.07  meshes" in out
    code, out = mitre_pair(capsys, tmp_path, (0.0, 0.0, 0.8))
    assert code == 1 and "engagement a/b 0.49  FAULT: wants 1.06 within 0.2" in out


# mesh: a mitre pinion moved 1.0 out along its own axis reaches 0.35 (1.06 less 1.0 sin 45). Mutation: the bevel's
# line of centres taken square to gear a's axis, as a spur pair's (d = (1, 0) for every pair).
def test_mesh_engagement_pinion_along_its_axis(capsys, tmp_path):
    code, out = mitre_pair(capsys, tmp_path, (-1.0, 0.0, 0.0))
    assert code == 1 and "engagement a/b 0.35  FAULT: wants 1.06 within 0.2" in out


# mesh: a mitre pinion with its addendum cut to 0.3 reaches 0.74 (1.06 less 0.45 sin 45); within --depth-tol 0.5 it
# passes. Mutation: --depth-tol ignored (a fixed 0.2).
def test_mesh_engagement_addendum_cut(capsys, tmp_path):
    code, out = mitre_pair(capsys, tmp_path, addendum=0.3)
    assert code == 1 and "engagement a/b 0.74  FAULT: wants 1.06 within 0.2" in out
    code, out = mitre_pair(capsys, tmp_path, (0.0, 0.0, 0.0), "--depth-tol", "0.5", addendum=0.3)
    assert code == 0 and "engagement a/b 0.74  meshes" in out


# mesh: a mitre pinion drawn 0.8 into the crown reaches 1.63, its tips past the crown's roots. Mutation: the overlap
# of the swept solids read in place of tip to tip (0.72).
def test_mesh_engagement_pinion_into_the_crown(capsys, tmp_path):
    code, out = mitre_pair(capsys, tmp_path, (0.0, 0.0, -0.8))
    assert code == 1 and "engagement a/b 1.63  FAULT: wants 1.06 within 0.2" in out


def pinion_rack(capsys, tmp_path, off=0.0, along=0.0, *argv, swap=False, short=False):
    """mesh --engage on a 12-tooth spur_wheel pinion on z through (20, 10), the default pitch, and a racks.rack of 12
    teeth along x on its minus side with the pinion's pitch circle on the rack's pitch line, the bar moved `off`
    voxels from there away from the pinion and `along` voxels along its length. The pair is (pinion, rack), or
    (rack, pinion) with `swap`; with `short` the rack is one tooth on a bar a pitch long, shorter than it is thick."""
    from vsshape.recipes.gears import PITCH, spur_wheel
    from vsshape.recipes.racks import pitch_line, rack
    pin, bar = [], []
    spur_wheel(pin, teeth=12, axis=(0.0, 0.0), hub=(3.0, 2.4))
    n, first = (1, PITCH / 2) if short else (12, 8.0 * PITCH)
    rack(bar, teeth=n, phase=0.0 if short else PITCH, length=PITCH if short else 14.0 * PITCH,
         origin=(20.0 - first + along, pitch_line(10.0, 12) - off, 0.0))
    pinion = {"name": "Pin", "from": [20, 10, 0], "to": [20, 10, 0], "rotationOrigin": [20, 10, 0], "children": pin}
    pair = (["Pin"], ["Rack"])[::-1 if swap else 1]
    return engage_out(capsys, tmp_path, raw_of(pinion, *bar), pair, *argv)


# mesh: a spur_wheel pinion (addendum 0.4) on a racks.rack bar (addendum 0.4) at the pitch reads their 0.8 working
# depth, whichever gear is a. Mutation: the rack branch removed (gear b's missing axis a usage error again).
def test_mesh_engagement_pinion_on_a_rack(capsys, tmp_path):
    for swap in (False, True):
        code, out = pinion_rack(capsys, tmp_path, 0.0, 0.0, "--depth", "0.8", swap=swap)
        assert code == 0 and re.search(r"engagement a/b 0\.(79|8\d)  meshes", out), out


# mesh: the bar moved 0.5 off the pitch line away from the pinion reads 0.5 less, 0.5 toward it 0.5 more, a bar
# the pinion's axis does not lie over reads 0, and a one-tooth bar shorter than it is thick reads as the long one.
# Mutations: the tip taken from the bar's far end in place of the end facing the pinion; the over-the-length test
# removed; the tooth axis taken as the shorter extent alone.
def test_mesh_engagement_rack_off_the_pitch_line(capsys, tmp_path):
    out = pinion_rack(capsys, tmp_path, 0.5)[1]
    assert re.search(r"engagement a/b 0\.3\d  meshes", out), out
    code, out = pinion_rack(capsys, tmp_path, 0.5, 0.0, "--depth", "0.8", "--depth-tol", "0.1")
    assert code == 1 and re.search(r"engagement a/b 0\.3\d  FAULT: wants 0.80 within 0.1", out), out
    out = pinion_rack(capsys, tmp_path, -0.5)[1]
    assert re.search(r"engagement a/b 1\.3\d  meshes", out), out
    out = pinion_rack(capsys, tmp_path, 0.0, 20.0)[1]
    assert "engagement a/b 0.00  FAULT: does not mesh" in out
    assert re.search(r"engagement a/b 0\.(79|8\d)  meshes", pinion_rack(capsys, tmp_path, short=True)[1])


# mesh: the bar a half pitch along its length puts tooth on tooth: the two-way depth reads 0.50 and faults, as it does
# for a wheel pair; in tune it reads 0.09. Mutation: the rack branch removed.
def test_mesh_rack_half_pitch_shift_overlaps(capsys, tmp_path):
    from vsshape.recipes.gears import PITCH
    code, out = pinion_rack(capsys, tmp_path)
    assert code == 0 and "worst 0.09 at rest" in out
    code, out = pinion_rack(capsys, tmp_path, 0.0, PITCH / 2)
    assert code == 1 and "worst 0.50 at rest" in out and "100%  FAULT" in out, out


# mesh: an overlap small against --limit is still deep in a thin tooth. Mutation: the share divided by the larger
# dimension of the leaves in place of the least.
def test_mesh_share_of_the_thinner_tooth(capsys, tmp_path):
    thin = variant(tmp_path, "mesh.json", lambda r: element(r, "ToothB").update({"from": [1.5, 0.5, 0.5],
                                                                                 "to": [3.5, 1.0, 1.5]}))
    args = ("mesh", thin, "--spec", SPEC, "--slide", "GearB:0,0,0", "--limit", "0.6")
    code, out = run(capsys, *args)
    assert code == 0
    code, out = run(capsys, *args, "--share", "0.5")
    assert code == 1
    assert "share 1.00  FAULT: past the share of the thinner tooth" in out
    code, out = run(capsys, *args, "--share", "1.0")
    assert code == 0


# mesh: a share past --share faults where --limit does not. Mutation: the share test (frac.max() > share) removed.
def test_mesh_share_faults_on_thick_teeth_too(capsys):
    args = ("mesh", FIX / "mesh.json", "--spec", SPEC, "--slide", "GearB:2,0,0", "--limit", "0.6")
    code, out = run(capsys, *args, "--share", "0.2")
    assert code == 1
    assert "share 0.25  FAULT" in out
    code, out = run(capsys, *args, "--share", "0.3")
    assert code == 0


def apex_spec(tmp_path):
    raw = json.loads(Path(SPEC).read_text())
    raw["meshes"][0]["apex"] = [1.75, 1, 5]
    out = tmp_path / "apex.json"
    out.write_text(json.dumps(raw))
    return out


BEVEL_PAIRS = {  # (crown teeth, pinion teeth, crown pitch_r, pinion pitch_r, pinion phase) of a pair meshed at its apex
    "32:8": (32, 8, 8.0, 2.0, 22.5),
    "6:12": (6, 12, 4.0, 8.0, 0.0),
}


def bevel_pair(tmp_path, name, pinion_phase=None, wheel="bevel"):
    """A crown on z through (8, 8) and a pinion turned about their shared apex onto x, the pair `name` of BEVEL_PAIRS,
    each wheel's hub 0.4 and 0.3 of its pitch radius, no arms; the pinion's wheel is group Wheel and the crown's is
    Crown. wheel="mitre" draws both as 45-degree mitre wheels on one apex. Returns (shape path, spec path)."""
    from vsshape.recipes.gears import bevel_wheel, mitre_wheel
    nc, npn, rc, rp, phase = BEVEL_PAIRS[name]
    phase = phase if pinion_phase is None else pinion_phase
    ratio = nc / npn
    ac, ap = rc / ratio + 0.85, rp * ratio + 0.85
    common = dict(addendum=0.5, dedendum=0.6, arms=0, root_thick=0.5, tex="iron", face=1.0, eye=0.0, hub_z=(0.0, 0.8))
    crown, pin = [], []
    if wheel == "bevel":
        bevel_wheel(crown, teeth=nc, mate_teeth=npn, pitch_r=rc, apex=ac, hub=(0.4 * rc, 0.3 * rc), phase=0.0, **common)
        bevel_wheel(pin, teeth=npn, mate_teeth=nc, pitch_r=rp, apex=ap, hub=(0.4 * rp, 0.3 * rp), phase=phase,
                    **common)
    else:
        ap = ac = rc + 0.85
        mitre_wheel(crown, teeth=nc, pitch_r=rc, apex=ac, hub=(0.4 * rc, 0.3 * rc), phase=0.0, **common)
        mitre_wheel(pin, teeth=npn, pitch_r=rp, apex=ap, hub=(0.4 * rp, 0.3 * rp), phase=phase, **common)
    group = lambda nm, kids, **kw: {"name": nm, "from": [0, 0, 0], "to": [0, 0, 0], "children": kids, **kw}
    wheel_g = group("Wheel", pin, rotationOrigin=[8, 8, 0])
    pin_g = group("Pin", [wheel_g], rotationOrigin=[8, 8, ap], rotationY=90)
    place = group("Place", [pin_g])
    place["from"] = place["to"] = [0, 0, ac - ap]
    raw = raw_of(group("Crown", crown, rotationOrigin=[8, 8, 0]), place)
    shape, spec = tmp_path / "bevel.json", tmp_path / "bevel-spec.json"
    shape.write_text(json.dumps(raw))
    spec.write_text(json.dumps({"meshes": [{"name": "a/b", "a": {"refs": ["Crown/Teeth"]},
                                            "b": {"refs": ["Place/Pin/Wheel/Teeth"]}, "pitch": 15}]}))
    return shape, spec


def bevel_turn(capsys, shape, spec, name, ratio_scale=1.0):
    """mesh --engage over a full turn of the pinion's Wheel, the crown turned against it at the tooth ratio times
    `ratio_scale`, the overlap held to 0.1."""
    nc, npn = BEVEL_PAIRS[name][:2]
    return run(capsys, "mesh", shape, "--spec", spec, "--engage", "--limit", "0.1", "--samples", "24",
               "--turn", "Wheel:360", "--turn", f"Crown:{-360.0 * npn / nc * ratio_scale:g}")


@pytest.mark.parametrize("name", sorted(BEVEL_PAIRS))
def test_mesh_bevel_pair_meshes_at_its_ratio(capsys, tmp_path, name):
    """A 32:8 and a 6:12 pair of bevel_wheel at right angles on one apex mesh over a full pinion turn at the tooth
    ratio. Fails when bevel_wheel's cone half-angle is fixed at 45 degrees (tan(delta) = 1.0), when its band's back is
    placed at apex - pitch_r, and when its tooth halves lean at 45 degrees on the 32:8 pair."""
    shape, spec = bevel_pair(tmp_path, name)
    code, out = bevel_turn(capsys, shape, spec, name)
    assert code == 0, out
    worst = float(out.split("worst ")[1].split()[0])
    engage = float(out.split("engagement a/b ")[1].split()[0])
    assert worst <= 0.1 and engage >= 0.3 and "meshes" in out


def test_mesh_bevel_pair_faults_off_its_ratio_and_phase(capsys, tmp_path):
    """The 32:8 pair turned at half its ratio, or with the pinion's first tooth on the crown's, runs the teeth
    through each other. Fails when mesh's overlap test (v.max() > limit) is removed."""
    shape, spec = bevel_pair(tmp_path, "32:8")
    code, out = bevel_turn(capsys, shape, spec, "32:8", 0.5)
    assert code == 1 and "FAULT" in out
    shape, spec = bevel_pair(tmp_path, "32:8", pinion_phase=0.0)
    code, out = bevel_turn(capsys, shape, spec, "32:8")
    assert code == 1 and "FAULT" in out


def test_mesh_bevel_pair_of_mitre_wheels_does_not_mesh(capsys, tmp_path):
    """A 32:8 pair drawn with 45-degree mitre wheels on one apex reaches no working depth; the control for the pair
    above. Fails when mesh --engage's engagement test (e < limit) is removed."""
    shape, spec = bevel_pair(tmp_path, "32:8", wheel="mitre")
    code, out = bevel_turn(capsys, shape, spec, "32:8")
    assert code == 1 and "engagement a/b 0.00  FAULT: does not mesh" in out


# mesh: two wheels of a mitre pair stand one distance from the apex. Mutation: the apex test
# (abs(da - db) > tol) removed.
def test_mesh_apex_faults_a_wheel_moved_along_its_axis(capsys, tmp_path):
    spec = apex_spec(tmp_path)
    args = ("mesh", FIX / "mesh.json", "--spec", spec, "--slide", "GearB:0,0,0", "--limit", "1")
    code, out = run(capsys, *args)
    assert code == 0
    assert "apex a/b a 4.07 b 4.07 from (1.75, 1, 5)  meets" in out
    code, out = run(capsys, *args, "--shift", "GearB:0,0,-1")
    assert code == 1
    assert "apex a/b a 4.07 b 5.06 from (1.75, 1, 5)  FAULT: wheels not at one apex" in out


# mesh: the apex tolerance. Mutation: --apex-tol ignored (a fixed 0.2 used).
def test_mesh_apex_tolerance(capsys, tmp_path):
    spec = apex_spec(tmp_path)
    args = ("mesh", FIX / "mesh.json", "--spec", spec, "--slide", "GearB:0,0,0", "--limit", "1", "--shift",
            "GearB:0,0,-1")
    code, out = run(capsys, *args, "--apex-tol", "5")
    assert code == 0
    assert "meets" in out


# probe and joints: a swept pass through a post is left unless a joint names it. Mutation: joint_of() matching
# only one way round.
def test_probe_sweep_and_joints(capsys, tmp_path):
    code, out = run(capsys, "probe", FIX / "probe.json", "--run", "swing")
    assert "SWEEP Arm" in out and "worst  1.00 @f5" in out
    probe = tmp_path / "probe.txt"
    probe.write_text(out)
    code, out = run(capsys, "joints", probe, "--spec", SPEC)
    assert code == 0
    assert "joint Arm= / Post=: worst 1.00" in out
    spec = tmp_path / "spec.json"
    spec.write_text(json.dumps({"joints": [[["Post="], ["Arm="]], [["Other"], ["Else"]]]}))
    code, out = run(capsys, "joints", probe, "--spec", spec)
    assert code == 0
    spec.write_text(json.dumps({"joints": [[["Other"], ["Else"]]]}))
    code, out = run(capsys, "joints", probe, "--spec", spec)
    assert code == 1
    assert "1 pairs outside the drawn joints" in out


def plate_and_lever(reach):
    """A 0.1-thick plate across x 4..4.1 and a lever on offsetX whose tip ends at x `reach`."""
    return Shape({"elements": [
        {"name": "Plate", "from": [4, 0, 0], "to": [4.1, 8, 8]},
        {"name": "Lever", "from": [0, 3, 3], "to": [3, 4, 4]}], "animations": [
        {"code": "drive", "quantityframes": 2, "keyframes": [
            {"frame": 0, "elements": {"Lever": {"offsetX": 0}}},
            {"frame": 1, "elements": {"Lever": {"offsetX": reach - 3}}}]}]})


# probe: a lever driven to the middle of a 0.1 plate is a strike through it. Mutation: RECORD skipping every depth
# at or under it, thin boxes included.
def test_probe_records_a_strike_through_a_thin_plate(capsys, tmp_path):
    out = tmp_path / "thin.json"
    out.write_text(json.dumps(plate_and_lever(4.05).raw))
    code, text = run(capsys, "probe", out, "--run", "drive")
    assert "SWEEP Lever" in text and "into Plate" in text
    assert "rest  0.00 worst  0.05 @f1" in text


# probe: a lever 0.02 short of the same plate, or flush on its face, is not recorded. Mutation: the thin-box test
# taking any depth within 0.1 of saturation, which records the flush tip at depth 0 (the 0.02 gap is cut earlier,
# by the boxes not touching).
@pytest.mark.parametrize("reach", [3.98, 4.0])
def test_probe_leaves_a_lever_resting_off_a_thin_plate(reach):
    from vsshape.checks.probe import run_probe
    sh = plate_and_lever(reach)
    assert run_probe(sh, "drive", [e for e in sh.walk()], 1.0) == {}


# probe: a hidden subtree is not drawn. Mutation: --hide ignored.
def test_probe_hide(capsys):
    code, out = run(capsys, "probe", FIX / "probe.json", "--run", "swing", "--hide", "Post")
    assert "SWEEP" not in out


# footsweep: reach past the principal and past a golden's collision box. Mutation: the collisionBox read as a whole
# cell.
def test_footsweep_limit_and_golden_box(capsys):
    code, out = run(capsys, "footsweep", FIX / "foot.json")
    assert code == 1
    assert "cell (0, 0, 1)" in out and "worst reach 5.00" in out
    code, out = run(capsys, "footsweep", FIX / "foot.json", "--golden", FIX / "golden.json")
    assert code == 0
    assert "worst reach 1.00" in out
    code, out = run(capsys, "footsweep", FIX / "foot.json", "--extra", "0,0,1")
    assert "worst reach 0.00" in out


# footsweep: a sample on a cell's face counts in its element's cell. Mutation: the nudge toward the element's middle
# removed.
def test_footsweep_attributes_boundary_samples_to_their_element(capsys):
    code, out = run(capsys, "footsweep", FIX / "foot.json")
    cells = [line.split(")")[0] + ")" for line in out.splitlines() if line.startswith("cell")]
    assert cells == ["cell (0, 0, 1)"]


def reaches(tmp_path, reach):
    """A frame whose Body reaches 5 and Arm 3 into cell (0, 0, 1), and a checks file listing `reach`."""
    box = lambda name, frm, to: {"name": name, "from": frm, "to": to, "faces": {"up": {"texture": "#iron"}}}
    shape = tmp_path / "frame.json"
    shape.write_text(json.dumps({"elements": [{"name": "Frame", "from": [0, 0, 0], "to": [0, 0, 0], "children": [
        box("Body", [0, 0, 0], [16, 16, 21]), box("Arm", [0, 0, 16], [2, 2, 19])]}], "animations": []}))
    spec = tmp_path / "checks.json"
    spec.write_text(json.dumps({"reach": reach}))
    return shape, spec


# footsweep --spec reach: a listed reach within its max passes with its reason and leaves its group's line to the
# other elements. Mutation: the allow lookup skipped.
def test_footsweep_passes_a_listed_reach(capsys, tmp_path):
    shape, spec = reaches(tmp_path, [{"element": "Frame/Body", "cell": [0, 0, 1], "max": 5, "reason": "ruled"}])
    code, out = run(capsys, "footsweep", shape, "--spec", spec, "--depth", "1")
    assert code == 0, out
    assert "reach  5.00 (rest) Frame/Body  allowed to 5: ruled" in out
    assert "reach  3.00 (rest) Frame/Arm" in out
    assert "worst reach 3.00" in out


# footsweep --spec reach: a reach past its entry's max fails. Mutation: the max test removed (every listed reach
# allowed).
def test_footsweep_fails_a_reach_past_its_max(capsys, tmp_path):
    shape, spec = reaches(tmp_path, [{"element": "Frame/Body", "cell": [0, 0, 1], "max": 4.5, "reason": "ruled"}])
    code, out = run(capsys, "footsweep", shape, "--spec", spec)
    assert code == 1
    assert "reach  5.00 (rest) Frame/Body  past its allowed 4.5" in out


# footsweep --spec reach: an entry for another cell does not cover the element's reach, and entries not needed
# print unused. Mutations: the cell left out of the allow key; the unused loop removed.
def test_footsweep_reach_entry_holds_to_its_cell_and_prints_unused(capsys, tmp_path):
    shape, spec = reaches(tmp_path, [{"element": "Frame/Body", "cell": [0, 0, -1], "max": 5, "reason": "x"},
                                     {"element": "Frame/Arm", "cell": [0, 0, 1], "max": 5, "reason": "y"}])
    code, out = run(capsys, "footsweep", shape, "--spec", spec)
    assert code == 1
    assert "worst reach 5.00" in out
    assert "reach: Frame/Body [0, 0, -1] unused, the reach passes as drawn" in out
    assert "reach: Frame/Arm [0, 0, 1] unused, the reach passes as drawn" in out


# footsweep --spec reach: an entry naming a group covers the reach of every element under it. Mutation: the lookup
# matching the element's own path only.
def test_footsweep_reach_entry_covers_its_subtree(capsys, tmp_path):
    shape, spec = reaches(tmp_path, [{"element": "Frame", "cell": [0, 0, 1], "max": 5, "reason": "ruled"}])
    code, out = run(capsys, "footsweep", shape, "--spec", spec)
    assert code == 0, out
    assert "reach  5.00 (rest) Frame/Body  allowed to 5: ruled" in out
    assert "worst reach 3.00" in out
    assert "unused" not in out


# footsweep --spec reach: of two entries for one cell, the one nearest the element holds. Mutation: the first
# match taken instead of the longest.
def test_footsweep_nearest_reach_entry_holds(capsys, tmp_path):
    shape, spec = reaches(tmp_path, [{"element": "Frame", "cell": [0, 0, 1], "max": 5, "reason": "group"},
                                     {"element": "Frame/Body", "cell": [0, 0, 1], "max": 4.5, "reason": "body"}])
    code, out = run(capsys, "footsweep", shape, "--spec", spec)
    assert code == 1
    assert "reach  5.00 (rest) Frame/Body  past its allowed 4.5" in out


# footsweep --spec reach: an entry naming an element the shape lacks exits 2. Mutation: the missing-element test
# removed.
def test_footsweep_reach_names_a_missing_element(capsys, tmp_path):
    shape, spec = reaches(tmp_path, [{"element": "Frame/Nope", "cell": [0, 0, 1], "max": 5, "reason": "x"}])
    code, out = run(capsys, "footsweep", shape, "--spec", spec)
    assert code == 2
    assert "reach: no element Frame/Nope" in out


def wraps(capsys, tmp_path, clips, *argv):
    """wrapcheck over wrap.json cut to `clips`: (exit code, {(clip, element): (wrap, before, after, verdict)}, text)."""
    path = variant(tmp_path, "wrap.json", lambda raw: raw.update(
        animations=[a for a in raw["animations"] if a["code"] in clips]))
    code, out = run(capsys, "wrapcheck", path, *argv)
    rows = {(p[0], p[1]): (float(p[2]), float(p[3]), float(p[4]), p[5])
            for p in (line.split() for line in out.splitlines()) if len(p) >= 7 and p[0] in clips}
    return code, rows, out


# wrapcheck: a turn keyed 354 of 360 at f59 of 60 with rotShortestDistance moves 6 deg (0.592 at the corner, radius
# 5.657) across the wrap like every other frame. Mutation: the flag ignored in anim.Clip.pose (a raw lerp back 354
# deg).
def test_wrapcheck_passes_a_turn_one_frame_short(capsys, tmp_path):
    code, rows, _ = wraps(capsys, tmp_path, ["vanilla"])
    assert code == 0
    w, b, a, v = rows[("vanilla", "Wheel")]
    assert (round(w, 3), round(b, 3), round(a, 3), v) == (0.592, 0.592, 0.592, "ok")


# wrapcheck: 0 at f0 and 360 at f59 without the flag unwinds the whole turn in the wrap frame. Mutation: the POP
# branch of verdict() removed.
def test_wrapcheck_fails_a_full_turn_unwinding_as_a_pop(capsys, tmp_path):
    code, rows, _ = wraps(capsys, tmp_path, ["pop"])
    assert code == 1
    w, b, a, v = rows[("pop", "Wheel")]
    assert v == "POP"
    assert w == pytest.approx(2 * np.pi * np.sqrt(32), rel=1e-3)
    assert b == pytest.approx(a, abs=0.001) == pytest.approx(360 / 59 * np.pi / 180 * np.sqrt(32), abs=0.001)


# wrapcheck: the same turn with the flag stands still across the wrap; the clip has no onAnimationEnd, so it
# loops. Mutation: the HITCH branch of verdict() removed; looping() reading only "Repeat".
def test_wrapcheck_fails_a_full_turn_with_the_flag_as_a_hitch(capsys, tmp_path):
    code, rows, _ = wraps(capsys, tmp_path, ["hitch"])
    assert code == 1
    w, b, a, v = rows[("hitch", "Wheel")]
    assert (round(w, 3), v) == (0.0, "HITCH")
    assert min(b, a) > 0.6


# wrapcheck: a rod at rest from f50 through the wrap, moving only after f0, passes; a hitch needs both neighbours
# moving. Mutation: verdict() testing max(before, after) where it tests min.
def test_wrapcheck_passes_a_part_at_rest_across_the_wrap(capsys, tmp_path):
    code, rows, _ = wraps(capsys, tmp_path, ["rest"])
    assert code == 0
    assert rows[("rest", "Rod")] == (0.0, 0.0, pytest.approx(4 / 30, abs=0.001), "ok")


# wrapcheck: a rod that reverses at the wrap, keyed back home at f59, stands a frame at its end of stroke and
# passes. Mutation: `not reverses` dropped from verdict().
def test_wrapcheck_passes_a_part_reversing_at_the_wrap(capsys, tmp_path):
    code, rows, _ = wraps(capsys, tmp_path, ["reverse"])
    assert code == 0
    w, b, a, v = rows[("reverse", "Rod")]
    assert (w, v) == (0.0, "ok")
    assert min(b, a) > 0.1


# wrapcheck: a return drawn across the wrap over 20 frames at twice the stroke's speed passes. Mutation: POP = 1.5.
def test_wrapcheck_passes_a_return_drawn_across_the_wrap(capsys, tmp_path):
    code, rows, _ = wraps(capsys, tmp_path, ["return"])
    assert code == 0
    assert rows[("return", "Rod")] == (pytest.approx(0.2), pytest.approx(0.1), pytest.approx(0.1), "ok")


# wrapcheck: a hammer dropping 10 in 4 frames and lifted over the other 26 across the wrap: the lift runs at 0.154 of
# the drop and passes. Mutation: HITCH = 1/3.
def test_wrapcheck_passes_a_slow_lift_across_the_wrap(capsys, tmp_path):
    code, rows, _ = wraps(capsys, tmp_path, ["stroke"])
    assert code == 0
    assert rows[("stroke", "Rod")] == (pytest.approx(10 / 26, abs=0.001), 2.5, 2.5, "ok")


# wrapcheck: a snap home of 0.05 across the wrap, the part at rest either side, is under FLOOR and passes.
# Mutation: `wrap > FLOOR and` dropped from the POP test.
def test_wrapcheck_passes_a_pop_under_the_floor(capsys, tmp_path):
    code, rows, _ = wraps(capsys, tmp_path, ["creep"])
    assert code == 0
    assert rows[("creep", "Rod")] == (0.05, 0.0, 0.0, "ok")


# wrapcheck: a turn of 0.6 deg a frame (0.059 at the corner) keyed 360 with the flag stands across the wrap but its
# neighbours are under FLOOR, so it passes. Mutation: `min(before, after) > FLOOR and` dropped from the HITCH test.
def test_wrapcheck_passes_a_hitch_under_the_floor(capsys, tmp_path):
    code, rows, _ = wraps(capsys, tmp_path, ["slow"])
    assert code == 0
    w, b, a, v = rows[("slow", "Wheel")]
    assert (w, v) == (0.0, "ok")
    assert 0 < min(b, a) < 0.1


# wrapcheck: a Hold clip has no wrap and is not judged. Mutation: looping() accepting any onAnimationEnd.
def test_wrapcheck_skips_a_held_clip(capsys, tmp_path):
    code, rows, out = wraps(capsys, tmp_path, ["open"])
    assert code == 0
    assert rows == {}
    assert out.splitlines()[-1] == "0 wraps at fault"


# wrapcheck: the rod keyed at f0 and f30 but not at the clip's last keyframe f59; the game resolves it at f59 on its
# own wrap from f30 to f0, 4/30 a frame all the way. Mutations: the ONE-END test removed from check(); anim.resolved()
# holding t at 0 where the next key wraps.
def test_wrapcheck_fails_an_element_keyed_at_one_end(capsys, tmp_path):
    code, rows, _ = wraps(capsys, tmp_path, ["oneend"])
    assert code == 1
    assert rows[("oneend", "Rod")] == (pytest.approx(4 / 30, abs=0.001),) * 3 + ("ONE-END",)
    assert rows[("oneend", "Wheel")][3] == "ok"


# wrapcheck: a keyed element that draws nothing (a pivot with no faces) is listed with no travel, in a clip with no
# leaves at all. Mutation: check() taking judged[0] with no fallback.
def test_wrapcheck_lists_a_keyed_element_without_leaves(capsys, tmp_path):
    code, rows, _ = wraps(capsys, tmp_path, ["empty"])
    assert code == 0
    assert rows == {("empty", "Pivot"): (0.0, 0.0, 0.0, "ok")}


# wrapcheck --spec: a listed wrap passes with its reason, an entry for a wrap that passes is printed unused, and an
# entry naming an element or a clip the shape lacks exits 2. Mutations: the allow lookup skipped; the unused loop
# removed; the missing-element test removed; the missing-clip test removed.
def test_wrapcheck_allow_list(capsys, tmp_path):
    spec = tmp_path / "checks.json"
    spec.write_text(json.dumps({"wraps": [
        {"clip": "pop", "element": "Wheel", "reason": "turned by the drive in code"},
        {"clip": "vanilla", "element": "Wheel", "reason": "not needed"}]}))
    code, rows, out = wraps(capsys, tmp_path, ["pop", "vanilla"], "--spec", spec)
    assert code == 0
    assert rows[("pop", "Wheel")][3] == "POP"
    assert "allowed: turned by the drive in code" in out
    assert "wraps: vanilla Wheel unused, the wrap passes as drawn" in out
    spec.write_text(json.dumps({"wraps": [{"clip": "pop", "element": "Nope", "reason": "x"}]}))
    code, _, out = wraps(capsys, tmp_path, ["pop"], "--spec", spec)
    assert code == 2
    assert "wraps: no element Nope" in out
    spec.write_text(json.dumps({"wraps": [{"clip": "nope", "element": "Wheel", "reason": "x"}]}))
    code, _, out = wraps(capsys, tmp_path, ["pop"], "--spec", spec)
    assert code == 2
    assert "wraps: no clip nope" in out


# jumpcheck: a one-frame move. Mutation: steady() returning True.
def test_jumpcheck(capsys):
    code, out = run(capsys, "jumpcheck", FIX / "probe.json")
    assert code == 1
    assert "JUMP jump              f9 ..10 Arm            travel   5.00" in out
    assert "JUMP swing" not in out


# jumpcheck: four whole turns back in the wrap frame, 360 deg a quarter-frame sample, so each sampled pose matches
# the last. Mutation: cuts = 1 in travels().
def test_jumpcheck_sees_whole_turns_between_samples(capsys, tmp_path):
    p = tmp_path / "wheel.json"
    p.write_text(json.dumps({"elements": [
        {"name": "Wheel", "from": [-2, 0, -2], "to": [2, 1, 2], "rotationOrigin": [0, 0, 0],
         "faces": {"up": {"texture": "#iron"}}}], "animations": [
        {"code": "spin", "quantityframes": 10, "keyframes": [
            {"frame": 0, "elements": {"Wheel": {"rotationY": 0}}},
            {"frame": 9, "elements": {"Wheel": {"rotationY": 1440}}}]}]}))
    code, out = run(capsys, "jumpcheck", p)
    assert code == 0
    assert "WRAP spin              f9 ..0  Wheel          travel  70.28" in out


def keyed(tmp_path, name, xs):
    """A shape whose clip `go` offsets element Part in X by xs[i] at frame i, every frame keyed."""
    p = tmp_path / name
    p.write_text(json.dumps({"elements": [
        {"name": "Part", "from": [0, 0, 0], "to": [1, 1, 1], "rotationOrigin": [0, 0, 0],
         "faces": {"up": {"texture": "#iron"}}}], "animations": [
        {"code": "go", "quantityframes": len(xs), "keyframes": [
            {"frame": i, "elements": {"Part": {"offsetX": x}}} for i, x in enumerate(xs)]}]}))
    return p


# jumpcheck: a part keyed every frame on a crank, travel rising and falling smoothly over the limit, is no jump.
# Mutation: the ramp chain dropped from steady().
def test_jumpcheck_ramp_is_no_jump(capsys, tmp_path):
    xs = np.concatenate([[0], np.cumsum([0.4, 0.5, 0.6, 0.7, 0.8, 0.9, 0.8, 0.7, 0.6, 0.5, 0.4, 0.3])])
    xs = list(xs) + list(xs[-1] - np.cumsum([0.4, 0.5, 0.6, 0.7, 0.8, 0.9, 0.8, 0.7, 0.6, 0.5, 0.4, 0.3]))
    code, out = run(capsys, "jumpcheck", keyed(tmp_path, "crank.json", xs))
    assert code == 0
    assert "jumps 0" in out


# jumpcheck: a part that moves 3 in two frames and holds otherwise is a jump. Mutation: the ramp chain accepting
# a pair that differs by more than STEADY (a run of two frames passing).
def test_jumpcheck_two_frame_burst_is_a_jump(capsys, tmp_path):
    code, out = run(capsys, "jumpcheck", keyed(tmp_path, "burst.json", [0, 0, 0, 3, 6, 6, 6, 6, 6, 0]))
    assert code == 1
    assert "JUMP go                f2 ..3  Part           travel   3.00" in out
    assert "JUMP go                f3 ..4  Part           travel   3.00" in out


# jumpcheck: a single-frame spike inside a steady turn is a jump. Mutation: the ramp chain comparing against the
# frame's neighbours with no STEADY bound.
def test_jumpcheck_spike_in_a_steady_turn_is_a_jump(capsys, tmp_path):
    xs = [0, 1, 2, 3, 4, 5, 8, 6.5, 7.5, 8.5, 9.5, 10.5, 11.5, 12.5]
    code, out = run(capsys, "jumpcheck", keyed(tmp_path, "spike.json", xs))
    assert code == 1
    assert "JUMP go                f5 ..6  Part           travel   3.00" in out


# jumpcheck: a slide back in the wrap frame is a JUMP unless --spec's wraps names it for that clip. Mutation: the
# (clip, element) allow test dropped from check().
def test_jumpcheck_spec_wraps(capsys, tmp_path):
    p = tmp_path / "slide.json"
    p.write_text(json.dumps({"elements": [
        {"name": "Slide", "from": [0, 0, 0], "to": [1, 1, 1], "rotationOrigin": [0, 0, 0],
         "faces": {"up": {"texture": "#iron"}}}], "animations": [
        {"code": "gauge", "quantityframes": 10, "keyframes": [
            {"frame": 0, "elements": {"Slide": {"offsetX": 0}}},
            {"frame": 9, "elements": {"Slide": {"offsetX": 4.5}}}]}]}))
    code, out = run(capsys, "jumpcheck", p)
    assert code == 1
    assert "JUMP gauge             f9 ..0  Slide          travel   4.50" in out
    spec = tmp_path / "checks.json"
    spec.write_text(json.dumps({"wraps": [{"clip": "gauge", "element": "Slide", "reason": "parked by code"}]}))
    code, out = run(capsys, "jumpcheck", p, "--spec", spec)
    assert code == 0
    assert "WRAP gauge             f9 ..0  Slide          travel   4.50" in out
    spec.write_text(json.dumps({"wraps": [{"clip": "other", "element": "Slide", "reason": "parked by code"}]}))
    code, out = run(capsys, "jumpcheck", p, "--spec", spec)
    assert code == 1


def slides(tmp_path):
    """A shape whose clip `throw` slides both Slide and Other 4.5 voxels in its wrap frame."""
    p = tmp_path / "throw.json"
    p.write_text(json.dumps({"elements": [
        {"name": n, "from": [0, 0, 0], "to": [1, 1, 1], "rotationOrigin": [0, 0, 0],
         "faces": {"up": {"texture": "#iron"}}} for n in ("Slide", "Other")], "animations": [
        {"code": "throw", "quantityframes": 10, "keyframes": [
            {"frame": 0, "elements": {n: {"offsetX": 0} for n in ("Slide", "Other")}},
            {"frame": 9, "elements": {n: {"offsetX": 4.5} for n in ("Slide", "Other")}}]}]}))
    return p


def trips(tmp_path, *entries):
    spec = tmp_path / "checks.json"
    spec.write_text(json.dumps({"trips": [
        {"clip": c, "element": e, "limit": lim, "reason": "ruled a trip"} for c, e, lim in entries]}))
    return spec


# jumpcheck: a trip lets its element travel up to its limit, and prints its worst travel. Mutation: the trips
# lookup in check() dropped (--limit used for every element).
def test_jumpcheck_trip_passes_its_element(capsys, tmp_path):
    p = slides(tmp_path)
    code, out = run(capsys, "jumpcheck", p, "--spec", trips(tmp_path, ("throw", "Slide", 4.55), ("throw", "Other", 4.55)))
    assert code == 0
    assert "TRIP throw             Slide          worst travel   4.50 of limit 4.55: ruled a trip" in out
    assert "JUMP" not in out
    code, out = run(capsys, "jumpcheck", p, "--spec", trips(tmp_path, ("throw", "Slide", 4.4), ("throw", "Other", 4.55)))
    assert code == 1
    assert "JUMP throw             f9 ..0  Slide          travel   4.50" in out


# jumpcheck: a trip leaves every other element at --limit. Mutation: the trip limit applied to all elements of the
# clip (trips.get keyed on the clip alone).
def test_jumpcheck_trip_leaves_other_elements_at_the_limit(capsys, tmp_path):
    code, out = run(capsys, "jumpcheck", slides(tmp_path), "--spec", trips(tmp_path, ("throw", "Slide", 4.55)))
    assert code == 1
    assert "JUMP throw             f9 ..0  Other          travel   4.50" in out
    assert "JUMP throw             f9 ..0  Slide" not in out


# jumpcheck: a trip naming an element or a clip the shape lacks fails. Mutation: the element test in cli() removed
# for the first case, the clip test removed for the second.
def test_jumpcheck_trip_unknown_element_or_clip_fails(capsys, tmp_path):
    p = slides(tmp_path)
    code, out = run(capsys, "jumpcheck", p, "--spec", trips(tmp_path, ("throw", "Nope", 5)))
    assert code == 2
    assert "trips: no element Nope" in out
    code, out = run(capsys, "jumpcheck", p, "--spec", trips(tmp_path, ("nope", "Slide", 5)))
    assert code == 2
    assert "trips: no clip nope" in out


# jumpcheck: a Hold clip's last frame is held, so its slide back to frame 0 is never drawn and is no jump. Mutation:
# travels() posing a Hold clip past its last frame.
def test_jumpcheck_hold_clip_has_no_wrap(capsys, tmp_path):
    p = tmp_path / "lift.json"
    p.write_text(json.dumps({"elements": [
        {"name": "Slide", "from": [0, 0, 0], "to": [1, 1, 1], "rotationOrigin": [0, 0, 0],
         "faces": {"up": {"texture": "#iron"}}}], "animations": [
        {"code": "lift", "quantityframes": 10, "onAnimationEnd": "Hold", "keyframes": [
            {"frame": 0, "elements": {"Slide": {"offsetX": 0}}},
            {"frame": 9, "elements": {"Slide": {"offsetX": 4.5}}}]}]}))
    code, out = run(capsys, "jumpcheck", p)
    assert code == 0
    assert "lift" not in out
    assert "jumps 0" in out


# flushcheck: coplanar same-facing faces, also when turned. Mutation: the exit forced to 0.
def test_flushcheck_turned_and_apart(capsys, tmp_path):
    code, out = run(capsys, "flushcheck", FIX / "flush.json")
    assert code == 1
    assert "flush  A north | B north  area 8.00" in out

    def turn(r):
        r["elements"] = [{"name": "T", "from": [0, 0, 0], "to": [0, 0, 0], "rotationOrigin": [0, 0, 0],
                          "rotationY": 30, "children": r["elements"]}]
    code, out = run(capsys, "flushcheck", variant(tmp_path, "flush.json", turn))
    assert "4 flush pairs" in out
    apart = variant(tmp_path, "flush.json", lambda r: element(r, "B").update({"from": [2, 0.5, 0.5], "to": [6, 4.5, 4.5]}))
    code, out = run(capsys, "flushcheck", apart)
    assert code == 0


# flushcheck: planes 0.01 apart share a bucket but are not flush. Mutation: the plane-distance test removed.
def test_flushcheck_near_planes_are_not_flush(capsys, tmp_path):
    near = variant(tmp_path, "flush.json",
                   lambda r: element(r, "B").update({"from": [2, 0.01, 0.01], "to": [6, 4.01, 4.01]}))
    code, out = run(capsys, "flushcheck", near)
    assert code == 0
    assert "0 flush pairs" in out


# flushcheck: planes 0.0005 apart are one plane, though the faces' boxes miss by that much. Mutation: the box
# prefilter's slack cut from 0.002 to 1e-6.
def test_flushcheck_planes_within_the_tolerance_are_flush(capsys, tmp_path):
    near = variant(tmp_path, "flush.json",
                   lambda r: element(r, "B").update({"from": [2, 0.0005, 0.0005], "to": [6, 4.0005, 4.0005]}))
    code, out = run(capsys, "flushcheck", near)
    assert code == 1
    assert "flush  A north | B north  area 8.00" in out


def tilted(r, deg, pivot_x, dy=0.0, dz=0.0):
    """flush.json moved 260 east, B shifted by dy, dz and turned deg about Y around (pivot_x, 0, 0)."""
    for name in "AB":
        element(r, name)["from"][0] += 260
        element(r, name)["to"][0] += 260
    b = element(r, "B")
    for end in ("from", "to"):
        b[end][1] += dy
        b[end][2] += dz
    b.update(rotationOrigin=[pivot_x, 0, 0], rotationY=deg)


# flushcheck: B turned 0.0003 rad about the middle of the overlap stays within 0.0003 of A's north face there,
# though the planes' offsets from the origin differ by 0.08. Mutations: the pairing back to |d2 - d1| <= 0.001;
# the bucket step held at 0.02.
def test_flushcheck_finds_a_tilted_pair_far_from_the_origin(capsys, tmp_path):
    code, out = run(capsys, "flushcheck", variant(tmp_path, "flush.json", lambda r: tilted(r, 0.0172, 263)))
    assert code == 1
    assert "flush  A north | B north  area 8.00" in out
    assert "12 faces; 4 flush pairs" in out


# flushcheck: B 0.01 behind A at the overlap's centre and turned 0.0044 rad, so 0.0056 to 0.0144 apart over the
# overlap, while its far end swings its face's box into A's. Mutation: the centre-gap test and the per-sample
# distance test both removed (either alone rejects the pair).
def test_flushcheck_leaves_a_separated_tilted_pair(capsys, tmp_path):
    code, out = run(capsys, "flushcheck",
                    variant(tmp_path, "flush.json", lambda r: tilted(r, 0.2521, 263, dy=0.01, dz=0.01)))
    assert code == 0
    assert "12 faces; 0 flush pairs" in out


# flushcheck: B 0.0015 behind A at the overlap's centre and turned 0.0004 rad, so 0.0011 to 0.0019 apart over it:
# the centre gap lies within the tilt's allowance, every sample does not. Mutation: the per-sample distance test
# removed from shown_overlap.
def test_flushcheck_measures_the_tilted_gap_at_each_sample(capsys, tmp_path):
    code, out = run(capsys, "flushcheck",
                    variant(tmp_path, "flush.json", lambda r: tilted(r, 0.0229, 263, dy=0.01, dz=0.0015)))
    assert code == 0
    assert "12 faces; 0 flush pairs" in out


# flushcheck: B turned 0.0015 rad about the overlap's west edge meets A there and lies 0.0015 off it at the
# overlap's centre; the 0.67 west of the overlap that lies within 0.001 is flush. Mutation: the tilt's allowance
# (swing) cut from the centre-gap test.
def test_flushcheck_counts_the_part_of_a_tilted_pair_within_the_tolerance(capsys, tmp_path):
    code, out = run(capsys, "flushcheck", variant(tmp_path, "flush.json", lambda r: tilted(r, 0.0859, 262, dy=0.01)))
    assert code == 1
    assert "flush  A north | B north  area 2.60" in out


# flushcheck: a pose that stretches B to nothing leaves it out, at every frame of the clip. Mutation: the stretch
# test removed (inverting B's matrix raises).
def test_flushcheck_leaves_out_a_part_stretched_to_nothing(capsys, tmp_path):
    def hide(r):
        r["animations"] = [{"name": "hide", "code": "hide", "quantityframes": 4, "onAnimationEnd": "Repeat",
                            "keyframes": [{"frame": 0, "elements": {"B": {"stretchX": 0.0, "stretchY": 0.0,
                                                                          "stretchZ": 0.0}}}]}]
    code, out = run(capsys, "flushcheck", variant(tmp_path, "flush.json", hide), "--every", "1")
    assert code == 0
    assert "hide f3: 6 faces; 0 flush pairs" in out
    assert "1 views, 4 poses; 0 flush pairs" in out


# flushcheck: an element with zero-size axes draws no faces. Mutation: the no-area test removed (arange raises).
def test_flushcheck_leaves_out_faces_of_no_area(capsys, tmp_path):
    def line(r):
        r["elements"].insert(0, {"name": "L", "from": [0, 1, 0], "to": [4, 1, 0], "faces": element(r, "A")["faces"]})
    code, out = run(capsys, "flushcheck", variant(tmp_path, "flush.json", line))
    assert code == 1
    assert "12 faces; 4 flush pairs" in out


def slide(r):
    r["animations"] = [{"code": "slide", "quantityframes": 10, "keyframes": [
        {"frame": 0, "elements": {"B": {"offsetX": 0}}}, {"frame": 5, "elements": {"B": {"offsetX": 4}}}]}]


# flushcheck: a held clip frame poses the shape. Mutation: view_poses() returning [(None, None)].
def test_flushcheck_holds_a_clip_frame(capsys, tmp_path):
    path = variant(tmp_path, "flush.json", slide)
    code, out = run(capsys, "flushcheck", path, "--clip", "slide", "--frame", 5)
    assert code == 0
    assert "12 faces; 0 flush pairs" in out
    code, out = run(capsys, "flushcheck", path, "--clip", "slide", "--frame", 0)
    assert code == 1
    assert "12 faces; 4 flush pairs" in out


# flushcheck: a hidden subtree draws no faces. Mutation: the hide filter on the leaves removed.
def test_flushcheck_hide_leaves_a_subtree_out(capsys):
    code, out = run(capsys, "flushcheck", FIX / "flush.json", "--hide", "B")
    assert code == 0
    assert "6 faces; 0 flush pairs" in out


# flushcheck: a hidden cover no longer covers. Mutation: shows() testing every leaf of the shape.
def test_flushcheck_hidden_cover_uncovers_a_pair(capsys, tmp_path):
    def cover(r):
        r["elements"].append({"name": "C", "from": [-1, -1, -1], "to": [7, 5, 5], "faces": element(r, "A")["faces"]})
    path = variant(tmp_path, "flush.json", cover)
    code, out = run(capsys, "flushcheck", path)
    assert "0 flush pairs" in out
    code, out = run(capsys, "flushcheck", path, "--hide", "C")
    assert code == 1
    assert "12 faces; 4 flush pairs" in out


# flushcheck: a spec's views run one by one and any flush view fails the run. Mutation: total = len(found).
def test_flushcheck_runs_the_spec_views(capsys, tmp_path):
    path = variant(tmp_path, "flush.json", slide)
    spec = tmp_path / "views.json"
    spec.write_text(json.dumps({"views": {"whole": {}, "slid": {"clip": "slide", "frame": 5}, "alone": {"hide": ["B"]}}}))
    code, out = run(capsys, "flushcheck", path, "--spec", spec)
    assert code == 1
    assert "view whole: 12 faces; 4 flush pairs" in out
    assert "view whole: flush  A north | B north  area 8.00" in out
    assert "view slid: 12 faces; 0 flush pairs" in out
    assert "view alone: 6 faces; 0 flush pairs" in out
    assert "3 views, 3 poses; 4 flush pairs" in out


# flushcheck: a view hiding a path the shape lacks is a usage error. Mutation: the missing-path test removed.
def test_flushcheck_view_naming_a_missing_path_is_a_usage_error(capsys, tmp_path):
    spec = tmp_path / "views.json"
    spec.write_text(json.dumps({"views": {"v": {"hide": ["Nope"]}}}))
    code, out = run(capsys, "flushcheck", FIX / "flush.json", "--spec", spec)
    assert code == 2
    assert "view v: no element Nope" in out


# flushcheck: each usage guard, by an input only it rejects. Mutations: the --spec with --hide test removed; the
# no-views test removed; KeyError not caught round view_poses(); the ramp test in view_poses() removed; the step
# test in view_poses() removed.
def test_flushcheck_usage_guards(capsys, tmp_path):
    path = variant(tmp_path, "flush.json", slide)
    spec = tmp_path / "views.json"
    spec.write_text(json.dumps({"views": {"v": {}}}))
    code, out = run(capsys, "flushcheck", path, "--spec", spec, "--hide", "B")
    assert (code, out.strip()) == (2, "--spec runs its views; --clip, --every and --hide belong in them")
    empty = tmp_path / "empty.json"
    empty.write_text("{}")
    code, out = run(capsys, "flushcheck", path, "--spec", empty)
    assert (code, out.strip()) == (2, f'{empty}: no "views" object')
    code, out = run(capsys, "flushcheck", path, "--clip", "nosuch")
    assert code == 2 and "no clip 'nosuch'" in out
    code, out = run(capsys, "flushcheck", path, "--clip", "slide@5~4")
    assert code == 2 and "not a ramp" in out
    code, out = run(capsys, "flushcheck", path, "--every", "-1")
    assert (code, out.strip()) == (2, "a frame step must be above 0, not -1")


# flushcheck: --every sweeps each clip at a frame step, pose by pose, and a flush pose fails the run. Mutation:
# view_poses() taking the first frame of each clip only.
def test_flushcheck_sweeps_every_clip(capsys, tmp_path):
    path = variant(tmp_path, "flush.json", slide)
    code, out = run(capsys, "flushcheck", path, "--every", 2.5)
    assert code == 1
    assert [line for line in out.splitlines() if "faces" in line or "poses" in line] == [
        "slide f0: 12 faces; 4 flush pairs", "slide f2.5: 12 faces; 0 flush pairs",
        "slide f5: 12 faces; 0 flush pairs", "slide f7.5: 12 faces; 0 flush pairs", "1 views, 4 poses; 4 flush pairs"]
    spec = tmp_path / "views.json"
    spec.write_text(json.dumps({"views": {"swept": {"clip": "slide", "every": 5, "hide": ["A"]}}}))
    code, out = run(capsys, "flushcheck", path, "--spec", spec)
    assert code == 0
    assert "view swept: slide f5: 6 faces; 0 flush pairs" in out and "1 views, 2 poses; 0 flush pairs" in out


def curve(mitre=False):
    """Two members of a bend, the second turned -30 deg about z at their shared inner corner (4, 0), and with
    `mitre` the WorldDoc mitre that closes the joint."""
    from vsshape.recipes.worlddoc import WorldDoc
    doc = WorldDoc(1)
    g = doc.add(None, "Bend", [0, 0, 0], [0, 0, 0], "iron")
    doc.add(g, "A", [0, 0, 0], [4, 1, 1], "iron")
    doc.add(g, "B", [4, 0, 0], [8, 1, 1], "iron", rot={"Z": -30}, origin=[4, 0, 0])
    if mitre:
        end = (4 + 4 * np.cos(np.radians(-30)), 4 * np.sin(np.radians(-30)))
        doc.mitre(g, "M", (0, 0), (4, 0), end, (4, 3), (1.0, 1.0), (0.0, 1.0), "iron")
    for e in [g] + g["children"]:
        for f in e["faces"].values():
            f["uv"] = [0, 0, 1, 1]
    return {"textures": {"iron": "x"}, "elements": [g]}


# curvecheck and WorldDoc.mitre: the open wedge of a bend and the mitre that closes it. Mutation: q1 = c in mitre().
def test_curvecheck_open_bend_and_its_mitre(capsys, tmp_path):
    p = tmp_path / "bend.json"
    p.write_text(json.dumps(curve()))
    code, out = run(capsys, "curvecheck", p)
    assert code == 1
    assert "open  Bend  A | B  30.0 deg" in out
    p.write_text(json.dumps(curve(mitre=True)))
    code, out = run(capsys, "curvecheck", p)
    assert "A | B" not in out



# curvecheck judges every pose: a bend keyed in a clip, flat at rest. Mutation: runs default to ["rest"] alone.
def test_curvecheck_judges_the_keyed_bend_in_every_pose(capsys, tmp_path):
    raw = curve()
    b = raw["elements"][0]["children"][1]
    del b["rotationZ"]
    raw["animations"] = [{"code": "bend", "quantityframes": 4, "keyframes": [
        {"frame": 0, "elements": {"B": {"rotationZ": -10}}}, {"frame": 2, "elements": {"B": {"rotationZ": -30}}}]}]
    p = tmp_path / "keyed.json"
    p.write_text(json.dumps(raw))
    code, out = run(capsys, "curvecheck", p)
    assert code == 1
    assert "open  Bend  A | B  30.0 deg" in out and "worst at bend f2, open in 4 of 4 poses" in out
    assert "run rest: 1 poses, 0 joints; 0 open" in out and "run bend: 4 poses, 1 joints; 1 open at worst" in out
    assert run(capsys, "curvecheck", p, "--run", "rest")[0] == 0
    code, out = run(capsys, "curvecheck", p, "--clip", "bend", "--frame", "1")
    assert code == 1 and "20.0 deg" in out and "worst at bend f1" in out
    assert run(capsys, "curvecheck", p, "--run", "nosuch")[0] == 2

def test_unknown_check_is_a_usage_error(capsys):
    assert check(["nosuch"]) == 2


def tube(name, at, z0, z1, rot=None, origin=None, lo=2.0, hi=3.0, n=16):
    """A group at `at` holding `n` chord plates about its local z, plate k turned 360k/n deg: a bored regular
    n-gon, bore flat `lo`, outer flat `hi`. z0 and z1 are the plates' ends, numbers or functions of the plate's
    greatest offset along the group's local +x."""
    w = 2 * hi * np.tan(np.pi / n)
    g = {"name": name, "from": list(at), "to": list(at), "rotationOrigin": list(origin or at), "children": []}
    g.update({"rotation" + k: v for k, v in (rot or {}).items()})
    face = {"texture": "#iron", "uv": [0, 0, 1, 1]}
    for k in range(n):
        a = np.radians(360.0 / n * k)
        u = max(r * np.cos(a) - s * np.sin(a) for r in (lo, hi) for s in (-w / 2, w / 2))
        ends = [e(u) if callable(e) else e for e in (z0, z1)]
        p = {"name": f"{name}{k}", "from": [lo, -w / 2, ends[0]], "to": [hi, w / 2, ends[1]],
             "rotationOrigin": [0, 0, 0], "faces": {f: dict(face) for f in geom_faces()}, "children": []}
        if k:
            p["rotationZ"] = 360.0 / n * k
        g["children"].append(p)
    return g


def geom_faces():
    return ("north", "east", "south", "west", "up", "down")


def elbow(short=0.0):
    """A mitred right-angle bend: A along z from the north face to (8, 8, 8), B from there yawed -90 deg to the
    west face, each plate cut to its own mitre length; with `short`, B's plates stop that far short of the mitre."""
    a = tube("A", [8, 8, 0], 0, lambda u: 8 + u)
    b = tube("B", [8, 8, 8], lambda u: short - u, 8, rot={"Y": -90})
    return {"textures": {"iron": "x"}, "elements": [a, b]}


def seat(end):
    """A run along z from the north face to z = `end`, before a solid body z 4..6."""
    body = {"name": "Body", "from": [3, 3, 4], "to": [13, 13, 6], "children": [],
            "faces": {f: {"texture": "#iron", "uv": [0, 0, 1, 1]} for f in geom_faces()}}
    return {"textures": {"iron": "x"}, "elements": [tube("Run", [8, 8, 0], 0, end), body]}


# mitrecheck: a two-axis mitre whose second piece stops 1.0 short (0.6 short, the first piece's plates, each cut to
# its own greatest offset, still cover the gap). The first piece's plates reach the mitre plane, so only the samples
# off the plane find it. Mutation: DEPTHS = ().
def test_mitrecheck_finds_a_parted_mitre(capsys, tmp_path):
    p = tmp_path / "elbow.json"
    p.write_text(json.dumps(elbow()))
    code, out = run(capsys, "mitrecheck", p, "--joints", 1)
    assert code == 0
    assert "mitre  A hi | B lo  90.0 deg  at (8.00, 8.00, 8.00)" in out and "open 0" in out
    assert "2 rings: 2 ports, 0 collars; 1 joints judged, 0 open" in out
    p.write_text(json.dumps(elbow(short=1.0)))
    code, out = run(capsys, "mitrecheck", p)
    assert code == 1
    assert "mitre  A hi | B lo" in out and "1 joints judged, 1 open" in out


def port_elbow(short=0.0):
    """A mitred right-angle bend of a 2-across tube at (1.2, 8, 8): A along z from the north face, B from the mitre
    1.2 west to the cell's west face, a port; with `short`, B's plates stop that far short of the mitre."""
    a = tube("A", [1.2, 8, 0], 0, lambda u: 8 + u, lo=0.5, hi=1.0)
    b = tube("B", [1.2, 8, 8], lambda u: short - u, 1.2, rot={"Y": -90}, lo=0.5, hi=1.0)
    return {"textures": {"iron": "x"}, "elements": [a, b]}


# mitrecheck: a mitre 1.2 from a port judges no sample past the port or within 0.1 of it, and still finds its second
# piece stopping 0.5 short. Mutation: short_of_port() returning its points whole (the closed bend goes red).
def test_mitrecheck_stops_at_a_port_near_a_mitre(capsys, tmp_path):
    p = tmp_path / "elbow.json"
    p.write_text(json.dumps(port_elbow()))
    code, out = run(capsys, "mitrecheck", p, "--joints", 1)
    assert code == 0
    assert "mitre  A hi | B lo  90.0 deg  at (1.20, 8.00, 8.00)" in out and "open 0" in out
    assert "2 rings: 2 ports, 0 collars; 1 joints judged, 0 open" in out
    p.write_text(json.dumps(port_elbow(short=0.5)))
    code, out = run(capsys, "mitrecheck", p)
    assert code == 1 and "1 joints judged, 1 open" in out


def open_elbow(short=0.0):
    """port_elbow moved 3 east: B ends 1.2 past the mitre at x = 3, in the cell and no port, with no body drawn there."""
    a = tube("A", [4.2, 8, 0], 0, lambda u: 8 + u, lo=0.5, hi=1.0)
    b = tube("B", [4.2, 8, 8], lambda u: short - u, 1.2, rot={"Y": -90}, lo=0.5, hi=1.0)
    return {"textures": {"iron": "x"}, "elements": [a, b]}


# mitrecheck: a mitre 1.2 from an --open end judges no sample past that end's plane; without --open those samples are
# open. Mutation: trimming at a port end only (the old behaviour: the loop in short_of_open() emptied).
def test_mitrecheck_trims_a_mitre_at_an_open_end(capsys, tmp_path):
    code, out = mitre_out(capsys, tmp_path, open_elbow(), "--open", "B:hi", "--joints", 1)
    assert code == 0
    assert "mitre  A hi | B lo  90.0 deg  at (4.20, 8.00, 8.00)" in out and "open 0" in out
    assert "1 joints judged, 0 open" in out
    code, out = mitre_out(capsys, tmp_path, open_elbow())
    assert code == 1 and "mitre  A hi | B lo  90.0 deg  at (4.20, 8.00, 8.00)  1402 points, open 6" in out


# mitrecheck: the trim at an --open end keeps a mitre whose second piece stops 1.0 short of the mitre red. Mutation:
# short_of_open() dropping every in-wall sample (past = all points).
def test_mitrecheck_open_end_keeps_a_parted_mitre_red(capsys, tmp_path):
    code, out = mitre_out(capsys, tmp_path, open_elbow(short=1.0), "--open", "B:hi")
    assert code == 1 and "1 joints judged, 1 open" in out


# mitrecheck: --joints fails a shape whose judged mitres and seats number otherwise. Mutation: the --joints test
# removed.
def test_mitrecheck_counts_its_joints(capsys, tmp_path):
    p = tmp_path / "elbow.json"
    p.write_text(json.dumps(elbow()))
    code, out = run(capsys, "mitrecheck", p, "--joints", 2)
    assert code == 1 and "expected 2 joints, judged 1" in out


# mitrecheck: a run that stands on a body is seated, one that stops 0.3 before it is open. Mutations: the samples
# 0.02 past the end dropped (the flush run goes red); the run's own plates counted as cover (the parted run passes).
def test_mitrecheck_seats_a_run_on_its_body(capsys, tmp_path):
    p = tmp_path / "seat.json"
    p.write_text(json.dumps(seat(4.0)))
    code, out = run(capsys, "mitrecheck", p, "--joints", 1)
    assert code == 0
    assert "seat   Run hi  at (8.00, 8.00, 4.00)" in out and "open 0" in out
    p.write_text(json.dumps(seat(3.7)))
    code, out = run(capsys, "mitrecheck", p)
    assert code == 1 and "seat   Run hi" in out and "1 joints judged, 1 open" in out


# mitrecheck: a flange ring on a straight is a collar and the straight's ends are ports, so nothing is judged.
# Mutations: is_collar() returning False (the flange's inner end is judged a seat in air); is_port() returning
# False (the run's ends are judged seats in air).
def test_mitrecheck_leaves_ports_and_collars(capsys, tmp_path):
    raw = {"textures": {"iron": "x"}, "elements": [tube("Barrel", [8, 8, 0], 0, 16),
                                                     tube("Flange", [8, 8, 0], 0.02, 1, lo=2.5, hi=4.0)]}
    p = tmp_path / "straight.json"
    p.write_text(json.dumps(raw))
    code, out = run(capsys, "mitrecheck", p, "--joints", 0)
    assert code == 0
    assert "2 rings: 2 ports, 1 collars; 0 joints judged, 0 open" in out


# mitrecheck: a round run with one plate turned 2 deg off its step is at fault though its mitre closes; 0.02 deg off
# (inside TURN_TOL) and the whole ring turned 5 deg are not; the same plate on a collar is not judged. Mutations: the
# turns test dropped from cli(); TURN_TOL = 0.01; the test over every ring, not the runs.
def test_mitrecheck_holds_a_plate_off_its_step(capsys, tmp_path):
    def judged(raw):
        p = tmp_path / "bend.json"
        p.write_text(json.dumps(raw))
        return run(capsys, "mitrecheck", p, "--joints", 1)

    raw = elbow()
    raw["elements"][0]["children"][3]["rotationZ"] += 2.0
    code, out = judged(raw)
    assert code == 1 and "turns  A  16 turns, off their step: 69.5 deg" in out
    assert "1 joints judged, 0 open, 1 with turns off their step" in out
    raw["elements"][0]["children"][3]["rotationZ"] -= 1.98
    assert judged(raw)[0] == 0
    raw = elbow()
    for c in raw["elements"][0]["children"]:
        c["rotationZ"] = c.get("rotationZ", 0.0) + 5.0
    assert judged(raw)[0] == 0
    flange = tube("Flange", [8, 8, 0], 0.02, 1, lo=2.5, hi=4.0)
    flange["children"][3]["rotationZ"] += 2.0
    raw = {"textures": {"iron": "x"}, "elements": [tube("Barrel", [8, 8, 0], 0, 16), flange]}
    p = tmp_path / "straight.json"
    p.write_text(json.dumps(raw))
    code, out = run(capsys, "mitrecheck", p, "--joints", 0)
    assert code == 0 and "1 collars" in out


def raw_of(*elements):
    return {"textures": {"iron": "x"}, "elements": list(elements)}


def arc(order=None, ra=6.0, turn=30.0, lo=2.0, hi=3.0):
    """The round bend of shape-review pipes/propose.py: 2-long stubs at the north and west faces and the pieces
    between on a `ra` radius about (2, 2) in plan, `turn` deg mitres (90 / turn + 1 pieces with the stubs), each
    plate cut to its own mitre, the wall `lo`..`hi` out; the pieces in `order` (default as they run)."""
    n = round(90.0 / turn)
    h = np.radians(turn / 2)
    t, far = np.tan(h), ra / np.cos(h)
    starts = [(2 + ra, 0.0)] + [(2 + far * np.cos(h * (2 * i - 1)), 2 + far * np.sin(h * (2 * i - 1)))
                                for i in range(1, n + 1)]
    st = [2.0] + [ra * t] * n
    pieces = []
    for i in range(n + 1):
        z0 = 0.0 if i == 0 else (lambda u, i=i: st[i] - (ra + u) * t)
        z1 = 2 + ra * t if i == n else (lambda u, i=i: st[i] + (ra + u) * t)
        pieces.append(tube(f"P{i}", [starts[i][0], 8, starts[i][1]], z0, z1, rot={"Y": -turn * i} if i else None,
                           lo=lo, hi=hi))
    return raw_of(*[pieces[i] for i in (order or range(n + 1))])


def mitre_out(capsys, tmp_path, raw, *argv):
    p = tmp_path / "shape.json"
    p.write_text(json.dumps(raw))
    return run(capsys, "mitrecheck", p, *argv)


def ring_variant(edit):
    g = tube("Barrel", [8, 8, 0], 0, 16)
    edit(g["children"])
    return raw_of(g)


# mitrecheck: a ring is 6 or more distinct turns about one axis through one origin, with a wall thicker than
# 2 RIM. Each variant breaks one of these alone. Mutations, one per variant: the one-axis test removed; the origin
# test removed; MIN_PLATES = 1; the zero-radius break removed; the wall test removed.
@pytest.mark.parametrize("name,edit", [
    ("one plate turned about x", lambda ps: ps[3].update(rotationX=ps[3].pop("rotationZ"))),
    ("one plate on another origin", lambda ps: ps[3].update(rotationOrigin=[0.5, 0, 0])),
    ("three distinct turns", lambda ps: [p.update(rotationZ=22.5 * (1 + k % 2)) for k, p in enumerate(ps) if k]),
    ("one plate on the axis", lambda ps: ps[3].update({"from": [-0.5, -0.5, 0], "to": [0.5, 0.5, 16]})),
    ("a wall 0.08 thick", lambda ps: [p["to"].__setitem__(0, 2.08) for p in ps]),
])
def test_mitrecheck_ring_guards(capsys, tmp_path, name, edit):
    code, out = mitre_out(capsys, tmp_path, ring_variant(lambda ps: None))
    assert "1 rings: 2 ports" in out
    code, out = mitre_out(capsys, tmp_path, ring_variant(edit))
    assert "0 rings" in out, name


# mitrecheck: a collar stands on another ring's wall, its ends on that ring's axis and inside its span. Each case
# breaks one of these alone. Mutations: the wall test removed from is_collar(); the axis-gap test removed; the span
# test removed.
def test_mitrecheck_collar_guards(capsys, tmp_path):
    lagging = raw_of(tube("Barrel", [8, 8, 0], 0, 16), tube("Lagging", [8, 8, 0], 4, 6, lo=3.0, hi=3.5))
    assert "0 collars" in mitre_out(capsys, tmp_path, lagging)[1]
    beside = raw_of(tube("Barrel", [8, 8, 0], 0, 16), tube("Band", [8, 8.5, 4], 0, 2, lo=2.5, hi=3.5))
    assert "0 collars" in mitre_out(capsys, tmp_path, beside)[1]
    beyond = raw_of(tube("Barrel", [8, 8, 0], 0, 12), tube("Flange", [8, 8, 0], 13, 14, lo=2.5, hi=4.0))
    assert "0 collars" in mitre_out(capsys, tmp_path, beyond)[1]
    band = raw_of(tube("Barrel", [8, 8, 0], 0, 16), tube("Band", [8, 8.2, 7], 0, 2, rot={"X": 5}, lo=2.5, hi=3.5))
    assert "1 collars" in mitre_out(capsys, tmp_path, band)[1]


# mitrecheck: an end on a cell face is a port only on a run along a world axis. Mutation: the axis test removed
# from is_port().
def test_mitrecheck_port_needs_an_axis_run(capsys, tmp_path):
    code, out = mitre_out(capsys, tmp_path, raw_of(tube("Run", [8, 8, 0], 0, 8, rot={"Y": 10})))
    assert "0 ports" in out and "seat   Run lo  at (8.00, 8.00, 0.00)" in out


# mitrecheck: a tee of three arms seated on a body: the coaxial arms never meet, the branch meets them 4 past its
# end, beyond 3.06 tan 45 deg. Mutations: the parallel test removed from meet(); the past-end limit removed.
def test_mitrecheck_seats_the_arms_of_a_tee(capsys, tmp_path):
    body = {"name": "Body", "from": [4, 4, 4], "to": [12, 12, 12], "children": [],
            "faces": {f: {"texture": "#iron", "uv": [0, 0, 1, 1]} for f in geom_faces()}}
    raw = raw_of(tube("W", [0, 8, 8], 0, 4, rot={"Y": 90}), tube("E", [16, 8, 8], 0, 4, rot={"Y": -90}),
                 tube("N", [8, 8, 0], 0, 4), body)
    code, out = mitre_out(capsys, tmp_path, raw, "--joints", 3)
    assert code == 0 and "mitre" not in out
    assert "3 rings: 3 ports, 0 collars; 3 joints judged, 0 open" in out


# mitrecheck: a branch whose axis crosses a run's deep inside the run's span is a seat, not a mitre, though the
# meeting point stands only 2.5 past the branch's end. Mutation: the limit inside the span removed.
def test_mitrecheck_seats_a_branch_on_a_passing_run(capsys, tmp_path):
    raw = raw_of(tube("Run", [0, 8, 8], 0, 16, rot={"Y": 90}), tube("N", [8, 8, 0], 0, 5.5))
    code, out = mitre_out(capsys, tmp_path, raw)
    assert "mitre" not in out and "seat   N hi" in out


# mitrecheck: axes 0.5 apart do not meet, and runs that fold back on themselves (179.5 deg, the longer one reaching
# past the shorter's far end, so neither is a collar) are no mitre.
# Mutations: the MEET test removed; the 179 deg test removed.
def test_mitrecheck_meeting_guards(capsys, tmp_path):
    raised = elbow()
    raised["elements"][1]["from"][1] += 0.5
    raised["elements"][1]["to"][1] += 0.5
    raised["elements"][1]["rotationOrigin"][1] += 0.5
    code, out = mitre_out(capsys, tmp_path, raised)
    assert "mitre" not in out and "seat   A hi" in out
    back = raw_of(tube("A", [8, 8, 0], 0, 8), tube("B", [8, 8, 8], 0, 12, rot={"Y": 179.5}))
    code, out = mitre_out(capsys, tmp_path, back)
    assert "mitre" not in out and "seat   A hi" in out


# mitrecheck: fallen's round bend with its pieces listed out of order pairs each end with its neighbour, though the
# first and third pieces also meet within reach. Mutations: the candidates left unsorted; the used-end test removed.
def test_mitrecheck_pairs_the_nearest_ends(capsys, tmp_path):
    code, out = mitre_out(capsys, tmp_path, arc(order=(0, 2, 1, 3)), "--joints", 3)
    assert code == 0
    pairs = {frozenset(line.split("  ")[1].split(" | ")) for line in out.splitlines() if line.startswith("mitre")}
    assert pairs == {frozenset(p) for p in (("P0 hi", "P1 lo"), ("P1 hi", "P2 lo"), ("P2 hi", "P3 lo"))}
    assert "4 rings: 2 ports, 0 collars; 3 joints judged, 0 open" in out


# mitrecheck: a tight round bend (4 radius, a 3 outer flat, 22.5 deg mitres) pairs each end with its neighbour,
# though the meeting point of the first and third pieces stands nearer both their ends than either end's own mitre.
# Mutation: the candidates sorted by the meeting point's distance from the ends.
def test_mitrecheck_pairs_a_tight_bend(capsys, tmp_path):
    code, out = mitre_out(capsys, tmp_path, arc(ra=4.0, turn=22.5), "--joints", 4)
    assert code == 0
    pairs = {frozenset(line.split("  ")[1].split(" | ")) for line in out.splitlines() if line.startswith("mitre")}
    assert pairs == {frozenset((f"P{i} hi", f"P{i + 1} lo")) for i in range(4)}
    assert "5 rings: 2 ports, 0 collars; 4 joints judged, 0 open" in out


# mitrecheck: a tight round bend (0.76 radius, a 0.62 outer flat, 22.5 deg mitres: pieces 0.3 long) judges no sample
# deeper than the piece it stands in, and a piece stopping 0.2 short of its mitre still reads open there.
# Mutation: the span tests on the depth removed (the 0.5 samples stand in the next piece).
def test_mitrecheck_holds_depth_samples_to_the_piece(capsys, tmp_path):
    code, out = mitre_out(capsys, tmp_path, arc(ra=0.76, turn=22.5, lo=0.41, hi=0.62), "--joints", 4)
    assert code == 0 and "4 joints judged, 0 open" in out


# mitrecheck: a tight bend with one plate of its fourth piece missing still reads open at the mitre of that piece, on
# the samples within the span. Mutation: the span test on the depth dropping every depth sample (d <= -1).
def test_mitrecheck_tight_bend_gap_stays_open(capsys, tmp_path):
    raw = arc(ra=0.76, turn=22.5, lo=0.41, hi=0.62)
    piece = next(e for e in raw["elements"] if e["name"] == "P2")
    piece["children"] = piece["children"][1:]
    code, out = mitre_out(capsys, tmp_path, raw, "--joints", 4)
    assert code == 1
    assert "mitre  P1 hi | P2 lo  22.5 deg  at (2.64, 8.00, 2.43)  162 points, open 4" in out
    assert "4 joints judged, 2 open" in out


def oct_tube(name, at, z0, z1, rot=None, lo=1.25, hi=2.5):
    """fallen's octagon about the group's local z, as tube: 8 plates, the flats `lo`..`hi` out and `hi` wide, the
    diagonals 1.5 / sqrt 2 times as far out and hi / sqrt 2 wide; a plate's greatest offset is taken over its outer
    face and its inner face's part across the bore's flat."""
    g = {"name": name, "from": list(at), "to": list(at), "rotationOrigin": list(at), "children": []}
    g.update({"rotation" + k: v for k, v in (rot or {}).items()})
    face = {"texture": "#iron", "uv": [0, 0, 1, 1]}
    c = 1.5 / np.sqrt(2)
    for k in range(8):
        a = np.radians(45.0 * k)
        r0, r1, w, wi = (lo, hi, hi, lo) if k % 2 == 0 else (c * lo, c * hi, hi / np.sqrt(2), lo / np.sqrt(2))
        u = max(r * np.cos(a) - s * np.sin(a) for r, ww in ((r0, wi), (r1, w)) for s in (-ww / 2, ww / 2))
        ends = [e(u) if callable(e) else e for e in (z0, z1)]
        p = {"name": f"{name}{k}", "from": [r0, -w / 2, ends[0]], "to": [r1, w / 2, ends[1]],
             "rotationOrigin": [0, 0, 0], "faces": {f: dict(face) for f in geom_faces()}, "children": []}
        if k:
            p["rotationZ"] = 45.0 * k
        g["children"].append(p)
    return g


# mitrecheck: a closed right-angle mitre of fallen's octagon 2.5 out on its flats: its diagonal plates stand 2.65
# out, so the median outer flat is 2.58, and points 2.5 to 2.53 out across a flat stand outside every plate.
# Mutation: in_wall judging against the median flats.
def test_mitrecheck_wall_of_fallens_octagon(capsys, tmp_path):
    raw = raw_of(oct_tube("A", [8, 8, 0], 0, lambda u: 8 + u), oct_tube("B", [8, 8, 8], lambda u: -u, 8, rot={"Y": -90}))
    code, out = mitre_out(capsys, tmp_path, raw, "--joints", 1)
    assert code == 0
    assert "mitre  A hi | B lo  90.0 deg  at (8.00, 8.00, 8.00)" in out and "open 0" in out


# mitrecheck: --open leaves a seat end unjudged and lists it; one naming no seat end fails, a malformed one is a
# usage error. Mutations: the --open skip removed from the seat loop; the unmatched test removed; the RING:END
# test removed.
def test_mitrecheck_leaves_an_end_open(capsys, tmp_path):
    code, out = mitre_out(capsys, tmp_path, seat(3.7), "--open", "Run:hi", "--joints", 0)
    assert code == 0
    assert "open   Run hi  at (8.00, 8.00, 3.70)  left open, not judged" in out and "seat" not in out
    code, out = mitre_out(capsys, tmp_path, seat(3.7), "--open", "Run:hi", "--open", "Run:lo")
    assert code == 1 and "no seat end Run:lo to leave open" in out
    assert mitre_out(capsys, tmp_path, seat(3.7), "--open", "Run")[0] == 2


# mitrecheck: a shape that cannot be read is a usage error. Mutation: the except clause narrowed to OSError.
def test_mitrecheck_unreadable_shape(capsys, tmp_path):
    assert run(capsys, "mitrecheck", tmp_path / "missing.json")[0] == 2
    bad = tmp_path / "bad.json"
    bad.write_text("{ nope")
    assert run(capsys, "mitrecheck", bad)[0] == 2


def leaf(name, frm, to, **rot):
    el = {"name": name, "from": list(frm), "to": list(to), "children": [],
          "faces": {f: {"texture": "#iron", "uv": [0, 0, 1, 1]} for f in geom_faces()}}
    if rot:
        el["rotationOrigin"] = list(frm)
        el.update({"rotation" + k: v for k, v in rot.items()})
    return el


def hanger(tmp_path, top=16.0, lift=0.0, part=0.0, extra=()):
    """A pipe box x, y 6..10 along z and a hanger for it: a saddle on the pipe's top `lift` above it and a rod from
    the saddle (`part` above it) to y `top`. Returns (support path, body path)."""
    body, sup = tmp_path / "pipe.json", tmp_path / "hanger.json"
    body.write_text(json.dumps(raw_of(leaf("Pipe", [6, 6, 0], [10, 10, 16]))))
    sup.write_text(json.dumps(raw_of(leaf("Saddle", [6.5, 10 + lift, 7], [9.5, 10.5 + lift, 9]),
                                     leaf("Rod", [7.75, 10.5 + lift + part, 7.75], [8.25, top, 8.25]), *extra)))
    return sup, body


# bearcheck: a hanger whose rod reaches the cell's top face and whose saddle stands on the pipe bears 0.25 (the
# rod's 0.5 square), holds 6.00 (the saddle's 3 x 2 underside) and links face to pipe. Mutation: FACE_IN sampled
# outside the cell (+0.02 past the face) reads 0 bearing.
def test_bearcheck_hanger_bears_and_holds(capsys, tmp_path):
    sup, body = hanger(tmp_path)
    code, out = run(capsys, "bearcheck", sup, "--on", body, "--face", "up")
    assert code == 0
    assert "bears on up: 0.25 sq vx on 1 leaves (Rod)" in out
    assert "holds pipe.json: 6.00 sq vx on 1 leaves (Saddle)" in out
    assert "load path: Rod > Saddle (2 leaves)" in out


# bearcheck: a rod stopped 0.5 below the face does not bear. Mutation: the bearing test (bear.sum() < min) removed.
def test_bearcheck_rod_off_its_face(capsys, tmp_path):
    sup, body = hanger(tmp_path, top=15.5)
    code, out = run(capsys, "bearcheck", sup, "--on", body, "--face", "up")
    assert code == 1 and "does not bear: 0.00" in out


# bearcheck: a support drawn above the face, in the block over the cell, does not bear on it. Mutation: the face
# grid sampled FACE_IN outside the face instead of inside.
def test_bearcheck_support_past_the_face(capsys, tmp_path):
    sup, body = hanger(tmp_path, top=15.5, extra=[leaf("Cap", [7, 16, 7], [9, 17, 9])])
    code, out = run(capsys, "bearcheck", sup, "--on", body, "--face", "up")
    assert code == 1 and "does not bear: 0.00" in out


# bearcheck: a saddle lifted 0.3 off the pipe does not hold it. Mutation: REACH raised to 0.5 (a near miss counted
# as contact).
def test_bearcheck_saddle_off_the_pipe(capsys, tmp_path):
    sup, body = hanger(tmp_path, lift=0.3)
    code, out = run(capsys, "bearcheck", sup, "--on", body, "--face", "up")
    assert code == 1 and "does not hold: 0.00" in out


# bearcheck: a rod parted 0.5 from its saddle bears and the saddle holds, but no leaf chain joins them. Mutation:
# the load path not walked (bearing and holding alone pass).
def test_bearcheck_parted_rod(capsys, tmp_path):
    sup, body = hanger(tmp_path, part=0.5)
    code, out = run(capsys, "bearcheck", sup, "--on", body, "--face", "up")
    assert code == 1 and "load path: broken" in out


# bearcheck: a turned leaf is pushed along its turned normals: a saddle drawn 0.5 x 3 and turned 90 deg about z,
# so its local -x face is its underside, stands 0.03 over the pipe and holds it through that face's 0.05 reach.
# Mutation: face_samples() leaving the normals local (the underside pushed along world -x never reaches the pipe).
def test_bearcheck_turned_saddle(capsys, tmp_path):
    body, sup = tmp_path / "pipe.json", tmp_path / "hanger.json"
    body.write_text(json.dumps(raw_of(leaf("Pipe", [6, 6, 0], [10, 10, 16]))))
    sup.write_text(json.dumps(raw_of(leaf("Saddle", [9.5, 10.03, 7], [10, 13.03, 9], Z=90),
                                     leaf("Rod", [7.75, 10.5, 7.75], [8.25, 16, 8.25]))))
    code, out = run(capsys, "bearcheck", sup, "--on", body, "--face", "up")
    assert code == 0 and "holds pipe.json: 6.00 sq vx" in out and "load path: Rod > Saddle" in out


# bearcheck: a face name it does not know and a shape it cannot read are usage errors. Mutations: the FACES test
# removed; the except clause narrowed to OSError.
def test_bearcheck_usage_errors(capsys, tmp_path):
    sup, body = hanger(tmp_path)
    assert run(capsys, "bearcheck", sup, "--on", body, "--face", "top")[0] == 2
    bad = tmp_path / "bad.json"
    bad.write_text("{ nope")
    assert run(capsys, "bearcheck", bad, "--on", body, "--face", "up")[0] == 2


# bearcheck: --cell moves the face to that cell: the hanger and pipe drawn one cell up bear on that cell's top face.
# Mutation: face_grid() leaving out the cell offset.
def test_bearcheck_cell_offset(capsys, tmp_path):
    sup, body = hanger(tmp_path)
    for p in (sup, body):
        raw = json.loads(p.read_text())
        for el in raw["elements"]:
            el["from"][1] += 16
            el["to"][1] += 16
        p.write_text(json.dumps(raw))
    assert run(capsys, "bearcheck", sup, "--on", body, "--face", "up", "--cell", "0,1,0")[0] == 0
    assert run(capsys, "bearcheck", sup, "--on", body, "--face", "up")[0] == 1


def plate(tmp_path, frm, to, **rot):
    """A lone plate support, turned about the middle of its underside, and a body drawn clear of it. Returns
    (support path, body path)."""
    body, sup = tmp_path / "body.json", tmp_path / "plate.json"
    body.write_text(json.dumps(raw_of(leaf("Body", [6, 20, 6], [10, 24, 10]))))
    el = leaf("Plate", frm, to, **rot)
    if rot:
        el["rotationOrigin"] = [(frm[0] + to[0]) / 2, frm[1], (frm[2] + to[2]) / 2]
    sup.write_text(json.dumps(raw_of(el)))
    return sup, body


# bearcheck --flat: a plate lying on the down face bears with and without the flag. Mutation: flatness() never
# setting flat (the plane test and the angle test both dropped to False).
def test_bearcheck_flat_plate_bears_flat(capsys, tmp_path):
    sup, body = plate(tmp_path, [2, 0, 2], [14, 1, 14])
    for extra in ((), ("--flat",)):
        code, out = run(capsys, "bearcheck", sup, "--on", body, "--face", "down", "--min", "1", *extra)
        assert "bears on down: 144.00 sq vx on 1 leaves (Plate)" in out
        assert "does not bear" not in out


# bearcheck --flat: the plate turned 10 deg about x, still crossing the face, bears without --flat and fails with
# it, naming the plate and its 10 deg. Mutation: the angle test (deg <= FLAT_DEG) dropped from flatness().
def test_bearcheck_flat_turned_plate_fails(capsys, tmp_path):
    sup, body = plate(tmp_path, [2, 0, 2], [14, 1, 14], X=10)
    code, out = run(capsys, "bearcheck", sup, "--on", body, "--face", "down", "--min", "1")
    assert "does not bear" not in out and "bears on down:" in out
    code, out = run(capsys, "bearcheck", sup, "--on", body, "--face", "down", "--min", "1", "--flat")
    assert code == 1
    assert "does not bear: 0.00" in out
    assert "crosses down without lying flat: Plate (10.0 deg off the face normal)" in out


# bearcheck --flat: a plate flat but standing through the face, its underside 1 below the face plane, bears without
# --flat and fails with it. Mutation: the plane test (off <= REACH) dropped from flatness().
def test_bearcheck_flat_plate_off_the_plane(capsys, tmp_path):
    sup, body = plate(tmp_path, [2, -1, 2], [14, 1, 14])
    code, out = run(capsys, "bearcheck", sup, "--on", body, "--face", "down", "--min", "1")
    assert "does not bear" not in out
    code, out = run(capsys, "bearcheck", sup, "--on", body, "--face", "down", "--min", "1", "--flat")
    assert code == 1 and "crosses down without lying flat: Plate (0.0 deg off the face normal)" in out


# bearcheck --flat: a plate turned 30 deg about the face normal stays flat and bears. Mutation: the cell normal
# taken from the wrong axis (want[a] set on axis 0).
def test_bearcheck_flat_plate_turned_about_the_normal(capsys, tmp_path):
    sup, body = plate(tmp_path, [4, 0, 4], [12, 1, 12], Y=30)
    code, out = run(capsys, "bearcheck", sup, "--on", body, "--face", "down", "--min", "1", "--flat")
    assert "bears on down: 64.00 sq vx on 1 leaves (Plate)" in out
    assert "does not bear" not in out


def brick_spec(tmp_path):
    spec = json.loads(Path(SPEC).read_text())
    spec["uv"]["brick"] = "position"
    out = tmp_path / "brick.json"
    out.write_text(json.dumps(spec))
    return out


def with_brick(tmp_path, edit):
    """flush.json with a brick texture and `edit(raw)` applied."""
    def both(r):
        r["textures"]["brick"] = "game:block/clay/brick/four/running/fire1"
        edit(r)
    return variant(tmp_path, "flush.json", both)


def brick_box(name, frm, to, uvs=None, rotation=0, **extra):
    uvs = uvs or {}
    return {"name": name, "from": frm, "to": to, **extra, "faces": {
        f: {"texture": "#brick", "uv": uvs.get(f, geom.position_uv(f, frm, to)), "rotation": rotation}
        for f in geom.FACES}}


# facecheck: a created brick face takes its place's uv; at 0,0 where its place is elsewhere it fails.
# Mutation: placed() returning None.
def test_facecheck_holds_a_created_position_face_to_its_place(capsys, tmp_path):
    spec = brick_spec(tmp_path)
    path = with_brick(tmp_path, lambda r: r["elements"].append(brick_box("Base", [0, 0, 0], [16, 3, 16])))
    code, out = run(capsys, "facecheck", path, FIX / "flush.json", "--table", spec)
    assert code == 0, out
    path = with_brick(tmp_path, lambda r: r["elements"].append(
        brick_box("Base", [0, 0, 0], [16, 3, 16], {"west": [0, 0, 16, 3]})))
    code, out = run(capsys, "facecheck", path, FIX / "flush.json", "--table", spec)
    assert code == 1
    assert "Base west: created, uv [0, 0, 16, 3] rotation 0 off 'brick''s position uv [0.0, 13.0, 16.0, 16.0] " \
           "rotation 0" in out
    assert "1 at fault" in out


# facecheck: a brick face at its place's uv but turned fails. Mutation: the rotation test in placed() removed.
def test_facecheck_holds_a_position_face_unturned(capsys, tmp_path):
    path = with_brick(tmp_path, lambda r: r["elements"].append(brick_box("Top", [0, 13, 0], [16, 16, 16], rotation=90)))
    code, out = run(capsys, "facecheck", path, FIX / "flush.json", "--table", brick_spec(tmp_path))
    assert code == 1
    assert out.count("rotation 90 off 'brick''s position uv") == 6


# facecheck: a brick face on an element turned at rest fails even at the uv its unturned place would take.
# Mutation: the turned-element test in placed() removed.
def test_facecheck_refuses_a_position_face_on_a_turned_element(capsys, tmp_path):
    def add(r):
        el = brick_box("Turned", [4, 0, 4], [8, 4, 8], rotationOrigin=[4, 0, 4], rotationY=90)
        m = geom.world_matrices(Shape({"elements": [el]}))["Turned"]
        lo = m[:3, 3]
        for f in geom.FACES:
            el["faces"][f]["uv"] = geom.position_uv(f, lo, lo + 4)
        r["elements"].append(el)
    code, out = run(capsys, "facecheck", with_brick(tmp_path, add), FIX / "flush.json", "--table", brick_spec(tmp_path))
    assert code == 1
    assert out.count("Turned") == 6
    assert "created, position texture 'brick' on an element turned at rest" in out


# facecheck: a brick face across a tile's edge is a fault, not a crash. Mutation: the ValueError caught nowhere.
def test_facecheck_reports_a_position_face_across_a_tile(capsys, tmp_path):
    def add(r):
        el = brick_box("Long", [8, 0, 0], [16, 4, 4])
        el["to"][0] = 24
        r["elements"].append(el)
    code, out = run(capsys, "facecheck", with_brick(tmp_path, add), FIX / "flush.json", "--table", brick_spec(tmp_path))
    assert code == 1
    assert "Long north: created, north face 8..24 on axis x crosses a 16 tile" in out


# facecheck: a resized brick face is held to its place too. Mutation: the resized "position" branch removed.
def test_facecheck_holds_a_resized_position_face_to_its_place(capsys, tmp_path):
    def edit(r):
        a = element(r, "A")
        a["to"][1] = 3
        for f in ("east", "south", "west"):
            a["faces"][f] = {"texture": "#brick", "uv": geom.position_uv(f, a["from"], a["to"])}
        a["faces"]["north"] = {"texture": "#brick", "uv": [0, 0, 4, 3]}
    code, out = run(capsys, "facecheck", with_brick(tmp_path, edit), FIX / "flush.json", "--table", brick_spec(tmp_path))
    assert code == 1
    assert "A north: resized, uv [0, 0, 4, 3] rotation 0 off 'brick''s position uv [12.0, 13.0, 16.0, 16.0]" in out
    assert "1 at fault" in out


AT_ZERO = {"north": [0, 0, 16, 3], "south": [0, 0, 16, 3], "east": [0, 0, 2, 3], "west": [0, 0, 2, 3],
           "up": [0, 0, 16, 2], "down": [0, 0, 16, 2]}


# facecheck: a kept brick face moved from the shipped uv to its place passes with no "changes" entry; one left at
# the shipped uv where its place is elsewhere fails. Mutation: the kept "position" branch removed.
def test_facecheck_holds_a_kept_position_face_to_its_place(capsys, tmp_path):
    def shipped(r):
        r["textures"]["brick"] = "game:block/clay/brick/four/running/fire1"
        r["elements"].append(brick_box("Wall", [0, 4, 0], [16, 7, 2], AT_ZERO))
    ship = tmp_path / "shipped.json"
    ship.write_bytes(variant(tmp_path, "flush.json", shipped).read_bytes())
    spec = brick_spec(tmp_path)
    path = with_brick(tmp_path, lambda r: r["elements"].append(brick_box("Wall", [0, 4, 0], [16, 7, 2])))
    code, out = run(capsys, "facecheck", path, ship, "--table", spec)
    assert code == 0, out
    path = with_brick(tmp_path, lambda r: r["elements"].append(
        brick_box("Wall", [0, 4, 0], [16, 7, 2], AT_ZERO)))
    code, out = run(capsys, "facecheck", path, ship, "--table", spec)
    assert code == 1
    assert "Wall north: kept, uv [0, 0, 16, 3] rotation 0 off 'brick''s position uv [0.0, 9.0, 16.0, 12.0] " \
           "rotation 0" in out


def shift(raw, name, axis, d):
    e = element(raw, name)
    e["from"][axis] += d
    e["to"][axis] += d


# chain: a door hung from a lever tip; the fixture is the coke oven's drawn door cut to Door/BracketEye, Lever/TipPin
# and Chain (Shackle, top link), with both lifts' keys. Mutation: the seat measured against the pin's top corner.
def test_chain_seated_and_clear_over_both_lifts(capsys):
    code, out = run(capsys, "chain", FIX / "chain.json", "--ramp", 8)
    assert code == 0
    assert "rest       1 poses, 0 at fault; worst rest         seat   0.065  side   0.065  eye   0.050" in out
    assert "open      59 poses, 0 at fault; worst open f14     seat   0.065  side   0.065  eye   0.035" in out
    assert "closed    59 poses, 0 at fault; worst closed f15   seat   0.065  side   0.065  eye   0.035" in out
    assert out.endswith("0 fault(s)\n")


# chain: the eye bar 3 up out of the shackle's loop. Mutation: `eye >= 0` dropped from the pose's verdict.
def test_chain_eye_bar_out_of_the_shackle_faults(capsys, tmp_path):
    code, out = run(capsys, "chain", variant(tmp_path, "chain.json", lambda r: shift(r, "BracketEye", 1, 3.0)))
    assert code == 1
    assert "rest       1 poses, 1 at fault; worst rest         seat   0.065  side   0.065  eye  -" in out


# chain: the eye bar renamed and named by --eye, and a name the shape lacks. Mutation: `a.eye` replaced by "BracketEye"
# in the lookups.
def test_chain_eye_bar_named_by_option(capsys, tmp_path):
    def rename(raw):
        element(raw, "BracketEye")["name"] = "LugCrown"
    renamed = variant(tmp_path, "chain.json", rename)
    code, out = run(capsys, "chain", renamed, "--eye", "LugCrown")
    assert code == 0
    assert "rest       1 poses, 0 at fault; worst rest         seat   0.065  side   0.065  eye   0.050" in out
    code, out = run(capsys, "chain", renamed)
    assert code == 2
    assert out == "the shape lacks TipPin, Shackle, BracketEye or Lever\n"


# chain: the top bar (Cube154) 0.1 down onto the pin, the seat under 0 and the sides clear. Mutation: the seat's lower
# bound (`0 <=`) dropped from the pose's verdict.
def test_chain_top_bar_down_on_the_pin_faults(capsys, tmp_path):
    code, out = run(capsys, "chain", variant(tmp_path, "chain.json", lambda r: shift(r, "Cube154", 1, -0.1)))
    assert code == 1
    assert "rest       1 poses, 1 at fault; worst rest         seat  -0.035  side   0.065" in out


# chain: the top bar 0.3 up off the pin, the seat over 0.2 and the sides clear. Mutation: the seat's upper bound
# (`<= a.seat`) dropped.
def test_chain_top_bar_up_off_the_pin_faults(capsys, tmp_path):
    up = variant(tmp_path, "chain.json", lambda r: shift(r, "Cube154", 1, 0.3))
    code, out = run(capsys, "chain", up)
    assert code == 1
    assert "rest       1 poses, 1 at fault; worst rest         seat   0.365  side   0.065" in out
    assert run(capsys, "chain", up, "--seat", 0.4)[0] == 0


# chain: a side bar (Cube152) 0.1 in on the pin, the seat unchanged. Mutation: `side >= 0` dropped.
def test_chain_side_bar_against_the_pin_faults(capsys, tmp_path):
    code, out = run(capsys, "chain", variant(tmp_path, "chain.json", lambda r: shift(r, "Cube152", 0, -0.1)))
    assert code == 1
    assert "rest       1 poses, 1 at fault; worst rest         seat   0.065  side  -0.035" in out


# chain: only the open clip's last key turns the lever 5 deg short. Mutation: the clips sampled at `a.step` replaced
# by a step of 100 frames (only frame 0).
def test_chain_poses_run_to_the_last_key(capsys, tmp_path):
    def edit(raw):
        clip = next(a for a in raw["animations"] if a["code"] == "open")
        clip["keyframes"][-1]["elements"]["Lever"]["rotationZ"] += 5
    code, out = run(capsys, "chain", variant(tmp_path, "chain.json", edit))
    assert code == 1
    assert "open      59 poses, 2 at fault; worst open f29     seat   1.014  side  -0.374" in out
    assert "closed    59 poses, 0 at fault" in out


# chain: --ramp prints the switch between the lifts and never gates on it. Mutation: the ramp block skipped.
def test_chain_ramp_prints_the_switch_without_gating(capsys):
    _, out = run(capsys, "chain", FIX / "chain.json", "--ramp", 8)
    assert ("switch open held, closed easing in over 7.5 frames, 8 steps (not gated): seat off its rest by up to "
            "0.004, least side clearance 0.061") in out
    assert "switch closed held, open easing in over 7.5 frames, 8 steps (not gated): seat off its rest by up to 0.005" in out
    _, out = run(capsys, "chain", FIX / "chain.json")
    assert "switch" not in out


# chain: a shape without the shackle is a usage error. Mutation: the parts test removed.
def test_chain_needs_its_parts(capsys, tmp_path):
    def edit(raw):
        door = element(raw, "Chain")
        door["children"] = [c for c in door["children"] if c["name"] != "Shackle"]
    assert run(capsys, "chain", variant(tmp_path, "chain.json", edit))[0] == 2


# rest: parts on a drawn box, on the floor, in the air and against a wall. Mutation: the exit forced to 0.
def test_rest_bears_on_boxes_and_the_floor(capsys):
    code, out = run(capsys, "rest", FIX / "rest.json", "Post", "Floater", "Peg", "Bracket:-z")
    assert code == 1
    assert "Post           ok    foot -y at 4.00, 1 box(es); on Base (+0.00, 16.00); bearing 16.00 of 1" in out
    assert "Floater        FAULT foot -y at 6.00, 1 box(es); on nothing; bearing 0.00 of 1" in out
    assert "Peg            ok    foot -y at 0.00, 1 box(es); on the floor; bearing 0.00 of 1" in out
    assert "Bracket:-z     ok    foot -z at 2.00, 1 box(es); on Wall (+0.00, 4.00); bearing 4.00 of 1" in out
    assert out.endswith("1 fault(s)\n")
    assert run(capsys, "rest", FIX / "rest.json", "Post", "Peg", "Bracket:-z")[0] == 0


# rest: the column 0.5 up off the base, past --tol. Mutation: the carrier's gap test (`<= a.tol`) removed.
def test_rest_gap_past_the_tolerance_faults(capsys, tmp_path):
    up = variant(tmp_path, "rest.json", lambda r: shift(r, "Column", 1, 0.5))
    assert run(capsys, "rest", up, "Post")[0] == 1
    assert run(capsys, "rest", up, "Post", "--tol", 0.6)[0] == 0


# rest: the column overhanging the base so 0.8 of it bears, under the default 1. Mutation: the threshold test
# (`bearing >= a.area`) replaced by `bearing > 0`.
def test_rest_bearing_under_the_area_faults(capsys, tmp_path):
    aside = variant(tmp_path, "rest.json", lambda r: shift(r, "Column", 0, 11.8))
    code, out = run(capsys, "rest", aside, "Post")
    assert code == 1 and "bearing 0.80 of 1" in out
    assert run(capsys, "rest", aside, "Post", "--area", 0.5)[0] == 0


# rest: the floor line moved to 5. Mutation: the floor test reading a constant 0 for --floor.
def test_rest_floor_line_is_an_argument(capsys):
    assert run(capsys, "rest", FIX / "rest.json", "Peg", "--floor", 5)[0] == 1


# rest: a base turned 30 deg carries nothing, though boxes overlap. Mutation: square() returning True.
def test_rest_turned_boxes_are_no_carriers(capsys, tmp_path):
    def turned(raw):
        element(raw, "Base").update({"rotationY": 30, "origin": [8, 2, 8]})
    code, out = run(capsys, "rest", variant(tmp_path, "rest.json", turned), "Post")
    assert code == 1 and "on nothing" in out


# rest: a bad side, a missing part and a part with no box are usage errors. Mutation: each early return dropped.
def test_rest_usage_errors(capsys, tmp_path):
    assert run(capsys, "rest", FIX / "rest.json", "Post:up")[0] == 2
    assert run(capsys, "rest", FIX / "rest.json", "Nothing")[0] == 2
    assert run(capsys, "rest", variant(tmp_path, "rest.json", lambda r: element(r, "Column").update(faces={})),
               "Post")[0] == 2


def wheel(rim_lo=5.0):
    """A hub 4 across at (8, 8), a 16-gon rim of flats `rim_lo` to `rim_lo` + 1 about it, z 6..10, and four spokes
    from the hub's faces out to 5.2 from the axis, z 7.5..8.5."""
    spokes = [leaf("Spoke0", [10, 7.5, 7.5], [13.2, 8.5, 8.5]), leaf("Spoke1", [2.8, 7.5, 7.5], [6, 8.5, 8.5]),
              leaf("Spoke2", [7.5, 10, 7.5], [8.5, 13.2, 8.5]), leaf("Spoke3", [7.5, 2.8, 7.5], [8.5, 6, 8.5])]
    return raw_of(leaf("Hub", [6, 6, 7], [10, 10, 9]), tube("Rim", [8, 8, 6], 0, 4, lo=rim_lo, hi=rim_lo + 1), *spokes)


def frame(brace_at=(1, 4), post_z=(7, 9)):
    """A post x 0..2 and a beam y 12..14, both z 7..9 unless `post_z`, and a brace 12 long, 1 x 1, turned 45 deg
    about z from its corner at `brace_at`, z 7.5..8.5: at (1, 4) both its ends lie inside the post and the beam."""
    x, y = brace_at
    return raw_of(leaf("Post", [0, 0, post_z[0]], [2, 16, post_z[1]]), leaf("Beam", [0, 12, 7], [16, 14, 9]),
                  leaf("Brace", [x, y, 7.5], [x + 12, y + 1, 8.5], Z=45))


def bar_out(capsys, tmp_path, raw, *argv):
    p = tmp_path / "bars.json"
    p.write_text(json.dumps(raw))
    return run(capsys, "barcheck", p, *argv)


# barcheck: four spokes reach 0.2 into the rim's inner flat and stand on the hub's faces; with the rim moved out by
# 0.5 each spoke's outer end is 0.30 short. Mutation: the gap test (gap > GAP) dropped from the verdict.
def test_barcheck_spokes_reach_the_rim(capsys, tmp_path):
    code, out = bar_out(capsys, tmp_path, wheel())
    assert code == 0
    assert "spoke Spoke0 hi  meets Rim/Rim0, gap 0.00" in out and "spoke Spoke0 lo  meets Hub, gap 0.00" in out
    assert "4 bars, 8 ends; 0 at fault" in out
    code, out = bar_out(capsys, tmp_path, wheel(rim_lo=5.5))
    assert code == 1
    assert "spoke Spoke0 hi  meets Rim/Rim0, gap 0.30  FAULT: short by 0.30" in out
    assert "4 bars, 8 ends; 4 at fault" in out


# barcheck: a 45 deg brace whose ends are sunk in the post and the beam passes; drawn square-ended against the
# post's face, one corner touching, its other corner is 0.99 short (1 across at 45 deg, less the 0.01 edge inset);
# drawn alone it meets nothing. Mutations: the samples cast along the bar's axis unturned (world x), so the slanted
# end reads as touching; the met-nothing line folded into the gap line (met is None not tested).
def test_barcheck_brace_ends_on_its_member(capsys, tmp_path):
    code, out = bar_out(capsys, tmp_path, frame())
    assert code == 0
    assert "brace Brace lo  meets Post, gap 0.00" in out and "brace Brace hi  meets Beam, gap 0.00" in out
    code, out = bar_out(capsys, tmp_path, frame(brace_at=(2 + 0.5 ** 0.5, 4)))
    assert code == 1 and "brace Brace lo  meets Post, gap 0.99  FAULT: short by 0.99" in out
    code, out = bar_out(capsys, tmp_path, raw_of(leaf("Brace", [1, 4, 7.5], [13, 5, 8.5], Z=45)))
    assert code == 1 and "brace Brace lo  FAULT: meets nothing within 12.00" in out


# barcheck: a brace end 0.3 wider than its post in z overhangs it: the samples past the post's edge meet nothing,
# 0.29 out (the edge inset taken off). Mutation: the overhang test (over > GAP) dropped from the verdict.
def test_barcheck_brace_overhanging_its_member(capsys, tmp_path):
    code, out = bar_out(capsys, tmp_path, frame(post_z=(7.8, 9.8)))
    assert code == 1
    assert "brace Brace lo  meets Post, gap 0.00, 33 samples meet nothing, 0.29 past its box  FAULT: overhangs by 0.29" \
        in out


# barcheck: six arms turned 60 deg apart about one origin are a turned set, not braces, though four of them run off
# the axes and end in air; a box drawn along x in a group turned 30 deg about y is read in the group's frame, so is
# no brace. Mutations: the turned-set exclusion removed; the direction read in the world frame.
def test_barcheck_braces_leave_out_turned_sets_and_turned_assemblies(capsys, tmp_path):
    star = raw_of(*[leaf(f"Arm{k}", [8, 8, 7.5], [14, 9, 8.5], **({"Z": 60 * k} if k else {})) for k in range(6)])
    star["elements"][0]["rotationOrigin"] = [8, 8, 7.5]
    assert "0 bars, 0 ends" in bar_out(capsys, tmp_path, star)[1]
    group = {"name": "Turned", "from": [8, 8, 8], "to": [8, 8, 8], "rotationOrigin": [8, 8, 8], "rotationY": 30,
             "children": [leaf("Rail", [0, 0, 0], [8, 1, 1])]}
    assert "0 bars, 0 ends" in bar_out(capsys, tmp_path, raw_of(group))[1]


# barcheck: two braces turned 45 and -45 deg about one origin, and an unturned bolt inside the first's box, make
# three turns with the bolt counted, but only two of the braces' own: both stay bars, and --expect 2 holds where
# --expect 3 exits 1 printing the count. Mutation: bars() reading every turned_sets member as a ring (the own-turn
# count dropped, the old reading).
def test_barcheck_braces_beside_an_unturned_sibling_stay_bars(capsys, tmp_path):
    raw = frame()
    raw["elements"].append(leaf("Brace2", [1, 4, 7.5], [13, 5, 8.5], Z=-45))
    raw["elements"].append(leaf("Bolt", [5, 4.2, 7.6], [6, 4.8, 8.4]))
    code, out = bar_out(capsys, tmp_path, raw, "--expect", "2")
    assert "brace Brace  lo" in out and "brace Brace2 lo" in out and "2 bars, 4 ends" in out
    assert "expected" not in out
    code, out = bar_out(capsys, tmp_path, raw, "--expect", "3")
    assert code == 1 and out.endswith("expected 3 bars read, found 2\n")


# barcheck: an octagon drawn as unturned Plate0 and Plate90 and plates turned 45 and 135 deg about one origin is a
# plate ring: its chamfer plates are no braces, though only two turns are their own. Mutation: turned_members() not
# reading ring_families().
def test_barcheck_ring_plates_drawn_unturned_leave_no_braces(capsys, tmp_path):
    ring = raw_of(leaf("Plate0", [5, 7.5, 7.5], [11, 8.5, 8.5]), leaf("Plate90", [5, 7.5, 7.5], [11, 8.5, 8.5]),
                  leaf("Plate45", [5, 7.5, 7.5], [11, 8.5, 8.5], Z=45), leaf("Plate135", [5, 7.5, 7.5], [11, 8.5, 8.5], Z=135))
    for el in ring["elements"]:
        el["rotationOrigin"] = [8, 8, 7.5]
    ring["elements"][1]["rotationZ"] = 0
    ring["elements"][1]["from"], ring["elements"][1]["to"] = [7.5, 5, 7.5], [8.5, 11, 8.5]
    assert "0 bars, 0 ends" in bar_out(capsys, tmp_path, ring)[1]


# barcheck: braces named as the editor names them, Cube1 and Cube2 turned 45 and -45 deg and an unturned Cube3 of their
# section, are not a family of ring plates: both braces stay bars. Mutation: the `name != "Cube"` test dropped from
# ring_families().
def test_barcheck_default_names_are_no_ring_family(capsys, tmp_path):
    raw = raw_of(leaf("Cube1", [1, 4, 7.5], [13, 5, 8.5], Z=45), leaf("Cube2", [1, 4, 7.5], [13, 5, 8.5], Z=-45),
                 leaf("Cube3", [1, 4, 7.5], [13, 5, 8.5]))
    assert "2 bars, 4 ends" in bar_out(capsys, tmp_path, raw)[1]


# barcheck: --except leaves a named bar out. Mutation: the --except refs not passed to bars().
def test_barcheck_except_leaves_a_bar_out(capsys, tmp_path):
    code, out = bar_out(capsys, tmp_path, frame(brace_at=(2 + 0.5 ** 0.5, 4)), "--except", "Brace")
    assert code == 0 and "0 bars, 0 ends; 0 at fault" in out


def gears_spec(tmp_path, pairs):
    p = tmp_path / "gears-spec.json"
    p.write_text(json.dumps({"meshes": pairs}))
    return p


def axis_out(capsys, tmp_path, raw, pairs, *argv):
    p = tmp_path / "gears.json"
    p.write_text(json.dumps(raw))
    return run(capsys, "axischeck", p, "--spec", gears_spec(tmp_path, pairs), *argv)


AB = [{"name": "A/B", "a": ["A"], "b": ["B"], "pitch": 15}]


# axischeck: two 16-gon wheels on z axes 8 apart are a spur pair; with B tilted 5 deg about x through its centre the
# axes pass 8 apart, skew. Mutation: the parallel test widened to 10 deg (PARALLEL = 10).
def test_axischeck_spur_axes_parallel_and_tilted(capsys, tmp_path):
    spur = raw_of(tube("A", [4, 8, 0], 0, 2), tube("B", [12, 8, 0], 0, 2))
    code, out = axis_out(capsys, tmp_path, spur, AB)
    assert code == 0 and "A/B  parallel (0.00 deg), 8.00 apart" in out
    tilted = raw_of(tube("A", [4, 8, 0], 0, 2), tube("B", [12, 8, 0], 0, 2, rot={"X": 5}, origin=[12, 8, 1]))
    code, out = axis_out(capsys, tmp_path, tilted, AB)
    assert code == 1 and "A/B  FAULT: skew, 8.00 apart at their closest, 5.00 deg" in out
    assert "1 pairs; 1 skew" in out


# axischeck: a bevel pair on a z axis and an x axis meets at (8, 8, 8); with B raised 0.5 in y its axis passes 0.50
# from A's, skew. Mutation: MEET raised to 1.0.
def test_axischeck_bevel_axes_meet_or_pass(capsys, tmp_path):
    bevel = raw_of(tube("A", [8, 8, 0], 0, 2), tube("B", [8, 8, 8], 0, 2, rot={"Y": 90}, origin=[8, 8, 8]))
    code, out = axis_out(capsys, tmp_path, bevel, AB)
    assert code == 0 and "A/B  meet at (8.00, 8.00, 8.00), 90.00 deg, 0.00 apart" in out
    off = raw_of(tube("A", [8, 8, 0], 0, 2), tube("B", [8, 8.5, 8], 0, 2, rot={"Y": 90}, origin=[8, 8.5, 8]))
    code, out = axis_out(capsys, tmp_path, off, AB)
    assert code == 1 and "A/B  FAULT: skew, 0.50 apart at their closest, 90.00 deg" in out


# axischeck: only pairs with a pitch are judged unless --pair names others, and a gear with no turned set or no
# leaves is a usage error. Mutations: the pitch filter dropped; the no-axis return removed; the message's leaves test
# removed.
def test_axischeck_pairs_and_gears_without_an_axis(capsys, tmp_path):
    raw = raw_of(tube("A", [4, 8, 0], 0, 2), tube("B", [12, 8, 0], 0, 2), leaf("Frame", [0, 0, 0], [2, 2, 2]))
    pairs = AB + [{"name": "A/frame", "a": ["A"], "b": ["Frame"]}]
    code, out = axis_out(capsys, tmp_path, raw, pairs)
    assert code == 0 and "1 pairs; 0 skew" in out
    code, out = axis_out(capsys, tmp_path, raw, pairs, "--pair", "A/frame")
    assert code == 2 and "A/frame: gear b has no turned set to read an axis from" in out
    code, out = axis_out(capsys, tmp_path, raw, [{"name": "A/none", "a": ["A"], "b": ["Missing"], "pitch": 15}])
    assert code == 2 and "A/none: gear b has no leaves" in out


def facet_out(capsys, tmp_path, raw, *argv):
    p = tmp_path / "facets.json"
    p.write_text(json.dumps(raw))
    return run(capsys, "facetcheck", p, *argv)


# facetcheck: a 16-gon barrel 6 across passes, its unturned first plate counted; a 12-gon of the same size is a
# fault. Mutations: the unturned members left out of turned_sets() (15 facets); FACETS = 12.
def test_facetcheck_counts_the_facets_of_a_ring(capsys, tmp_path):
    code, out = facet_out(capsys, tmp_path, raw_of(tube("Barrel", [8, 8, 0], 0, 16)))
    assert code == 0 and "Barrel  16 facets, 6.00 across" in out and "1 turned parts; 0 at fault" in out
    code, out = facet_out(capsys, tmp_path, raw_of(tube("Barrel", [8, 8, 0], 0, 16, n=12)))
    assert code == 1 and "Barrel  12 facets, 6.00 across  FAULT: under 16 facets at 6 or more across" in out


# facetcheck: a 16-gon barrel whose plates on the x and y axes are drawn unturned in place (a carved shell's axis
# plates) counts them at their quarter turns. Mutation: quarter_turn() trying 0 deg only (13 turns, no ring).
def test_facetcheck_counts_axis_plates_drawn_unturned(capsys, tmp_path):
    barrel = tube("Barrel", [8, 8, 0], 0, 16)
    w = barrel["children"][0]["to"][1]
    for k, (x, y) in ((4, ((-w, w), (2.0, 3.0))), (8, ((-3.0, -2.0), (-w, w))), (12, ((-w, w), (-3.0, -2.0)))):
        p = barrel["children"][k]
        del p["rotationZ"]
        p["from"], p["to"] = [x[0], y[0], 0], [x[1], y[1], 16]
    code, out = facet_out(capsys, tmp_path, raw_of(barrel))
    assert code == 0 and "Barrel  16 facets, 6.00 across" in out and "1 turned parts; 0 at fault" in out


# facetcheck: an octagon 5.8 across is under the size held; six narrow plates turned 60 deg apart leave gaps, spokes
# rather than a ring; seven turned empty groups draw nothing. Mutations: the across test removed; the closing test
# (CLOSE) removed; the no-leaves test removed from turned_sets().
def test_facetcheck_small_rings_and_open_sets(capsys, tmp_path):
    code, out = facet_out(capsys, tmp_path, raw_of(tube("Pin", [8, 8, 0], 0, 16, lo=2.0, hi=2.9, n=8)))
    assert code == 0 and "Pin   8 facets, 5.80 across" in out
    spokes = tube("Spokes", [8, 8, 0], 0, 2, lo=1.0, hi=6.0, n=6)
    for p in spokes["children"]:
        p["from"][1], p["to"][1] = -0.25, 0.25
    code, out = facet_out(capsys, tmp_path, raw_of(spokes))
    assert code == 0 and "0 turned parts" in out
    empty = {"name": "Empty", "from": [8, 8, 0], "to": [8, 8, 0], "children": [
        {"name": f"G{k}", "from": [0, 0, 0], "to": [0, 0, 0], "rotationOrigin": [0, 0, 0], "rotationZ": 45 * k}
        for k in range(1, 8)]}
    code, out = facet_out(capsys, tmp_path, raw_of(empty))
    assert code == 0 and "0 turned parts" in out


def toothed(name, n, lo, hi, reach=1.4):
    """`tube` n plates deep from `lo` to `hi`, each with one narrow tooth as a child standing `reach` of the plate's
    depth past its outer face."""
    ring = tube(name, [8, 8, 0], 0, 4, lo=lo, hi=hi, n=n)
    w = 2 * hi * np.tan(np.pi / n)
    for p in ring["children"]:
        d = hi - lo
        p["children"].append(leaf("Tooth", [d - 0.05, w / 2 - 0.2, 0.5], [d + reach * d, w / 2 + 0.2, 3.5]))
    return ring


# facetcheck: an 8-sided ring 14 across carrying a tooth on every plate is read on its plates, 8 facets, and faults.
# Mutation: split_teeth() returning no teeth (the tips make the plates read as not closing, no part at all).
def test_facetcheck_reads_a_toothed_rim_without_its_teeth(capsys, tmp_path):
    code, out = facet_out(capsys, tmp_path, raw_of(toothed("Wheel", 8, 6.0, 7.0)))
    assert code == 1 and "Wheel   8 facets, 14.00 across  FAULT: under 16 facets at 6 or more across" in out


# facetcheck: a 16-sided toothed ring 14 across passes at 16 facets, 14.00 across (the tips would read 16.80).
# Mutation: split_teeth() returning no teeth.
def test_facetcheck_a_sixteen_sided_toothed_rim_passes(capsys, tmp_path):
    code, out = facet_out(capsys, tmp_path, raw_of(toothed("Wheel", 16, 6.0, 7.0)))
    assert code == 0 and "Wheel  16 facets, 14.00 across" in out and "1 turned parts; 0 at fault" in out


# facetcheck: an 8-sided toothed pinion 4 across is under the size held and passes. Mutation: the across test removed.
def test_facetcheck_a_small_toothed_pinion_is_not_judged(capsys, tmp_path):
    code, out = facet_out(capsys, tmp_path, raw_of(toothed("Pinion", 8, 1.0, 2.0)))
    assert code == 0 and "Pinion   8 facets, 4.00 across" in out


# facetcheck: a leaf standing past the plate's face by more than twice its depth is no tooth: plates with spikes
# 3 deep keep them, and the tips leave no polygon closed (no part). Mutation: TOOTH_REACH raised to 4.
def test_facetcheck_a_leaf_far_past_the_rim_is_no_tooth(capsys, tmp_path):
    code, out = facet_out(capsys, tmp_path, raw_of(toothed("Wheel", 16, 6.0, 7.0, reach=3.0)))
    assert code == 0 and "0 turned parts" in out


def scaled(el, f):
    for k in ("from", "to", "rotationOrigin"):
        if k in el:
            el[k] = [v * f for v in el[k]]
    for c in el.get("children", []):
        scaled(c, f)
    return el


# facetcheck: fallen's octagonal bar scaled to 6 across is an 8-facet turned part at fault; at 4 across it passes.
# Mutation: octagons() yielding nothing.
def test_facetcheck_holds_octagonal_bars(capsys, tmp_path):
    code, out = facet_out(capsys, tmp_path, raw_of(octagon()))
    assert code == 0 and "Bar   8 facets, 4.00 across" in out
    code, out = facet_out(capsys, tmp_path, raw_of(scaled(octagon(), 1.5)))
    assert code == 1 and "Bar   8 facets, 6.00 across  FAULT" in out


# facetcheck: --except prints a plated octagon pipe without holding it. Mutation: the --except refs ignored.
def test_facetcheck_except_leaves_a_part_out(capsys, tmp_path):
    code, out = facet_out(capsys, tmp_path, raw_of(tube("Plated", [8, 8, 0], 0, 16, n=8)), "--except", "Plated")
    assert code == 0 and "Plated   8 facets, 6.00 across  left out (--except)" in out


# facetcheck: a 16-plate ring with the plate at 112.5 deg dropped is an open set at fault, naming the turn; the closed
# ring passes with no open line; a half ring is open too, and --arcs names it open on purpose. Mutations: the OPEN
# check disabled (open_sets() yielding nothing); --arcs ignored; the glob match removed.
def test_facetcheck_open_rings_and_arcs(capsys, tmp_path):
    code, out = facet_out(capsys, tmp_path, raw_of(tube("Ring", [8, 8, 0], 0, 16)))
    assert code == 0 and "OPEN" not in out and "0 open sets" in out
    gap = tube("Ring", [8, 8, 0], 0, 16)
    del gap["children"][5]
    code, out = facet_out(capsys, tmp_path, raw_of(gap))
    assert code == 1 and "OPEN Ring  15 plates, 1 turns missing: 112.5 deg" in out and "1 open sets" in out
    arc = tube("Arc", [8, 8, 0], 0, 16)
    arc["children"] = arc["children"][:9]
    code, out = facet_out(capsys, tmp_path, raw_of(arc))
    assert code == 1 and "OPEN Arc  9 plates, 7 turns missing: 202.5, 225, 247.5, 270, 292.5, 315, 337.5 deg" in out
    code, out = facet_out(capsys, tmp_path, raw_of(arc), "--arcs", "Arc")
    assert code == 0 and "open on purpose (--arcs)" in out and "0 open sets" in out
    code, out = facet_out(capsys, tmp_path, raw_of(arc), "--arcs", "Nope", "A*")
    assert code == 0 and "open on purpose (--arcs)" in out


# facetcheck: four squares 6 across turned 0, 22.5, 45 and 67.5 deg cover the turns 90 deg on and close a 16-gon; the
# same four 6 by 2 are bars across the axis, cover the turns 180 deg on only and leave 8 turns open; a square drawn off
# the axis covers none and leaves 12. Mutations: covered_turns() returning the set's own turns; is_square() always
# true.
def test_facetcheck_counts_the_turns_a_square_member_covers(capsys, tmp_path):
    def plates(w, d, shift=0.0):
        g = {"name": "Disc", "from": [8, 8, 8], "to": [8, 8, 8], "rotationOrigin": [8, 8, 8], "children": []}
        for k in range(4):
            p = leaf(f"Disc{k}", [-w / 2 + shift, 0.0, -d / 2], [w / 2 + shift, 2.0, d / 2])
            p["rotationOrigin"] = [0, 0, 0]
            if k:
                p["rotationY"] = 22.5 * k
            g["children"].append(p)
        return raw_of(g)

    code, out = facet_out(capsys, tmp_path, plates(6.0, 6.0))
    assert code == 0 and "OPEN" not in out and "0 open sets" in out
    code, out = facet_out(capsys, tmp_path, plates(6.0, 2.0))
    assert code == 1 and "OPEN Disc  4 plates, 8 turns missing: 90, 112.5, 135, 157.5, 270" in out
    code, out = facet_out(capsys, tmp_path, plates(6.0, 6.0, shift=1.0))
    assert code == 1 and "OPEN Disc  4 plates, 12 turns missing: 90, 112.5" in out


def worm_core(root_across):
    """The core group of recipes.worms.worm `root_across` across its flats, 3 long, alone in a shape."""
    from vsshape.recipes.worms import worm
    els: list = []
    worm(els, length=3.0, pitch=1.0, root_across=root_across, depth=0.4, origin=(8.0, 8.0, 0.0))
    els[0]["children"] = [c for c in els[0]["children"] if c["name"] == "Core"]
    return els[0]


# facetcheck: a worm's solid core (recipes.worms) 6.4 across, 8 bars across the axis, is a 16-facet part and passes;
# every other bar left, widened to an octagon's side, it is 8 facets at fault; a bar gone leaves its turn and the turn
# 180 deg on open; bars too narrow to close the polygon are no part. Mutations: solid_measure() returning None; the
# 180 deg turn left out of covered_turns() for a centred member; the closing test removed from solid_measure().
def test_facetcheck_reads_a_worm_core(capsys, tmp_path):
    code, out = facet_out(capsys, tmp_path, raw_of(worm_core(6.4)))
    assert code == 0 and "Worm/Core  16 facets, 6.40 across" in out and "0 open sets" in out
    eight = worm_core(6.4)
    bars = eight["children"][0]["children"][::2]
    for b in bars:
        half = 3.2 * math.tan(math.pi / 8)
        b["from"][1], b["to"][1] = -half, half
    eight["children"][0]["children"] = bars
    code, out = facet_out(capsys, tmp_path, raw_of(eight))
    assert code == 1 and "Worm/Core   8 facets, 6.40 across  FAULT" in out
    gap = worm_core(6.4)
    del gap["children"][0]["children"][2]
    code, out = facet_out(capsys, tmp_path, raw_of(gap))
    assert code == 1 and "OPEN Worm/Core  7 plates, 2 turns missing: 45, 225 deg" in out
    thin = worm_core(6.4)
    for b in thin["children"][0]["children"]:
        b["from"][1], b["to"][1] = -0.3, 0.3
    code, out = facet_out(capsys, tmp_path, raw_of(thin))
    assert "Worm/Core" not in out.split("turned parts")[0]


# ringcheck and octcheck: a worm's core 2.2 across (4 bars across the axis at 45 deg steps) is no plate ring, and
# facetcheck reads it, 8 facets. Mutation: the centred-bars test removed from plate_rings.
def test_a_worm_core_is_no_plate_ring(capsys, tmp_path):
    p = tmp_path / "core.json"
    p.write_text(json.dumps(raw_of(worm_core(2.2))))
    code, out = run(capsys, "ringcheck", p)
    assert code == 0 and "0 bored octagons, 0 plate rings; no fault" in out
    code, out = run(capsys, "facetcheck", p)
    assert code == 0 and "Worm/Core   8 facets, 2.20 across" in out


# facetcheck: a 16-gon with its 22.5 deg plate turned 22.4 closes and counts 16 facets, and is at fault for the skewed
# turn; a 16-gon turned 5 deg as a whole is not. Mutation: skewed_turns() returning [].
def test_facetcheck_holds_a_plate_off_its_step(capsys, tmp_path):
    ring = tube("Ring", [8, 8, 0], 0, 16)
    ring["children"][1]["rotationZ"] = 22.4
    code, out = facet_out(capsys, tmp_path, raw_of(ring))
    assert code == 1 and "Ring  16 facets, 6.00 across  FAULT: turns off their step: 22.4 deg" in out
    whole = tube("Ring", [8, 8, 0], 0, 16)
    for p in whole["children"]:
        p["rotationZ"] = p.get("rotationZ", 0.0) + 5.0
    code, out = facet_out(capsys, tmp_path, raw_of(whole))
    assert code == 0 and "1 turned parts; 0 at fault" in out


# facetcheck: an octagon ring whose unturned plate is longer along the axis than the turned ones (a mitred ring,
# which turned_sets leaves out) is closed; with the plate dropped it is open at 0 deg. Mutation: slab_turns() returning
# nothing.
def test_facetcheck_open_check_counts_a_longer_unturned_plate(capsys, tmp_path):
    ring = tube("Mitre", [8, 8, 0], 0, 2, n=8)
    ring["children"][0]["to"][2] = 2.5
    code, out = facet_out(capsys, tmp_path, raw_of(ring))
    assert "OPEN" not in out and "0 open sets" in out
    del ring["children"][0]
    code, out = facet_out(capsys, tmp_path, raw_of(ring))
    assert code == 1 and "OPEN Mitre  7 plates, 1 turns missing: 0 deg" in out


# barcheck, axischeck, facetcheck: a shape that cannot be read is a usage error. Mutation: each except clause
# narrowed to OSError.
def test_new_checks_unreadable_shape(capsys, tmp_path):
    bad = tmp_path / "bad.json"
    bad.write_text("{ nope")
    spec = gears_spec(tmp_path, AB)
    assert run(capsys, "barcheck", bad)[0] == 2
    assert run(capsys, "facetcheck", bad)[0] == 2
    assert run(capsys, "axischeck", bad, "--spec", spec)[0] == 2


def wood(name, frm, to, **rot):
    el = leaf(name, frm, to, **rot)
    for f in el["faces"].values():
        f["texture"] = "#oak"
    return el


def kit(shaft_lift=0.0, cheek_lift=0.0, shaft_x=2.0, leg_y=1.8, leg_x=14.0, stand_tex="oak", clip=True):
    """A wood kit: a cross shaft x `shaft_x`..8 through a stand plank x 4..6, y and z 4..12 (centre y 8, z 8; swept
    r 1.118, so 2.882 to spare at rest); an iron hinge bar 1 x 1 along x through a cheek 4 x 4 in section (1.5 to
    spare); a leg y `leg_y`..10 on a sill whose top is y 2. Clip `cycle` (2 frames) lifts the shaft and the cheek by
    `shaft_lift` and `cheek_lift` at f1."""
    stand = wood("Stand", [4, 4, 4], [6, 12, 12])
    if stand_tex != "oak":
        for f in stand["faces"].values():
            f["texture"] = "#" + stand_tex
    raw = raw_of(stand, wood("ShaftA", [shaft_x, 7.5, 7], [8, 8.5, 9]), wood("ShaftB", [shaft_x, 7, 7.5], [8, 9, 8.5]),
                 wood("Cheek", [10, 4, 4], [12, 8, 8]), leaf("HingeBar", [9, 5.5, 5.5], [13, 6.5, 6.5]),
                 wood("Leg", [leg_x, leg_y, 4], [leg_x + 1, 10, 5]), wood("Sill", [13, 0, 3], [16, 2, 6]))
    if clip:
        lift = {"ShaftA": {"offsetY": shaft_lift}, "ShaftB": {"offsetY": shaft_lift}, "Cheek": {"offsetY": cheek_lift}}
        raw["animations"] = [{"code": "cycle", "quantityframes": 2, "keyframes": [
            {"frame": 0, "elements": {k: {"offsetY": 0} for k in lift}}, {"frame": 1, "elements": lift}]}]
    return raw


KIT_SPEC = {"woodkit": {
    "kit": ["Stand", "ShaftA", "ShaftB", "Cheek", "Leg", "Sill"], "listed": ["HingeBar"], "metal": ["iron", "brass"],
    "cover": 0.5, "covers": [{"name": "shaft in stand", "shaft": ["ShaftA", "ShaftB"], "stand": "Stand"}],
    "bars": [{"name": "hinge bar in cheek", "bar": "HingeBar", "member": "Cheek"}],
    "seats": [{"name": "leg in sill", "part": "Leg", "into": "Sill", "axis": "y", "least": 0.2, "most": 0.5}]}}


def kit_out(capsys, tmp_path, raw, spec=None):
    p, s = tmp_path / "kit.json", tmp_path / "kit-spec.json"
    p.write_text(json.dumps(raw))
    s.write_text(json.dumps(spec or KIT_SPEC))
    return run(capsys, "woodkit", p, "--spec", s)


# woodkit: the kit passes every hold, the iron hinge bar listed, not held; the stand drawn in iron is a fault.
# Mutation: the metal-prefix test dropped from hold_texture.
def test_woodkit_passes_and_holds_metal_on_the_kit(capsys, tmp_path):
    code, out = kit_out(capsys, tmp_path, kit())
    assert code == 0
    assert "listed HingeBar: iron" in out and "texture: 6 kit elements read" in out
    assert "cover shaft in stand: least 2.882 at rest, 3 poses" in out
    assert "bar hinge bar in cheek: least 1.500 at rest, 3 poses" in out
    assert "seat leg in sill: 0.200 deep along y, 1.000 across" in out and "0 faults" in out
    code, out = kit_out(capsys, tmp_path, kit(stand_tex="iron5"))
    assert code == 1 and "FAULT texture Stand: iron5 on a wood-tier part" in out


# woodkit: the shaft lifted 2.6 at cycle f1 leaves 0.282 round its swept circle, under the 0.5 cover; a shaft that
# starts inside the plank does not span it. Mutations: cycle_poses returning rest alone; the span test dropped.
def test_woodkit_cover_over_the_cycle_and_the_span(capsys, tmp_path):
    code, out = kit_out(capsys, tmp_path, kit(shaft_lift=2.6))
    assert code == 1
    assert "cover shaft in stand: least 0.282 at cycle f1, 3 poses" in out
    assert "FAULT cover shaft in stand at cycle f1: 0.282 round the swept r 1.118" in out
    code, out = kit_out(capsys, tmp_path, kit(shaft_x=4.5))
    assert code == 1 and "FAULT cover shaft in stand at rest: shaft x 4.50..8.00 short of the plank's 4.00..6.00" in out


# woodkit: the cheek lifted 1.8 at f1 leaves the bar's corners 0.3 below its faces. Mutation: the bar's room test
# (room < -TOL) dropped.
def test_woodkit_bar_breaks_out_of_the_turning_member(capsys, tmp_path):
    code, out = kit_out(capsys, tmp_path, kit(cheek_lift=1.8))
    assert code == 1
    assert "bar hinge bar in cheek: least -0.300 at cycle f1, 3 poses" in out
    assert "FAULT bar hinge bar in cheek at cycle f1: a corner 0.300 out of the member's faces" in out


# woodkit: a leg stopped 0.1 above the sill is a fault on its depth; a leg beside the sill on its across. Mutations:
# the depth range test dropped; the across test (across <= TOL) dropped.
def test_woodkit_seat_depth_and_across(capsys, tmp_path):
    code, out = kit_out(capsys, tmp_path, kit(leg_y=2.1))
    assert code == 1 and "FAULT seat leg in sill: -0.100 deep (want 0.2..0.5), 1.000 across" in out
    code, out = kit_out(capsys, tmp_path, kit(leg_x=16.5))
    assert code == 1 and "FAULT seat leg in sill: 0.200 deep (want 0.2..0.5), -0.500 across" in out


# woodkit: a shape with no `cycle` clip is held at rest alone; a ref naming no element is a fault, not a crash; a
# spec with no woodkit section and an unreadable shape are usage errors. Mutations: the KeyError catch in
# cycle_poses removed; the count guards of covers, bars and seats removed; the missing-section test removed; the
# read-error clause narrowed to OSError.
def test_woodkit_rest_only_missing_refs_and_usage(capsys, tmp_path):
    code, out = kit_out(capsys, tmp_path, kit(clip=False))
    assert code == 0 and "cover shaft in stand: least 2.882 at rest, 1 poses" in out
    spec = json.loads(json.dumps(KIT_SPEC))
    spec["woodkit"]["covers"][0]["stand"] = "Nope"
    spec["woodkit"]["bars"][0]["member"] = "Nope"
    spec["woodkit"]["seats"][0]["into"] = "Nope"
    code, out = kit_out(capsys, tmp_path, kit(), spec)
    assert code == 1 and "FAULT cover shaft in stand: 2 shaft leaves, 0 stand planks" in out
    assert "FAULT bar hinge bar in cheek: 1 bars, 0 members" in out
    assert "FAULT seat leg in sill: 1 parts, 0 members" in out
    assert kit_out(capsys, tmp_path, kit(), {"joints": []})[0] == 2
    bad = tmp_path / "bad.json"
    bad.write_text("{ nope")
    assert run(capsys, "woodkit", bad, "--spec", tmp_path / "kit-spec.json")[0] == 2


# woodkit: a texture kept off the shape but for its allow list: the iron hinge bar is held when allow is empty and
# passes when it names the bar. Mutation: the allow set ignored (hits not filtered by it).
def test_woodkit_forbid_holds_a_texture_off_the_shape(capsys, tmp_path):
    spec = json.loads(json.dumps(KIT_SPEC))
    spec["woodkit"]["forbid"] = [{"texture": "iron", "allow": ["HingeBar"]}]
    code, out = kit_out(capsys, tmp_path, kit(), spec)
    assert code == 0 and "forbid iron: 0 elements carry it outside 1 allowed" in out
    spec["woodkit"]["forbid"] = [{"texture": "iron", "allow": []}]
    code, out = kit_out(capsys, tmp_path, kit(), spec)
    assert code == 1 and "FAULT forbid HingeBar: iron outside nothing" in out
    assert "forbid iron: 1 elements carry it outside 0 allowed" in out


# woodkit: the sill is 3 x 2 across its section; wanting 3 x 2.5 or 3.5 x 2 faults on the narrow or the wide side,
# and a ref naming nothing is a fault. Mutations: the narrow test dropped; the wide test dropped; the empty-members
# guard removed.
def test_woodkit_section_holds_the_least_member(capsys, tmp_path):
    spec = json.loads(json.dumps(KIT_SPEC))
    spec["woodkit"]["sections"] = [{"name": "sill", "members": ["Sill"], "across": 3, "deep": 2}]
    code, out = kit_out(capsys, tmp_path, kit(), spec)
    assert code == 0 and "section sill: 1 members, least 3.00 x 2.00 at Sill" in out
    spec["woodkit"]["sections"][0]["deep"] = 2.5
    code, out = kit_out(capsys, tmp_path, kit(), spec)
    assert code == 1 and "FAULT section Sill: 3.00 x 2.00 (want 3 x 2.5)" in out
    spec["woodkit"]["sections"][0].update(deep=2, across=3.5)
    code, out = kit_out(capsys, tmp_path, kit(), spec)
    assert code == 1 and "FAULT section Sill: 3.00 x 2.00 (want 3.5 x 2)" in out
    spec["woodkit"]["sections"][0]["members"] = ["Nope"]
    code, out = kit_out(capsys, tmp_path, kit(), spec)
    assert code == 1 and "FAULT section sill: no members" in out


def turned_tenon():
    """A post 2 x 10 x 2 and a tenon 1 x 2 x 1 on its top, 0.3 let in, both under a group turned 45 deg about z, so
    their world boxes are not their frames."""
    group = leaf("Group", [0, 0, 0], [1, 1, 1], Z=45)
    group["children"] = [leaf("Post", [0, 0, 0], [2, 10, 2]), leaf("Tenon", [0.5, 9.7, 0.5], [1.5, 11.7, 1.5])]
    return raw_of(group)


# woodkit: a seat with frame "into" reads a part turned with its member in the member's frame (0.3 deep along y, 1
# across); read by world boxes the same seat is not. Mutation: the frame branch removed (world boxes always).
def test_woodkit_seat_frame_into_reads_the_members_frame(capsys, tmp_path):
    seat_spec = {"name": "tenon in post", "part": "Group/Tenon=", "into": "Group/Post=", "axis": "y", "least": 0.2, "most": 0.5}
    spec = {"woodkit": {"kit": ["Group/Post="], "listed": [], "metal": ["brass"], "cover": 0.5, "covers": [],
                        "seats": [dict(seat_spec, frame="into")]}}
    code, out = kit_out(capsys, tmp_path, turned_tenon(), spec)
    assert code == 0 and "seat tenon in post: 0.300 deep along y, 1.000 across" in out
    spec["woodkit"]["seats"] = [seat_spec]
    code, out = kit_out(capsys, tmp_path, turned_tenon(), spec)
    assert code == 1 and "FAULT seat tenon in post" in out


def housed(top=2.5, sill_z=2.0, house=(0.2, 0.5)):
    """A brace 1 x 10 x 1 turned 45 deg about z from its corner (4, 1.5): its lower end's corners stand at y 1.5 and
    2.207, so in a sill x 3..8, z 0..`sill_z` whose top is y `top` they lie top - 1.5 and top - 2.207 deep."""
    raw = raw_of(leaf("Sill", [3, 0, 0], [8, top, sill_z]), leaf("Brace", [4, 1.5, 0.5], [5, 11.5, 1.5], Z=45))
    seats = {"ends": [{"name": "brace foot", "piece": "Brace", "member": "Sill", "face": "+y"}]}
    if house is not None:
        seats["house"] = list(house)
    return raw, {"seats": seats}


def seat_out(capsys, tmp_path, raw, spec=None, *argv):
    p, s = tmp_path / "seat.json", tmp_path / "seat-spec.json"
    p.write_text(json.dumps(raw))
    args = [p, *argv]
    if spec is not None:
        s.write_text(json.dumps(spec))
        args += ["--spec", s]
    return run(capsys, "seat", *args)


# seat: the slanted foot's shallowest corner is 0.293 past the sill's top, its deepest 1.000; 1.0 higher the
# shallowest is 1.293, past the 0.5 most; a sill with a child is named by its own path. Mutations: the shallowest read
# as the deepest corner (max); the end chosen as the shallower one (argmin); one() taking no exact path.
def test_seat_measures_a_slanted_end_by_its_corners(capsys, tmp_path):
    code, out = seat_out(capsys, tmp_path, *housed())
    assert code == 0
    assert "brace foot: shallowest 0.293, deepest 1.000 past Sill +y" in out and "1 ends, 0 at fault" in out
    code, out = seat_out(capsys, tmp_path, *housed(top=3.5))
    assert code == 1 and "FAULT shallowest corner 1.293 past the face, not 0.2..0.5" in out
    raw, spec = housed()
    raw["elements"][0]["children"] = [leaf("Key", [1, 0, 0], [2, 1, 1])]
    assert seat_out(capsys, tmp_path, raw, spec)[0] == 0


# seat: a sill 1.2 deep in z leaves the brace's corners at z 1.5 out of its flank; with no upper bound (house most
# null, or no house at all: [0.2, null]) a foot 1.293 deep passes, and one 0.1 deep does not. Mutations: the corners'
# inside test dropped; `most` None read as 0; the default house removed.
def test_seat_corners_inside_the_member_and_the_open_house(capsys, tmp_path):
    code, out = seat_out(capsys, tmp_path, *housed(sill_z=1.2))
    assert code == 1 and "FAULT a corner outside the member's box" in out and "FAULT shallowest" not in out
    assert seat_out(capsys, tmp_path, *housed(top=3.5, house=(0.2, None)))[0] == 0
    assert seat_out(capsys, tmp_path, *housed(top=3.5, house=None))[0] == 0
    code, out = seat_out(capsys, tmp_path, *housed(top=2.307, house=None))
    assert code == 1 and "FAULT shallowest corner 0.100 past the face, not 0.2.." in out


# seat --find: a brace whose ends lie in the post and the beam stands; drawn square-ended against the post's face,
# its lower end has two corners in air, the farther 0.71 from the post's face (1 across at 45 deg); --allow prints
# it, not held.
# Mutations: the in-air test (gap > FLUSH) dropped; --allow ignored.
def test_seat_find_lists_a_free_brace_end(capsys, tmp_path):
    code, out = seat_out(capsys, tmp_path, frame(), None, "--find")
    assert code == 0 and "--find: 1 bars, 0 free ends, 0 held" in out
    code, out = seat_out(capsys, tmp_path, frame(brace_at=(2 + 0.5 ** 0.5, 4)), None, "--find")
    assert code == 1
    assert "FREE Brace lo: 2 of 4 corners in air, farthest 0.71 from any element" in out
    assert "--find: 1 bars, 1 free ends, 1 held" in out
    code, out = seat_out(capsys, tmp_path, frame(brace_at=(2 + 0.5 ** 0.5, 4)), None, "--find", "--allow", "Brace")
    assert code == 0 and "free on purpose (--allow) Brace lo" in out and "1 free ends, 0 held" in out


# seat --find: the brace's own child covering its free end does not seat it; a spoke stopped 0.3 short of its rim is
# free though it lies on the axes. Mutations: the bar's own subtree not left out of the boxes; barcheck's spokes
# left out of the bars.
def test_seat_find_leaves_out_the_bar_itself_and_reads_spokes(capsys, tmp_path):
    raw = frame(brace_at=(2 + 0.5 ** 0.5, 4))
    raw["elements"][2]["children"] = [leaf("Cap", [-1, -1, 0], [2, 1, 1])]
    code, out = seat_out(capsys, tmp_path, raw, None, "--find")
    assert code == 1 and "FREE Brace lo" in out
    code, out = seat_out(capsys, tmp_path, wheel(rim_lo=5.5), None, "--find")
    assert code == 1 and "FREE Spoke0 hi: 4 of 4 corners in air, farthest 0.30 from any element" in out


# seat: neither --spec nor --find, a spec with no seats section, a ref naming no element and an unreadable shape are
# usage errors, as is an --allow ref whose head is missing. Mutations: the no-mode test removed; the missing-section
# test removed; either KeyError catch removed; the read-error clause narrowed to OSError.
def test_seat_usage(capsys, tmp_path):
    raw, spec = housed()
    assert seat_out(capsys, tmp_path, raw)[0] == 2
    assert seat_out(capsys, tmp_path, raw, {"joints": []})[0] == 2
    spec["seats"]["ends"][0]["member"] = "Nope"
    code, out = seat_out(capsys, tmp_path, raw, spec)
    assert code == 2 and "brace foot: 'Nope' names 0 elements" in out
    code, out = seat_out(capsys, tmp_path, frame(), None, "--find", "--allow", "Nope#2")
    assert code == 2 and "no element 'Nope'" in out
    bad = tmp_path / "bad.json"
    bad.write_text("{ nope")
    assert run(capsys, "seat", bad, "--find")[0] == 2


def plate_in_sill():
    """A sill x 3..8, y 0..2.5, z 0..2 and a plate 4.4 x 4 x 1 (longest along x) standing on y 2.0 inside it: housed
    through the sill's top by its y end 0.5 deep, though its longest end, along x, is not housed at all."""
    return raw_of(leaf("Sill", [3, 0, 0], [8, 2.5, 2]), leaf("Plate", [3.1, 2.0, 0.5], [7.5, 6.0, 1.5]))


def plate_end(**extra):
    return {"ends": [dict({"name": "plate", "piece": "Plate", "member": "Sill", "face": "+y"}, **extra)],
            "house": [0.2, 0.3]}


# seat: an end's `axis` picks the end housed, its `house` overrides the spec's. The plate's longest-axis end is 3.5
# short of the top; its y end is 0.5 deep, past the spec's 0.2..0.3 but within the end's own 0.4..0.6. Mutations: the
# axis key ignored (the longest used); the end's house ignored (the spec's used).
def test_seat_end_axis_and_house(capsys, tmp_path):
    code, out = seat_out(capsys, tmp_path, plate_in_sill(), {"seats": plate_end()})
    assert code == 1 and "plate: shallowest -3.500, deepest 0.500 past Sill +y" in out
    code, out = seat_out(capsys, tmp_path, plate_in_sill(), {"seats": plate_end(axis="y")})
    assert code == 1 and "FAULT shallowest corner 0.500 past the face, not 0.2..0.3" in out
    code, out = seat_out(capsys, tmp_path, plate_in_sill(), {"seats": plate_end(axis="y", house=[0.4, 0.6])})
    assert code == 0 and "plate: shallowest 0.500, deepest 0.500 past Sill +y" in out


# seat: the member's box and face are its own, turned with it: a tenon 0.3 into a post under a group turned 45 deg
# reads 0.3 past its +y face. Mutation: the member's world box used (the frame inverse dropped).
def test_seat_reads_the_member_in_its_own_frame(capsys, tmp_path):
    spec = {"seats": {"house": [0.2, 0.5], "ends": [{"name": "tenon", "piece": "Group/Tenon=", "member": "Group/Post=",
                                                      "face": "+y"}]}}
    code, out = seat_out(capsys, tmp_path, turned_tenon(), spec)
    assert code == 0 and "tenon: shallowest 0.300, deepest 0.300 past Group/Post= +y" in out


def lapped_seat(body_z):
    """A run along z from the north face to z = 3.5, a lap ring over its last 0.5 flush with the end, and a body from
    z = `body_z`."""
    body = {"name": "Body", "from": [3, 3, body_z], "to": [13, 13, 6], "children": [],
            "faces": {f: {"texture": "#iron", "uv": [0, 0, 1, 1]} for f in geom_faces()}}
    lap = tube("Lap", [8, 8, 0], 3.0, 3.5, lo=2.5, hi=4.0)
    return {"textures": {"iron": "x"}, "elements": [tube("Run", [8, 8, 0], 0, 3.5), lap, body]}


# mitrecheck: a run whose end meets the end face of a lap ring on its own barrel is open when the body stands 0.5
# beyond; with the body on the end it is seated. Mutation: judge_seat() covering the inside sample by every leaf but
# the run's own (coaxial_leaves() returning r.leaves).
def test_mitrecheck_reads_a_barrel_open_behind_a_lap_ring(capsys, tmp_path):
    code, out = mitre_out(capsys, tmp_path, lapped_seat(4.0), "--joints", 1)
    assert code == 1
    assert "seat   Run hi  at (8.00, 8.00, 3.50)" in out and "1 joints judged, 1 open" in out
    code, out = mitre_out(capsys, tmp_path, lapped_seat(3.5), "--joints", 1)
    assert code == 0 and "1 joints judged, 0 open" in out


def ring_out(capsys, tmp_path, name, raw, *argv):
    p = tmp_path / "shape.json"
    p.write_text(json.dumps(raw))
    return run(capsys, name, p, *argv)


# ringcheck: a plate ring of 8 with one plate turned 44.9 deg is a fault naming the plate and its turn, where it was
# dropped without a word. Mutation: off_step_plates() returning [].
def test_ringcheck_faults_a_plate_off_the_steps(capsys, tmp_path):
    code, out = ring_out(capsys, tmp_path, "ringcheck", raw_of(tube("Octa", [8, 8, 0], 0, 4, n=8)))
    assert code == 0 and "1 plate rings; no fault" in out
    raw = raw_of(tube("Octa", [8, 8, 0], 0, 4, n=8))
    raw["elements"][0]["children"][1]["rotationZ"] = 44.9
    code, out = ring_out(capsys, tmp_path, "ringcheck", raw)
    assert code == 1
    assert "FAULT Octa/Octa1: a plate turned 44.9 deg, off the 45 deg steps" in out and "faults" in out


# ringcheck and octcheck: a 16-gon is named as skipped, and --expect fails when fewer rings are read than N, printing
# the count. Mutations: sixteen_gons() returning [] (no SKIPPED line); the --expect test removed in either check.
def test_ring_and_octcheck_expect_and_skip_a_16_gon(capsys, tmp_path):
    raw = raw_of(tube("Gon", [8, 8, 0], 0, 4, n=16))
    for name, word in (("ringcheck", "rings"), ("octcheck", "octagons")):
        code, out = ring_out(capsys, tmp_path, name, raw)
        assert code == 0 and f"SKIPPED Gon  16 plates, a 16-gon: held by facetcheck, not by {name}" in out
        code, out = ring_out(capsys, tmp_path, name, raw, "--expect", 1)
        assert code == 1 and f"expected 1 {word} read, found 0" in out
        code, out = ring_out(capsys, tmp_path, name, raw_of(tube("Octa", [8, 8, 0], 0, 4, n=8)), "--expect", 1)
        assert code == 0 and "SKIPPED" not in out


def sunk_branch(body_z):
    """A barrel group Branch/Barrel of one box 2.02 across from z = 0 to 3.5, and a body from z = `body_z`."""
    face = {f: {"texture": "#iron", "uv": [0, 0, 1, 1]} for f in geom_faces()}
    plate = {"name": "Plate", "from": [6.99, 6.99, 0], "to": [9.01, 9.01, 3.5], "faces": face, "children": []}
    barrel = {"name": "Barrel", "from": [0, 0, 0], "to": [0, 0, 0], "children": [plate]}
    body = {"name": "Body", "from": [3, 3, body_z], "to": [13, 13, 6], "faces": face, "children": []}
    return {"textures": {"iron": "x"}, "elements": [{"name": "Branch", "from": [0, 0, 0], "to": [0, 0, 0],
                                                        "children": [barrel]}, body]}


# sink: a branch whose last 0.5 stands in its body's wall passes; one ended 0.3 short of the wall reads uncovered
# from 0.3 in. Mutation: the barrel's own leaves counted as cover (`others` made every leaf).
def test_sink_holds_the_last_half_voxel_in_the_wall(capsys, tmp_path):
    args = ("--port", "8,8,0:0,0,1", "--barrel", "Branch/Barrel")
    code, out = ring_out(capsys, tmp_path, "sink", sunk_branch(3.0), *args)
    assert code == 0 and "ends 3.500 in from the face; 1536 of 1536 samples" in out
    code, out = ring_out(capsys, tmp_path, "sink", sunk_branch(3.3), *args)
    assert code == 1 and "uncovered:" in out and "the shallowest 3.020 in" in out
    assert ring_out(capsys, tmp_path, "sink", sunk_branch(3.0), "--port", "8,8,0:0,0,1", "--barrel", "No")[0] == 2
    assert ring_out(capsys, tmp_path, "sink", sunk_branch(3.0), "--port", "8,8", "--barrel", "Branch/Barrel")[0] == 2


def butted_octagons(gap=0.0):
    """Two coaxial octagons butting at z = 8 outside any flange, outer flat 3.0 but 2.9 on three plates of each; the
    first stops `gap` short of the butt."""
    runs = []
    for name, z0, z1 in (("A", 4, 8 - gap), ("B", 8, 12)):
        g = tube(name, [8, 8, 0], z0, z1, n=8)
        for k in (1, 3, 5):
            g["children"][k]["to"][0] = 2.9
        runs.append(g)
    return raw_of(*runs)


# mitrecheck: the seat samples stand inside the run's own wall, so two coaxial octagons butting at a joint, their outer
# flats uneven, read closed, and the same with one barrel 0.1 short of the butt reads open. Mutation: judge_seat()
# scaling the samples to the median outer flat (r.hi - RIM) instead of each plate's own (r.his - RIM).
def test_mitrecheck_seats_a_butt_of_coaxial_octagons_in_the_wall(capsys, tmp_path):
    ends = ("--open", "A:lo", "--open", "B:hi")
    code, out = mitre_out(capsys, tmp_path, butted_octagons(), *ends)
    assert code == 0 and "seat   A hi  at (8.00, 8.00, 8.00)  188 points, open 0" in out
    assert "2 joints judged, 0 open" in out
    code, out = mitre_out(capsys, tmp_path, butted_octagons(0.1), *ends)
    assert code == 1 and "seat   A hi  at (8.00, 8.00, 7.90)  188 points, open 188" in out
    assert "2 joints judged, 2 open" in out


def overlap_shape(tmp_path, *extra):
    """A group Slide that clip `go` keys, holding P (x 0..4) and Q (x 3..6), 1 deep into each other, with a fixed
    pair F and G (x 0..4 and 3..6, outside Slide) and `extra` leaves added under Slide."""
    slide = {"name": "Slide", "from": [0, 0, 0], "to": [0, 0, 0], "children": [
        leaf("P", [0, 0, 0], [4, 1, 1]), leaf("Q", [3, 0, 0], [6, 1, 1]), *extra]}
    raw = raw_of(slide, leaf("F", [0, 5, 0], [4, 6, 1]), leaf("G", [3, 5, 0], [6, 6, 1]))
    raw["animations"] = [{"code": "go", "quantityframes": 10, "keyframes": [
        {"frame": 0, "elements": {"Slide": {"rotationY": 0}}}, {"frame": 5, "elements": {"Slide": {"rotationY": 5}}}]}]
    p = tmp_path / "overlap.json"
    p.write_text(json.dumps(raw))
    return p


def overlap_spec(tmp_path, **keys):
    p = tmp_path / "overlap-spec.json"
    p.write_text(json.dumps(keys))
    return p


JOINT = {"a": "Slide/P", "b": "Slide/Q", "depth": 1.0, "why": "drawn"}


# restoverlap: P and Q of one moving group overlap 1; a joint at that depth allows it and --list prints it, one less
# deep does not. Mutation: allowed() ignoring the joint's depth.
def test_restoverlap_pair_and_the_drawn_joint_depth(capsys, tmp_path):
    shape = overlap_shape(tmp_path)
    code, out = run(capsys, "restoverlap", shape, overlap_spec(tmp_path))
    assert code == 1 and "overlap Slide/P, Slide/Q depth 1.000 in Slide  FAULT" in out
    assert out.endswith("restoverlap 1 overlapping pairs, 0 joints, 1 faults\n")
    code, out = run(capsys, "restoverlap", shape, overlap_spec(tmp_path, restoverlap=[JOINT]), "--list")
    assert code == 0 and "overlap Slide/P, Slide/Q depth 1.000 in Slide  Slide/P Slide/Q" in out
    code, out = run(capsys, "restoverlap", shape, overlap_spec(tmp_path, restoverlap=[{**JOINT, "depth": 0.5}]))
    assert code == 1 and "FAULT" in out


# restoverlap: a joint no pair uses is a fault. Mutation: the unused-joint loop removed.
def test_restoverlap_joint_left_in_the_spec_is_a_fault(capsys, tmp_path):
    spec = overlap_spec(tmp_path, restoverlap=[JOINT, {"a": "Slide/P", "b": "Slide/Z", "depth": 1.0}])
    code, out = run(capsys, "restoverlap", overlap_shape(tmp_path), spec)
    assert code == 1 and "joint unused Slide/P, Slide/Z  FAULT" in out


# restoverlap: the unkeyed F and G overlap 1 and are paired only with --fixed. Mutation: groups() leaving the fixed
# frame out when asked for it.
def test_restoverlap_fixed_frame_is_a_group_with_fixed(capsys, tmp_path):
    shape, spec = overlap_shape(tmp_path), overlap_spec(tmp_path, restoverlap=[JOINT])
    assert run(capsys, "restoverlap", shape, spec)[0] == 0
    code, out = run(capsys, "restoverlap", shape, spec, "--fixed")
    assert code == 1 and "overlap F, G depth 1.000 in   FAULT" in out


# restoverlap: R0 and R1 under Slide/Ring/ overlap each other, and read as one part with the "units" prefix.
# Mutation: unit() never returning the unit prefix.
def test_restoverlap_units_are_one_part(capsys, tmp_path):
    ring = {"name": "Ring", "from": [0, 0, 0], "to": [0, 0, 0], "children": [
        leaf("R0", [0, 8, 0], [4, 9, 1]), leaf("R1", [3, 8, 0], [6, 9, 1])]}
    shape = overlap_shape(tmp_path, ring)
    code, out = run(capsys, "restoverlap", shape, overlap_spec(tmp_path, restoverlap=[JOINT]))
    assert code == 1 and "Slide/Ring/R0, Slide/Ring/R1" in out
    assert run(capsys, "restoverlap", shape, overlap_spec(tmp_path, restoverlap=[JOINT], units=["Slide/Ring/"]))[0] == 0


# restoverlap: with scope Slide/P/ only pairs holding a leaf under it are read; the ring's pair is left alone.
# Mutation: the scope test removed.
def test_restoverlap_scope_reads_its_own_pairs(capsys, tmp_path):
    ring = {"name": "Ring", "from": [0, 0, 0], "to": [0, 0, 0], "children": [
        leaf("R0", [0, 8, 0], [4, 9, 1]), leaf("R1", [3, 8, 0], [6, 9, 1])]}
    shape = overlap_shape(tmp_path, ring)
    code, out = run(capsys, "restoverlap", shape, overlap_spec(tmp_path, restoverlap=[JOINT], scope=["Slide/P"]))
    assert code == 0 and out.endswith("restoverlap 1 overlapping pairs, 1 joints, 0 faults\n")


def turned_shape():
    """Group G (rotationX 10, origin 8,8,8) holding leaf L at z 12..13 and a sibling S."""
    return Shape({"elements": [
        {"name": "G", "from": [0, 0, 0], "to": [16, 16, 16], "rotationOrigin": [8, 8, 8], "rotationX": 10, "children": [
            {"name": "L", "from": [7, 8, 12], "to": [9, 9, 13]}]},
        {"name": "S", "from": [0, 0, 0], "to": [1, 1, 1]}]})


def leaf_origin(sh, pose):
    return (geom.world_matrices(sh, pose)["G/L"] @ np.array([0, 0, 0, 1.0]))[:3]


def about_origin(deg):
    """Where L's corner (7, 8, 12) goes when G turns `deg` about (8, 8, 8)."""
    a = math.radians(deg)
    y, z = 0.0, 4.0
    return np.array([7.0, 8.0 + y * math.cos(a) - z * math.sin(a), 8.0 + y * math.sin(a) + z * math.cos(a)])


# Poses: a turn run turns the named group about its own origin on top of its stored rotation, at FROM, a middle angle
# and TO. Mutations: the axis ignored (always x); the origin ignored.
def test_turn_run_turns_a_group_about_its_origin_from_its_stored_rotation():
    sh = turned_shape()
    run_ = poses.run(sh, "turn:G:x:-20:40:20")
    assert [l for l, _ in run_] == ["turn -20", "turn 0", "turn 20", "turn 40"]
    for (_, p), total in zip(run_, (-10, 10, 30, 50)):
        assert leaf_origin(sh, p) == pytest.approx(about_origin(total))


# Poses: a turn about y moves a leaf in x and z, not y. Mutation: the axis ignored (always x).
def test_turn_run_takes_its_axis():
    sh = turned_shape()
    (_, p), = poses.run(sh, "turn:G:y:30:30:5")
    m = geom.world_matrices(sh, p)["G/L"]
    expect = geom.translate([8, 8, 8]) @ geom.rotate_by_xyz(10, 30, 0) @ geom.translate([-1, 0, 4])
    assert (m @ np.array([0, 0, 0, 1.0]))[:3] == pytest.approx((expect @ np.array([0, 0, 0, 1.0]))[:3])


# Poses: the last pose is at TO when STEP does not divide the span. Mutation: TO dropped.
def test_turn_run_ends_on_to_when_step_does_not_divide():
    angles = [l for l, _ in poses.run(turned_shape(), "turn:G:x:0:25:10")]
    assert angles == ["turn 0", "turn 10", "turn 20", "turn 25"]


# Poses: moving names exactly the turned elements; a missing name raises. Mutation: moving returns empty.
def test_turn_run_moving_and_missing_name():
    sh = turned_shape()
    assert poses.moving(sh, "turn:G,S:z:0:10:5") == {"G", "S"}
    with pytest.raises(KeyError):
        poses.run(sh, "turn:G,Nope:x:0:10:5")
    with pytest.raises(KeyError):
        poses.moving(sh, "turn:Nope:x:0:10:5")


def ring_uv(starts, span=2.0, u=(2.0, 8.0)):
    """An edit setting the up face of Bar{k} of uvwrap-ring.json to v starts[k] .. starts[k] + span."""
    def edit(raw):
        for k, e in enumerate(raw["elements"]):
            e["faces"]["up"]["uv"] = [u[0], starts[k], u[1], starts[k] + span]
    return edit


# uvwrapcheck: an unrolled ring of eight bars about x passes, a closed run's seam being its one allowed break.
# Mutation: OUTWARD set to 2, so no face of any box counts as outward.
def test_uvwrapcheck_passes_an_unrolled_ring(capsys):
    code, out = run(capsys, "uvwrapcheck", FIX / "uvwrap-ring.json")
    assert code == 0, out
    assert "8 members  #iron  PASS" in out
    assert "1 round runs; 0 fail" in out


# uvwrapcheck: rects with no order to them are breaks. Mutation: the run-on test in _breaks made `continue` always.
def test_uvwrapcheck_faults_random_rects(capsys, tmp_path):
    bad = variant(tmp_path, "uvwrap-ring.json", ring_uv([5.0, 11.0, 0.5, 8.0, 13.0, 2.5, 9.5, 6.0]))
    code, out = run(capsys, "uvwrapcheck", bad)
    assert code == 1
    assert "8 members  #iron  FAIL  " in out
    assert re.search(r"Bar\d up to Bar\d up: ends at [\d.]+, the next starts at [\d.]+", out)


# uvwrapcheck: an arc is read from one end to the other wherever it lies, so one that steps through 0 deg passes when
# unrolled. Mutation: the `if not closed` rotation in _faces removed.
@pytest.mark.parametrize("first", range(8))
def test_uvwrapcheck_passes_an_unrolled_arc_anywhere_round_the_axis(capsys, tmp_path, first):
    def edit(raw):
        bars = raw["elements"]
        arc = [bars[(first + k) % 8] for k in range(6)]
        for k, e in enumerate(arc):
            e["faces"]["up"]["uv"] = [2.0, 2.0 * k, 8.0, 2.0 * k + 2.0]
        raw["elements"] = arc
    code, out = run(capsys, "uvwrapcheck", variant(tmp_path, "uvwrap-ring.json", edit))
    assert code == 0, out
    assert "6 members  #iron  PASS" in out


# uvwrapcheck: faces that carry one rect fail. Each rect spans the texture, so every pair runs on by a wrap and only
# the repeat test rejects the run. Mutation: the one-rect return in verdict removed.
def test_uvwrapcheck_faults_one_rect_repeated(capsys, tmp_path):
    bad = variant(tmp_path, "uvwrap-ring.json", ring_uv([0.0] * 8, span=16.0))
    code, out = run(capsys, "uvwrapcheck", bad)
    assert code == 1
    assert "FAIL  all 8 faces carry one rect" in out
    flat = variant(tmp_path, "uvwrap-ring.json", ring_uv([3.0] * 8))
    assert run(capsys, "uvwrapcheck", flat)[0] == 1


# uvwrapcheck: an unrolled octagon (the cross, its transposed box and four chamfers, eight outward faces) passes.
# Mutation: the `len(chamfers) != 4` test in _octagons made `continue` always, so no octagon is read.
def test_uvwrapcheck_passes_an_unrolled_octagon(capsys, tmp_path):
    code, out = run(capsys, "uvwrapcheck", FIX / "uvwrap-octagon.json")
    assert code == 0, out
    assert "6 members  #iron  PASS" in out


# uvwrapcheck: eight unturned bars standing where a ring's would are no round run, their centres circling an axis
# nothing turns about. Mutation: the `return None` of the turn test in _circle made `pass`.
def test_uvwrapcheck_reads_no_run_in_unturned_boxes_on_a_circle(capsys, tmp_path):
    def edit(raw):
        for k, e in enumerate(raw["elements"]):
            y, z = 8 + 1.5 * math.cos(math.radians(k * 45)), 8 + 1.5 * math.sin(math.radians(k * 45))
            e["from"], e["to"] = [2, y - 0.5, z - 1], [8, y + 0.5, z + 1]
            del e["rotationX"], e["rotationOrigin"]
    code, out = run(capsys, "uvwrapcheck", variant(tmp_path, "uvwrap-ring.json", edit))
    assert (code, out.strip()) == (0, "0 round runs; 0 fail")


# uvwrapcheck: eight turned bars as thin as bolts, each turning with its place on the circle, are a bolt circle with
# no surface between them, so no run; the turn test passes them and only the neighbour test rejects. Mutation: the
# `all(...)` of _joined made `True`.
def test_uvwrapcheck_reads_no_run_in_a_bolt_circle(capsys, tmp_path):
    def edit(raw):
        for e in raw["elements"]:
            e["from"][2], e["to"][2] = 7.8, 8.2
    code, out = run(capsys, "uvwrapcheck", variant(tmp_path, "uvwrap-ring.json", edit), "--list")
    assert (code, out.strip()) == (0, "0 round runs; 0 fail")


# uvwrapcheck: thick bars sharing one pivot whose places on the circle run against their turns are no turned copies,
# however well their faces meet, so no run; the neighbour test passes them and only the place test rejects.
# Mutation: the `return False` of the place test in _turn_with_place made `pass`.
def test_uvwrapcheck_reads_no_run_in_pieces_sharing_a_pivot(capsys, tmp_path):
    def edit(raw):
        for k, e in enumerate(raw["elements"]):
            a = math.radians(-45 * k)
            y, z = 8 + 1.5 * math.cos(a), 8 + 1.5 * math.sin(a)
            e["from"], e["to"] = [2, y - 1.5, z - 1], [8, y + 1.5, z + 1]
    code, out = run(capsys, "uvwrapcheck", variant(tmp_path, "uvwrap-ring.json", edit), "--list")
    assert (code, out.strip()) == (0, "0 round runs; 0 fail")


# uvwrapcheck: a fan of eight thin bars turned in 22.5 deg steps about an axis through their own centres has no place
# on the axis to judge and is still a run, as the cast anvil's horn roots are. Mutation: the `continue` for a centre
# on the axis in _turn_with_place removed.
def test_uvwrapcheck_reads_a_fan_turned_about_its_own_centres(capsys, tmp_path):
    def edit(raw):
        for k, e in enumerate(raw["elements"]):
            e["from"], e["to"] = [2, 7.75, 7], [8, 8.25, 9]
            e["rotationX"] = 22.5 * k
    code, out = run(capsys, "uvwrapcheck", variant(tmp_path, "uvwrap-ring.json", edit), "--list")
    assert code == 0
    assert "8 members" in out and "1 round runs" in out


# uvwrapcheck: --list exits 0 over a failing run, the plain call 1. Mutation: the exit made `1 if failed else 0`.
def test_uvwrapcheck_list_exits_zero_over_a_failure(capsys, tmp_path):
    bad = variant(tmp_path, "uvwrap-ring.json", ring_uv([5.0, 11.0, 0.5, 8.0, 13.0, 2.5, 9.5, 6.0]))
    code, out = run(capsys, "uvwrapcheck", bad, "--list")
    assert code == 0
    assert "FAIL" in out


def bars_for_unroll(count=8, width=2.0):
    """Raw bars along x, `width` across on z, in block coordinates, each with an up, a north and an east face."""
    return [{"name": f"B{k}", "from": [2.0, 9.0, 7.0], "to": [8.0, 10.0, 7.0 + width],
             "faces": {f: {"texture": "#iron"} for f in ("up", "north", "east")}} for k in range(count)]


# unroll: each rect starts where the previous ends, spans the face's size, takes its axial span from its place.
# Mutation: `c0 = end` replaced by `c0 = 0.0`.
def test_unroll_runs_the_circumference_on():
    bars = bars_for_unroll(5, 3.0)
    unroll([(b, "up") for b in bars], axis=0, origin=1.0)
    assert [b["faces"]["up"]["uv"] for b in bars] == [[2.0, s, 8.0, s + 3.0] for s in (1.0, 4.0, 7.0, 10.0, 13.0)]


# unroll: a rect that would leave the texture starts at 0. Mutation: the `c0 = 0.0` after the overflow test removed.
def test_unroll_wraps_to_zero_where_the_texture_ends():
    bars = bars_for_unroll(4, 6.0)
    unroll([(b, "up") for b in bars], axis=0, origin=0.0)
    assert [b["faces"]["up"]["uv"][1::2] for b in bars] == [[0.0, 6.0], [6.0, 12.0], [0.0, 6.0], [6.0, 12.0]]


# unroll: an east face runs its circumference on u (z) and its axial span on v (y), the span position_uv gives.
# Mutation: `a = axes.index(axis)` made 0.
def test_unroll_picks_the_circumference_by_face():
    bars = bars_for_unroll(3, 1.0)
    unroll([(b, "east") for b in bars], axis=1, origin=0.0)
    lo, hi = geom.position_uv("east", bars[0]["from"], bars[0]["to"])[1::2]
    assert [b["faces"]["east"]["uv"] for b in bars] == [[s, lo, s + 1.0, hi] for s in (0.0, 1.0, 2.0)]


# unroll: the same seed writes the same bytes and another seed a different start. Mutation: random.Random(seed)
# replaced by random.Random(0).
def test_unroll_draws_its_origin_from_the_seed():
    def start(seed):
        bars = bars_for_unroll(3, 1.0)
        unroll([(b, "up") for b in bars], axis=0, seed=seed)
        return json.dumps(bars)
    assert start(7) == start(7)
    assert len({start(s) for s in range(1, 12)}) > 1


# unroll: an end face and a quarter-turned face are refused. Mutations: the `axis not in axes` test removed; the quarter-turn test removed.
def test_unroll_refuses_an_end_face():
    bars = bars_for_unroll(2)
    with pytest.raises(ValueError, match="end face"):
        unroll([(bars[0], "east")], axis=0)
    bars[0]["faces"]["up"]["rotation"] = 90
    with pytest.raises(ValueError, match="quarter"):
        unroll([(bars[0], "up")], axis=0)


def stave_ring(key="iron", height=6.0, width=3.3137, count=8):
    """Raw staves standing round the y axis through (5, 8), 4 out to their east faces, each `width` across so that
    eight of them meet edge to edge; every face carries texture `key` at uv 0,0,2,2."""
    return {"textures": {key: "x"}, "elements": [
        {"name": f"S{k}", "from": [8, 2, 8 - width / 2], "to": [9, 2 + height, 8 + width / 2], "rotationOrigin": [5, 2, 8],
         "rotationY": 360 / count * k,
         "faces": {f: {"texture": "#" + key, "uv": [0, 0, 2, 2]} for f in ("north", "east", "south", "west", "up", "down")}}
        for k in range(count)]}


def write_raw(tmp_path, raw, name="ring.json"):
    path = tmp_path / name
    path.write_text(json.dumps(raw))
    return path


def unroll_file(capsys, path, *argv):
    """Runs `vsshape uvunroll PATH ARGV` and returns (exit code, printed text)."""
    code = uvunroll_cli([str(path), *argv])
    return code, capsys.readouterr().out


# texel_dirs: the world vectors u and v grow along for each quarter turn are the gradient of vertex_texels.
# Mutation: the second row of uvmap._texel_dirs' table, (-h, -w), made (h, -w).
def test_texel_dirs_follow_the_vertex_texels():
    sh = Shape({"elements": [{"name": "B", "from": [0, 0, 0], "to": [2, 3, 4], "rotationOrigin": [1, 1, 1], "rotationY": 30,
                              "faces": {"east": {"texture": "#t", "uv": [0, 0, 4, 3]}}}]})
    q = geom.face_quads(sh.elements[0], geom.world_matrices(sh)["B"])[0]
    w, h = q.pts[0] - q.pts[3], q.pts[1] - q.pts[0]
    for s in range(4):
        q.rotation = 90 * s
        g = geom.texel_gradient(q)
        for row, vec in zip(g, uvmap._texel_dirs(w, h, s)):
            assert row / np.linalg.norm(row) == pytest.approx(vec / np.linalg.norm(vec))


# uvwrapcheck --directed: an octagon whose outward faces are turned half a turn against each other fails, and
# uvunroll makes it pass. Mutations: the texel test in verdict_directed made `> 1e9`; in _unroll_directed's plan() the
# `sign = -1.0` flip removed.
def test_uvunroll_turns_an_octagon_running_against_itself(capsys, tmp_path):
    def turn(raw):
        for k, f in enumerate(next(iter(round_runs(Shape.load(FIX / "uvwrap-octagon.json"))))[4]):
            if k % 2:
                el = raw["elements"][0]
                for name in f[1].path.split("/")[1:]:
                    el = next(c for c in el["children"] if c["name"] == name)
                el["faces"][f[2].face]["rotation"] = 180
    bad = variant(tmp_path, "uvwrap-octagon.json", turn)
    code, out = run(capsys, "uvwrapcheck", bad, "--directed")
    assert code == 1 and "FAIL" in out
    assert run(capsys, "uvwrapcheck", FIX / "uvwrap-octagon.json", "--directed")[0] == 0
    code, out = unroll_file(capsys, bad, "--write")
    assert code == 0 and "1 unrolled" in out
    assert run(capsys, "uvwrapcheck", bad, "--directed")[0] == 0


def outward_faces(path):
    """[(element name, face name, uv, rotation)] of the first round run of the shape at `path`."""
    return [(f[1].name, f[2].face, f[2].uv.tolist(), f[2].rotation) for f in next(iter(round_runs(Shape.load(path))))[4]]


# uvunroll: a plain ring unrolls on whichever of u and v spares quarter turns and passes --directed; a wood ring
# keeps u along the axis, so its faces turn a quarter. Mutation: `if directed.wood:` in _unroll_directed made
# `if False:`.
def test_uvunroll_keeps_u_axial_on_wood_and_spares_turns_on_plain(capsys, tmp_path):
    plain = write_raw(tmp_path, stave_ring("iron"), "plain.json")
    wood = write_raw(tmp_path, stave_ring("oak"), "wood.json")
    for path in (plain, wood):
        assert run(capsys, "uvwrapcheck", path, "--directed")[0] == 1
        assert unroll_file(capsys, path, "--write")[0] == 0
        assert run(capsys, "uvwrapcheck", path, "--directed")[0] == 0
    assert {r for _, _, _, r in outward_faces(plain)} <= {0, 180}
    assert {r for _, _, _, r in outward_faces(wood)} <= {90, 270} and len(outward_faces(wood)) == 8
    assert all(abs(uv[2] - uv[0]) > abs(uv[3] - uv[1]) for _, _, uv, _ in outward_faces(wood))


# uvwrapcheck --directed: a wood face whose u runs round the axis fails though every edge meets. The ring is unrolled
# plain, then its texture key made oak. Mutation: the wood test removed from verdict_directed.
def test_uvwrapcheck_directed_faults_wood_grain_running_round(capsys, tmp_path):
    path = write_raw(tmp_path, stave_ring("iron"))
    unroll_file(capsys, path, "--write")
    swapped = path.read_text().replace("iron", "oak")
    path.write_text(swapped)
    code, out = run(capsys, "uvwrapcheck", path, "--directed")
    assert code == 1 and "grain runs round the axis" in out


def oak_table(tmp_path):
    out = tmp_path / "oak-table.json"
    out.write_text(json.dumps({"uv": {"oak": [0, 0, [0]]}}))
    return out


def unrolled_oak_ring(capsys, tmp_path):
    path = write_raw(tmp_path, stave_ring("oak"), "oak.json")
    unroll_file(capsys, path, "--write")
    return path


def move_stave_rect(path, name="S3"):
    raw = json.loads(path.read_text())
    face = element(raw, name)["faces"]["east"]
    face["uv"] = [face["uv"][0], face["uv"][1] + 7, face["uv"][2], face["uv"][3] + 7]
    path.write_text(json.dumps(raw))


# facecheck: a wood ring unrolled passes as created; the same ring with one stave's rect moved off the strip faults on
# every stave. Mutation: unrolled() returning an empty set (first half), verdict_directed(...)[0] made `True` (second).
def test_facecheck_passes_an_unrolled_round_run_as_created(capsys, tmp_path):
    path = unrolled_oak_ring(capsys, tmp_path)
    code, out = run(capsys, "facecheck", path, FIX / "flush.json", "--table", oak_table(tmp_path))
    assert code == 0, out
    move_stave_rect(path)
    code, out = run(capsys, "facecheck", path, FIX / "flush.json", "--table", oak_table(tmp_path))
    assert code == 1 and out.count("off 'oak''s aligned 0,0 rotation 0") == 8, out


# facecheck: a ring of staves each turned a few degrees off the axis, unrolled with unroll(), passes the plain verdict
# and fails the directed one; its kept faces changed from the shipped uv still pass. Mutation: the `or verdict(faces,
# tex)[0]` branch in unrolled removed.
def test_facecheck_frees_a_twisted_run_the_plain_verdict_passes(capsys, tmp_path):
    raw = stave_ring("iron")
    for k, el in enumerate(raw["elements"]):
        el["rotationZ"] = 5 if k % 2 else -5
    unroll([(el, "east") for el in raw["elements"]], axis=1)
    ring = write_raw(tmp_path, raw, "twisted.json")
    assert run(capsys, "uvwrapcheck", ring)[0] == 0
    assert run(capsys, "uvwrapcheck", ring, "--directed")[0] == 1
    for el in raw["elements"]:
        el["faces"]["east"]["rotation"] = 180
    shipped = write_raw(tmp_path, raw, "shipped.json")
    table = tmp_path / "iron-table.json"
    table.write_text(json.dumps({"uv": {"iron": [0, 0, [0]]}}))
    code, out = run(capsys, "facecheck", ring, shipped, "--table", table)
    assert code == 0 and "shipped face changed" not in out, out


# facecheck: a kept face on an unrolled run changed from its shipped uv passes; a kept face off any run changed from its
# shipped uv still faults. Mutations: the `not in rolled` test on the kept branch removed (second half).
def test_facecheck_passes_a_kept_face_on_an_unrolled_run(capsys, tmp_path):
    ring = unrolled_oak_ring(capsys, tmp_path)
    raw = json.loads(ring.read_text())
    for e in raw["elements"]:
        e["faces"]["east"]["rotation"] = (e["faces"]["east"].get("rotation", 0) + 180) % 360
    shipped = write_raw(tmp_path, raw, "shipped.json")
    code, out = run(capsys, "facecheck", ring, shipped, "--table", oak_table(tmp_path))
    assert code == 0 and "shipped face changed" not in out, out
    lone = write_raw(tmp_path, {"textures": {"oak": "x"}, "elements": [stave_ring("oak")["elements"][0]]}, "lone.json")
    moved = json.loads(lone.read_text())
    moved["elements"][0]["faces"]["north"]["uv"] = [2, 2, 4, 4]
    changed = write_raw(tmp_path, moved, "changed.json")
    code, out = run(capsys, "facecheck", changed, lone, "--table", oak_table(tmp_path))
    assert code == 1 and "shipped face changed" in out


# facecheck: a resized face on an unrolled run whose strip starts at 0,0 passes; the same face off any run faults on
# its origin. Mutation: the `not in rolled` test on the resized random branch removed.
def test_facecheck_passes_a_resized_face_on_an_unrolled_run_at_the_origin(capsys, tmp_path):
    raw = stave_ring("iron")
    unroll([(el, "east") for el in raw["elements"]], axis=1)
    for el in raw["elements"]:
        uv = el["faces"]["east"]["uv"]
        el["faces"]["east"]["uv"] = [uv[0], uv[1] - 8, uv[2], uv[3] - 8]
    ring = write_raw(tmp_path, raw, "ring.json")
    assert run(capsys, "uvwrapcheck", ring)[0] == 0
    smaller = json.loads(ring.read_text())
    smaller["elements"][3]["faces"]["east"]["uv"][2] -= 0.5
    shipped = write_raw(tmp_path, smaller, "shipped.json")
    table = tmp_path / "iron-random.json"
    table.write_text(json.dumps({"uv": {"iron": "random"}}))
    code, out = run(capsys, "facecheck", ring, shipped, "--table", table)
    assert code == 0 and "origin 0,0" not in out, out
    lone = write_raw(tmp_path, {"textures": {"iron": "x"}, "elements": [raw["elements"][3]]}, "lone.json")
    lone_old = json.loads(lone.read_text())
    lone_old["elements"][0]["faces"]["east"]["uv"][2] -= 0.5
    old = write_raw(tmp_path, lone_old, "lone-old.json")
    code, out = run(capsys, "facecheck", lone, old, "--table", table)
    assert code == 1 and "resized, origin 0,0 on random texture 'iron'" in out, out


# uvunroll: a ring on an aligned or position row, or on a key the table does not hold, is left as it is and listed.
# Mutations: the `elif kinds - {"random", "wood"}` branch removed; the `if None in kinds` branch removed.
def test_uvunroll_leaves_patterned_and_unknown_textures(capsys, tmp_path):
    for key, why in (("copper3", "aligned row"), ("fire1", "position row"), ("mystery", "not in the table")):
        path = write_raw(tmp_path, stave_ring(key), key + ".json")
        before = path.read_bytes()
        code, out = unroll_file(capsys, path, "--write")
        assert code == 0 and "1 runs, 0 unrolled, 1 left" in out and f"#{key}  {why}" in out
        assert path.read_bytes() == before


# uvunroll: a run whose members have no outward face (a ring of staves with only end faces) is left and listed.
# Mutation: the `if not faces:` branch in unrolled removed.
def test_uvunroll_leaves_a_run_with_no_outward_face(capsys, tmp_path):
    raw = stave_ring("iron")
    for el in raw["elements"]:
        for face in ("north", "east", "south", "west"):
            del el["faces"][face]
    path = write_raw(tmp_path, raw)
    before = path.read_bytes()
    code, out = unroll_file(capsys, path, "--write")
    assert code == 0 and "1 runs, 0 unrolled, 1 left" in out and "no outward face" in out
    assert path.read_bytes() == before


# uvunroll: a file that raises is listed with its error and left unwritten, the files after it are still done, and the
# exit code is 1. Mutation: the `try`/`except` in cli replaced by the bare calls.
def test_uvunroll_goes_on_past_a_file_that_errors(capsys, tmp_path):
    bad = tmp_path / "bad.json"
    bad.write_text("{not json")
    good = write_raw(tmp_path, stave_ring("iron"), "good.json")
    code = uvunroll_cli([str(bad), str(good), "--write"])
    out = capsys.readouterr().out
    assert code == 1 and f"{bad}: error" in out and "1 files errored" in out
    assert "8 faces changed" in out or "faces changed" in out
    assert run(capsys, "uvwrapcheck", good, "--directed")[0] == 0
    assert bad.read_text() == "{not json"


# uvunroll: --write changes only uv numbers and inserts rotation members in the file's own layout (tabs, CRLF, a
# face on one line); a second run writes nothing. Mutations: the inserted member's lead whitespace `lead` made "\n";
# random.Random(seed) in _unroll_directed made random.Random().
def test_uvunroll_writes_only_uvs_in_the_files_layout_and_is_idempotent(capsys, tmp_path):
    raw = stave_ring("oak")
    for face in raw["elements"][3]["faces"].values():
        face["marker"] = 1

    def dump(x, depth=0, flat=False):
        if flat or not isinstance(x, (dict, list)):
            return json.dumps(x)
        pad = "\r\n" + "\t" * (depth + 1)
        end = "\r\n" + "\t" * depth
        if isinstance(x, list):
            return "[" + ",".join(pad + dump(v, depth + 1) for v in x) + end + "]"
        return "{" + ",".join(f'{pad}"{k}": ' + dump(v, depth + 1, flat or (k == "faces" and x["name"] == "S5"))
                              for k, v in x.items()) + end + "}"
    text = dump(raw)
    path = tmp_path / "crlf.json"
    path.write_bytes(text.encode())
    assert unroll_file(capsys, path, "--write")[0] == 0
    after = path.read_bytes().decode()
    assert after != text and after.count("\n") == after.count("\r\n")
    strip = lambda t: re.sub(r',(\r\n\t+| )"rotation": \d+', "", re.sub(r'("uv": \[)[^\]]*', r"\1", t))
    assert strip(after) == strip(text)
    assert len(re.findall(r'\],\r\n(\t+)"rotation": (?:90|270)(?:\r\n|,)', after)) == 7
    assert len(re.findall(r'"uv": \[[^\]\r\n]*\], "rotation": (?:90|270)', after)) == 1
    unroll_file(capsys, path, "--write")
    unroll_file(capsys, path, "--write")
    assert path.read_bytes().decode() == after


# uvunroll: a ring whose axial span passes the texture, one with a face lacking a uv, and one whose faces cannot be made
# to meet (a stave turned 8 deg off its place) are left as they were. Mutations: the `the axial span` raise removed;
# the `"uv" not in` branch removed; the verdict_directed test after unroll removed.
def test_uvunroll_leaves_what_it_cannot_unroll(capsys, tmp_path):
    long_ring = write_raw(tmp_path, stave_ring("oak", height=20.0), "long.json")
    nouv = stave_ring("iron")
    del nouv["elements"][2]["faces"]["east"]["uv"]
    skew = stave_ring("iron")
    skew["elements"][3]["rotationZ"] = 8
    cases = ((long_ring, "the axial span passes the texture"),
             (write_raw(tmp_path, nouv, "nouv.json"), "a face has no uv"),
             (write_raw(tmp_path, skew, "skew.json"), "its faces do not meet within 0.01"))
    for path, why in cases:
        before = path.read_bytes()
        code, out = unroll_file(capsys, path, "--write")
        assert code == 0 and "1 runs, 0 unrolled, 1 left" in out and why in out
        assert path.read_bytes() == before


# round_runs: a run whose members are all members of a larger run found after it is dropped with nested False and kept
# by default; uvunroll counts only the larger. Mutation: the `nested or` of round_runs' last line made `True or`.
def test_round_runs_drops_a_run_inside_a_larger_one_when_asked(capsys):
    sh = Shape.load(FIX / "uvwrap-nested.json")
    assert [len(r[1]) for r in round_runs(sh)] == [6, 8]
    assert [len(r[1]) for r in round_runs(sh, nested=False)] == [8]
    assert [r[1] for r in uvwrapcheck.runs(sh)] == [6, 8] and [r[1] for r in uvwrapcheck.runs(sh, directed=True)] == [8]
    code, out = unroll_file(capsys, FIX / "uvwrap-nested.json")
    assert "1 runs, 1 unrolled, 0 left" in out


def ring_mats(raw):
    sh = Shape(raw)
    wm = geom.world_matrices(sh)
    return [(e.raw, "east") for e in sh.elements], [wm[e.path] for e in sh.elements]


# unroll, directed: a face whose edges lie more than 60 deg off the axis, a circumference or an axial span past the
# texture raises ValueError and leaves every face as it was. Mutations: the `fits[s] < 0.5` test made `< -1`; the two
# `> tex + 1e-6` tests removed.
def test_unroll_directed_refuses_what_it_cannot_lay_out():
    def refused(raw, axis, match):
        run, mats = ring_mats(raw)
        before = json.dumps(raw)
        with pytest.raises(ValueError, match=match):
            unroll(run, 1, directed=Directed(mats, np.array(axis)))
        assert json.dumps(raw) == before
    tilt = np.array([math.sin(math.radians(70)), math.cos(math.radians(70)), 0.0])
    refused(stave_ring(), tilt, "does not run along the axis")
    refused(stave_ring(width=20.0), [0, 1, 0], "circumference passes")
    refused(stave_ring(height=20.0), [0, 1, 0], "axial span passes")


# uvunroll: `vsshape uvunroll` runs it; --out writes a changed copy and leaves the source, and takes one file only.
# Mutations: the "uvunroll" entry of cli.COMMANDS removed; the `a.out` branch writing to the source path.
def test_uvunroll_command_and_out_copy(capsys, tmp_path):
    path = write_raw(tmp_path, stave_ring("oak"))
    before = path.read_bytes()
    copy = tmp_path / "copy.json"
    assert vsshape_main(["uvunroll", str(path), "--out", str(copy)]) == 0
    assert "1 runs, 1 unrolled, 0 left, 8 faces changed" in capsys.readouterr().out
    assert path.read_bytes() == before and copy.read_bytes() != before
    assert run(capsys, "uvwrapcheck", copy, "--directed")[0] == 0
    assert vsshape_main(["uvunroll", str(path), str(copy), "--out", str(tmp_path / "x.json")]) == 2
