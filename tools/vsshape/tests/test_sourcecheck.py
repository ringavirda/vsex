from vsshape.checks import cli as check


def run(capsys, *argv):
    """Runs `vsshape check sourcecheck ARGV` and returns (exit code, printed text)."""
    code = check(["sourcecheck", *[str(a) for a in argv]])
    return code, capsys.readouterr().out


def touch(tmp_path, *parts):
    path = tmp_path.joinpath(*parts)
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text("{}")
    return path


# sourcecheck: a source under old/ is retired. Mutation: the `old` component test removed.
def test_old_directory_is_retired(capsys, tmp_path):
    src = touch(tmp_path, "shapes", "old", "a.json")
    code, out = run(capsys, src)
    assert code == 1 and out == f"{src}: retired: it lies under an old/ directory\n", out


# sourcecheck: a relative source is judged by where it lies. Mutation: the test reading the argument's own components.
def test_relative_source_inside_old(capsys, tmp_path, monkeypatch):
    touch(tmp_path, "old", "a.json")
    monkeypatch.chdir(tmp_path / "old")
    code, out = run(capsys, "a.json")
    assert code == 1 and out == "a.json: retired: it lies under an old/ directory\n", out


# sourcecheck: a file called `old` is not under old/. Mutation: the directory test applied to the file name too.
def test_file_named_old_is_live(capsys, tmp_path):
    src = touch(tmp_path, "old")
    code, out = run(capsys, src)
    assert code == 0 and out == "sourcecheck: 1 sources ok\n", out


# sourcecheck: a plain source with a sketch beside it faults. Mutation: the sketch test removed.
def test_sketch_beside_plain_source(capsys, tmp_path):
    src = touch(tmp_path, "a.json")
    touch(tmp_path, "a-sketch.json")
    code, out = run(capsys, src)
    assert code == 1 and out == f"{src}: a sketch stands beside it: a-sketch.json\n", out


# sourcecheck: a -sketch.json source with a plain sibling passes. Mutation: the `-sketch` stem exclusion removed.
def test_sketch_source_passes(capsys, tmp_path):
    touch(tmp_path, "a.json")
    src = touch(tmp_path, "a-sketch.json")
    touch(tmp_path, "a-sketch-sketch.json")
    code, out = run(capsys, src)
    assert code == 0 and out == "sourcecheck: 1 sources ok\n", out


# sourcecheck: a -proposed.json beside a plain source is no fault. Mutation: any sibling sharing the stem prefix faults.
def test_proposed_beside_source_is_no_fault(capsys, tmp_path):
    src = touch(tmp_path, "a.json")
    touch(tmp_path, "a-proposed.json")
    code, out = run(capsys, src)
    assert code == 0, out


# sourcecheck: a sketch in another directory is not beside it. Mutation: the sketch looked up by name in the tree.
def test_sketch_elsewhere_is_no_fault(capsys, tmp_path):
    src = touch(tmp_path, "x", "a.json")
    touch(tmp_path, "y", "a-sketch.json")
    code, out = run(capsys, src)
    assert code == 0, out


# sourcecheck: both faults on one source print both lines. Mutation: the first fault returns.
def test_both_faults_listed(capsys, tmp_path):
    src = touch(tmp_path, "old", "a.json")
    touch(tmp_path, "old", "a-sketch.json")
    code, out = run(capsys, src)
    assert code == 1 and len(out.splitlines()) == 2, out


# sourcecheck: no SOURCE is a usage error. Mutation: an empty list passes.
def test_no_source_is_usage_error(capsys):
    code, out = run(capsys)
    assert code == 2 and "needs at least one SOURCE" in out, out


# sourcecheck: a missing SOURCE is a usage error even beside a faulty one. Mutation: the existence test removed.
def test_missing_source_is_usage_error(capsys, tmp_path):
    bad = touch(tmp_path, "old", "a.json")
    gone = tmp_path / "gone.json"
    code, out = run(capsys, bad, gone)
    assert code == 2 and out == f"{gone}: no such file\n", out


# sourcecheck: the count printed is the number of sources given. Mutation: the count hard-coded to 1.
def test_count_covers_every_source(capsys, tmp_path):
    a, b = touch(tmp_path, "a.json"), touch(tmp_path, "b.json")
    code, out = run(capsys, a, b)
    assert code == 0 and out == "sourcecheck: 2 sources ok\n", out
