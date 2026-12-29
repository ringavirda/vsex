import json

from vsshape.checks import cli as check

FACES = ("north", "south", "east", "west", "up", "down")


def run(capsys, *argv):
    """Runs `vsshape check clipcheck ARGV` and returns (exit code, printed lines)."""
    code = check(["clipcheck", *[str(a) for a in argv]])
    return code, capsys.readouterr().out.splitlines()


def turn(deg):
    return {"rotationX": 0.0, "rotationY": deg, "rotationZ": 0.0}


def clip(code, keys, end="Hold", q=30, element="Valve"):
    """A clip keying `element` with `keys`, (frame, degrees about rotationY) pairs."""
    return {"name": code, "code": code, "quantityframes": q, "onAnimationEnd": end, "keyframes": [
        {"frame": f, "elements": {element: turn(d)}} for f, d in keys]}


def row(name="open", seconds=(0.5, 2.0), **over):
    r = {"clip": name, "action": "valve", "seconds": list(seconds), "closing": "none", "reason": "run clip",
         "hold": True}
    r.update(over)
    return r


def setup(tmp_path, clips, rows, golden=None, **spec):
    """Writes the shape, the spec and (when given) the golden into tmp_path; returns the check's argv."""
    face = {f: {"texture": "#iron", "uv": [0, 0, 1, 1]} for f in FACES}
    el = {"name": "Valve", "from": [0.0, 0.0, 0.0], "to": [4.0, 4.0, 1.0], "faces": face}
    shape = tmp_path / "valve.json"
    shape.write_text(json.dumps({"textures": {}, "elements": [el], "animations": clips}))
    body = {"clips": rows, **spec}
    if golden is not None:
        (tmp_path / "golden.json").write_text(json.dumps(golden))
        body["golden"] = "golden.json"
    path = tmp_path / "spec.json"
    path.write_text(json.dumps(body))
    return [shape, "--spec", path, "--exmods", tmp_path]


def judge(capsys, tmp_path, clips, rows, golden=None, **spec):
    return run(capsys, *setup(tmp_path, clips, rows, golden, **spec))


def actions(*acts, attr=None):
    return {"attributesByType": {attr: {"clipActions": list(acts)}}} if attr else {"attributes": {"clipActions": list(acts)}}


OPEN = [clip("open", [(0, 0.0), (29, 180.0)])]


# A clip within its seconds, turns and hold passes. Mutation: the final return made 1.
def test_passes_a_clip_in_bounds(capsys, tmp_path):
    code, out = judge(capsys, tmp_path, OPEN, [row(turns=1)])
    assert (code, out) == (0, ["clipcheck: 1 clips ok"])


# A listed clip the shape lacks. Mutation: the KeyError branch of the clip lookup removed.
def test_faults_a_listed_clip_missing_from_the_shape(capsys, tmp_path):
    code, out = judge(capsys, tmp_path, OPEN, [row(), row("ghost")])
    assert code == 1 and out == ["ghost: no such clip in the shape"], out


# A shape clip the spec omits. Mutation: the unlisted-clip loop removed.
def test_faults_a_shape_clip_not_in_the_spec(capsys, tmp_path):
    code, out = judge(capsys, tmp_path, OPEN + [clip("shut", [(0, 0.0), (29, 1.0)])], [row()])
    assert code == 1 and out == ["shut: in the shape, not in the spec"], out


# Seconds from frames, upper bound inclusive and exclusive. Mutation: `lo <= secs <= hi` made `lo <= secs < hi`.
def test_seconds_bounds_are_inclusive(capsys, tmp_path):
    q31 = [clip("open", [(0, 0.0), (30, 180.0)], q=31)]
    assert judge(capsys, tmp_path, q31, [row(seconds=(0.5, 1.0))])[0] == 0
    code, out = judge(capsys, tmp_path, q31, [row(seconds=(0.5, 0.99))])
    assert code == 1 and out == [
        "open: valve takes 1.00 s (31 frames at 30 fps, no clip action), the spec allows 0.5-0.99 s"], out


# Lower bound inclusive. Mutation: `lo <= secs` made `lo < secs`.
def test_seconds_lower_bound_is_inclusive(capsys, tmp_path):
    q31 = [clip("open", [(0, 0.0), (30, 180.0)], q=31)]
    assert judge(capsys, tmp_path, q31, [row(seconds=(1.0, 2.0))])[0] == 0
    code, out = judge(capsys, tmp_path, q31, [row(seconds=(1.01, 2.0))])
    assert code == 1 and "the spec allows 1.01-2 s" in out[0], out


# The golden's seconds win over the frames: frames give 1.00 s, inside 0.5-2, the golden 2.50 s is not. Mutation:
# the golden's seconds ignored.
def test_seconds_come_from_the_clip_action(capsys, tmp_path):
    q31 = [clip("open", [(0, 0.0), (30, 180.0)], q=31)]
    gold = actions({"clip": "open", "seconds": 2.5})
    code, out = judge(capsys, tmp_path, q31, [row()], gold)
    assert code == 1 and out == ["open: valve takes 2.50 s (clip action), the spec allows 0.5-2 s"], out


# A golden second inside the bounds passes where the frames' 1.00 s would not. Mutation: same as above.
def test_clip_action_seconds_pass_where_frames_fail(capsys, tmp_path):
    q31 = [clip("open", [(0, 0.0), (30, 180.0)], q=31)]
    code, _ = judge(capsys, tmp_path, q31, [row(seconds=(2.0, 3.0))], actions({"clip": "open", "seconds": 2.5}))
    assert code == 0


# An action without seconds takes the frames and says so. Mutation: the "without seconds" wording dropped.
def test_clip_action_without_seconds(capsys, tmp_path):
    q31 = [clip("open", [(0, 0.0), (30, 180.0)], q=31)]
    code, out = judge(capsys, tmp_path, q31, [row(seconds=(0.1, 0.9))], actions({"clip": "open"}))
    assert code == 1 and out == [
        "open: valve takes 1.00 s (31 frames at 30 fps, clip action without seconds), the spec allows 0.1-0.9 s"], out


# The action of another clip is not this clip's. Mutation: the action lookup matching any entry.
def test_another_clips_action_is_ignored(capsys, tmp_path):
    q31 = [clip("open", [(0, 0.0), (30, 180.0)], q=31)]
    code, _ = judge(capsys, tmp_path, q31, [row(seconds=(0.5, 2.0))], actions({"clip": "other", "seconds": 9.0}))
    assert code == 0


# `attr` reads attributesByType[attr]; the plain `attributes` hold a different time. Mutation: attr ignored.
def test_attr_selects_the_golden_block(capsys, tmp_path):
    gold = {"attributes": {"clipActions": [{"clip": "open", "seconds": 9.0}]},
            "attributesByType": {"*-cast-*": {"clipActions": [{"clip": "open", "seconds": 1.5}]}}}
    code, _ = judge(capsys, tmp_path, OPEN, [row()], gold, attr="*-cast-*")
    assert code == 0


# A golden without the attr declares no action. Mutation: the attr lookup raising KeyError instead.
def test_golden_without_the_attr_declares_none(capsys, tmp_path):
    code, out = judge(capsys, tmp_path, OPEN, [row(seconds=(5.0, 6.0))], {"attributesByType": {}}, attr="x")
    assert code == 1 and "(30 frames at 30 fps, no clip action)" in out[0], out


# Turns: 540 degrees is 1.50 turns. Mutation: the turn sum taken over the first axis only (rotationY is the second).
def test_faults_too_many_turns(capsys, tmp_path):
    spin = [clip("open", [(0, 0.0), (29, 540.0)])]
    code, out = judge(capsys, tmp_path, spin, [row(turns=1)])
    assert code == 1 and out == ["open: Valve turns 1.50 times, the spec allows 1"], out


# Two axes swinging together are not added: 270 about X and 270 about Y is 0.75 turns. Mutation: the three axes summed
# per element instead of the largest axis taken.
def test_turns_are_per_axis(capsys, tmp_path):
    both = [{"name": "open", "code": "open", "quantityframes": 30, "onAnimationEnd": "Hold", "keyframes": [
        {"frame": f, "elements": {"Valve": {"rotationX": d, "rotationY": d, "rotationZ": 0.0}}}
        for f, d in [(0, 0.0), (29, 270.0)]]}]
    assert judge(capsys, tmp_path, both, [row(turns=0.75)])[0] == 0


# Turns equal to the limit pass. Mutation: the `+ 1e-6` slack and `>` made `>=`.
def test_turns_at_the_limit_pass(capsys, tmp_path):
    spin = [clip("open", [(0, 0.0), (29, 540.0)])]
    assert judge(capsys, tmp_path, spin, [row(turns=1.5)])[0] == 0


# A back-and-forth sums, not nets: 0 -> 360 -> 0 is 2 turns. Mutation: the sum of absolute changes made a net change.
def test_turns_sum_the_path(capsys, tmp_path):
    there = [clip("open", [(0, 0.0), (15, 360.0), (29, 0.0)])]
    code, out = judge(capsys, tmp_path, there, [row(turns=1.5)])
    assert code == 1 and out == ["open: Valve turns 2.00 times, the spec allows 1.5"], out


# No `turns` key, no turns judgement. Mutation: the `"turns" in row` guard removed.
def test_no_turns_key_no_turns_fault(capsys, tmp_path):
    spin = [clip("open", [(0, 0.0), (29, 5400.0)])]
    assert judge(capsys, tmp_path, spin, [row()])[0] == 0


FRAME = actions({"clip": "open", "pose": "frame"})


# closing frame, a golden Frame action. Mutation: declares_frame returning False.
def test_frame_action_passes_without_a_closing_clip(capsys, tmp_path):
    code, out = judge(capsys, tmp_path, OPEN, [row(closing="frame")], FRAME)
    assert (code, out) == (0, ["clipcheck: 1 clips ok"])


# closing frame, no golden at all. Mutation: the `action is None` guard removed.
def test_frame_without_a_golden_faults(capsys, tmp_path):
    code, out = judge(capsys, tmp_path, OPEN, [row(closing="frame")])
    assert code == 1 and out == ["open: closing by frame, but the golden declares no frame action for it"], out


# A golden action with a non-frame pose faults even on a Hold clip. Mutation: the explicit `pose` branch removed.
def test_run_pose_is_not_frame(capsys, tmp_path):
    code, out = judge(capsys, tmp_path, OPEN, [row(closing="frame")], actions({"clip": "open", "pose": "run"}))
    assert code == 1 and out == ["open: closing by frame, but the golden declares no frame action for it"], out


# A Hold clip with no `pose` counts as frame. Mutation: the onAnimationEnd fallback made always False.
def test_no_pose_on_a_hold_clip_is_frame(capsys, tmp_path):
    code, _ = judge(capsys, tmp_path, OPEN, [row(closing="frame")], actions({"clip": "open"}))
    assert code == 0


# A Repeat clip with no `pose` does not count as frame. Mutation: the fallback comparing against "Hold".
def test_repeat_clip_with_no_pose_is_not_frame(capsys, tmp_path):
    rep = [clip("open", [(0, 0.0), (29, 180.0)], end="Repeat")]
    code, out = judge(capsys, tmp_path, rep, [row(closing="frame", hold=False)], actions({"clip": "open"}))
    assert code == 1 and out == ["open: closing by frame, but the golden declares no frame action for it"], out


# An absent onAnimationEnd is Repeat. Mutation: an absent key read as Hold.
def test_absent_end_is_repeat(capsys, tmp_path):
    raw = clip("open", [(0, 0.0), (29, 180.0)])
    del raw["onAnimationEnd"]
    code, out = judge(capsys, tmp_path, [raw], [row(closing="frame", hold=False)], actions({"clip": "open"}))
    assert code == 1 and "closing by frame" in out[0], out


PAIR = [clip("open", [(0, 0.0), (29, 90.0)]), clip("shut", [(0, 90.0), (29, 0.0)])]
PAIRROWS = [row(closing="shut"), row("shut")]


# A reverse clip closes. Mutation: the closing branch returning a fault.
def test_a_reverse_clip_closes(capsys, tmp_path):
    code, out = judge(capsys, tmp_path, PAIR, PAIRROWS)
    assert (code, out) == (0, ["clipcheck: 2 clips ok"])


# The named closing clip is absent from the shape. Mutation: the KeyError branch removed.
def test_faults_a_missing_closing_clip(capsys, tmp_path):
    code, out = judge(capsys, tmp_path, PAIR[:1], [row(closing="shut")])
    assert code == 1 and out == ["open: closing clip shut is missing"], out


# Different elements keyed, same poses on the shared one. Mutation: the name-set comparison removed.
def test_faults_closing_clip_keying_other_elements(capsys, tmp_path):
    shut = clip("shut", [(0, 90.0), (29, 0.0)])
    for kf in shut["keyframes"]:
        kf["elements"]["Plate"] = turn(0.0)
    code, out = judge(capsys, tmp_path, [PAIR[0], shut], PAIRROWS)
    assert code == 1 and out == ["open: shut keys Plate, Valve, open keys Valve"], out


# The closing clip starts away from the last pose, ends right. Mutation: the start comparison removed.
def test_faults_closing_clip_not_starting_at_the_last_pose(capsys, tmp_path):
    shut = clip("shut", [(0, 45.0), (29, 0.0)])
    code, out = judge(capsys, tmp_path, [PAIR[0], shut], PAIRROWS)
    assert code == 1 and out == ["open: shut does not start at open's last pose"], out


# The closing clip starts right, ends away from the first pose. Mutation: the end comparison removed.
def test_faults_closing_clip_not_ending_at_the_first_pose(capsys, tmp_path):
    shut = clip("shut", [(0, 90.0), (29, 45.0)])
    code, out = judge(capsys, tmp_path, [PAIR[0], shut], PAIRROWS)
    assert code == 1 and out == ["open: shut does not end at open's first pose"], out


# hold true on a clip that ends on Repeat, last key on the last frame. Mutation: the Hold test removed.
def test_faults_a_hold_clip_ending_on_repeat(capsys, tmp_path):
    rep = [clip("open", [(0, 0.0), (29, 180.0)], end="Repeat")]
    code, out = judge(capsys, tmp_path, rep, [row()])
    assert code == 1 and out == ["open: holds, but ends on Repeat"], out


# hold true on a Hold clip whose last key is early. Mutation: the last-key test removed.
def test_faults_a_hold_clip_with_an_early_last_key(capsys, tmp_path):
    early = [clip("open", [(0, 0.0), (20, 180.0)])]
    code, out = judge(capsys, tmp_path, early, [row()])
    assert code == 1 and out == ["open: holds, but its last key is at frame 20, not 29"], out


# hold false skips both hold tests. Mutation: the `if row["hold"]` guard removed.
def test_hold_false_judges_no_hold(capsys, tmp_path):
    early = [clip("open", [(0, 0.0), (20, 180.0)], end="Repeat")]
    assert judge(capsys, tmp_path, early, [row(hold=False)])[0] == 0


# Usage errors, each with a spec only that guard rejects. Mutation: the named guard removed.
def test_usage_no_spec(capsys, tmp_path):
    argv = setup(tmp_path, OPEN, [row()])
    code, out = run(capsys, argv[0])
    assert code == 2 and "give --spec" in out[0], out


def test_usage_no_clips(capsys, tmp_path):
    argv = setup(tmp_path, OPEN, [row()])
    argv[2].write_text("{}")
    code, out = run(capsys, *argv)
    assert code == 2 and out == ['no "clips" list'], out


def test_usage_none_without_a_reason(capsys, tmp_path):
    code, out = judge(capsys, tmp_path, OPEN, [row(reason="")])
    assert code == 2 and out == ['clips[0]: closing "none" needs a reason'], out


def test_usage_a_row_without_each_field(capsys, tmp_path):
    for key in ("clip", "action", "seconds", "closing", "hold"):
        r = row()
        del r[key]
        code, out = judge(capsys, tmp_path, OPEN, [r])
        assert code == 2 and out == [f"clips[0]: no {key!r}"], (key, out)


def test_usage_seconds_not_a_pair(capsys, tmp_path):
    for bad in ([1.0], [0.5, 1.0, 2.0], "1-2", [0.5, "2"]):
        code, out = judge(capsys, tmp_path, OPEN, [row(seconds=bad)])
        assert code == 2 and out == ["clips[0]: seconds is not [MIN, MAX]"], (bad, out)


def test_usage_unreadable_golden(capsys, tmp_path):
    argv = setup(tmp_path, OPEN, [row()], golden={})
    (tmp_path / "golden.json").write_text("{not json")
    code, out = run(capsys, *argv)
    assert code == 2 and out[0].startswith("golden "), out


def test_usage_keyframe_past_quantityframes(capsys, tmp_path):
    bad = [clip("open", [(0, 0.0), (30, 180.0)], q=30)]
    code, out = judge(capsys, tmp_path, bad, [row()])
    assert code == 2 and "not below quantityframes 30" in out[0], out


# Mutation: golden_actions letting exmods_root's SpecError through (it escapes instead of exit 2).
def test_a_golden_without_a_tree_root_exits_two(capsys, tmp_path, monkeypatch):
    argv = setup(tmp_path, [clip("open", [(0, 0), (29, 90)])], [row()], golden=actions())
    monkeypatch.delenv("VSSHAPE_EXMODS", raising=False)
    monkeypatch.chdir(tmp_path)
    code, out = run(capsys, *argv[:-2])
    assert code == 2 and any(f"no exmod.json in or above {tmp_path}" in line for line in out), out
