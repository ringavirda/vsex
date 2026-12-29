import json

from vsshape.checks import cli as check

FACES = ("north", "south", "east", "west", "up", "down")


def run(capsys, *argv):
    """Runs `vsshape check doorclips ARGV` and returns (exit code, printed text)."""
    code = check(["doorclips", *[str(a) for a in argv]])
    return code, capsys.readouterr().out


def turn(deg, axis="rotationY"):
    return {"rotationX": 0.0, "rotationY": 0.0, "rotationZ": 0.0, axis: deg}


def clip(code, keys, end="Hold", q=30, element="Hatch"):
    """A clip keying `element` with `keys`, (frame, degrees about rotationY) pairs."""
    return {"name": code, "code": code, "quantityframes": q, "onAnimationEnd": end, "keyframes": [
        {"frame": f, "elements": {element: turn(d)}} for f, d in keys]}


def standard():
    return [clip("hatchopen", [(0, 0.0), (29, 180.0)]), clip("hatchclosed", [(0, 180.0), (29, 0.0)])]


def build(tmp_path, clips):
    face = {f: {"texture": "#iron", "uv": [0, 0, 1, 1]} for f in FACES}
    el = {"name": "Hatch", "from": [0.0, 0.0, 0.0], "to": [4.0, 4.0, 1.0], "faces": face}
    path = tmp_path / "hatch.json"
    path.write_text(json.dumps({"textures": {}, "elements": [el], "animations": clips}))
    return path


def verdict(capsys, tmp_path, clips):
    return run(capsys, build(tmp_path, clips), "Hatch", "hatchopen", "hatchclosed")


# doorclips: a two-key open clip and its reverse pass. Mutation: the final return made 1.
def test_passes_a_move_and_its_reverse(capsys, tmp_path):
    code, out = verdict(capsys, tmp_path, standard())
    assert code == 0 and "moves it from rest over 30 frames" in out and "no fault" in out, out


# doorclips: a one-key open clip faults. Mutation: the open-clip key-count guard removed.
def test_faults_a_one_key_open_clip(capsys, tmp_path):
    clips = [clip("hatchopen", [(0, 180.0)]), standard()[1]]
    code, out = verdict(capsys, tmp_path, clips)
    assert code == 1 and "hatchopen keys Hatch fewer than twice" in out, out


# doorclips: an open clip that starts open faults. Mutation: the rest-start guard removed.
def test_faults_an_open_clip_that_does_not_start_at_rest(capsys, tmp_path):
    clips = [clip("hatchopen", [(0, 20.0), (29, 180.0)]), standard()[1]]
    code, out = verdict(capsys, tmp_path, clips)
    assert code == 1 and "hatchopen does not start at rest on frame 0" in out, out


# doorclips: an open clip that ends at rest faults. Mutation: the ends-at-rest guard removed.
def test_faults_an_open_clip_that_ends_at_rest(capsys, tmp_path):
    clips = [clip("hatchopen", [(0, 0.0), (29, 0.0)]), clip("hatchclosed", [(0, 0.0), (29, 0.0)])]
    code, out = verdict(capsys, tmp_path, clips)
    assert code == 1 and "hatchopen ends at rest" in out, out


# doorclips: an open clip whose last key is short of the last frame faults. Mutation: the last-frame guard removed.
def test_faults_an_open_clip_whose_last_key_is_early(capsys, tmp_path):
    clips = [clip("hatchopen", [(0, 0.0), (20, 180.0)]), standard()[1]]
    code, out = verdict(capsys, tmp_path, clips)
    assert code == 1 and "hatchopen last key at frame 20, not 29" in out, out


# doorclips: an open clip that repeats faults. Mutation: the open clip's Hold guard removed.
def test_faults_an_open_clip_that_repeats(capsys, tmp_path):
    clips = [clip("hatchopen", [(0, 0.0), (29, 180.0)], end="Repeat"), standard()[1]]
    code, out = verdict(capsys, tmp_path, clips)
    assert code == 1 and "hatchopen does not end on Hold" in out and out.count("fault:") == 1, out


# doorclips: a missing closed clip exits 2. Mutation: the KeyError branch removed.
def test_a_missing_closed_clip_is_a_usage_error(capsys, tmp_path):
    code, out = verdict(capsys, tmp_path, standard()[:1])
    assert code == 2 and "hatchclosed" in out, out


# doorclips: a closed clip ending on Repeat faults. Mutation: the closed clip's Hold guard removed.
def test_faults_a_closed_clip_that_repeats(capsys, tmp_path):
    clips = [standard()[0], clip("hatchclosed", [(0, 180.0), (29, 0.0)], end="Repeat")]
    code, out = verdict(capsys, tmp_path, clips)
    assert code == 1 and "hatchclosed does not end on Hold" in out and out.count("fault:") == 1, out


# doorclips: a closed clip that stops short of rest faults. Mutation: the last-pose guard removed.
def test_faults_a_closed_clip_that_does_not_return_to_rest(capsys, tmp_path):
    clips = [standard()[0], clip("hatchclosed", [(0, 180.0), (29, 30.0)])]
    code, out = verdict(capsys, tmp_path, clips)
    assert code == 1 and "hatchclosed last pose is not hatchopen's first" in out and out.count("fault:") == 1, out


# doorclips: a closed clip that starts elsewhere than the open pose faults. Mutation: the first-pose guard removed.
def test_faults_a_closed_clip_that_does_not_start_open(capsys, tmp_path):
    clips = [standard()[0], clip("hatchclosed", [(0, 90.0), (29, 0.0)])]
    code, out = verdict(capsys, tmp_path, clips)
    assert code == 1 and "hatchclosed first pose is not hatchopen's last" in out and out.count("fault:") == 1, out


# doorclips: a closed clip of another frame count faults. Mutation: the frame-count guard removed.
def test_faults_a_closed_clip_of_another_frame_count(capsys, tmp_path):
    clips = [standard()[0], clip("hatchclosed", [(0, 180.0), (29, 0.0)], q=31)]
    code, out = verdict(capsys, tmp_path, clips)
    assert code == 1 and "hatchclosed has 31 frames, hatchopen has 30" in out and out.count("fault:") == 1, out


# doorclips: a one-key closed clip faults. Mutation: the closed-clip key-count guard removed.
def test_faults_a_one_key_closed_clip(capsys, tmp_path):
    clips = [standard()[0], clip("hatchclosed", [(0, 0.0)])]
    code, out = verdict(capsys, tmp_path, clips)
    assert code == 1 and "hatchclosed keys Hatch fewer than twice" in out, out


# doorclips: a closed clip keying another element faults. Mutation: the keys-only-ELEMENT guard removed.
def test_faults_a_closed_clip_keying_another_element(capsys, tmp_path):
    closed = standard()[1]
    closed["keyframes"][0]["elements"]["Other"] = turn(0.0)
    code, out = verdict(capsys, tmp_path, [standard()[0], closed])
    assert code == 1 and "hatchclosed keys other than Hatch" in out and out.count("fault:") == 1, out


def lever(deg, axis="rotationX"):
    return turn(deg, axis)


def slide(x):
    return {"offsetX": x, "offsetY": 0.0, "offsetZ": 0.0}


def gclip(code, slide_keys, lever_keys, end="Hold", q=30, extra=None):
    """A clip keying Slide with `slide_keys` (frame, offsetX) and Lever with `lever_keys` (frame, degrees about X)."""
    frames = {}
    for f, x in slide_keys:
        frames.setdefault(f, {})["Slide"] = slide(x)
    for f, d in lever_keys:
        frames.setdefault(f, {})["Lever"] = lever(d)
    for f, name in (extra or []):
        frames.setdefault(f, {})[name] = turn(0.0)
    return {"name": code, "code": code, "quantityframes": q, "onAnimationEnd": end,
            "keyframes": [{"frame": f, "elements": frames[f]} for f in sorted(frames)]}


def gstandard():
    return [gclip("gateopen", [(0, 0.0), (29, 4.0)], [(0, 0.0), (29, 60.0)]),
            gclip("gateclosed", [(0, 4.0), (29, 0.0)], [(0, 60.0), (29, 0.0)])]


def gbuild(tmp_path, clips):
    face = {f: {"texture": "#iron", "uv": [0, 0, 1, 1]} for f in FACES}

    def el(name, children=()):
        return {"name": name, "from": [0.0, 0.0, 0.0], "to": [4.0, 4.0, 1.0], "faces": face, "children": list(children)}

    tree = [el("Gate", [el("Slide"), el("Lever")]), el("Frame")]
    path = tmp_path / "gate.json"
    path.write_text(json.dumps({"textures": {}, "elements": tree, "animations": clips}))
    return path


def gverdict(capsys, tmp_path, clips, element="Gate"):
    return run(capsys, "--group", gbuild(tmp_path, clips), element, "gateopen", "gateclosed")


# doorclips --group: a parent with a sliding and a levering child, and their reverse, pass. Mutation: the group branch's
# final return made 1.
def test_group_passes_a_slide_and_a_lever_moving_together(capsys, tmp_path):
    code, out = gverdict(capsys, tmp_path, gstandard())
    assert code == 0 and "moves 2 elements (Lever, Slide)" in out and "no fault" in out, out


# doorclips --group: an open clip keying an element outside the group faults. Mutation: the outside-the-group guard removed.
def test_group_faults_an_open_clip_keying_an_outsider(capsys, tmp_path):
    clips = gstandard()
    clips[0] = gclip("gateopen", [(0, 0.0), (29, 4.0)], [(0, 0.0), (29, 60.0)], extra=[(0, "Frame"), (29, "Frame")])
    code, out = gverdict(capsys, tmp_path, clips)
    assert code == 1 and "gateopen keys Frame outside Gate" in out and out.count("fault:") == 1, out


# doorclips --group: a closed clip keying an element the open clip does not move faults. Mutation: the closed-extra guard removed.
def test_group_faults_a_closed_clip_keying_a_non_member(capsys, tmp_path):
    clips = gstandard()
    clips[1] = gclip("gateclosed", [(0, 4.0), (29, 0.0)], [(0, 60.0), (29, 0.0)], extra=[(0, "Frame")])
    code, out = gverdict(capsys, tmp_path, clips)
    assert code == 1 and "gateclosed keys Frame outside the moving set" in out and out.count("fault:") == 1, out


# doorclips --group: a closed clip leaving a member out faults. Mutation: the closed-missing guard removed.
def test_group_faults_a_closed_clip_missing_a_member(capsys, tmp_path):
    clips = gstandard()
    clips[1] = gclip("gateclosed", [(0, 4.0), (29, 0.0)], [])
    code, out = gverdict(capsys, tmp_path, clips)
    assert code == 1 and "gateclosed does not key Lever" in out and out.count("fault:") == 1, out


# doorclips --group: a member keyed once in the open clip faults. Mutation: the open-clip member key-count guard removed.
def test_group_faults_a_member_keyed_once_in_the_open_clip(capsys, tmp_path):
    clips = gstandard()
    clips[0] = gclip("gateopen", [(0, 0.0), (29, 4.0)], [(29, 60.0)])
    code, out = gverdict(capsys, tmp_path, clips)
    assert code == 1 and "gateopen keys Lever fewer than twice" in out, out


# doorclips --group: a member keyed once in the closed clip faults. Mutation: the closed-clip member key-count guard removed.
def test_group_faults_a_member_keyed_once_in_the_closed_clip(capsys, tmp_path):
    clips = gstandard()
    clips[1] = gclip("gateclosed", [(0, 4.0), (29, 0.0)], [(0, 60.0)])
    code, out = gverdict(capsys, tmp_path, clips)
    assert code == 1 and "gateclosed keys Lever fewer than twice" in out, out


# doorclips --group: a member that starts the open clip off rest faults. Mutation: the member rest-start guard removed.
def test_group_faults_a_member_not_at_rest_on_frame_zero(capsys, tmp_path):
    clips = gstandard()
    clips[0] = gclip("gateopen", [(0, 0.0), (29, 4.0)], [(0, 10.0), (29, 60.0)])
    code, out = gverdict(capsys, tmp_path, clips)
    assert code == 1 and "gateopen does not start Lever at rest on frame 0" in out, out


# doorclips --group: a member whose closed clip starts elsewhere than its open pose faults. Mutation: the member first-pose guard removed.
def test_group_faults_a_closed_member_not_starting_open(capsys, tmp_path):
    clips = gstandard()
    clips[1] = gclip("gateclosed", [(0, 4.0), (29, 0.0)], [(0, 30.0), (29, 0.0)])
    code, out = gverdict(capsys, tmp_path, clips)
    assert code == 1 and "gateclosed first pose of Lever is not gateopen's last" in out and out.count("fault:") == 1, out


# doorclips --group: a member whose closed clip stops short of rest faults. Mutation: the member last-pose guard removed.
def test_group_faults_a_closed_member_not_returning_to_rest(capsys, tmp_path):
    clips = gstandard()
    clips[1] = gclip("gateclosed", [(0, 4.0), (29, 0.0)], [(0, 60.0), (29, 20.0)])
    code, out = gverdict(capsys, tmp_path, clips)
    assert code == 1 and "gateclosed last pose of Lever is not gateopen's first" in out and out.count("fault:") == 1, out


# doorclips --group: an open clip that ends every member at rest faults. Mutation: the some-member-off-rest guard removed.
def test_group_faults_an_open_clip_ending_everything_at_rest(capsys, tmp_path):
    clips = [gclip("gateopen", [(0, 0.0), (29, 0.0)], [(0, 0.0), (29, 0.0)]),
             gclip("gateclosed", [(0, 0.0), (29, 0.0)], [(0, 0.0), (29, 0.0)])]
    code, out = gverdict(capsys, tmp_path, clips)
    assert code == 1 and "gateopen ends every element of Gate at rest" in out, out


# doorclips --group: one member at rest at the end does not fault while another moves. Mutation: the some-member guard
# made to require every member off rest.
def test_group_allows_one_member_to_end_at_rest(capsys, tmp_path):
    clips = [gclip("gateopen", [(0, 0.0), (29, 4.0)], [(0, 0.0), (29, 0.0)]),
             gclip("gateclosed", [(0, 4.0), (29, 0.0)], [(0, 0.0), (29, 0.0)])]
    code, out = gverdict(capsys, tmp_path, clips)
    assert code == 0, out


# doorclips --group: a group clip's last key short of the last frame faults. Mutation: the group last-frame guard removed.
def test_group_faults_a_last_key_that_is_early(capsys, tmp_path):
    clips = gstandard()
    clips[0] = gclip("gateopen", [(0, 0.0), (20, 4.0)], [(0, 0.0), (20, 60.0)])
    code, out = gverdict(capsys, tmp_path, clips)
    assert code == 1 and "gateopen last key at frame 20, not 29" in out, out


# doorclips --group: a repeating open clip faults. Mutation: the group open Hold guard removed.
def test_group_faults_an_open_clip_that_repeats(capsys, tmp_path):
    clips = gstandard()
    clips[0]["onAnimationEnd"] = "Repeat"
    code, out = gverdict(capsys, tmp_path, clips)
    assert code == 1 and "gateopen does not end on Hold" in out and out.count("fault:") == 1, out


# doorclips --group: a repeating closed clip faults. Mutation: the group closed Hold guard removed.
def test_group_faults_a_closed_clip_that_repeats(capsys, tmp_path):
    clips = gstandard()
    clips[1]["onAnimationEnd"] = "Repeat"
    code, out = gverdict(capsys, tmp_path, clips)
    assert code == 1 and "gateclosed does not end on Hold" in out and out.count("fault:") == 1, out


# doorclips --group: a closed clip of another frame count faults. Mutation: the group frame-count guard removed.
def test_group_faults_a_closed_clip_of_another_frame_count(capsys, tmp_path):
    clips = gstandard()
    clips[1] = gclip("gateclosed", [(0, 4.0), (29, 0.0)], [(0, 60.0), (29, 0.0)], q=31)
    code, out = gverdict(capsys, tmp_path, clips)
    assert code == 1 and "gateclosed has 31 frames, gateopen has 30" in out and out.count("fault:") == 1, out


# doorclips --group: an element not in the shape exits 2. Mutation: the missing-element branch removed.
def test_group_a_missing_element_is_a_usage_error(capsys, tmp_path):
    code, out = gverdict(capsys, tmp_path, gstandard(), element="Nope")
    assert code == 2 and "Nope" in out, out
