import json

from vsshape.checks import cli as check

FACES = ("north", "south", "east", "west", "up", "down")


def run(capsys, *argv):
    """Runs `vsshape check sizes ARGV` and returns (exit code, printed text)."""
    code = check(["sizes", *[str(a) for a in argv]])
    return code, capsys.readouterr().out


def box(name, z0, z1, children=()):
    face = {f: {"texture": "#iron", "uv": [0, 0, 1, 1]} for f in FACES}
    el = {"name": name, "from": [0.0, 0.0, z0], "to": [2.0, 2.0, z1], "faces": face}
    if children:
        el["children"] = list(children)
    return el


def group(name, children):
    return {"name": name, "from": [0.0, 0.0, 0.0], "to": [0.0, 0.0, 0.0], "children": list(children)}


def shape(tmp_path, elements):
    path = tmp_path / "s.json"
    path.write_text(json.dumps({"textures": {}, "elements": elements}))
    return path


def spec(tmp_path, rows):
    path = tmp_path / "spec.json"
    path.write_text(json.dumps({"sizes": rows}))
    return path


def row(element="Rod", axis="z", voxels=10):
    return {"element": element, "axis": axis, "voxels": voxels}


def rod(tmp_path):
    return shape(tmp_path, [box("Rod", 0, 10, [box("R2", 10, 20), box("R3", 20, 30), box("R4", 30, 40)])])


# sizes: a parent of three children spanning 40 passes at 40. Mutation: the extent read from the parent's own from/to.
def test_parent_extent_is_its_children_too(capsys, tmp_path):
    code, out = run(capsys, rod(tmp_path), "--spec", spec(tmp_path, [row(voxels=40)]))
    assert code == 0 and out == "sizes: 1 rows ok\n", out


# sizes: the same parent faults at 10. Mutation: the extent read from the parent's own from/to.
def test_parent_faults_at_its_own_length(capsys, tmp_path):
    code, out = run(capsys, rod(tmp_path), "--spec", spec(tmp_path, [row(voxels=10)]))
    assert code == 1 and out == "Rod: spans 40 voxels on z, the spec says 10\n", out


# sizes: the axis picks the extent. Mutation: the axis index fixed at 2.
def test_axis_selects_the_extent(capsys, tmp_path):
    code, out = run(capsys, rod(tmp_path), "--spec", spec(tmp_path, [row(axis="x", voxels=2)]))
    assert code == 0, out


# sizes: a difference past 1e-6 faults. Mutation: the tolerance widened to 0.01.
def test_difference_over_tolerance_faults(capsys, tmp_path):
    code, out = run(capsys, rod(tmp_path), "--spec", spec(tmp_path, [row(voxels=40.00001)]))
    assert code == 1 and "spans 40 voxels" in out and "the spec says 40" in out, out


# sizes: a difference under 1e-6 passes. Mutation: the tolerance set to 0.
def test_difference_under_tolerance_passes(capsys, tmp_path):
    code, out = run(capsys, rod(tmp_path), "--spec", spec(tmp_path, [row(voxels=40.0000001)]))
    assert code == 0, out


# sizes: a sibling whose name extends the element's is not under it. Mutation: the subtree test made a prefix match without "/".
def test_sibling_with_a_longer_name_is_not_under(capsys, tmp_path):
    sh = shape(tmp_path, [box("Rod", 0, 10), box("Rod2", 10, 30)])
    code, out = run(capsys, sh, "--spec", spec(tmp_path, [row(voxels=10)]))
    assert code == 0, out


# sizes: a SHAPE that does not exist exits 2. Mutation: the OSError/ValueError catch around Shape.load removed (traceback).
def test_missing_shape_exits_two(capsys, tmp_path):
    code, out = run(capsys, tmp_path / "none.json", "--spec", spec(tmp_path, [row()]))
    assert code == 2 and out.startswith(f"shape {tmp_path / 'none.json'}: "), out


# sizes: a non-numeric voxels exits 2. Mutation: the number check dropped (TypeError).
def test_non_numeric_voxels_exits_two(capsys, tmp_path):
    code, out = run(capsys, rod(tmp_path), "--spec", spec(tmp_path, [row(voxels="40")]))
    assert code == 2 and out == "Rod: voxels is a number, not '40'\n", out


# sizes: an absent element. Mutation: the missing-element line dropped.
def test_no_such_element(capsys, tmp_path):
    code, out = run(capsys, rod(tmp_path), "--spec", spec(tmp_path, [row(element="Nope")]))
    assert code == 1 and out == "Nope: no such element in the shape\n", out


# sizes: a group with no leaf. Mutation: the no-faces line dropped.
def test_draws_no_faces(capsys, tmp_path):
    sh = shape(tmp_path, [group("Empty", [group("Inner", [])]), box("Rod", 0, 10)])
    code, out = run(capsys, sh, "--spec", spec(tmp_path, [row(element="Empty")]))
    assert code == 1 and out == "Empty: draws no faces\n", out


# sizes: every row is judged. Mutation: the loop returning after the first row.
def test_each_row_is_judged(capsys, tmp_path):
    rows = [row(voxels=40), row(element="Nope")]
    code, out = run(capsys, rod(tmp_path), "--spec", spec(tmp_path, rows))
    assert code == 1 and out == "Nope: no such element in the shape\n", out


# sizes: no --spec. Mutation: the missing-spec guard removed.
def test_no_spec(capsys, tmp_path):
    code, out = run(capsys, rod(tmp_path))
    assert code == 2 and "--spec" in out, out


# sizes: a spec without the section. Mutation: the missing-section guard removed.
def test_no_sizes_section(capsys, tmp_path):
    path = tmp_path / "other.json"
    path.write_text(json.dumps({"clips": []}))
    code, out = run(capsys, rod(tmp_path), "--spec", path)
    assert code == 2 and "no `sizes` section" in out, out


# sizes: an axis outside x, y, z. Mutation: the axis guard removed.
def test_bad_axis(capsys, tmp_path):
    code, out = run(capsys, rod(tmp_path), "--spec", spec(tmp_path, [row(axis="w")]))
    assert code == 2 and "x, y or z" in out, out


# sizes: a row lacking each key. Mutation: the key guard checking only `element`.
def test_row_missing_a_key(capsys, tmp_path):
    for key in ("element", "axis", "voxels"):
        r = row()
        del r[key]
        code, out = run(capsys, rod(tmp_path), "--spec", spec(tmp_path, [r]))
        assert code == 2 and "needs element, axis and voxels" in out, (key, out)
