import json

from vsshape import layout
from vsshape.checks import cli as check

FACE = {"north": {"texture": "#iron", "uv": [0, 0, 1, 1]}}
GAUGE = {"id": "g", "glyph": "G", "kind": "instrument", "elements": ["Gauge"], "verb": "shows the pressure"}


def box(name, frm, to):
    return {"name": name, "from": frm, "to": to, "faces": FACE}


def turning(*names):
    keys = [{"frame": f, "elements": {n: {"offsetY": r}}} for n in names for f, r in ((0, 0), (3, 1))]
    return [{"name": "t", "code": "t", "quantityframes": 4, "onAnimationEnd": "Repeat", "keyframes": keys}]


def ctl(cid, element, **kw):
    return {"id": cid, "glyph": cid[0].upper(), "kind": "control", "elements": [element], "verb": "turns it", **kw}


def setup(tmp, capsys, elements, animations=(), **spec):
    """Writes the copy and the spec under tmp and measures a plan to tmp/plan.json, its printout dropped; returns the check's argv."""
    (tmp / "copy.json").write_text(json.dumps({"textures": {"iron": "x"}, "elements": elements,
                                               "animations": list(animations)}))
    (tmp / "spec.json").write_text(json.dumps({"copy": "copy.json", **spec}))
    layout.cli(["measure", str(tmp / "spec.json"), "--out", str(tmp / "plan.json"), "--exmods", str(tmp)])
    capsys.readouterr()
    return ["selboxes", str(tmp / "spec.json"), "--plan", str(tmp / "plan.json"), "--exmods", str(tmp)]


def run(capsys, argv):
    code = check(argv)
    return code, capsys.readouterr().out.splitlines()


def two_cells(*extra):
    return [box("Body", [0, 0, 0], [32, 2, 16]), *extra]


# A plan that matches the copy passes and counts its controls. Mutation: the pass line printing len(planned["undeclared"])
# in place of len(planned["controls"]) (the count reads 0).
def test_current_plan_passes(tmp_path, capsys):
    argv = setup(tmp_path, capsys, [box("Body", [0, 0, 10], [16, 6, 16]), box("Gauge", [3, 10, 0], [7, 14, 2])], controls=[GAUGE])
    assert run(capsys, argv) == (0, ["selboxes: 1 controls, plan current"])


# A gauge no control names is an interactable fault. Mutation: the planned["undeclared"] lines dropped from cli.
def test_interactable_faults(tmp_path, capsys):
    argv = setup(tmp_path, capsys, [box("Body", [0, 0, 10], [16, 6, 16]), box("Gauge", [3, 10, 0], [7, 14, 2])])
    code, lines = run(capsys, argv)
    assert code == 1
    assert lines == ["interactable Gauge: named like an instrument or work place, and no control names it"]


# A moved lever no control names is an unclaimed fault, which layout measure's exit ignores. Mutation: the
# planned["unclaimed"] lines dropped from cli.
def test_unclaimed_faults(tmp_path, capsys):
    shape = [box("Body", [0, 0, 0], [16, 16, 16]), box("Lever", [4, 16, 4], [6, 20, 6])]
    argv = setup(tmp_path, capsys, shape, turning("Lever"))
    code, lines = run(capsys, argv)
    assert code == 1 and lines == ["unclaimed Lever: moved, named like a control, and no control names it"]


# A control enclosed by a neighbour cell's box fails in the multi-cell plan, and only there. Mutation: the
# planned["failures"] lines dropped from cli.
def test_multi_cell_failure_faults(tmp_path, capsys):
    shape = two_cells(box("Big", [12, 4, 4], [20, 12, 12]), box("Small", [17, 6, 6], [18, 8, 8]))
    argv = setup(tmp_path, capsys, shape, controls=[ctl("big", "Big"), ctl("small", "Small")])
    code, lines = run(capsys, argv)
    assert code == 1 and lines[0].startswith("failure: small and big are nested by design")


# A cut over the CONTROL_BOXES bound leaves parts uncovered and is a failure of the built plan. Mutation: the
# planned["failures"] term dropped from the failure lines.
def test_cut_over_the_bound_faults(tmp_path, capsys, monkeypatch):
    monkeypatch.setattr(layout, "CONTROL_BOXES", 2)
    shape = two_cells(box("Top", [2, 8, 2], [14, 10, 14]), box("Leg", [2, 2, 2], [4, 8, 4]), box("B", [8, 4, 8], [10, 6, 10]))
    argv = setup(tmp_path, capsys, shape, controls=[ctl("a", "Top", elements=["Top", "Leg"]), ctl("b", "B")])
    code, lines = run(capsys, argv)
    assert code == 1 and any(l.startswith("failure: a's boxes leave its parts uncovered: ") for l in lines)


# A oneCell block whose collision needs more boxes than ONE_MAX_BOXES fails under oneCell. Mutation: the
# planned["oneCell"]["failures"] term dropped from the failure lines.
def test_one_cell_failure_faults(tmp_path, capsys, monkeypatch):
    monkeypatch.setattr(layout, "ONE_MAX_BOXES", 1)
    posts = [box(f"Post{i}", [2 + 4 * i, 0, 2], [3 + 4 * i, 6, 3]) for i in range(2)]
    argv = setup(tmp_path, capsys, posts, oneCell=True)
    code, lines = run(capsys, argv)
    assert code == 1 and lines == ["failure: collision needs 2 boxes, over 1"]


# One selection box of the written plan edited makes that cell differ, naming the key. Mutation: KEYS without
# "selectionBoxes" (the edit is not seen); the built plan compared after rounding to 2 places (the 0.001 edit is not seen).
def test_edited_plan_differs(tmp_path, capsys):
    argv = setup(tmp_path, capsys, [box("Body", [0, 0, 10], [16, 6, 16]), box("Gauge", [3, 10, 0], [7, 14, 2])], controls=[GAUGE])
    plan = json.loads((tmp_path / "plan.json").read_text())
    plan["planned"]["principal"]["selectionBoxes"][-1]["x1"] += 0.001
    (tmp_path / "plan.json").write_text(json.dumps(plan))
    code, lines = run(capsys, argv)
    assert code == 1 and lines == ["plan differs at (0, 0, 0): selectionBoxes"]


# A cell the written plan lacks differs in the keys it holds. Mutation: the cells of the written plan only walked
# (the extra cell is not named).
def test_cell_missing_from_the_written_plan_differs(tmp_path, capsys):
    shape = two_cells(box("A", [15.4, 4, 7], [16.6, 10, 9]))
    argv = setup(tmp_path, capsys, shape, controls=[ctl("a", "A")])
    plan = json.loads((tmp_path / "plan.json").read_text())
    plan["attributes"]["fillerOffsets"] = [e for e in plan["attributes"]["fillerOffsets"] if (e["x"], e["y"], e["z"]) != (1, 0, 0)]
    (tmp_path / "plan.json").write_text(json.dumps(plan))
    code, lines = run(capsys, argv)
    assert code == 1 and lines == ["plan differs at (1, 0, 0): selectionBoxes, controls"]


# No written plan is a fault naming the way out. Mutation: the missing file read as an empty plan.
def test_missing_plan_faults(tmp_path, capsys):
    argv = setup(tmp_path, capsys, [box("Body", [0, 0, 10], [16, 6, 16]), box("Gauge", [3, 10, 0], [7, 14, 2])], controls=[GAUGE])
    (tmp_path / "plan.json").unlink()
    code, lines = run(capsys, argv)
    assert code == 1 and lines == [f"no plan at {tmp_path / 'plan.json'}: run vsshape layout measure {tmp_path / 'spec.json'}"]


# A spec with no out whose copy lies outside shapes-finished and no --plan has no plan to read. Mutation: the
# default_out None case falling through to the plan comparison (TypeError).
def test_no_out_faults(tmp_path, capsys):
    argv = setup(tmp_path, capsys, [box("Body", [0, 0, 10], [16, 6, 16]), box("Gauge", [3, 10, 0], [7, 14, 2])], controls=[GAUGE])
    code, lines = run(capsys, argv[:2] + argv[4:])
    assert code == 1 and lines == [f"no plan for {tmp_path / 'spec.json'}: it names no out"]


# The check writes nothing. Mutation: the --plan file rewritten with its own content (the mtime changes).
def test_writes_nothing(tmp_path, capsys):
    argv = setup(tmp_path, capsys, [box("Body", [0, 0, 10], [16, 6, 16]), box("Gauge", [3, 10, 0], [7, 14, 2])], controls=[GAUGE])
    state = lambda: sorted((p.name, p.read_bytes(), p.stat().st_mtime_ns) for p in tmp_path.iterdir())
    before = state()
    run(capsys, argv)
    assert state() == before


# A spec that cannot be read exits 2 with layout's message. Mutation: SpecError let through (traceback).
def test_spec_error_exits_two(tmp_path, capsys):
    code, lines = run(capsys, ["selboxes", str(tmp_path / "none.json")])
    assert code == 2 and lines[0].startswith(f"spec {tmp_path / 'none.json'}: ")


# A written plan that is not JSON exits 2 naming the file. Mutation: ValueError removed from the plan read's except
# (traceback).
def test_unreadable_plan_exits_two(tmp_path, capsys):
    argv = setup(tmp_path, capsys, [box("Body", [0, 0, 10], [16, 6, 16]), box("Gauge", [3, 10, 0], [7, 14, 2])], controls=[GAUGE])
    (tmp_path / "plan.json").write_text("{")
    code, lines = run(capsys, argv)
    assert code == 2 and lines[0].startswith(f"plan {tmp_path / 'plan.json'}: ")


# Mutation: exmods_root called outside the try (SpecError escapes instead of exit 2).
def test_no_tree_root_exits_two(capsys, tmp_path, monkeypatch):
    argv = setup(tmp_path, capsys, two_cells())
    monkeypatch.delenv("VSSHAPE_EXMODS", raising=False)
    monkeypatch.chdir(tmp_path)
    code, out = run(capsys, argv[:-2])
    assert code == 2 and out == [f"no exmod.json in or above {tmp_path}: pass --exmods DIR"]
