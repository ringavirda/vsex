import json

from vsshape.checks import cli as check

FACES = ("north", "south", "east", "west", "up", "down")


def run(capsys, *argv):
    """Runs `vsshape check parentgrew ARGV` and returns (exit code, printed text)."""
    code = check(["parentgrew", *[str(a) for a in argv]])
    return code, capsys.readouterr().out


def box(name, frm, to):
    face = {f: {"texture": "#iron", "uv": [0, 0, 1, 1]} for f in FACES}
    return {"name": name, "from": list(frm), "to": list(to), "faces": face}


def write(tmp_path, name, *elements):
    path = tmp_path / name
    path.write_text(json.dumps({"elements": list(elements)}))
    return path


def pair(tmp_path, part_box, wall_to=(4, 4, 4)):
    parent = write(tmp_path, "parent.json", box("Wall", (0, 0, 0), wall_to))
    part = write(tmp_path, "part.json", part_box)
    return parent, part


# parentgrew: a part sunk exactly MAX passes. Mutation: the fault test `t[0] > a.depth` made `>=`.
def test_part_sunk_exactly_max_passes(capsys, tmp_path):
    parent, part = pair(tmp_path, box("Pipe", (0, 0, 0), (2, 2, 2)))
    code, out = run(capsys, parent, part, "--at", "0,0,3", "--turn", 0, "--depth", 1)
    assert code == 0 and out == "parentgrew: clear, deepest 1.00\n", out


# parentgrew: a part sunk 1 voxel faults at 0.25 and passes at 1.5. Mutation: the fault test `>` MAX made `>=` 0.
def test_sunk_part_depth_threshold(capsys, tmp_path):
    parent, part = pair(tmp_path, box("Pipe", (0, 0, 0), (2, 2, 2)))
    code, out = run(capsys, parent, part, "--at", "0,0,3", "--turn", 0, "--depth", 0.25)
    assert code == 1, out
    assert out == ("Pipe in Wall: 1.00 voxels\n"
                   "parentgrew: 1 overlaps deeper than 0.25, deepest 1.00 (Pipe in Wall)\n"), out
    code, out = run(capsys, parent, part, "--at", "0,0,3", "--turn", 0, "--depth", 1.5)
    assert code == 0 and out == "parentgrew: clear, deepest 1.00\n", out


# parentgrew: turn 90 swings an off-centre leaf into the parent. Mutation: rotationY left out of the group.
def test_turn_moves_leaf_into_parent(capsys, tmp_path):
    parent, part = pair(tmp_path, box("Arm", (8, 0, 0), (10, 2, 2)), (4, 4, 20))
    code, out = run(capsys, parent, part, "--at", "0,0,8", "--turn", 0, "--depth", 0.25)
    assert code == 0 and out == "parentgrew: clear, deepest 0.00\n", out
    code, out = run(capsys, parent, part, "--at", "0,0,8", "--turn", 90, "--depth", 0.25)
    assert code == 1 and "Arm in Wall: 2.00 voxels\n" in out, out


# parentgrew: a negative quarter turn is the same as its positive. Mutation: the `% 360` removed.
def test_negative_turn_is_a_quarter_turn(capsys, tmp_path):
    parent, part = pair(tmp_path, box("Arm", (8, 0, 0), (10, 2, 2)), (4, 4, 20))
    code, out = run(capsys, parent, part, "--at", "0,0,8", "--turn", -270, "--depth", 0.25)
    assert code == 1 and "Arm in Wall: 2.00 voxels\n" in out, out


# parentgrew: more than ten faults list ten and a count. Mutation: the SHOWN cut removed.
def test_fault_list_is_cut_at_ten(capsys, tmp_path):
    parent = write(tmp_path, "parent.json", box("Wall", (0, 0, 0), (4, 4, 4)))
    part = write(tmp_path, "part.json", *[box(f"P{i}", (0, 0, 0), (2, 2, 2)) for i in range(12)])
    code, out = run(capsys, parent, part, "--at", "0,0,0", "--turn", 0, "--depth", 0.25)
    assert code == 1 and out.count(" voxels\n") == 10 and "... and 2 more\n" in out, out
    assert "parentgrew: 12 overlaps deeper than 0.25, deepest 2.00" in out, out


# parentgrew: faults list deepest first and the summary names the deepest. Mutation: the sort ascending.
def test_faults_deepest_first(capsys, tmp_path):
    parent = write(tmp_path, "parent.json", box("Wall", (0, 0, 0), (4, 4, 4)))
    part = write(tmp_path, "part.json", box("Shallow", (0, 0, 0), (2, 2, 2)), box("Deep", (0, 0, -1), (2, 2, 2)))
    code, out = run(capsys, parent, part, "--at", "0,0,3", "--turn", 0, "--depth", 0.25)
    assert code == 1 and out == ("Deep in Wall: 2.00 voxels\n"
                                 "Shallow in Wall: 1.00 voxels\n"
                                 "parentgrew: 2 overlaps deeper than 0.25, deepest 2.00 (Deep in Wall)\n"), out


# parentgrew: a missing --turn is a usage error. Mutation: --turn given a default.
def test_turn_is_required(capsys, tmp_path):
    parent, part = pair(tmp_path, box("Pipe", (0, 0, 0), (2, 2, 2)))
    try:
        run(capsys, parent, part, "--at", "0,0,0", "--depth", 1)
    except SystemExit as e:
        assert e.code == 2
    else:
        raise AssertionError("no usage error")


# parentgrew: usage errors exit 2. Mutation: each early return removed in turn.
def test_usage_errors(capsys, tmp_path):
    parent, part = pair(tmp_path, box("Pipe", (0, 0, 0), (2, 2, 2)))
    for args in ((parent, tmp_path / "none.json", "--at", "0,0,0", "--turn", 0, "--depth", 1),
                 (tmp_path / "none.json", part, "--at", "0,0,0", "--turn", 0, "--depth", 1),
                 (parent, part, "--at", "0,0,0", "--turn", 45, "--depth", 1),
                 (parent, part, "--at", "0,0", "--turn", 0, "--depth", 1),
                 (parent, part, "--at", "a,b,c", "--turn", 0, "--depth", 1)):
        code, out = run(capsys, *args)
        assert code == 2 and out, (args, out)


def nested(name, child):
    """A group `name` holding one box `child`, the group's own box zero-sized."""
    return {"name": name, "from": [0, 0, 0], "to": [0, 0, 0], "children": [child]}


def joint_pair(tmp_path):
    parent = write(tmp_path, "parent.json", nested("Rod", box("Foot", (0, 0, 0), (4, 4, 4))),
                   box("Rod2", (0, 0, 0), (4, 4, 4)))
    part = write(tmp_path, "part.json", nested("Piston", box("Key", (0, 0, 0), (2, 2, 2))),
                 box("Piston2", (0, 0, 0), (2, 2, 2)))
    return parent, part


# parentgrew: --allow drops the pairs of the named parent subtree and part subtree, and only those. Mutation: the
# allowed test made `or` instead of `and`.
def test_allow_names_one_joint(capsys, tmp_path):
    parent, part = joint_pair(tmp_path)
    args = (parent, part, "--at", "0,0,3", "--turn", 0, "--depth", 0.25)
    code, out = run(capsys, *args)
    assert code == 1 and "4 overlaps deeper than 0.25" in out, out
    code, out = run(capsys, *args, "--allow", "Rod/Foot:Piston")
    assert code == 1 and "3 overlaps deeper than 0.25" in out and "Key in Foot" not in out, out
    code, out = run(capsys, *args, "--allow", "Rod:Piston", "--allow", "Rod2:Piston2")
    assert code == 1 and "Piston2 in Rod" in out and "2 overlaps" in out, out


# parentgrew: a path matches whole names, so `Rod` does not take in `Rod2`. Mutation: `under` made a bare startswith.
def test_allow_path_is_whole_names(capsys, tmp_path):
    parent, part = joint_pair(tmp_path)
    code, out = run(capsys, parent, part, "--at", "0,0,3", "--turn", 0, "--depth", 0.25,
                    "--allow", "Rod:Piston", "--allow", "Rod:Piston2", "--allow", "Rod2:Piston")
    assert code == 1 and "Piston2 in Rod2" in out and "1 overlaps" in out, out


# parentgrew: the allowed pairs do not count toward the deepest. Mutation: the deepest taken before the allow test.
def test_allow_everything_is_clear(capsys, tmp_path):
    parent, part = joint_pair(tmp_path)
    code, out = run(capsys, parent, part, "--at", "0,0,3", "--turn", 0, "--depth", 0.25,
                    "--allow", "Rod:Piston", "--allow", "Rod:Piston2", "--allow", "Rod2:Piston", "--allow", "Rod2:Piston2")
    assert code == 0 and out == "parentgrew: clear, deepest 0.00\n", out


# parentgrew: an --allow without both paths is a usage error. Mutation: the malformed-spec return removed.
def test_allow_malformed(capsys, tmp_path):
    parent, part = joint_pair(tmp_path)
    for spec in ("Rod", "Rod:", ":Piston", "a:b:c"):
        code, out = run(capsys, parent, part, "--at", "0,0,3", "--turn", 0, "--depth", 0.25, "--allow", spec)
        assert code == 2 and spec in out, (spec, out)
