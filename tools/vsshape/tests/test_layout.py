import json
from pathlib import Path

import numpy as np
import pytest

from vsshape import asset, layout
from vsshape.checks import cli as check

FACE = {"north": {"texture": "#iron", "uv": [0, 0, 1, 1]}}


def box(name, frm, to, children=None):
    el = {"name": name, "from": frm, "to": to, "faces": FACE}
    if children:
        el["children"] = children
    return el


def clip(name, element, offset_x):
    keys = [{"frame": f, "elements": {element: {"offsetX": x}}} for f, x in ((0, 0), (5, offset_x), (9, 0))]
    return {"name": name, "code": name, "quantityframes": 10, "onAnimationEnd": "Repeat", "keyframes": keys}


def golden(tmp, cells, attr=None, name="golden.json"):
    offsets = [dict(zip("xyz", c[:3]), **(c[3] if len(c) > 3 else {})) for c in cells]
    attrs = {"fillerOffsets": offsets}
    (tmp / name).write_text(json.dumps({"attributesByType": {attr: attrs}} if attr else {"attributes": attrs}))
    return name


def measure(tmp, capsys, elements, animations=(), **spec):
    """Runs `layout measure` on a shape of `elements` under tmp; returns (exit code, printed text, plan or None)."""
    (tmp / "copy.json").write_text(json.dumps({"textures": {"iron": "x"}, "elements": elements,
                                               "animations": list(animations)}))
    (tmp / "spec.json").write_text(json.dumps({"copy": "copy.json", **spec}))
    (tmp / "plan.json").unlink(missing_ok=True)
    code = layout.cli(["measure", str(tmp / "spec.json"), "--out", str(tmp / "plan.json"), "--exmods", str(tmp)])
    out = capsys.readouterr().out
    return code, out, json.loads((tmp / "plan.json").read_text()) if code in (0, 1) else None


def cube_spec(tmp):
    (tmp / "copy.json").write_text(json.dumps({"textures": {"iron": "x"}, "elements": [box("A", [0, 0, 0], [16, 16, 16])]}))
    spec = tmp / "spec.json"
    spec.write_text(json.dumps({"copy": "copy.json", "out": "plan.json"}))
    return str(spec)


# Mutations: the walk stopped at the working directory (exit 2 from the folder below); VSSHAPE_EXMODS not read
# (the second tree's plan is not written).
def test_the_tree_root_is_found_from_the_working_directory(tmp_path, capsys, monkeypatch):
    tree, named, below = tmp_path / "tree", tmp_path / "named", tmp_path / "tree" / "mods" / "m"
    below.mkdir(parents=True)
    named.mkdir()
    (tree / "exmod.json").write_text("{}")
    spec = cube_spec(tree)
    cube_spec(named)
    monkeypatch.delenv("VSSHAPE_EXMODS", raising=False)
    monkeypatch.chdir(below)
    assert layout.cli(["measure", spec]) in (0, 1), capsys.readouterr().out
    assert (tree / "plan.json").is_file()
    monkeypatch.setenv("VSSHAPE_EXMODS", str(named))
    assert layout.cli(["measure", spec]) in (0, 1), capsys.readouterr().out
    assert (named / "plan.json").is_file()


# Mutations: the working directory taken as the root when no exmod.json is above it (exit 0 or 1); exmods_root left
# outside a command's try (SpecError escapes).
@pytest.mark.parametrize("command", [["measure"], ["diff"], ["stale"]])
def test_no_tree_root_is_a_bad_spec(tmp_path, capsys, monkeypatch, command):
    spec = cube_spec(tmp_path)
    monkeypatch.delenv("VSSHAPE_EXMODS", raising=False)
    monkeypatch.chdir(tmp_path)
    assert layout.cli([*command, spec]) == 2
    assert f"no exmod.json in or above {tmp_path}" in capsys.readouterr().out


# Mutation: default_out gives a path for a spec naming no out.
def test_no_out_writes_no_plan(tmp_path, capsys):
    spec = cube_spec(tmp_path)
    Path(spec).write_text(json.dumps({"copy": "copy.json"}))
    assert layout.cli(["measure", spec, "--exmods", str(tmp_path)]) in (0, 1)
    assert "wrote" not in capsys.readouterr().out
    assert sorted(p.name for p in tmp_path.iterdir()) == ["copy.json", "spec.json"]


# Mutation: measure records spec["copy"] as given (the plan names the tree's absolute path).
@pytest.mark.parametrize("copy, named", [
    ("tree/mods/m/copy.json", "mods/m/copy.json"),
    ("elsewhere/copy.json", None),
])
def test_an_absolute_copy_is_named_without_its_tree(tmp_path, capsys, copy, named):
    path = tmp_path / copy
    path.parent.mkdir(parents=True)
    path.write_text(json.dumps({"textures": {"iron": "x"}, "elements": [box("A", [0, 0, 0], [16, 16, 16])]}))
    spec, plan = tmp_path / "spec.json", tmp_path / "plan.json"
    spec.write_text(json.dumps({"copy": str(path)}))
    code = layout.cli(["measure", str(spec), "--out", str(plan), "--exmods", str(tmp_path / "tree")])
    assert code in (0, 1), capsys.readouterr().out
    assert json.loads(plan.read_text())["planned"]["copy"]["path"] == (named or str(path))


def cells(plan):
    return {tuple(c["at"]): c for c in plan["planned"]["cells"]}


def declared(plan):
    return {(e["x"], e["y"], e["z"]) for e in plan["attributes"]["fillerOffsets"]}


# The 8 cubic voxel floor. Mutation: FLOOR = 4.0 declares the 6-voxel rod; FLOOR = 9.0 leaves the 8-voxel rod out.
def test_floor_of_eight_voxels(tmp_path, capsys):
    rods = [box("Six", [22, 6, 6], [23, 7, 12]), box("Eight", [6, 6, 38], [8, 8, 40])]
    _, _, plan = measure(tmp_path, capsys, rods)
    c = cells(plan)
    assert c[(1, 0, 0)]["band"] == "conflict" and c[(1, 0, 0)]["volume"]["swept"] == 6
    assert c[(0, 0, 2)]["band"] == "solid" and c[(0, 0, 2)]["volume"]["swept"] == 8
    assert declared(plan) == {(0, 0, 2)}


# A cell is solid only with a point more than 4 voxels inside every face. Mutation: the core test dropped from
# classify (`ok and vv >= FLOOR` becomes `vv >= FLOOR`) reads the strip as solid.
def test_core_rule(tmp_path, capsys):
    strip = [box("Strip", [16, 0, 0], [32, 1, 2]), box("Block", [-16, 0, 0], [-4, 12, 12])]
    c = cells(measure(tmp_path, capsys, strip, noCollide=["Strip"])[2])
    assert (c[(1, 0, 0)]["band"], c[(1, 0, 0)]["volume"]["swept"]) == ("reach", 32)
    assert c[(-1, 0, 0)]["band"] == "solid"


# A cell holding 128 cubic voxels 3.75 deep is not claimed: only the fixpoint's reach past 4 claims a thin cell.
# Mutation: a band declaring any cell holding 64 voxels before the fixpoint (the old S = 64) claims it.
def test_shallow_cell_is_not_claimed(tmp_path, capsys):
    plan = measure(tmp_path, capsys, [box("A", [-3.75, 0, 0], [0, 4, 8.1333])], noCollide=["A"])[2]
    c = cells(plan)[(-1, 0, 0)]
    assert c["volume"]["swept"] == 128 and c["band"] == "overhang"
    assert declared(plan) == set()


# The fixpoint adds the worst reach first. Mutation: the candidate chosen by (y, z, x) alone declares the near strip
# in (1,0,0), which the far cell's box would have covered.
def test_fixpoint_adds_worst_reach_first(tmp_path, capsys):
    plan = measure(tmp_path, capsys, [box("Near", [28, 0, 0], [30, 2, 2]), box("Far", [32, 0, 0], [48, 1, 1])],
                   noCollide=["Near", "Far"])[2]
    assert declared(plan) == {(2, 0, 0)}
    assert cells(plan)[(1, 0, 0)]["band"] == "overhang"


# Reach ties go to the lower (y, z, x). Mutation: the tie broken the other way declares (1,0,1) first, and (1,0,0)
# then still reaches past 4.
def test_fixpoint_tie_goes_by_y_z_x(tmp_path, capsys):
    plan = measure(tmp_path, capsys, [box("A", [28, 0, 0], [32, 2, 4]), box("B", [28, 0, 16], [32, 2, 20])],
                   noCollide=["A", "B"])[2]
    assert declared(plan) == {(1, 0, 0)}
    assert cells(plan)[(1, 0, 1)]["band"] == "overhang"


# Cells below the floor are sunk, and the spec's floor moves the line. Mutation: `c[1] < floor` read as `c[1] < 0`.
def test_sunk_cells(tmp_path, capsys):
    pit = [box("Pit", [2, -14, 2], [14, -2, 14]), box("Body", [2, 2, 2], [14, 14, 14])]
    c = cells(measure(tmp_path, capsys, pit)[2])
    assert c[(0, -1, 0)]["sunk"] and not c[(0, 0, 0)]["sunk"]
    assert c[(0, -1, 0)]["glyph"] == "s"
    c = cells(measure(tmp_path, capsys, pit, floor=-1)[2])
    assert not c[(0, -1, 0)]["sunk"] and c[(0, -1, 0)]["glyph"] == "#"


# A golden cell with port attributes stays declared with them though nothing is drawn there; the spec's ports move
# it. Mutation: forced_of returns no cells for the golden (the port cell is dropped from the plan).
def test_forced_port_cell(tmp_path, capsys):
    g = golden(tmp_path, [(0, 0, 2, {"portFace": "w", "portNetwork": "pipe"}), (0, 1, 0)])
    body = [box("Body", [2, 2, 2], [14, 14, 14]), box("Top", [2, 18, 2], [14, 30, 14])]
    code, out, plan = measure(tmp_path, capsys, body, golden=g)
    assert {(e["x"], e["y"], e["z"]): e for e in plan["attributes"]["fillerOffsets"]}[(0, 0, 2)] == {
        "x": 0, "y": 0, "z": 2, "portFace": "w", "portNetwork": "pipe", "collisionBoxes": [], "selectionBoxes": []}
    c = cells(plan)[(0, 0, 2)]
    assert c["forced"] == ["portFace", "portNetwork"] and c["glyph"] == "P" and c["volume"]["swept"] == 0
    assert "diff: kept 1 box 1 added 0 dropped 0 ports 0" in out
    code, out, plan = measure(tmp_path, capsys, body, golden=g, ports=[{"cell": [0, 0, 3], "portFace": "e", "letter": "W"}])
    assert declared(plan) == {(0, 0, 3), (0, 1, 0)} and cells(plan)[(0, 0, 3)]["glyph"] == "W"
    rows = out.splitlines()
    assert rows[[i for i, r in enumerate(rows) if r.startswith("diff:")][0] - 1].startswith("ports (0, 0, 2)")
    assert "ports 1" in out


# A quarter turn of the frame maps (x, z) to (z, -x). Mutation: the 90 case in `north` mapped to (-z, x).
def test_quarter_turn(tmp_path, capsys):
    block = [box("Block", [18, 2, 2], [30, 14, 14])]
    assert declared(measure(tmp_path, capsys, block)[2]) == {(1, 0, 0)}
    assert declared(measure(tmp_path, capsys, block, frame={"turn": 90})[2]) == {(0, 0, -1)}
    assert declared(measure(tmp_path, capsys, block, frame={"turn": 180})[2]) == {(-1, 0, 0)}
    assert declared(measure(tmp_path, capsys, block, frame={"turn": 270})[2]) == {(0, 0, 1)}


# The anchor cell becomes the origin. Mutation: the shift in `north` added instead of subtracted.
def test_anchor_shift(tmp_path, capsys):
    shape = [box("A", [34, 2, 2], [46, 14, 14]), box("B", [50, 2, 2], [62, 14, 14])]
    assert declared(measure(tmp_path, capsys, shape, frame={"anchor": [2, 0, 0]})[2]) == {(1, 0, 0)}


# The frame check names a better turn and a better one-cell shift. Mutation: the turns comparison removed from
# frame_report (no warning for the quarter turn); the shift loop removed (no warning for the anchor).
def test_frame_warnings(tmp_path, capsys):
    g = golden(tmp_path, [(0, 0, -1)])
    block = [box("Block", [18, 2, 2], [30, 14, 14])]
    _, out, plan = measure(tmp_path, capsys, block, golden=g)
    fr = plan["planned"]["frame"]
    assert fr["turns"] == {"0": 0, "90": 1, "180": 0, "270": 0}
    assert "turn 0 matches 0 of 2, turn 90 matches 1" in fr["warning"]
    _, out, plan = measure(tmp_path, capsys, block, golden=g, frame={"turn": 90})
    assert plan["planned"]["frame"]["warning"] is None
    g = golden(tmp_path, [(1, 0, 0)])
    shape = [box("A", [34, 2, 2], [46, 14, 14]), box("B", [50, 2, 2], [62, 14, 14])]
    fr = measure(tmp_path, capsys, shape, golden=g)[2]["planned"]["frame"]
    assert "anchor [1, 0, 0] matches 1 of 2" in fr["warning"]


# A cell filled only by a swept part is declared and marked sweptOnly; a part under a moving group moves with it; the
# spec's sweep limits the poses. Mutation: poses not applied in sweep_cubes (cell absent); `moves` testing only the
# leaf's own name (child stays home); the spec's sweep ignored (cell present under sweep ["rest"]).
def test_swept_only_cell(tmp_path, capsys):
    arm = [box("Post", [2, 0, 2], [14, 2, 14]),
           box("Arm", [2, 2, 2], [14, 14, 14], [box("Hand", [0, 0, 0], [12, 12, 12])])]
    anim = [clip("swing", "Arm", 20)]
    plan = measure(tmp_path, capsys, arm, anim)[2]
    c = cells(plan)[(1, 0, 0)]
    assert c["sweptOnly"] and c["volume"] == {"rest": 0, "swept": 2304.0} and c["band"] == "solid"
    assert not cells(plan)[(0, 0, 0)]["sweptOnly"]
    assert declared(measure(tmp_path, capsys, arm, anim, sweep=["rest"])[2]) == set()


# Overlapping elements count their cubes once. Mutation: `union` without np.unique counts the overlap twice
# (80 voxels).
def test_union_counts_once(tmp_path, capsys):
    twin = [box("A", [-4, 0, 0], [0, 5, 2]), box("B", [-4, 0, 0], [0, 5, 2])]
    c = cells(measure(tmp_path, capsys, twin, noCollide=["A", "B"])[2])[(-1, 0, 0)]
    assert (c["volume"]["swept"], c["band"]) == (40, "overhang")


# An element's reach into a conflict cell is accepted up to its max, with the reason; an entry nothing needs is
# printed unused; an element the shape lacks exits 2. Mutation: the max ignored in accept_reach (the 2-voxel entry
# accepts); the unused list returning every entry.
def test_reach_entries(tmp_path, capsys):
    rod = [box("Rod", [22, 6, 6], [23, 7, 12])]
    entry = {"element": "Rod", "cell": [1, 0, 0], "max": 7, "reason": "a pin"}
    code, out, plan = measure(tmp_path, capsys, rod, reach=[entry, dict(entry, cell=[5, 0, 0], max=1)])
    c = cells(plan)[(1, 0, 0)]
    assert (c["band"], c["accepted"]) == ("overhang", "a pin")
    assert "reach: Rod [5, 0, 0] unused" in out and "unused" not in out.replace("Rod [5, 0, 0] unused", "")
    assert cells(measure(tmp_path, capsys, rod, reach=[dict(entry, max=2)])[2])[(1, 0, 0)]["band"] == "conflict"
    assert measure(tmp_path, capsys, rod, reach=[dict(entry, element="Nope")])[0] == 2


# An element a reach entry names for a cell never declares it: its voxels count neither toward the solid test nor
# toward the fixpoint's reach, while the reported volume stays 14 (the rod's 6 and the uncored band's 8) and
# the entry accepts the rod's reach of 6. Mutation: the named voxels dropped from the solid test read the cell solid;
# the fixpoint's candidate reach taken over every voxel reads a reach cell.
def test_reach_named_core_is_not_solid(tmp_path, capsys):
    shape = [box("Rod", [22, 6, 6], [23, 7, 12]), box("Band", [16, 0, 0], [20, 1, 2])]
    entry = {"element": "Rod", "cell": [1, 0, 0], "max": 7, "reason": "a pin"}
    code, out, plan = measure(tmp_path, capsys, shape, noCollide=["Rod", "Band"], reach=[entry])
    c = cells(plan)[(1, 0, 0)]
    assert (c["band"], c["accepted"], c["volume"]["swept"]) == ("overhang", "a pin", 14)
    assert "unused" not in out and (1, 0, 0) not in declared(plan)
    c = cells(measure(tmp_path, capsys, shape, noCollide=["Rod", "Band"])[2])[(1, 0, 0)]
    assert (c["band"], c["volume"]["swept"]) == ("solid", 14)


# diff exits 1 on any row but kept, and compares boxes within one 2-voxel grid step. Mutation: BOX_GRID = 0 flags
# the 0.125 shift; the exit code fixed at 0 passes the dropped golden cell.
def test_diff_command(tmp_path, capsys):
    g = golden(tmp_path, [(1, 0, 0)])
    body = [box("A", [18, 2, 2], [30, 14, 14])]
    _, _, plan = measure(tmp_path, capsys, body, golden=g)
    args = ["diff", str(tmp_path / "spec.json"), "--plan", str(tmp_path / "plan.json"), "--exmods", str(tmp_path)]
    assert layout.cli(args) == 0
    golden(tmp_path, [(1, 0, 0), (2, 0, 0)])
    assert layout.cli(args) == 1 and "dropped (2, 0, 0) volume 0.0" in capsys.readouterr().out
    golden(tmp_path, [(1, 0, 0, {"collisionBox": dict(zip(("x1", "y1", "z1", "x2", "y2", "z2"), (0, 0, 0, 1, 1, 0.5)))})])
    plan["attributes"]["fillerOffsets"][0]["collisionBoxes"] = [dict(zip(("x1", "y1", "z1", "x2", "y2", "z2"), (0, 0, 0, 1, 1, 0.625)))]
    (tmp_path / "plan.json").write_text(json.dumps(plan))
    assert layout.cli(args) == 0
    plan["attributes"]["fillerOffsets"][0]["collisionBoxes"][0]["z2"] = 0.75
    (tmp_path / "plan.json").write_text(json.dumps(plan))
    assert layout.cli(args) == 1 and "box (1, 0, 0)" in capsys.readouterr().out
    assert layout.cli(["diff", str(tmp_path / "missing.json")]) == 2


# The page row lists cells the plan and the spec's proposed grid disagree on. Mutation: proposed ignored in compare.
def test_page_row(tmp_path, capsys):
    body = [box("A", [18, 2, 2], [30, 14, 14])]
    g = golden(tmp_path, [(1, 0, 0)])
    out = measure(tmp_path, capsys, body, golden=g, proposed=[[1, 0, 0], [2, 0, 0]])[1]
    assert "page 1" in out and "page (2, 0, 0) plan False page True" in out


# stale exits 1 once the copy's bytes differ from the plan's sha256. Mutation: stale compares the recorded sha with
# itself.
def test_stale(tmp_path, capsys):
    measure(tmp_path, capsys, [box("A", [18, 2, 2], [30, 14, 14])])
    args = ["stale", str(tmp_path / "spec.json"), "--plan", str(tmp_path / "plan.json"), "--exmods", str(tmp_path)]
    assert layout.cli(args) == 0
    (tmp_path / "copy.json").write_text((tmp_path / "copy.json").read_text() + " ")
    assert layout.cli(args) == 1


# footsweep reads every box of collisionBoxes and an attributesByType entry. Mutation: golden_cells keeps only the
# first collisionBoxes entry (reach 1.00); --attr ignored (KeyError on a golden with no attributes).
def test_footsweep_golden_boxes_and_attr(tmp_path, capsys):
    shape = "tests/fixtures/checks/foot.json"
    first = dict(zip(("x1", "y1", "z1", "x2", "y2", "z2"), (0, 0, 0, 1, 1, 0.25)))
    second = dict(first, z1=0.25, z2=0.5)
    for attr, extra in ((None, []), ("*-n", ["--attr", "*-n"])):
        golden(tmp_path, [(0, 0, 1, {"collisionBoxes": [first, second]})], attr=attr)
        code = check(["footsweep", shape, "--golden", str(tmp_path / "golden.json"), *extra])
        out = capsys.readouterr().out
        assert code == 0 and "worst reach 0.00" in out
    golden(tmp_path, [(0, 0, 1, {"collisionBoxes": [first]})])
    check(["footsweep", shape, "--golden", str(tmp_path / "golden.json")])
    assert "worst reach 1.00" in capsys.readouterr().out


def boxes_of(plan, cell):
    c = cells(plan)[cell]["boxes"]
    return c if c == "full" else sorted((b["x1"], b["y1"], b["z1"], b["x2"], b["y2"], b["z2"]) for b in c)


def entry(plan, cell):
    return {(e["x"], e["y"], e["z"]): e for e in plan["attributes"]["fillerOffsets"]}[cell]


# A frame round a hole splits into boxes that leave the hole clear. Mutation: the split in `fit` removed (one
# bounding box covers the hole); FILL = 0.3 accepts the bounding box; the change-plane tie-break removed (the left
# bar is cut at x = 1 and the sides come out 3).
def test_frame_round_hole_gives_four_boxes(tmp_path, capsys):
    frame = [box("Top", [0, 0, 0], [16, 2, 16]), box("Bottom", [0, 14, 0], [16, 16, 16]),
             box("Left", [0, 2, 0], [2, 14, 16]), box("Right", [14, 2, 0], [16, 14, 16])]
    plan = measure(tmp_path, capsys, frame)[2]
    got = boxes_of(plan, (0, 0, 0))
    assert len(got) == 4 and not cells(plan)[(0, 0, 0)]["overflow"]
    assert not any(b[0] < 0.875 and b[3] > 0.125 and b[1] < 0.875 and b[4] > 0.125 for b in got)
    assert sorted(got)[0] == (0.0, 0.0, 0.0, 0.125, 1.0, 1.0)


# A slab is one box, snapped outward to the 2-voxel grid with a face within a step of the cell face going to it.
# Mutation: the cell-face snap removed from `snap` (the third slab keeps x 0.1875..0.8125); the outward snap turned
# inward (the second slab shrinks to 4..10).
def test_slab_is_one_box(tmp_path, capsys):
    plan = measure(tmp_path, capsys, [box("Slab", [0, 0, 0], [16, 6, 16])])[2]
    assert boxes_of(plan, (0, 0, 0)) == [(0.0, 0.0, 0.0, 1.0, 0.375, 1.0)]
    plan = measure(tmp_path, capsys, [box("Slab", [4, 0, 4], [11, 6, 12])])[2]
    assert boxes_of(plan, (0, 0, 0)) == [(0.25, 0.0, 0.25, 0.75, 0.375, 0.75)]
    plan = measure(tmp_path, capsys, [box("Slab", [3, 0, 3], [13, 6, 13])])[2]
    assert boxes_of(plan, (0, 0, 0)) == [(0.0, 0.0, 0.0, 1.0, 0.375, 1.0)]


# Thin elements collide and noCollide refs never do. Mutation: the thin elements left out of the collision masks in
# build (the rod gives no box); noCollide ignored (the rail gives one).
def test_thin_collides_and_nocollide_does_not(tmp_path, capsys):
    rod = measure(tmp_path, capsys, [box("Rod", [2, 2, 0], [4, 4, 16]), box("Base", [0, 0, 0], [16, 1, 1])])[2]
    assert holds(boxes_of(rod, (0, 0, 0)), (3, 3, 8)) and holds(boxes_of(rod, (0, 0, 0)), (8, 0, 0))
    plan = measure(tmp_path, capsys, [box("Rail", [0, 0, 0], [16, 6, 16])], noCollide=["Rail"])[2]
    assert boxes_of(plan, (0, 0, 0)) == []


# A fully covered cell is the full cube and writes no collisionBoxes. Mutation: FULL_SHARE = 1.01 writes a box for
# the 15 x 16 x 16 cell.
def test_ninety_percent_cell_is_full_cube(tmp_path, capsys):
    plan = measure(tmp_path, capsys, [box("Wall", [0, 0, 0], [15, 16, 16])])[2]
    assert boxes_of(plan, (0, 0, 0)) == "full" and "collisionBoxes" not in plan["planned"]["principal"]
    plan = measure(tmp_path, capsys, [box("Wall", [0, 0, 0], [12, 16, 16])])[2]
    assert boxes_of(plan, (0, 0, 0)) != "full"


def hatch(offset, leaf=(12, 12, 2)):
    keys = [{"frame": f, "elements": {"Hatch": {"offsetX": x}}} for f, x in ((0, 0), (5, offset), (9, 0))]
    clip = {"name": "swing", "code": "swing", "quantityframes": 10, "onAnimationEnd": "Repeat", "keyframes": keys}
    return [box("Wall", [0, 0, 0], [16, 16, 2]), box("Hatch", [4, 4, 0], [4 + leaf[0], 4 + leaf[1], leaf[2]])], [clip]


def framed(top):
    """A wall with a doorway 4..12 across and 0..12 up, a lintel above it, and a hatch from 4 to `top` in the doorway."""
    _, clips = hatch(4)
    return [box("WallL", [0, 0, 0], [4, 16, 2]), box("WallR", [12, 0, 0], [16, 16, 2]),
            box("Lintel", [4, 12, 0], [12, 16, 2]), box("Hatch", [4, 4, 0], [12, top, 2])], clips


DOOR = {"id": "hatch", "glyph": "D", "kind": "door", "elements": ["Hatch"], "verb": "opens the firebox",
        "shut": "rest", "open": "swing@5"}


# A door's shut box closes its opening, its open box stays out of it, and the base never covers it; a thin open leaf
# is selection only. Mutation: the opening not added to forb (a wall box covers the opening); open_boxes without the
# openings removed (the open box lands inside the opening); the thin test in apply_controls removed (openCollides
# stays true for the bar).
def test_door_shut_closes_open_clears(tmp_path, capsys):
    shape, clips = framed(12)
    plan = measure(tmp_path, capsys, shape, clips, controls=[DOOR])[2]
    d = plan["planned"]["principal"]["doors"][0]
    op = d["opening"][0]
    assert (op["x1"], op["x2"], op["z1"], op["z2"]) == (0.25, 0.75, 0.0, 1.0)

    def inside(b):
        return b["x1"] < op["x2"] and b["x2"] > op["x1"] and b["y1"] < op["y2"] and b["y2"] > op["y1"]

    assert d["shut"] and all(inside(b) for b in d["shut"])
    assert d["open"] and not any(inside(b) for b in d["open"]) and d["openCollides"] is True
    assert not any(inside(b) for b in plan["planned"]["principal"]["collisionBoxes"])
    shape, clips = hatch(4, (8, 2, 2))
    d = measure(tmp_path, capsys, shape, clips, controls=[DOOR])[2]["planned"]["principal"]["doors"][0]
    assert d["open"] and d["openCollides"] is False


# A leaf taller than its doorway overlaps the lintel above; the lintel keeps its box and the doorway stays clear.
# Mutation: the voxels other elements draw not removed from the opening (the lintel loses the box over the leaf).
def test_door_opening_leaves_the_wall_above(tmp_path, capsys):
    shape, clips = framed(14)
    plan = measure(tmp_path, capsys, shape, clips, controls=[DOOR])[2]
    boxes = plan["planned"]["principal"]["collisionBoxes"]
    assert any(b["y1"] == 0.75 and b["y2"] == 1.0 and b["x1"] <= 0.25 and b["x2"] >= 0.75 for b in boxes)
    assert not any(b["x1"] < 0.75 and b["x2"] > 0.25 and b["y1"] < 0.75 and b["y2"] > 0.25 for b in boxes)


# An element with enabled faces is drawn whether or not it has children; one without faces is not.
# Mutation: drawn() keeping only `not e.children` leaves the textured parent without a box; drawn() ignoring the
# faces boxes the faceless parent over the whole cell.
def test_parent_collides_by_its_faces(tmp_path, capsys):
    child = box("Child", [6, 6, 6], [10, 10, 10])
    wall = box("Wall", [0, 0, 0], [16, 16, 2], [child])
    boxes = measure(tmp_path, capsys, [wall])[2]["planned"]["principal"]["collisionBoxes"]
    assert any(b["x1"] == 0.0 and b["x2"] == 1.0 and b["y1"] == 0.0 and b["y2"] == 1.0 for b in boxes)
    frame = {"name": "Frame", "from": [0, 0, 0], "to": [16, 16, 16], "children": [child]}
    boxes = measure(tmp_path, capsys, [frame])[2]["planned"]["principal"]["collisionBoxes"]
    assert boxes and all(b["x1"] >= 0.375 and b["x2"] <= 0.625 for b in boxes)


WHEEL = {"id": "wheel", "glyph": "W", "elements": ["Wheel"], "verb": "turns it"}


def turning(*names):
    keys = [{"frame": f, "elements": {n: {"offsetY": r}}} for n in names for f, r in ((0, 0), (3, 1))]
    return [{"name": "t", "code": "t", "quantityframes": 4, "onAnimationEnd": "Repeat", "keyframes": keys}]


# A control's box is clipped per cell and snapped out to 1 voxel; selectionBoxes is written in each cell holding a
# control box, the control box last, whether or not the collision covers it. Mutation: `one_snap` read as `pad_snap`
# in prepare_controls (the pieces grow to 2 voxels); the `if sel` test in apply_controls removed (the cell with no
# control writes selectionBoxes).
def test_control_box_two_cells_snapped(tmp_path, capsys):
    shape = [box("Body", [0, 0, 0], [16, 16, 16]), box("Block", [16, 0, 0], [32, 16, 16]),
             box("Wheel", [15.5, 7, 7], [16.5, 8, 8])]
    plan = measure(tmp_path, capsys, shape, turning("Wheel"), controls=[WHEEL])[2]
    p = plan["planned"]
    left, right = p["principal"]["controls"][0]["box"], entry(plan, (1, 0, 0))["controls"][0]["box"]
    assert p["controls"][0]["home"] in ([0, 0, 0], [1, 0, 0])
    assert (left["x2"], right["x1"]) == (1.0, 0.0)
    assert (left["x1"], right["x2"]) == (0.9375, 0.0625) and left["y2"] - left["y1"] == 0.125
    assert "selectionBoxes" not in entry(measure(tmp_path, capsys, shape + [box("Far", [32, 0, 0], [48, 16, 16])],
                                                  turning("Wheel"), controls=[WHEEL])[2], (2, 0, 0))
    for got, ctl in ((p["principal"], left), (entry(plan, (1, 0, 0)), right)):
        assert got["selectionBoxes"][-1] == ctl and len(got["selectionBoxes"]) > 1
    plan = measure(tmp_path, capsys, [box("Post", [0, 0, 0], [16, 16, 2]), box("Wheel", [7.2, 6, 8], [7.4, 10, 9])],
                   turning("Wheel"), controls=[WHEEL])[2]
    p = plan["planned"]["principal"]
    assert len(p["selectionBoxes"]) == len(p["collisionBoxes"]) + 1
    assert (p["controls"][0]["box"]["x1"], p["controls"][0]["box"]["x2"]) == (0.4375, 0.5)


# An instrument is a control box whose elements collide by default, and two instruments side by side keep two boxes.
# Mutation: `kind == "instrument"` dropped from the `collides` default in prepare_controls (the gauges leave the
# collision); "instrument" removed from the kinds prepare_controls accepts (exit 2); the instrument sent down the door
# branch of apply_controls (`!= "door"` read `== "control"` there: no controls key is written).
def test_instruments_collide_and_keep_their_own_boxes(tmp_path, capsys):
    gauge = {"id": "g1", "glyph": "G", "kind": "instrument", "elements": ["Gauge1"], "verb": "shows the pressure"}
    twin = dict(gauge, id="g2", elements=["Gauge2"], verb="shows the temperature")
    shape = [box("Body", [0, 0, 10], [16, 6, 16]), box("Gauge1", [3, 10, 0], [7, 14, 2]), box("Gauge2", [9, 10, 0], [13, 14, 2])]
    code, out, plan = measure(tmp_path, capsys, shape, controls=[gauge, twin])
    p = plan["planned"]["principal"]
    assert code == 0 and [k["kind"] for k in plan["planned"]["controls"]] == ["instrument", "instrument"]
    one, two = (c["box"] for c in p["controls"])
    assert [c["id"] for c in p["controls"]] == ["g1", "g2"] and one["x2"] <= two["x1"]
    assert p["selectionBoxes"][-2:] == [one, two]
    assert holds(boxes_of(plan, (0, 0, 0)), (4, 12, 1)) and holds(boxes_of(plan, (0, 0, 0)), (10, 12, 1))
    plan = measure(tmp_path, capsys, shape, controls=[dict(gauge, collides=False), twin])[2]
    assert not holds(boxes_of(plan, (0, 0, 0)), (4, 12, 1)) and holds(boxes_of(plan, (0, 0, 0)), (10, 12, 1))
    plan = measure(tmp_path, capsys, shape, controls=[dict(gauge, verb=""), twin])[2]
    assert plan["planned"]["decorative"] == ["g1"] and [c["id"] for c in plan["planned"]["principal"]["controls"]] == ["g2"]


# A drawn element named like an instrument or work place that no control, door or instrument names and no
# ignoreControls entry excuses is an `interactable` row and exits 1, the plan still written; a group counts by the
# drawing below it and lists once, not again for a child named alike. Mutation: INTERACT_WORDS without "anvil" (the
# anvil is not listed); the claimed set ignored in undeclared_interactables (the thermometer is listed); the ignore
# list ignored (the die is listed); the listed-ancestor filter removed (Anvil/AnvilFace is listed too); the drawn
# test removed (the undrawn Bed group is listed).
def test_undeclared_interactables_exit_one(tmp_path, capsys):
    gauge = {"name": "PressureGauge", "from": [0, 0, 0], "to": [0, 0, 0], "children": [box("Face", [1, 1, 1], [3, 3, 2])]}
    shape = [box("Body", [0, 0, 8], [16, 16, 16]), box("Thermometer", [4, 4, 4], [6, 8, 6]), gauge,
             box("Anvil", [8, 0, 0], [12, 4, 4], [box("AnvilFace", [0, 0, 0], [2, 2, 2])]), box("Die", [0, 8, 0], [4, 12, 4]),
             {"name": "Bed", "from": [0, 0, 0], "to": [0, 0, 0]}]
    mercury = {"id": "t", "glyph": "T", "kind": "instrument", "elements": ["Thermometer"], "verb": "shows the temperature"}
    code, out, plan = measure(tmp_path, capsys, shape, controls=[mercury], ignoreControls=[{"element": "Die", "reason": "a mould"}])
    assert code == 1 and plan["planned"]["undeclared"] == ["Anvil", "PressureGauge"]
    assert "interactable Anvil:" in out and "interactable PressureGauge:" in out and "interactable Die" not in out
    code, out, plan = measure(tmp_path, capsys, shape, controls=[mercury, dict(mercury, id="g", elements=["PressureGauge"]),
                                                                  dict(mercury, id="a", elements=["Anvil"])],
                              ignoreControls=[{"element": "Die", "reason": "a mould"}])
    assert code == 0 and plan["planned"]["undeclared"] == []


# More than four boxes keep the four holding the most voxels and mark the cell overflow. Mutation: MAX_BOXES = 8.
def test_overflow_past_four(tmp_path, capsys):
    cubes = [box(f"C{i}", [x, y, z], [x + 3, y + 3, z + 3]) for i, (x, y, z) in
             enumerate([(0, 0, 0), (5, 5, 5), (10, 10, 10), (0, 10, 0), (10, 0, 10), (0, 0, 13)])]
    c = cells(measure(tmp_path, capsys, cubes)[2])[(0, 0, 0)]
    assert c["overflow"] and len(c["boxes"]) == 4


# A moving element named like a control that no control or ignoreControls entry names is listed; a decorative
# control (no verb) is listed and not boxed. Mutation: unclaimed_controls ignoring the claims (the wheel is listed);
# the ignore list ignored (the door stop is listed).
def test_unclaimed_lever_listed(tmp_path, capsys):
    shape = [box("Body", [0, 0, 0], [16, 16, 16]), box("Lever", [4, 16, 4], [6, 20, 6]),
             box("Wheel", [8, 16, 8], [10, 20, 10]), box("DoorStop", [10, 16, 4], [12, 20, 6])]
    code, out, plan = measure(tmp_path, capsys, shape, turning("Lever", "Wheel", "DoorStop"),
                              controls=[{"id": "w", "elements": ["Wheel"]}],
                              ignoreControls=[{"element": "DoorStop", "reason": "a stop"}])
    assert plan["planned"]["unclaimed"] == ["Lever"] and plan["planned"]["decorative"] == ["w"]
    assert "unclaimed Lever" in out and "decorative w" in out and plan["planned"]["controls"] == []


# A control's home cell is declared though nothing else earns it, and a door touching a cell the plan leaves
# undeclared lists it. Mutation: the forced home dropped in build (the cell is absent); touches computed over
# declared cells.
def test_control_home_declared_and_touches(tmp_path, capsys):
    shape = [box("Body", [2, 2, 2], [14, 14, 14]), box("Wheel", [20, 6, 6], [24, 10, 10])]
    plan = measure(tmp_path, capsys, shape, turning("Wheel"), controls=[WHEEL])[2]
    assert declared(plan) == {(1, 0, 0)} and cells(plan)[(1, 0, 0)]["glyph"] == "W"
    wide = {"id": "wheel", "glyph": "W", "elements": ["Wheel"], "verb": "turns it"}
    shape = [box("Body", [2, 2, 2], [14, 14, 14]), box("Wheel", [8, 6, 6], [34, 10, 10])]
    plan = measure(tmp_path, capsys, shape, turning("Wheel"), controls=[wide])[2]
    assert plan["planned"]["controls"][0]["home"] == [1, 0, 0]
    assert plan["planned"]["controls"][0]["touches"] == [[2, 0, 0]]
    assert declared(plan) == {(1, 0, 0)}


# A control's part reaching 2 voxels into the cell above claims nothing there: its box is written in its home cell past
# 0..16; the same part with no verb has no box. Mutation: the claimed set takes every reached cell (the cell above is
# declared, the box is written there).
def test_control_overhangs_a_shallow_cell(tmp_path, capsys):
    shape = [box("Body", [2, 2, 2], [14, 14, 14]), box("Wheel", [6, 12, 6], [10, 18, 10])]
    plan = measure(tmp_path, capsys, shape, turning("Wheel"), controls=[WHEEL])[2]
    assert declared(plan) == set() and cells(plan)[(0, 1, 0)]["band"] == "overhang"
    held = plan["planned"]["principal"]["controls"]
    assert {k["id"] for k in held} == {"wheel"} and max(k["box"]["y2"] for k in held) > 1
    plan = measure(tmp_path, capsys, shape, turning("Wheel"), controls=[dict(WHEEL, verb="")], noCollide=["Wheel"])[2]
    assert cells(plan)[(0, 1, 0)]["band"] == "overhang" and declared(plan) == set()


# A control reaching 0.1 or REACH voxels into a neighbour claims nothing there; one reaching past REACH with FLOOR
# volume claims it, and a thin one reaching as far (under FLOOR volume) does not. Mutation: the claimed set takes every
# reached cell (the first two stay declared); the FLOOR test dropped from handle_claims (the thin rod claims it).
@pytest.mark.parametrize("end,size,claims", [(16.1, 4, False), (20, 4, False), (21, 4, True), (21, 1, False), (30, 4, True)])
def test_control_claims_a_neighbour_only_past_the_reach(tmp_path, capsys, end, size, claims):
    shape = [box("Body", [2, 2, 2], [14, 14, 14]), box("Wheel", [6, 6, 6], [end, 6 + size, 6 + size])]
    plan = measure(tmp_path, capsys, shape, turning("Body"), controls=[WHEEL])[2]
    assert ((1, 0, 0) in declared(plan)) == claims
    assert (max(k["box"]["x2"] for k in plan["planned"]["principal"]["controls"]) > 1) != claims


# A door's shut leaf skimming a neighbour by one voxel claims nothing there, nor does a handle skimming it.
# Mutation: the box-grid depth test for doors dropped in `handle_claims` (the door claims (1,0,0)).
def test_door_rim_claims_no_cell(tmp_path, capsys):
    shape = [box("Wall", [0, 0, 0], [16, 16, 2]), box("Hatch", [4, 4, 0], [17, 8, 2])]
    plan = measure(tmp_path, capsys, shape, [clip("swing", "Hatch", -3)], controls=[DOOR])[2]
    assert declared(plan) == set() and cells(plan)[(1, 0, 0)]["band"] == "overhang"
    shape = [box("Body", [2, 2, 2], [14, 14, 14]), box("Wheel", [6, 6, 6], [17, 10, 10])]
    plan = measure(tmp_path, capsys, shape, turning("Wheel"), controls=[WHEEL])[2]
    assert (1, 0, 0) not in declared(plan)


# The overlay draws collision, selection, open and shut boxes as edge bars in the copy's own frame. Mutation:
# unnorth replaced by the identity (the turned bars land at the wrong cell).
def test_overlay_in_copy_frame(tmp_path, capsys):
    (tmp_path / "copy.json").write_text(json.dumps({"textures": {"iron": "x"}, "elements": [box("Block", [18, 2, 2], [30, 14, 14])]}))
    (tmp_path / "spec.json").write_text(json.dumps({"copy": "copy.json", "frame": {"turn": 90}}))
    args = ["measure", str(tmp_path / "spec.json"), "--out", str(tmp_path / "plan.json"),
            "--overlay", str(tmp_path / "ov.json"), "--exmods", str(tmp_path)]
    assert layout.cli(args) == 0
    ov = json.loads((tmp_path / "ov.json").read_text())
    bars = [e for e in ov["elements"] if e["name"].startswith("boxcollision")]
    assert len(bars) == 12 and ov["textures"]["boxcollision"].endswith("red")
    assert min(e["from"][0] for e in bars) == 16 and max(e["to"][0] for e in bars) == 32
    assert max(e["to"][2] for e in bars) == 16 and max(e["to"][1] for e in bars) == 16


# A fitted plan's cell without collisionBoxes is the full cube, and a golden slab there is a box row. Mutation:
# `fitted` ignored in compare (the full cube passes as kept).
def test_box_row_for_full_cube_plan(tmp_path, capsys):
    slab = dict(zip(("x1", "y1", "z1", "x2", "y2", "z2"), (0, 0, 0.5, 1, 1, 1)))
    g = golden(tmp_path, [(1, 0, 0, {"collisionBox": slab})])
    out = measure(tmp_path, capsys, [box("A", [18, 2, 2], [30, 14, 14])], golden=g)[1]
    assert "diff: kept 0 box 1 added 0 dropped 0" in out and "box (1, 0, 0) old [(0.0, 0.0, 0.5, 1.0, 1.0, 1.0)] new [(0.0, 0.0, 0.0, 1.0, 1.0, 1.0)]" in out


# A control naming no element, a door without its poses, a run the shape lacks and an ignoreControls entry without a
# reason exit 2. Mutation: the `not els` guard in prepare_controls removed (the empty control crashes); the door's
# open check removed (KeyError).
def test_bad_control_specs_exit_two(tmp_path, capsys):
    shape, clips = hatch(4)
    for extra in ({"controls": [{"id": "x", "elements": ["Nope"], "verb": "v"}]},
                  {"controls": [{k: v for k, v in DOOR.items() if k != "open"}]},
                  {"controls": [dict(DOOR, open="nosuchclip@1")]},
                  {"controls": [{"id": "x", "elements": ["Hatch"], "verb": "v", "kind": "lid", "open": "rest", "shut": "rest"}]},
                  {"ignoreControls": [{"element": "Hatch"}]}):
        assert measure(tmp_path, capsys, shape, clips, **extra)[0] == 2


def mask_of(*cubes):
    m = np.zeros((16, 16, 16), bool)
    for lo, hi in cubes:
        m[lo[0]:hi[0], lo[1]:hi[1], lo[2]:hi[2]] = True
    return m


# Past four fragments, `fit` joins them down to four boxes that cover every kept voxel, not the four largest.
# Mutation: the join loop in `fit` replaced by `frags = frags[:MAX_BOXES]` (the smallest cubes lose their boxes).
def test_overflow_joins_boxes_to_cover(tmp_path, capsys):
    cubes = [box(f"C{i}", [x, y, z], [x + 3, y + 3, z + 3]) for i, (x, y, z) in
             enumerate([(0, 0, 0), (5, 5, 5), (10, 10, 10), (0, 10, 0), (10, 0, 10), (0, 0, 13)])]
    plan = measure(tmp_path, capsys, cubes)[2]
    got = boxes_of(plan, (0, 0, 0))
    assert cells(plan)[(0, 0, 0)]["overflow"] and len(got) <= 4
    for i, (x, y, z) in enumerate([(0, 0, 0), (5, 5, 5), (10, 10, 10), (0, 10, 0), (10, 0, 10), (0, 0, 13)]):
        assert any(b[0] <= x / 16 and b[1] <= y / 16 and b[2] <= z / 16 and b[3] >= (x + 3) / 16 and b[4] >= (y + 3) / 16
                   and b[5] >= (z + 3) / 16 for b in got), f"C{i} uncovered"


# A cell with a door-opening voxel keeps up to eight boxes; one without joins down to four. Mutation: the door cap in
# `fit` set to MAX_BOXES (the six boxes join to four); the cap set to MAX_BOXES_DOOR for every cell (the plain cell
# keeps six).
SIX = [((x, y, z), (x + 3, y + 3, z + 3)) for x, y, z in [(0, 0, 0), (5, 5, 5), (10, 10, 10), (0, 10, 0), (10, 0, 10), (0, 0, 13)]]


def test_door_cell_keeps_eight_boxes():
    opening = np.zeros((16, 16, 16), bool)
    opening[7, 13, 7] = True
    boxes, over = layout.fit(mask_of(*SIX), opening)
    assert not over and boxes == sorted(SIX)


def test_plain_cell_joins_to_four():
    boxes, over = layout.fit(mask_of(*SIX), np.zeros((16, 16, 16), bool))
    assert over and len(boxes) == 4


# A door cell whose eight boxes leave colliding voxels uncovered takes up to sixteen; one that eight cover stays at
# eight. Mutation: the escalation in `cell_fit` removed (the cell stays at 8 and a cube stays uncovered).
def test_door_cell_escalates_to_sixteen_when_eight_leave_voxels():
    cubes = [((x, y, 0), (x + 2, y + 2, 2)) for x in (0, 4, 8, 12) for y in (0, 4, 8)]
    mask = mask_of(*cubes)
    boxes, over, cap = layout.cell_fit(mask, ~mask)
    cover = np.zeros((16, 16, 16), bool)
    for b in boxes:
        cover[layout.slices(b)] = True
    assert cap == 16 and 8 < len(boxes) <= 16 and not (mask & ~cover).any()


def test_door_cell_covered_by_eight_stays_at_eight():
    opening = np.zeros((16, 16, 16), bool)
    opening[7, 13, 7] = True
    boxes, over, cap = layout.cell_fit(mask_of(*SIX), opening)
    assert cap == 8 and len(boxes) <= 8 and not over


# The plan names the cap each cell had and the overflow line prints it. Mutation: the cap in `build` fixed at
# MAX_BOXES (the door cell reports 4); the line printing MAX_BOXES (the line names 4 for a cell capped at 8).
def test_plan_names_the_cell_cap(tmp_path, capsys):
    shape, clips = framed(12)
    plan = measure(tmp_path, capsys, shape, clips, controls=[DOOR])[2]
    assert cells(plan)[(0, 0, 0)]["maxBoxes"] == 8
    cubes = [box(f"C{i}", list(lo), list(hi)) for i, (lo, hi) in enumerate(SIX)]
    code, out, plan = measure(tmp_path, capsys, cubes)
    assert cells(plan)[(0, 0, 0)]["maxBoxes"] == 4 and "more than 4 boxes fit, joined down to 4" in out


# When every join of two boxes would cover a forbidden voxel, the box holding the fewest drawn voxels is dropped.
# Mutation: the fallback branch in `fit` replaced by `break` (nine boxes remain).
def test_overflow_drops_smallest_when_joins_cover_forbidden():
    cubes = [((x, 0, z), (x + 2, 4, z + 4)) for z in (0, 6) for x in (0, 3, 6, 9)] + [((12, 0, 0), (14, 3, 4))]
    mask = mask_of(*cubes)
    boxes, over = layout.fit(mask, ~mask)
    assert over and boxes == sorted(cubes[:8])


# Boxes another holds are dropped, before and after the snap. Mutation: nested_out removed from `cell_boxes` (the
# inner box stays beside the outer); the containment test in `contains` flipped (the outer box is dropped).
def test_nested_boxes_dropped_after_snap(monkeypatch):
    monkeypatch.setattr(layout, "fit", lambda mask, forb, cap=None, fill=None: ([((1, 0, 0), (7, 7, 16)), ((4, 0, 0), (6, 8, 16))], False))
    boxes, _ = layout.cell_boxes(mask_of(((1, 0, 0), (7, 7, 16))), np.zeros((16, 16, 16), bool))
    assert boxes == [((0, 0, 0), (8, 8, 16))]
    assert layout.nested_out([((0, 0, 0), (4, 4, 4)), ((0, 0, 0), (4, 4, 4)), ((1, 1, 1), (2, 2, 2))]) == [((0, 0, 0), (4, 4, 4))]


def straddle():
    shape = [box("Wall", [0, 0, 0], [16, 16, 2]), box("Hatch", [5, 5, 15], [10, 10, 18])]
    return shape, [clip("swing", "Hatch", 1)]


# A door's or control's `home` key names its home cell where the larger share would pick another. Mutation:
# `home_key` returning None (the leaf's larger share picks (0, 0, 1)); the cell the leaf reaches stays claimed.
def test_home_key_names_the_cell(tmp_path, capsys):
    shape, clips = straddle()
    door = {"id": "hatch", "glyph": "D", "kind": "door", "elements": ["Hatch"], "verb": "opens", "shut": "rest", "open": "swing@5"}
    plan = measure(tmp_path, capsys, shape, clips, controls=[door])[2]
    assert plan["planned"]["controls"][0]["home"] == [0, 0, 1] and (0, 0, 1) in declared(plan)
    plan = measure(tmp_path, capsys, shape, clips, controls=[dict(door, home=[0, 0, 0])])[2]
    assert plan["planned"]["controls"][0]["home"] == [0, 0, 0] and (0, 0, 1) in declared(plan)
    assert measure(tmp_path, capsys, shape, clips, controls=[dict(door, home=[0, 0])])[0] == 2


# A door claims its shut pieces; its open leaf skimming a neighbour 3 voxels claims nothing there and the cell is
# still listed as touched. Mutation: the door's open span added to the claimed cells in build (the cell is declared).
def test_door_open_pose_claims_nothing_shallow(tmp_path, capsys):
    shape = [box("Wall", [0, 0, 0], [16, 16, 2]), box("Hatch", [4, 4, 0], [8, 8, 2])]
    plan = measure(tmp_path, capsys, shape, [clip("swing", "Hatch", 11)], controls=[DOOR])[2]
    assert declared(plan) == set() and cells(plan)[(1, 0, 0)]["band"] == "overhang"
    assert plan["planned"]["controls"][0]["touches"] == [[1, 0, 0]]


# `claim` declares a shallow cell whatever collides there. Mutation: `wanted` left out of the classify argument in
# build (the claimed cell is not declared).
def test_claim_declares_a_shallow_cell(tmp_path, capsys):
    shape = [box("Body", [2, 2, 2], [14, 14, 14]), box("Skim", [16, 2, 2], [19, 10, 10])]
    assert declared(measure(tmp_path, capsys, shape, noCollide=["Skim"])[2]) == set()
    plan = measure(tmp_path, capsys, shape, claim=[[1, 0, 0]], noCollide=["Skim"])[2]
    assert declared(plan) == {(1, 0, 0)} and cells(plan)[(1, 0, 0)]["boxes"] == []
    assert measure(tmp_path, capsys, shape, claim=[[3, 0, 0]])[0] == 2
    assert measure(tmp_path, capsys, shape, claim=[[1, 0, 0]], host=[[1, 0, 0]])[0] == 2


# A cell holding colliding voxels and at least FLOOR voxels of drawing is declared and boxed though it only overhangs,
# a thin element and a fragment under 8 voxels included; a cell under FLOOR cannot be declared, and its voxels exit 1
# with a row naming the cell and the element, the plan still written. Mutation: `held` left out of the classify
# argument in build (the skim cell is not declared and exits 1); the FLOOR test removed from `held` (the 4-voxel pin
# cell is declared).
def test_colliding_overhang_is_claimed_and_tiny_cell_exits_one(tmp_path, capsys):
    shape = [box("Body", [2, 2, 2], [14, 14, 14]), box("Skim", [16, 2, 2], [19, 10, 10]), box("Rod", [32, 0, 0], [48, 1, 2]),
             box("Frag", [-3, 0, 0], [0, 1, 3])]
    code, out, plan = measure(tmp_path, capsys, shape)
    assert code == 0 and declared(plan) == {(1, 0, 0), (2, 0, 0), (-1, 0, 0)}
    assert holds(boxes_of(plan, (1, 0, 0)), (1, 5, 5)) and holds(boxes_of(plan, (2, 0, 0)), (8, 0, 1))
    assert boxes_of(plan, (-1, 0, 0)) == [(0.75, 0.0, 0.0, 1.0, 0.125, 0.25)]
    code, out, plan = measure(tmp_path, capsys, [shape[0], box("Pin", [16, 2, 2], [17, 3, 6])])
    c = cells(plan)[(1, 0, 0)]
    assert code == 1 and declared(plan) == set() and (c["uncovered"], c["uncoveredBy"]) == (4, ["Pin"])
    assert "uncovered (1, 0, 0): 4 colliding voxels no box holds: Pin" in out


# A declared cell whose fitted boxes miss a colliding voxel exits 1 with the voxels counted; a door cell counts none
# for its opening. Mutation: `& ~cover` removed from `bare_vox` (the covered cells count their voxels); the declared-cell
# loop's `bare_vox[c]` left out (the dropped boxes go unseen).
def test_declared_cell_voxel_no_box_holds_exits_one(tmp_path, capsys, monkeypatch):
    shape = [box("Slab", [0, 0, 0], [16, 6, 16])]
    assert measure(tmp_path, capsys, shape)[0] == 0
    real = layout.cell_boxes
    monkeypatch.setattr(layout, "cell_boxes", lambda mask, forb, cap=None: ([], False))
    code, out, plan = measure(tmp_path, capsys, shape)
    assert code == 1 and cells(plan)[(0, 0, 0)]["uncovered"] == 1536 and cells(plan)[(0, 0, 0)]["uncoveredBy"] == ["Slab"]
    monkeypatch.setattr(layout, "cell_boxes", real)
    framed_shape, clips = framed(12)
    code, _, plan = measure(tmp_path, capsys, framed_shape, clips, controls=[DOOR])
    assert code == 0 and cells(plan)[(0, 0, 0)]["uncovered"] == 0


# One port entry carries several faces, and entries for one cell join theirs. Mutation: `forced_of` keeping the
# last face only (the list entry and the joined entries both lose "n").
def test_port_entry_with_several_faces(tmp_path, capsys):
    body = [box("Body", [2, 2, 2], [14, 14, 14])]
    plan = measure(tmp_path, capsys, body, ports=[{"cell": [0, 1, 0], "portFace": ["n", "u"], "letter": "S"}])[2]
    assert entry(plan, (0, 1, 0))["portFace"] == ["n", "u"] and cells(plan)[(0, 1, 0)]["glyph"] == "S"
    plan = measure(tmp_path, capsys, body, ports=[{"cell": [0, 1, 0], "portFace": "n", "portNetwork": "steam"},
                                                  {"cell": [0, 1, 0], "portFace": "u", "letter": "S"}])[2]
    assert entry(plan, (0, 1, 0))["portFace"] == ["n", "u"] and entry(plan, (0, 1, 0))["portNetwork"] == "steam"
    plan = measure(tmp_path, capsys, body, ports=[{"cell": [0, 1, 0], "portFace": "n"}])[2]
    assert entry(plan, (0, 1, 0))["portFace"] == "n"


# A golden with no `attributes`, or none with fillerOffsets, declares no fillers. Mutation: `filler_offsets` indexing
# data["attributes"] and block["fillerOffsets"] again (exit 2).
def test_golden_without_attributes_declares_none(tmp_path, capsys):
    body = [box("Body", [2, 2, 2], [14, 14, 14])]
    for text in ({"code": "single"}, {"attributes": {"other": 1}}):
        (tmp_path / "bare.json").write_text(json.dumps(text))
        code, out, plan = measure(tmp_path, capsys, body, golden="bare.json")
        assert code == 0 and "diff: kept 0 box 0 added 0 dropped 0" in out


# Host cells are measured and reported, and never declared, written or counted as added. Mutation: `decl -= hosted`
# removed (the cell is declared and added); the clash guard removed (the principal can be hosted).
def test_host_cells_are_not_declared(tmp_path, capsys):
    two = [box("Body", [2, 2, 2], [14, 14, 14]), box("Sub", [18, 2, 2], [30, 14, 14])]
    g = golden(tmp_path, [])
    code, out, plan = measure(tmp_path, capsys, two, golden=g, host=[[1, 0, 0]])
    assert declared(plan) == set() and "added 0" in out and "host (1, 0, 0)" in out
    c = cells(plan)[(1, 0, 0)]
    assert c["hosted"] and c["glyph"] == "h" and c["boxes"] and c["band"] == "host"
    assert declared(measure(tmp_path, capsys, two)[2]) == {(1, 0, 0)}
    assert measure(tmp_path, capsys, two, host=[[0, 0, 0]])[0] == 2
    assert measure(tmp_path, capsys, two, host=[[1, 0, 0]], ports=[{"cell": [1, 0, 0], "letter": "P"}])[0] == 2


# A reserved cell is declared with its glyph and no box, drawn in or not. Mutation: the `reserved` box reset removed
# (the drawn cell gets a box); the reserved cells dropped from `forced` (the empty cell is absent).
def test_reserved_cell_declared_without_box(tmp_path, capsys):
    two = [box("Body", [2, 2, 2], [14, 14, 14]), box("Sub", [18, 2, 2], [30, 14, 14])]
    plan = measure(tmp_path, capsys, two, reserved=[{"cell": [1, 0, 0], "glyph": "c"}, {"cell": [0, 0, 3], "glyph": "f"}])[2]
    assert entry(plan, (1, 0, 0))["collisionBoxes"] == [] and entry(plan, (0, 0, 3))["collisionBoxes"] == []
    assert cells(plan)[(1, 0, 0)]["glyph"] == "c" and cells(plan)[(0, 0, 3)]["glyph"] == "f"
    assert measure(tmp_path, capsys, two, reserved=[{"cell": [1, 0, 0]}])[0] == 2


def holds(boxes, voxel):
    """True when one of `boxes` (cell fractions) holds the voxel (x, y, z) of the cell."""
    return any(b[0] * 16 <= voxel[0] < b[3] * 16 and b[1] * 16 <= voxel[1] < b[4] * 16 and b[2] * 16 <= voxel[2] < b[5] * 16
               for b in boxes)


SPOTS = [(0, 0, 0), (5, 5, 5), (10, 10, 10), (0, 10, 0), (10, 0, 10), (0, 0, 13)]


def spotted():
    cubes = [box(f"C{i}", [x, y, z], [x + 3, y + 3, z + 3]) for i, (x, y, z) in enumerate(SPOTS)]
    return cubes + [box("Wheel", [3.5, 3.5, 3.5], [4.5, 4.5, 4.5])]


# The collision fit ignores the control box, so it gives the boxes the shape gives without the control; the selection
# fit keeps the control box clear. Mutation: `| gaps[c]` removed from the selection `cell_boxes` call in build (the join
# of the first two cubes covers voxel (3, 3, 3) of the selection boxes); `| gaps[c]` added to the collision
# `cell_boxes` call (the joins avoid the control box and the boxes differ from the shape without it).
def test_control_box_stays_out_of_selection_not_collision(tmp_path, capsys):
    plan = measure(tmp_path, capsys, spotted(), turning("Wheel"), controls=[WHEEL])[2]
    p = plan["planned"]["principal"]
    got = boxes_of(plan, (0, 0, 0))
    assert cells(plan)[(0, 0, 0)]["overflow"] and len(got) <= 4
    bare = measure(tmp_path, capsys, spotted(), noCollide=["Wheel"])[2]
    assert got == boxes_of(bare, (0, 0, 0)) and holds(got, (3, 3, 3))
    ctl = p["controls"][0]["box"]
    base = [(b["x1"], b["y1"], b["z1"], b["x2"], b["y2"], b["z2"]) for b in p["selectionBoxes"][:-1]]
    assert p["selectionBoxes"][-1] == ctl and len(base) <= 4
    assert not any(holds(base, (x, y, z)) for x in (3, 4) for y in (3, 4) for z in (3, 4))


# A control marked `collides` keeps its collision and gets its control box; unmarked, its voxels leave the collision.
# Mutation: the `collides` test in prepare_controls removed (the table's voxels leave the collision).
def test_colliding_control_keeps_collision(tmp_path, capsys):
    shape = [box("Body", [2, 0, 2], [14, 6, 14]), box("Table", [2, 6, 2], [14, 8, 14])]
    table = {"id": "table", "glyph": "T", "elements": ["Table"], "verb": "takes the work piece", "collides": True}
    plan = measure(tmp_path, capsys, shape, controls=[table])[2]
    assert holds(boxes_of(plan, (0, 0, 0)), (7, 7, 7))
    assert plan["planned"]["principal"]["controls"][0]["id"] == "table"
    plain = measure(tmp_path, capsys, shape, controls=[{k: v for k, v in table.items() if k != "collides"}])[2]
    assert not holds(boxes_of(plain, (0, 0, 0)), (7, 7, 7))


def walled(*extra):
    """A hollow body of four 2-voxel walls round a 12 x 12 yard, the west one the door's cover, with `extra` inside."""
    return [box("Cover", [0, 0, 6], [2, 16, 10]), box("North", [2, 0, 0], [16, 16, 2]), box("Far", [14, 0, 2], [16, 16, 16]),
            box("South", [2, 0, 14], [14, 16, 16]), *extra]


COVER = {"id": "cover", "glyph": "D", "kind": "door", "elements": ["Cover"], "verb": "lifts the cover",
         "shut": "rest", "open": "swing@5"}


def lifting(name):
    keys = [{"frame": f, "elements": {name: {"offsetY": y}}} for f, y in ((0, 0), (5, 14), (9, 0))]
    return [{"name": "swing", "code": "swing", "quantityframes": 10, "onAnimationEnd": "Repeat", "keyframes": keys}]


def opening_of(plan):
    o = plan["planned"]["principal"]["doors"][0]["opening"][0]
    return tuple(o[k] for k in ("x1", "x2", "y1", "y2", "z1", "z2"))


# A door's opening runs from the leaf along its thin axis to the first kept voxel: a block deeper in the body ends it,
# a part swept behind the cover ends it and keeps its box. Mutation: the walk in `door_openings` replaced by the whole
# cell (0..16 on the thin axis: the opening reaches x 1.0 in the first case); the swept part left out of the stop
# masks (the opening reaches x 1.0 in the second case and the part loses its box).
def test_door_opening_stops_at_the_first_kept_voxel(tmp_path, capsys):
    body = walled(box("Block", [8, 0, 6], [12, 16, 10]))
    plan = measure(tmp_path, capsys, body, lifting("Absent"), controls=[COVER])[2]
    assert opening_of(plan) == (0.0, 0.5, 0.0, 1.0, 0.375, 0.625)
    ram = box("Ram", [6, 0, 6], [10, 16, 10])
    plan = measure(tmp_path, capsys, walled(ram), lifting("Ram"), controls=[COVER])[2]
    assert opening_of(plan) == (0.0, 0.375, 0.0, 1.0, 0.375, 0.625)
    assert any(b["x1"] <= 0.375 and b["x2"] >= 0.625 for b in plan["planned"]["principal"]["collisionBoxes"])
    mid = [box("Cover", [8, 0, 6], [10, 16, 10]), box("West", [2, 0, 6], [4, 16, 10]), box("East", [12, 0, 6], [14, 16, 10])]
    assert opening_of(measure(tmp_path, capsys, mid, lifting("Absent"), controls=[COVER])[2]) == (0.25, 0.75, 0.0, 1.0, 0.375, 0.625)


LEVER = {"id": "lever", "glyph": "L", "kind": "control", "elements": ["Lever"], "verb": "turns it"}


def sinking(name, drop):
    keys = [{"frame": f, "elements": {name: {"offsetY": y}}} for f, y in ((0, 0), (5, -drop), (9, 0))]
    return [{"name": "swing", "code": "swing", "quantityframes": 10, "onAnimationEnd": "Repeat", "keyframes": keys}]


# A oneCell block keeps a control's box past the cell: the lever rests at y 8..10 and sweeps to 22..24, its box runs to
# 24 voxels (1.5 of the cell) and no second cell is declared. Mutation: pad_snap clipping the piece to the cell
# (`cell=not one` read as `cell=True`: the box stops at 1.0); the fixpoint run under one (`while not one` read as
# `while True`: the cell above is declared).
def test_one_cell_control_box_reaches_past_the_cell(tmp_path, capsys):
    shape = [box("Body", [2, 0, 2], [14, 8, 14]), box("Lever", [7, 8, 7], [9, 10, 9])]
    code, _, plan = measure(tmp_path, capsys, shape, lifting("Lever"), controls=[LEVER], oneCell=True)
    assert code == 0 and declared(plan) == set()
    assert plan["planned"]["principal"]["controls"][0]["box"]["y2"] == 1.5
    assert plan["planned"]["controls"][0]["touches"] == []


# Drawing above the cell is boxed in the principal, and the cell above stays undeclared: a mast 5 voxels clear of the
# cell is a fixpoint candidate (volume and reach) and a cored cell. Mutations: the fixpoint run under one (`while True`),
# the cored test under one (`and not one` dropped), the conflict band under one (`and not one` dropped: the cell reads
# conflict), the place helper read as kept_masks (the cell above is held and declared), snap's far face at the cell
# (`top` left out: the mast's top voxels fall in no box and measure exits 1).
def test_one_cell_drawing_above_is_boxed_in_the_principal(tmp_path, capsys):
    shape = [box("Body", [2, 0, 2], [14, 8, 14]), box("Mast", [6, 21, 6], [10, 29, 10])]
    code, _, plan = measure(tmp_path, capsys, shape, oneCell=True)
    assert code == 0 and declared(plan) == set()
    assert holds(boxes_of(plan, (0, 0, 0)), (8, 25, 8))
    above = cells(plan)[(0, 1, 0)]
    assert above["band"] == "overhang" and above["boxes"] is None


# The block's box extends below the cell too: a foot drawn under y 0 is boxed, and a lever sinking to y -4 keeps its
# box there. Mutation: the drawing's low corner left out of `one_space` (the origin stays at 0 and the foot's voxels
# land in the wrong rows).
def test_one_cell_box_reaches_below_the_cell(tmp_path, capsys):
    shape = [box("Body", [2, 4, 2], [8, 12, 14]), box("Foot", [2, -6, 2], [8, 0, 14]), box("Lever", [10, 2, 7], [12, 4, 9])]
    code, _, plan = measure(tmp_path, capsys, shape, sinking("Lever", 6), controls=[LEVER], oneCell=True)
    assert code == 0 and declared(plan) == set()
    assert holds(boxes_of(plan, (0, 0, 0)), (5, -5, 8))
    assert plan["planned"]["principal"]["controls"][0]["box"]["y1"] == -0.25


# A oneCell spec refuses the keys that name another cell, a door control, and a home outside (0, 0, 0), each with an
# input only that check rejects. Mutations: the other-cell check removed (the claim declares the cell above and exits
# 0); the door check removed (the door builds and exits 0); the home check removed (the home cell above is declared).
def test_one_cell_refuses_other_cells_doors_and_homes(tmp_path, capsys):
    shape = [box("Body", [2, 0, 2], [14, 8, 14]), box("Lever", [7, 8, 7], [9, 10, 9])]
    code, out, _ = measure(tmp_path, capsys, shape, lifting("Lever"), controls=[LEVER], oneCell=True, claim=[[0, 1, 0]])
    assert code == 2 and "oneCell" in out
    code, out, _ = measure(tmp_path, capsys, shape, lifting("Lever"), controls=[{**LEVER, "home": [0, 1, 0]}], oneCell=True)
    assert code == 2 and "home" in out
    code, out, _ = measure(tmp_path, capsys, walled(), lifting("Cover"), controls=[COVER], oneCell=True)
    assert code == 2 and "door" in out


# A oneCell column filling its cell and the cell above is one box, never the full cube (the full cube is for the 16 cell
# alone). Mutation: the 16-cube test dropped from `cell_boxes` (the column reads as the full cube: no collisionBoxes).
def test_one_cell_column_is_boxed_not_full(tmp_path, capsys):
    plan = measure(tmp_path, capsys, [box("Column", [0, 0, 0], [16, 30, 16])], oneCell=True)[2]
    assert boxes_of(plan, (0, 0, 0)) == [(0.0, 0.0, 0.0, 1.0, 1.875, 1.0)]


def one_plan(plan):
    return plan["planned"]["oneCell"]


def extent(b):
    return tuple(b[k] * 16 for k in ("x1", "y1", "z1", "x2", "y2", "z2"))


def lever_with(*extra, name="Lever", frm=(7, 2, 7), to=(9, 8, 9)):
    return [box("Body", [2, 0, 2], [14, 2, 14]), box(name, list(frm), list(to)), *extra]


def ctl(cid, element, **kw):
    return {"id": cid, "glyph": cid[0].upper(), "kind": "control", "elements": [element], "verb": "turns it", **kw}


# A oneCell block's collision takes a rod under half a voxel across, voxel-exact: the 0.5 x 0.5 rod is held by a box of
# its own voxel column, the voxels beside it free. Mutations: `thin_leaves` returning the empty set (the rod is in no
# collision box); ONE_CUBES = 4 (the same).
def test_one_cell_collision_takes_thin_rods_voxel_exact(tmp_path, capsys):
    shape = [box("Body", [2, 0, 2], [14, 6, 14]), box("Rod", [7, 6, 7], [7.5, 14, 7.5])]
    code, _, plan = measure(tmp_path, capsys, shape, oneCell=True)
    assert code == 0
    held = [extent(b["box"]) for b in one_plan(plan)["collision"]]
    inside = lambda v: any(all(b[k] <= v[k] < b[k + 3] for k in range(3)) for b in held)
    assert inside((7, 13, 7)) and not any(inside(v) for v in ((6, 13, 7), (8, 13, 7), (7, 13, 6), (7, 13, 8)))


# More than 4 collision boxes are allowed (five posts are five boxes) and a box holds at most 30% air: a hollow square
# of walls is split rather than boxed whole, and its yard is not held. Mutations: ONE_MAX_BOXES = 4 (the five posts need
# 5 boxes and the measure exits 1); ONE_FILL = 0.2 (the ring is one box with 0.45 air and the yard is held).
def test_one_cell_collision_bound_and_air_share(tmp_path, capsys):
    posts = [box(f"Post{i}", [2 + 3 * i, 0, 2], [3 + 3 * i, 6, 3]) for i in range(5)]
    code, _, plan = measure(tmp_path, capsys, posts, oneCell=True)
    assert code == 0 and len(one_plan(plan)["collision"]) == 5
    ring = [box("N", [2, 0, 2], [14, 6, 4]), box("S", [2, 0, 12], [14, 6, 14]), box("W", [2, 0, 4], [4, 6, 12]),
            box("E", [12, 0, 4], [14, 6, 12])]
    code, _, plan = measure(tmp_path, capsys, ring, oneCell=True)
    assert code == 0
    coll = one_plan(plan)["collision"]
    assert len(coll) > 1 and all(c["air"] <= 0.3 for c in coll)
    assert not holds([(b["x1"], b["y1"], b["z1"], b["x2"], b["y2"], b["z2"]) for b in (c["box"] for c in coll)], (8, 3, 8))


# More boxes than the bound fail the measure naming the count. Mutation: the bound check removed from `one_report`
# (exit 0).
def test_one_cell_collision_over_the_bound_exits_1(tmp_path, capsys, monkeypatch):
    monkeypatch.setattr(layout, "ONE_MAX_BOXES", 1)
    posts = [box(f"Post{i}", [2 + 4 * i, 0, 2], [3 + 4 * i, 6, 3]) for i in range(2)]
    code, out, _ = measure(tmp_path, capsys, posts, oneCell=True)
    assert code == 1 and "collision needs 2 boxes, over 1" in out


# A control's box is its part over its sweep snapped to a voxel, and the base boxes round it clear: no two selection
# boxes overlap. Mutations: the base fitted without the control boxes
# forbidden (`base_boxes(mask & ~gaps[c], gaps[c])` read as `base_boxes(mask, gaps[c] & False)`: a base box holds the
# lever and the measure exits 1 on the overlap); ONE_GRID = 2 (the lever box is (6, 2, 6)-(10, 8, 10)).
def test_one_cell_selection_boxes_do_not_overlap(tmp_path, capsys):
    code, out, plan = measure(tmp_path, capsys, lever_with(), controls=[ctl("lever", "Lever", collides=True)], oneCell=True)
    assert code == 0, out
    sel = one_plan(plan)["selection"]
    lever = next(s for s in sel if s["id"] == "lever")
    assert extent(lever["box"]) == (7, 2, 7, 9, 8, 9)
    boxes = [extent(s["box"]) for s in sel]
    assert len(boxes) > 1
    for i, a in enumerate(boxes):
        for b in boxes[i + 1:]:
            assert not all(min(a[k + 3], b[k + 3]) - max(a[k], b[k]) > 0 for k in range(3))


# Two controls whose boxes overlap and whose drawn voxels share some are nested by design, the plan failing with both
# named; a gap of 0.2 voxel between parts that 1-voxel snapping closes is kept by the 0.25 snap. Mutations: `shared_cells`
# returning a count of 0 (the first case exits 0 with a takes-in message); `fine_snap` not called (the second case exits 1).
def test_one_cell_overlapping_controls_fail_and_a_small_gap_is_kept(tmp_path, capsys):
    both = [box("Body", [2, 0, 2], [14, 2, 14]), box("A", [7, 4, 7], [9, 10, 9]), box("B", [8, 6, 8], [10, 12, 10])]
    code, out, _ = measure(tmp_path, capsys, both, controls=[ctl("a", "A"), ctl("b", "B")], oneCell=True)
    assert code == 1 and "a and b are nested by design: their drawn voxels share 4 voxels, a by A and b by B" in out
    close = [box("Body", [2, 0, 2], [14, 2, 14]), box("A", [7.4, 13.4, 7.4], [8.6, 17.4, 8.6]), box("B", [6, 11.4, 6], [10, 13.2, 10])]
    code, out, plan = measure(tmp_path, capsys, close, controls=[ctl("a", "A"), ctl("b", "B")], oneCell=True)
    assert code == 0, out
    sel = {s["id"]: extent(s["box"]) for s in one_plan(plan)["selection"]}
    assert sel["a"][1] == 13.25 and sel["b"][4] == 13.25


# A control passes when its top face or one side face is under half hidden: a lever roofed over but open at the sides
# passes, one walled on every side but open above passes, one with a roof and walls on every side fails naming the
# faces. The closed lever's six base boxes are measured under a cap of six. Mutations: the test in `reach_failures` read
# as `or` of the two hidden tests (the roofed lever exits 1); as top-only (the walled lever exits 1); the failure
# removed (the closed lever exits 0).
def test_one_cell_hidden_control_fails_only_when_every_face_is(tmp_path, capsys, monkeypatch):
    code, out, _ = measure(tmp_path, capsys, lever_with(), controls=[ctl("lever", "Lever")], oneCell=True)
    assert code == 0, out
    roof = lever_with(box("Roof", [4, 10, 4], [12, 12, 12]), to=(9, 6, 9))
    code, out, plan = measure(tmp_path, capsys, roof, controls=[ctl("lever", "Lever")], oneCell=True)
    assert code == 0, out
    walls = lever_with(box("W", [5, 2, 5], [6, 12, 11]), box("E", [10, 2, 5], [11, 12, 11]),
                       box("N", [6, 2, 5], [10, 12, 6]), box("S", [6, 2, 10], [10, 12, 11]))
    code, out, _ = measure(tmp_path, capsys, walls, controls=[ctl("lever", "Lever")], oneCell=True)
    assert code == 0, out
    closed = lever_with(box("Roof", [4, 10, 4], [12, 12, 12]), *walls[2:], to=(9, 6, 9))
    monkeypatch.setattr(layout, "MAX_BOXES", 6)
    code, out, _ = measure(tmp_path, capsys, closed, controls=[ctl("lever", "Lever")], oneCell=True)
    assert code == 1 and "lever " in out and "cannot be reached from above or a side" in out


def holds_any(plan, v):
    return any(all(extent(s["box"])[k] <= v[k] < extent(s["box"])[k + 3] for k in range(3)) for s in one_plan(plan)["selection"])


# Base selection boxes number at most ONE_BASE_BOXES, never overlap a control box or each other, and stay inside the
# drawing's bounds; a bound of 2 on a plate round a lever keeps the two fullest and counts what is left out.
# Mutations: the `[:ONE_BASE_BOXES]` cut removed from `base_boxes` (the bound-2 case keeps 3 boxes).
def test_one_cell_base_boxes_are_few_and_inside_the_drawing(tmp_path, capsys, monkeypatch):
    shape = lever_with(*[box(f"Post{i}", [x, 2, z], [x + 1, 6, z + 1]) for i, (x, z) in enumerate(((3, 3), (11, 3), (3, 11), (11, 11)))])
    code, out, plan = measure(tmp_path, capsys, shape, controls=[ctl("lever", "Lever")], oneCell=True)
    assert code == 0, out
    base = [extent(s["box"]) for s in one_plan(plan)["selection"] if s["kind"] == "base"]
    assert len(base) == 3 and one_plan(plan)["baseUncovered"] == 0
    assert all(2 <= b[0] and b[3] <= 14 and 0 <= b[1] and b[4] <= 6 and 2 <= b[2] and b[5] <= 14 for b in base)
    assert not any(all(a[k] < c[k + 3] and c[k] < a[k + 3] for k in range(3)) for a in base for c in base if a != c)
    monkeypatch.setattr(layout, "ONE_BASE_BOXES", 2)
    code, out, plan = measure(tmp_path, capsys, shape, controls=[ctl("lever", "Lever")], oneCell=True)
    assert code == 0, out
    kept = [s for s in one_plan(plan)["selection"] if s["kind"] == "base"]
    assert len(kept) == 2 and one_plan(plan)["baseUncovered"] > 0


# A oneCell block's base boxes are capped at MAX_BOXES like any cell's, joined only where the join overlaps no other
# base box: three fitted boxes under a cap of 2, the cheapest join of which would cover the third, keep two that do not
# overlap. Mutations: the cap skipped for a oneCell block in `apply_controls` (three boxes); `disjoint` not passed from
# `build` (the two small boxes join over the tall one and the kept boxes overlap).
def test_one_cell_base_boxes_are_capped_and_stay_disjoint(tmp_path, capsys, monkeypatch):
    fitted = [((3, 10, 10), (4, 11, 11)), ((5, 10, 10), (6, 11, 11)), ((4, 10, 10), (5, 15, 11))]
    monkeypatch.setattr(layout, "base_boxes", lambda mask, forb: (fitted, 0))
    monkeypatch.setattr(layout, "MAX_BOXES", 2)
    code, out, plan = measure(tmp_path, capsys, [box("Lever", [7, 2, 7], [9, 8, 9])], controls=[ctl("lever", "Lever")], oneCell=True)
    assert code == 0, out
    base = [extent(s["box"]) for s in one_plan(plan)["selection"] if s["kind"] == "base"]
    assert len(base) == 2
    assert not any(all(a[k] < c[k + 3] and c[k] < a[k + 3] for k in range(3)) for a in base for c in base if a != c)


# A fitting with no controls takes one selection box, its drawing's bounds, in the principal's selectionBoxes.
# Mutation: the no-control branch removed (no selectionBoxes, and no base box in the plan).
def test_one_cell_without_controls_takes_one_box(tmp_path, capsys):
    shape = [box("Body", [2, 0, 2], [14, 6, 14]), box("Rod", [7, 6, 7], [7.5, 14, 7.5])]
    code, out, plan = measure(tmp_path, capsys, shape, oneCell=True)
    assert code == 0, out
    sel = one_plan(plan)["selection"]
    assert [(s["kind"], extent(s["box"])) for s in sel] == [("base", (2, 0, 2, 14, 14, 14))]
    assert plan["planned"]["principal"]["selectionBoxes"] == [sel[0]["box"]]


def two_cells(*extra):
    return [box("Body", [0, 0, 0], [32, 2, 16]), *extra]


# In a multi-cell plan a control's box is its part over its runs snapped out to 1 voxel in each cell it reaches. Mutation:
# `one_snap` read as `pad_snap` in `prepare_controls` (the first extents come out 2 voxels wide).
def test_cells_control_box_snaps_to_a_voxel_in_each_cell(tmp_path, capsys):
    shape = two_cells(box("A", [15.4, 4, 7], [16.6, 10, 9]))
    code, out, plan = measure(tmp_path, capsys, shape, controls=[ctl("a", "A")])
    assert code == 0, out
    left, right = plan["planned"]["principal"]["controls"][0]["box"], entry(plan, (1, 0, 0))["controls"][0]["box"]
    assert extent(left) == (15, 4, 7, 16, 10, 9) and extent(right)[:3] == (0, 4, 7) and extent(right)[3:] == (1, 10, 9)


# Two controls that draw some voxels in common fail as nested by design, naming the cutter first and the elements on
# each side, across a cell edge too: the larger control is cut around the smaller one's box and loses the shared parts.
# Mutation: `shared_cells` returning a count of 0 (the case exits 1 on a takes-in message instead).
def test_cells_controls_drawing_the_same_voxels_fail_as_nested(tmp_path, capsys):
    shape = two_cells(box("A", [15.4, 4, 7], [16.6, 10, 9]), box("B", [16, 6, 8], [18, 12, 10]))
    code, out, _ = measure(tmp_path, capsys, shape, controls=[ctl("a", "A"), ctl("b", "B")])
    assert code == 1 and "a and b are nested by design: their drawn voxels share 3 voxels, a by A and b by B" in out


# Parts a grid step apart that 1-voxel snapping closes across a cell edge keep a 0.25 snap. Mutations: `fine_snap` not
# called and the re-snap loop of `cut_controls` left out (the case exits 1); `structure_box` read as the first piece
# only (the pair is not seen to overlap, the snap stays at 1 voxel and the case exits 1 on the overlap in cell 1).
def test_cells_close_parts_across_a_cell_edge_keep_a_fine_snap(tmp_path, capsys):
    shape = two_cells(box("A", [15.4, 4, 7], [16.4, 10, 9]), box("B", [16.55, 6, 7], [18, 12, 9]))
    code, out, plan = measure(tmp_path, capsys, shape, controls=[ctl("a", "A"), ctl("b", "B")])
    assert code == 0, out
    a = entry(plan, (1, 0, 0))["controls"][0]["box"]
    b = entry(plan, (1, 0, 0))["controls"][1]["box"]
    assert extent(a)[3] == 0.5 and extent(b)[0] == 0.5


# A control enclosed by another's box that reaches into its cell from the next loses the drawn voxels the smaller one's
# box holds and fails as nested. Mutation: `lost_parts` returning nothing (the case exits 0).
def test_cells_control_enclosed_by_a_neighbour_cells_box_fails(tmp_path, capsys):
    shape = two_cells(box("Big", [12, 4, 4], [20, 12, 12]), box("Small", [17, 6, 6], [18, 8, 8]))
    code, out, _ = measure(tmp_path, capsys, shape, controls=[ctl("big", "Big"), ctl("small", "Small")], claim=[[1, 0, 0]])
    assert code == 1 and "small and big are nested by design: their drawn voxels share 4 voxels, small by Small and big by Big" in out


# A control walled on every side by base boxes, the one on its east side in the next cell, and roofed fails, naming the
# faces; with that wall gone it passes. Mutation: the base boxes of cells other than the principal left out of
# `structure_failures` (the closed case passes).
def test_cells_control_hidden_by_a_neighbour_cell_fails():
    lever = {"id": "lever", "kind": "control", "pieces": {(0, 0, 0): ((14, 2, 7), (16, 8, 9))}, "raw": (np.array([14, 2, 7]), np.array([16, 8, 9])),
             "cells": {}, "elements": ["Lever"]}
    here = [((9, 10, 2), (16, 12, 14)), ((10, 2, 3), (13, 10, 13)), ((13, 2, 3), (16, 10, 6)), ((13, 2, 10), (16, 10, 13))]
    east = [((1, 2, 3), (4, 10, 13))]
    closed = layout.structure_failures({"items": [lever]}, {(0, 0, 0): here, (1, 0, 0): east})
    assert len(closed) == 1 and closed[0].startswith("lever (14, 2, 7)-(16, 8, 9) cannot be reached from above or a side")
    assert closed[0].endswith("; elements Lever")
    assert layout.structure_failures({"items": [lever]}, {(0, 0, 0): here, (1, 0, 0): []}) == []


# A control that slides into another's drawn voxels in one of its poses is nested by design, its drawn voxels in every
# pose counted. Mutation: the pose loop of `own_cells` left out (the case exits 1 on a takes-in message instead).
def test_cells_moving_control_nests_on_the_cells_it_reaches(tmp_path, capsys):
    shape = two_cells(box("A", [12, 4, 4], [14, 6, 6]), box("B", [2, 4, 4], [4, 6, 6]))
    keys = [{"frame": f, "elements": {"B": {"offsetX": x, "offsetY": 0, "offsetZ": 0}}} for f, x in ((0, 0), (5, 12), (9, 0))]
    slide = {"name": "slide", "code": "slide", "quantityframes": 10, "onAnimationEnd": "Repeat", "keyframes": keys}
    code, out, _ = measure(tmp_path, capsys, shape, animations=[slide], controls=[ctl("a", "A"), ctl("b", "B")])
    assert code == 1 and "a and b are nested by design: their drawn voxels share 7 voxels, a by A and b by B" in out


# A box overlap names the elements of the control among it; a control with no drawn cells is never nested. Mutations:
# the elements named in the base overlap message left out (the first assertion fails); the guard in `shared_cells`
# removed (the second call raises on an empty set of cells).
def test_reach_failures_names_elements_of_overlaps():
    key = lambda x, y, z: layout.encode(np.array([[int(x * 4), int(y * 4), int(z * 4)]]))
    _, fails = layout.reach_failures({"a": ((0, 0, 0), (4, 4, 4))}, [((2, 2, 2), (6, 6, 6))], {"a": {"A": key(1, 1, 1)}}, {"a": ["A"]})
    assert fails == ["selection boxes overlap: a (0, 0, 0)-(4, 4, 4) and base0 (2, 2, 2)-(6, 6, 6); a elements A"]
    _, fails = layout.reach_failures({"a": ((0, 0, 0), (4, 4, 4)), "b": ((3, 3, 3), (7, 7, 7))}, [], {"a": {"A": key(5, 5, 5)}},
                                     {"a": ["A"], "b": ["B"]})
    assert fails == ["b's box takes in a's parts: A"]


# A colliding control keeps its collision, and the base selection boxes stay clear of its box all the same. Mutation:
# `whole=True` read as `whole=one` in the `control_gaps` call of build (a base box holds the control's voxels over the
# body and the case exits 1 on the overlap).
def test_cells_base_boxes_stay_clear_of_a_colliding_control(tmp_path, capsys):
    shape = [box("Body", [0, 0, 0], [32, 8, 16]), box("Table", [12, 6, 6], [20, 8, 10])]
    table = ctl("table", "Table", collides=True)
    code, out, plan = measure(tmp_path, capsys, shape, controls=[table])
    assert code == 0, out
    assert "failures" in plan["planned"] and plan["planned"]["failures"] == []


def column(*boxes, cid="a"):
    return {"id": cid, "kind": "control", "pieces": {(0, 0, 0): boxes[0]}, "raw": (np.array(boxes[0][0], float), np.array(boxes[0][1], float)),
            "cells": {}, "elements": [cid.upper()], "struct": [(np.array(lo, float), np.array(hi, float)) for lo, hi in boxes]}


def control_boxes(plan, cid):
    return [(c["box"], tuple(round(v, 4) for v in extent(c["box"]))) for e in [plan["planned"]["principal"], *plan["attributes"]["fillerOffsets"]]
            for c in e.get("controls", []) if c["id"] == cid]


def roofed():
    return two_cells(box("Top", [2, 8, 2], [14, 10, 14]), box("Leg", [2, 2, 2], [4, 8, 4]), box("B", [8, 4, 8], [10, 6, 10]))


# A control the box of a smaller one lies in takes a few boxes round it, each holding some of its parts, and no two
# control boxes overlap. Mutations: the carve in `cut_controls` replaced by the control's one box (the boxes overlap and
# the case exits 1); the pieces not holding a drawn cell kept in `cut_controls` (the three boxes become six).
def test_cells_larger_control_is_cut_round_a_smaller_one(tmp_path, capsys):
    code, out, plan = measure(tmp_path, capsys, roofed(), controls=[ctl("a", "Top", elements=["Top", "Leg"]), ctl("b", "B")])
    assert code == 0, out
    small = control_boxes(plan, "b")
    assert [e for _, e in small] == [(8, 4, 8, 10, 6, 10)]
    big = [e for _, e in control_boxes(plan, "a")]
    assert sorted(big) == [(2, 2, 2, 8, 10, 14), (8, 6, 2, 10, 10, 14), (10, 2, 2, 14, 10, 14)]
    holds = lambda e, p: all(e[k] <= p[k] <= e[k + 3] for k in range(3))
    assert any(holds(e, (3, 5, 3)) for e in big) and any(holds(e, (13, 9, 13)) for e in big)
    boxes = big + [small[0][1]]
    assert not any(layout.overlap((a[:3], a[3:]), (b[:3], b[3:])) for i, a in enumerate(boxes) for b in boxes[i + 1:])


# The smaller control is the one left whole, whichever the spec lists first. Mutation: the carve in `cut_controls`
# replaced by the control's one box (the two boxes overlap and the case exits 1).
def test_cells_smallest_control_keeps_its_box_whatever_the_spec_order(tmp_path, capsys):
    code, out, plan = measure(tmp_path, capsys, roofed(), controls=[ctl("b", "B"), ctl("a", "Top", elements=["Top", "Leg"])])
    assert code == 0, out
    assert [e for _, e in control_boxes(plan, "b")] == [(8, 4, 8, 10, 6, 10)]


# More boxes round a smaller control than CONTROL_BOXES leave the parts of the ones dropped uncovered, named. Mutation:
# the `[:CONTROL_BOXES]` cut left out of `cut_controls` (the case exits 0).
def test_cells_cut_over_the_bound_names_the_parts_it_leaves(tmp_path, capsys, monkeypatch):
    monkeypatch.setattr(layout, "CONTROL_BOXES", 2)
    code, out, plan = measure(tmp_path, capsys, roofed(), controls=[ctl("a", "Top", elements=["Top", "Leg"]), ctl("b", "B")])
    assert code == 1 and len(control_boxes(plan, "a")) == 2
    assert any(f.startswith("a's boxes leave its parts uncovered: ") for f in plan["planned"]["failures"])


# A smaller control whose 1-voxel box would take in a larger control's part is snapped to a quarter voxel instead, so
# a cock just off a gauge glass leaves it whole. Mutation: the re-snap loop of `cut_controls` left out (the cock's box
# starts at x 2 and the case exits 1 on the glass taken in).
def test_cells_smaller_control_beside_a_larger_ones_part_snaps_finer(tmp_path, capsys):
    shape = two_cells(box("Glass", [0, 4, 4], [2.25, 12, 6]), box("Foot", [0, 4, 11], [4, 6, 12]), box("Cock", [2.3, 6, 5.5], [3.3, 7, 6.5]))
    code, out, plan = measure(tmp_path, capsys, shape, controls=[ctl("gauge", "Glass", elements=["Glass", "Foot"]), ctl("cock", "Cock")])
    assert code == 0, out
    assert control_boxes(plan, "cock")[0][1][0] == 2.25


# Parts that overlap by less than a quarter voxel meet at a seam and are not nested; a half voxel is nested. Mutations:
# SEAM = 0 (the seam case exits 1); `thickness` read as the largest axis overlap (the seam case exits 1).
def test_cells_parts_meeting_at_a_seam_are_not_nested(tmp_path, capsys):
    shape = two_cells(box("A", [2, 4, 2], [8.2, 8, 6]), box("B", [8, 4, 2], [14, 8, 6]))
    code, out, plan = measure(tmp_path, capsys, shape, controls=[ctl("a", "A"), ctl("b", "B")])
    assert code == 0 and plan["planned"]["failures"] == [], out
    shape = two_cells(box("A", [2, 4, 2], [8.6, 8, 6]), box("B", [8, 4, 2], [14, 8, 6]))
    code, out, _ = measure(tmp_path, capsys, shape, controls=[ctl("a", "A"), ctl("b", "B")])
    assert code == 1 and "b and a are nested by design" in out


# The cells two elements share count only when the elements overlap by a quarter voxel or more. Mutation: the `seam`
# test of `shared_cells` always false (the first count is 1).
def test_shared_cells_skips_elements_that_meet_at_a_seam():
    enc = lambda *cells: layout.encode(np.array(cells))
    a, b = {"A": enc([0, 0, 0], [1, 0, 0])}, {"B": enc([1, 0, 0], [2, 0, 0])}
    seam = ({"A": (np.zeros(3), np.array([2.2, 1, 1]))}, {"B": (np.array([2, 0, 0.0]), np.array([4, 1, 1.0]))})
    assert layout.shared_cells(a, b, *seam) == (0, [], [])
    deep = ({"A": (np.zeros(3), np.array([2.7, 1, 1]))}, {"B": (np.array([2, 0, 0.0]), np.array([4, 1, 1.0]))})
    assert layout.shared_cells(a, b, *deep) == (1, ["A"], ["B"])
    assert layout.shared_cells(a, b) == (1, ["A"], ["B"])


def walled_lever():
    lever = column(((6, 2, 6), (10, 6, 10)), cid="lever")
    fitted = {(0, 0, 0): [((0, 6, 0), (16, 8, 16)), ((0, 2, 0), (16, 6, 2)), ((0, 2, 14), (16, 6, 16)), ((0, 2, 2), (2, 6, 14))],
              (1, 0, 0): [((0, 2, 2), (2, 6, 14))]}
    return lever, fitted


# A control hidden on all five faces by base boxes has the ones before its least-hidden face cut back to its plane; the
# others stay. Mutation: the `overlap` test of the cut in `trim_base` made false (nothing is cut and the control stays
# hidden).
def test_trim_base_cuts_the_roof_over_a_walled_control():
    lever, fitted = walled_lever()
    assert len(layout.structure_failures({"items": [lever]}, fitted)) == 1
    done = layout.trim_base({"items": [lever]}, fitted)
    assert done == ["lever: 1 base boxes cut back to the top face (6, 2, 6)-(10, 6, 10)"]
    assert layout.structure_failures({"items": [lever]}, fitted) == []
    roof = fitted[(0, 0, 0)]
    assert not any(layout.overlap(b, ((6, 6, 6), (10, 8, 10))) for b in roof if b[0][1] >= 6)
    assert ((0, 2, 0), (16, 6, 2)) in roof and fitted[(1, 0, 0)] == [((0, 2, 2), (2, 6, 14))]


# A control that one face leaves reached keeps the base as it is. Mutation: the `any(reached(...))` guard of
# `trim_base` removed (the roof is cut).
def test_trim_base_leaves_a_reached_control_alone():
    lever, fitted = walled_lever()
    fitted[(1, 0, 0)] = []
    before = {c: list(v) for c, v in fitted.items()}
    assert layout.trim_base({"items": [lever]}, fitted) == [] and fitted == before


# The face trimmed is the one other controls' boxes hide least. The controls roof the lever and wall three sides, the
# base walls the fourth; that wall is cut. Mutation: `theirs` read as the empty list where `trim_base` picks the face (the
# top, which the base does not hide, is picked and the lever stays hidden).
def test_trim_base_picks_the_face_the_controls_hide_least():
    lever = column(((6, 2, 6), (10, 6, 10)), cid="lever")
    around = [column(((0, 6, 0), (16, 8, 16)), cid="roof"), column(((0, 2, 0), (16, 6, 2)), cid="north"), column(((0, 2, 2), (2, 6, 14)), cid="west"),
              column(((14, 2, 2), (16, 6, 14)), cid="east")]
    fitted = {(0, 0, 0): [((0, 2, 14), (16, 6, 16))]}
    ctl_ = {"items": [lever, *around]}
    assert any(f.startswith("lever ") for f in layout.structure_failures(ctl_, fitted))
    assert layout.trim_base(ctl_, fitted) == ["lever: 1 base boxes cut back to the +z face (6, 2, 6)-(10, 6, 10)"]
    assert layout.structure_failures(ctl_, fitted) == []


def drawn(item, *voxels):
    """`item` with the drawn 0.25-voxel cells of the given whole voxels."""
    fine = np.array([[4 * v[0] + a, 4 * v[1] + b, 4 * v[2] + c] for v in voxels for a in range(4) for b in range(4) for c in range(4)])
    return {**item, "cells": {item["id"].upper(): layout.encode(fine)}}


IN_THE_WAY = [(7, 3, 1), (7, 3, 14), (1, 3, 7), (14, 3, 7)]


def boxed_lever(roof_voxels, roof_rank, **kw):
    lever = column(((6, 2, 6), (10, 6, 10)), cid="lever")
    lever["rank"] = 0
    big = drawn(column(((0, 6, 0), (16, 8, 16)), ((0, 2, 0), (16, 6, 2)), ((0, 2, 14), (16, 6, 16)), ((0, 2, 2), (2, 6, 14)),
                       ((14, 2, 2), (16, 6, 14)), cid="big"), *roof_voxels)
    big["rank"] = roof_rank
    return lever, big


# A control boxed in by a larger control's boxes is freed by cutting the larger one's roof back from the lever's top
# face; the larger control keeps the roof pieces holding its drawn cells. Mutation: the larger controls' cut in
# `trim_base` skipped (`pieces` read as None, the lever stays hidden).
def test_trim_base_cuts_a_larger_controls_air_over_a_boxed_control():
    lever, big = boxed_lever([(1, 7, 1)], 1)
    ctl_ = {"items": [lever, big]}
    assert len(layout.structure_failures(ctl_, {})) == 1
    assert layout.trim_base(ctl_, {}) == ["lever: boxes of big cut back to the top face (6, 2, 6)-(10, 6, 10)"]
    assert layout.structure_failures(ctl_, {}) == []
    assert not any(layout.overlap(b, ((6, 6, 6), (10, 8, 10))) for b in big["struct"])
    assert layout.inside(layout.centres(big["cells"]), next(b for b in big["struct"] if layout.overlap(b, ((1, 7, 1), (2, 8, 2))))).all()
    assert big["cut"] == layout.split_cells(big["struct"])


# A cut that would cost the larger control a drawn cell leaves its box as it is. Mutation: the lost-cell test of
# `carve_control` removed (the roof is cut and its cell in the way is lost).
def test_trim_base_keeps_a_larger_controls_box_when_the_cut_loses_a_cell():
    lever, big = boxed_lever([(1, 7, 1), (7, 7, 7), *IN_THE_WAY], 1)
    before = list(big["struct"])
    assert layout.trim_base({"items": [lever, big]}, {}) == []
    assert big["struct"] == before


# Where the first face's cut would cost the larger control a cell, the next face is tried: a drawn cell in the roof over
# the lever leaves the +x wall cut instead. Mutation: the loop over faces in `trim_base` stopped after the first.
def test_trim_base_tries_the_next_face_when_the_cut_loses_a_cell():
    lever, big = boxed_lever([(1, 7, 1), (7, 7, 7)], 1)
    ctl_ = {"items": [lever, big]}
    assert layout.trim_base(ctl_, {}) == ["lever: boxes of big cut back to the +x face (6, 2, 6)-(10, 6, 10)"]
    assert layout.structure_failures(ctl_, {}) == []
    assert ((0, 6, 0), (16, 8, 16)) in [(tuple(lo), tuple(hi)) for lo, hi in big["struct"]]


# A smaller control's boxes are never cut. Mutation: the rank test of `trim_base` removed.
def test_trim_base_never_cuts_a_smaller_controls_box():
    lever, big = boxed_lever([(1, 7, 1)], -1)
    before = list(big["struct"])
    assert layout.trim_base({"items": [lever, big]}, {}) == []
    assert big["struct"] == before


# A cut that leaves more pieces than CONTROL_BOXES leaves the box as it is. Mutation: the bound in `carve_control` removed.
def test_trim_base_keeps_a_larger_controls_box_over_the_bound(monkeypatch):
    lever, big = boxed_lever([(1, 7, 1), (14, 7, 14)], 1)
    monkeypatch.setattr(layout, "CONTROL_BOXES", 1)
    before = list(big["struct"])
    assert layout.trim_base({"items": [lever, big]}, {}) == []
    assert big["struct"] == before


# A control with one box reached and another hidden is reached. Mutation: `structure_failures` judging the first box of
# a control only.
def test_structure_failures_pass_a_control_with_one_box_reached():
    hid = column(((6, 2, 6), (10, 6, 10)), ((30, 2, 6), (34, 6, 10)), cid="lever")
    fitted = {(0, 0, 0): [((0, 6, 0), (16, 8, 16)), ((0, 2, 0), (16, 6, 2)), ((0, 2, 14), (16, 6, 16)), ((0, 2, 2), (2, 6, 14))],
              (1, 0, 0): [((0, 2, 2), (2, 6, 14))]}
    assert layout.structure_failures({"items": [hid]}, fitted) == []
    assert len(layout.structure_failures({"items": [column(((6, 2, 6), (10, 6, 10)), cid="lever")]}, fitted)) == 1


# A control may name another id it stands for, kept in the plan; an id another control has, or its own, is refused.
# Mutations: the check on `alsoIds` in `prepare_controls` left out (the repeated id exits 0); `alsoIds` left out of the
# plan's control rows (the first assertion fails).
def test_controls_name_the_ids_they_stand_for(tmp_path, capsys):
    shape = two_cells(box("A", [2, 4, 2], [4, 8, 4]), box("B", [10, 4, 2], [12, 8, 4]))
    a = ctl("a", "A", alsoIds=["x"])
    code, out, plan = measure(tmp_path, capsys, shape, controls=[a, ctl("b", "B")])
    assert code == 0, out
    assert [(c["id"], c.get("alsoIds")) for c in plan["planned"]["controls"]] == [("a", ["x"]), ("b", None)]
    for also in (["b"], ["a"], "x"):
        code, _, _ = measure(tmp_path, capsys, shape, controls=[ctl("a", "A", alsoIds=also), ctl("b", "B")])
        assert code == 2


# A control spanning two cells is cut round a smaller one in the second and keeps boxes at both ends. Mutation:
# `structure_box` read as the first piece only (the far end is outside the control's box and the case exits 1).
def test_cells_control_spanning_cells_is_cut_round_a_smaller_one(tmp_path, capsys):
    shape = two_cells(box("End1", [12, 4, 4], [13, 12, 5]), box("End2", [19, 4, 4], [20, 12, 5]), box("Small", [17, 6, 6], [18, 8, 8]))
    code, out, plan = measure(tmp_path, capsys, shape, controls=[ctl("big", "End1", elements=["End1", "End2"]), ctl("small", "Small")], claim=[[1, 0, 0]])
    assert code == 0, out
    assert [e for _, e in control_boxes(plan, "small")] == [(1, 6, 6, 2, 8, 8)]
    far = [e for _, e in control_boxes(plan, "big") if e[0] >= 0 and e[3] <= 4.001]
    assert any(e[3] == 4 for e in far)


# A smaller control whose box would take in a larger control's part is cut round that part, though the larger control
# is placed after it, and neither control loses a part. Mutations: the cutters of `cut_controls` limited to the boxes
# already placed (a's one box takes in b's Pin and the case exits 1); the controls ordered largest first (a's boxes
# are cut to b's grid and no longer meet its parts' bounds).
def test_cells_smaller_control_is_cut_round_a_larger_ones_part(tmp_path, capsys):
    shape = two_cells(box("A1", [2, 4, 2], [4, 6, 4]), box("A2", [10, 4, 2], [12, 6, 4]), box("Pin", [6, 4, 2], [8, 6, 4]),
                      box("Big", [2, 8, 2], [14, 14, 14]))
    controls = [ctl("a", "A1", elements=["A1", "A2"]), ctl("b", "Pin", elements=["Pin", "Big"])]
    code, out, plan = measure(tmp_path, capsys, shape, controls=controls)
    assert code == 0, out
    assert plan["planned"]["failures"] == []
    a = sorted(e for _, e in control_boxes(plan, "a"))
    assert a == [(2, 4, 2, 6, 6, 4), (8, 4, 2, 12, 6, 4)]
    assert any(e[:3] <= (6, 4, 2) and (8, 6, 4) <= e[3:] for _, e in control_boxes(plan, "b"))


def test_control_boxes_bound_is_eight():
    assert layout.CONTROL_BOXES == 8


# A drawing poking past a cell face into a neighbour is folded into the owner with `overhang`: one cell, its boxes past
# 16; without the key the neighbour is a cell of its own. Mutation: `fold_overhang` returning its codes unchanged (the
# extra cell is declared); the `hung` boxes not joined to the owner (no box past 16).
def test_overhang_folds_cells_into_owner(tmp_path, capsys):
    shape = [box("Body", [2, 2, 2], [14, 14, 14]), box("Leaf", [14, 2, 2], [20, 14, 14])]
    plain = measure(tmp_path, capsys, shape)[2]
    assert declared(plain) == {(1, 0, 0)}
    code, out, plan = measure(tmp_path, capsys, shape, overhang=[{"cells": [[1, 0, 0]], "into": [0, 0, 0]}])
    assert code == 0 and declared(plan) == set() and (1, 0, 0) not in cells(plan)
    assert max(b[3] for b in boxes_of(plan, (0, 0, 0))) * 16 == 20
    assert measure(tmp_path, capsys, shape, overhang=[{"cells": [[1, 0, 0]], "into": [1, 0, 0]}])[0] == 2


# `cellBox` joins a cell's selection boxes, overhang pieces included, into one box over their bounds. Mutation: the
# `cellBox` join in `build` removed (the cell keeps its pieces).
def test_cell_box_joins_selection_boxes_of_a_cell(tmp_path, capsys):
    shape = [box("Body", [2, 2, 2], [14, 14, 14]), box("Frame", [14, 2, 2], [20, 14, 14]),
             box("Wheel", [15.5, 6, 6], [16.5, 10, 10])]
    fold = [{"cells": [[1, 0, 0]], "into": [0, 0, 0]}]

    def pieces(key, **extra):
        return measure(tmp_path, capsys, shape, overhang=fold, **extra)[2]["planned"]["principal"][key]

    assert len(pieces("collisionBoxes")) > 1
    joined = pieces("selectionBoxes", cellBox=True)
    assert len(joined) == 1 and joined[0]["x2"] * 16 == 20


# A `cellBox` cell's one box is cut into pieces clear of its control boxes: the tally-like control stands inside the
# box, and every slab around it is kept. Mutation: `clip_clear` keeping only its largest slab (the pieces past the
# control are lost), `reach_clear` returning the control box itself (a piece stands in front of the control's face), or
# the `clip_clear` call in `apply_controls` removed (the box covers the control).
def test_cell_box_is_cut_into_pieces_around_a_control_box(tmp_path, capsys):
    shape = [box("Body", [2, 2, 2], [14, 14, 14]), box("Frame", [14, 2, 2], [20, 14, 14]),
             box("Wheel", [15.5, 6, 6], [16.5, 10, 10])]
    fold = [{"cells": [[1, 0, 0]], "into": [0, 0, 0]}]
    code, out, plan = measure(tmp_path, capsys, shape, turning("Wheel"), controls=[WHEEL], overhang=fold, cellBox=True)
    assert code == 0, out
    principal = plan["planned"]["principal"]
    ctls = [c["box"] for c in principal["controls"]]
    base = principal["selectionBoxes"][:-len(ctls)]
    assert len(base) > 1
    assert not [b for b in base for c in ctls
                if all(b[f"{a}1"] < c[f"{a}2"] and c[f"{a}1"] < b[f"{a}2"] for a in "xyz")]
    assert min(b["x1"] for b in base) == 0.125 and max(b["x2"] for b in base) * 16 == 20
    assert max(b["y2"] for b in base) * 16 == 14
    ahead = lambda b: b["x2"] * 16 > 17 and b["y1"] < 0.5 < b["y2"] and b["z1"] < 0.5 < b["z2"]
    assert not [b for b in base if ahead(b)]


def part_boxes(plan, pid, cell=None):
    entry = plan["planned"]["principal"] if cell is None else next(e for e in plan["attributes"]["fillerOffsets"] if (e["x"], e["y"], e["z"]) == cell)
    return [c["box"] for c in entry.get("controls", []) if c["id"] == pid]


# A part's boxes in a cell, the overhang piece hanging into it included, are one box over their bounds. Mutation: the
# join in `apply_controls` removed (the cell keeps its own box and the piece past 16).
def test_a_parts_boxes_in_a_cell_are_joined_with_its_overhang(tmp_path, capsys):
    shape = [box("Body", [2, 2, 2], [14, 14, 14]), box("Frame", [14, 2, 2], [20, 14, 14])]
    fold = [{"cells": [[1, 0, 0]], "into": [0, 0, 0]}]
    code, out, plan = measure(tmp_path, capsys, shape, controls=[part("p", "Body", elements=["Body", "Frame"])], overhang=fold)
    assert code == 0, out
    (joined,) = part_boxes(plan, "p")
    assert (joined["x1"] * 16, joined["x2"] * 16) == (2, 20)
    assert [joined[k] * 16 for k in ("y1", "z1", "y2", "z2")] == [2, 2, 14, 14]


# The joined box of a part is cut into pieces clear of a control of another id in the cell, and of the way out from the
# control to the box's face; a part with no control in its cell stays one box. Mutation: the `clip_clear` call of the
# part join in `apply_controls` removed (the part's box covers the wheel's).
def test_a_parts_joined_box_is_cut_around_a_control_in_the_cell(tmp_path, capsys):
    shape = [box("Body", [2, 2, 2], [14, 14, 14]), box("Frame", [14, 2, 2], [20, 14, 14]),
             box("Wheel", [15.5, 6, 6], [16.5, 10, 10])]
    fold = [{"cells": [[1, 0, 0]], "into": [0, 0, 0]}]
    code, out, plan = measure(tmp_path, capsys, shape, turning("Wheel"), controls=[WHEEL, part("p", "Body", elements=["Body", "Frame"])],
                              overhang=fold)
    assert code == 0, out
    wheel = next(c["box"] for c in plan["planned"]["principal"]["controls"] if c["id"] == "wheel")
    pieces = part_boxes(plan, "p")
    assert len(pieces) > 1
    assert not [b for b in pieces if all(b[f"{a}1"] < wheel[f"{a}2"] and wheel[f"{a}1"] < b[f"{a}2"] for a in "xyz")]
    assert min(b["x1"] for b in pieces) * 16 == 2 and max(b["x2"] for b in pieces) * 16 == 20
    ahead = lambda b: b["x2"] * 16 > 17 and b["y1"] < 0.5 < b["y2"] and b["z1"] < 0.5 < b["z2"]
    assert not [b for b in pieces if ahead(b)]


# A part keeps CONTROL_BOXES pieces in each cell it stands in, not that many in all, the pieces holding the most drawn
# cells first. Mutation: `cap_cells` counting the pieces kept over all cells (the second cell's piece is dropped).
def test_cap_cells_keeps_the_bound_in_each_cell(monkeypatch):
    monkeypatch.setattr(layout, "CONTROL_BOXES", 1)
    a, b, c = ((np.array(lo, float), np.array(hi, float)) for lo, hi in
                (((0, 0, 0), (8, 16, 16)), ((8, 0, 0), (16, 16, 16)), ((16, 0, 0), (32, 16, 16))))
    struct, cut = layout.cap_cells([(3, a, None), (9, b, None), (5, c, None)])
    assert [list(map(list, x)) for x in struct] == [list(map(list, x)) for x in (b, c)]
    assert cut == {(0, 0, 0): [((8, 0, 0), (16, 16, 16))], (1, 0, 0): [((0, 0, 0), (16, 16, 16))]}


def test_reach_clear_extends_a_control_through_its_nearest_side():
    box_ = ((0, 0, 0), (16, 16, 16))
    assert layout.reach_clear(box_, ((12, 6, 6), (13, 10, 10))) == ((12, 6, 6), (16, 10, 10))
    assert layout.reach_clear(box_, ((2, 6, 6), (3, 10, 10))) == ((0, 6, 6), (3, 10, 10))
    assert layout.reach_clear(box_, ((12, 6, 6), (16, 10, 10))) == ((12, 0, 6), (16, 10, 10))
    assert layout.reach_clear(box_, ((13, 8, 6), (14, 16, 10))) == ((13, 8, 6), (16, 16, 10))
    assert layout.reach_clear(box_, box_) == box_
    assert layout.reach_clear(((5, 0, 0), (11, 4, 13)), ((5, 0, 13), (11, 4, 16))) == ((5, 0, 13), (11, 4, 16))


# A `cellBox` cell keeps its box when its one control box stands beside it, sharing a face and no volume. Mutation:
# the no-overlap return of `reach_clear` removed (the control is stretched through the box and the base is lost).
def test_cell_box_beside_a_control_box_is_kept(tmp_path, capsys):
    shape = [box("Body", [0, 0, 0], [16, 16, 10]), box("Dial", [0, 0, 10], [16, 16, 14])]
    dial = {"id": "dial", "glyph": "G", "kind": "instrument", "elements": ["Dial"], "verb": "shows the count"}
    code, out, plan = measure(tmp_path, capsys, shape, controls=[dial], cellBox=True)
    assert code == 0, out
    principal = plan["planned"]["principal"]
    (ctl,) = [c["box"] for c in principal["controls"]]
    base = [b for b in principal["selectionBoxes"] if b != ctl]
    assert [[b[k] * 16 for k in ("x1", "y1", "z1", "x2", "y2", "z2")] for b in base] == [[0, 0, 0, 16, 16, 10]]


def test_clip_clear_leaves_the_slabs_around_a_box():
    box_ = ((0, 0, 0), (16, 16, 16))
    assert layout.clip_clear(box_, [((20, 0, 0), (24, 4, 4))]) == [box_]
    inner = ((4, 4, 4), (8, 8, 8))
    pieces = layout.clip_clear(box_, [inner])
    assert len(pieces) == 6 and sum(np.prod(np.subtract(h, l)) for l, h in pieces) == 16 ** 3 - 4 ** 3
    assert not [p for p in pieces if layout.overlap(p, inner)]
    assert layout.clip_clear(box_, [((0, 0, 0), (16, 16, 8))]) == [((0, 0, 8), (16, 16, 16))]


# A control part standing in a fold cell keeps the owner's overhang selection boxes clear of its box, as in-cell base
# boxes are. Mutation: `gaps` dropped from the `clear` call of `overhang_boxes` in `build` (exit 1, selection boxes overlap).
def test_overhang_boxes_keep_clear_of_control_in_fold_cell(tmp_path, capsys):
    shape = [box("Body", [2, 2, 2], [14, 14, 14]), box("Frame", [14, 2, 2], [20, 14, 14]),
             box("Wheel", [15.5, 6, 6], [16.5, 10, 10])]
    code, out, plan = measure(tmp_path, capsys, shape, turning("Wheel"), controls=[WHEEL],
                              overhang=[{"cells": [[1, 0, 0]], "into": [0, 0, 0]}])
    assert code == 0 and "selection boxes overlap" not in out, out
    sel = plan["planned"]["principal"]["selectionBoxes"]
    ctls = [c["box"] for c in plan["planned"]["principal"]["controls"]]
    assert sel[-len(ctls):] == ctls and len(sel) > len(ctls) and max(c["x2"] for c in ctls) > 1
    assert not [b for b in sel[:-len(ctls)] for ctl in ctls
                if all(b[f"{a}1"] < ctl[f"{a}2"] and ctl[f"{a}1"] < b[f"{a}2"] for a in "xyz")]


# A control whose box lies wholly in a fold cell is written in the owner, past 16. Mutation: the `owner.get(c)` home
# dropped from `apply_controls` (the owner holds no control and no box past 16).
def test_control_box_in_fold_cell_is_folded_into_owner(tmp_path, capsys):
    shape = [box("Body", [2, 2, 2], [14, 14, 14]), box("Frame", [14, 2, 2], [20, 14, 14]),
             box("Wheel", [16.5, 6, 6], [18.5, 10, 10])]
    code, out, plan = measure(tmp_path, capsys, shape, turning("Wheel"), controls=[WHEEL],
                              overhang=[{"cells": [[1, 0, 0]], "into": [0, 0, 0]}])
    assert code == 0, out
    principal = plan["planned"]["principal"]
    ctl = principal["controls"][0]["box"]
    assert ctl["x1"] >= 1 and ctl["x2"] > 1
    assert principal["selectionBoxes"][-1] == ctl and (1, 0, 0) not in cells(plan)


# A door leaf standing in a fold cell is written in the owner's doors, its shut, open and opening boxes past 16.
# Mutation: the door loop of `apply_controls` skipping undeclared cells again (the owner holds no door).
def test_door_leaf_in_fold_cell_is_folded_into_owner(tmp_path, capsys):
    shape = [box("Body", [0, 0, 0], [16, 16, 16]), box("Hatch", [4, 4, 16], [12, 12, 18])]
    keys = [{"frame": f, "elements": {"Hatch": {"offsetX": x}}} for f, x in ((0, 0), (5, 3), (9, 0))]
    swing = {"name": "swing", "code": "swing", "quantityframes": 10, "onAnimationEnd": "Repeat", "keyframes": keys}
    code, out, plan = measure(tmp_path, capsys, shape, [swing], controls=[DOOR],
                              overhang=[{"cells": [[0, 0, 1]], "into": [0, 0, 0]}])
    assert code == 0, out
    door = plan["planned"]["principal"]["doors"][0]
    assert door["shut"] and all(b["z1"] >= 1 and b["z2"] > 1 for b in door["shut"])
    assert door["open"] and max(b["x2"] for b in door["open"]) > 0.75 and (0, 0, 1) not in cells(plan)


# A plate hung in a fold cell keeps its collision clear of a door leaf's opening there, as a base box in the cell does.
# Mutation: `openings` not passed to the `hung` call of `overhang_boxes` in `build` (one plate box covers the doorway).
def test_hung_plate_keeps_clear_of_door_opening_in_fold_cell(tmp_path, capsys):
    shape = [box("Body", [0, 0, 0], [16, 16, 16]), box("PlateL", [0, 0, 16], [4, 16, 18]),
             box("PlateR", [12, 0, 16], [16, 16, 18]), box("PlateT", [4, 12, 16], [12, 16, 18]),
             box("PlateB", [4, 0, 16], [12, 4, 18]), box("Hatch", [4, 4, 16], [12, 12, 18])]
    keys = [{"frame": f, "elements": {"Hatch": {"offsetX": x}}} for f, x in ((0, 0), (5, 3), (9, 0))]
    swing = {"name": "swing", "code": "swing", "quantityframes": 10, "onAnimationEnd": "Repeat", "keyframes": keys}
    code, out, plan = measure(tmp_path, capsys, shape, [swing], controls=[DOOR],
                              overhang=[{"cells": [[0, 0, 1]], "into": [0, 0, 0]}])
    assert code == 0, out
    past = [b for b in plan["planned"]["principal"]["collisionBoxes"] if b["z2"] > 1]
    assert past and not [b for b in past if b["x1"] < 0.75 and b["x2"] > 0.25 and b["y1"] < 0.75 and b["y2"] > 0.25]


# An overhang more than 8 voxels past the face is refused. Mutation: the OVERHANG_MAX test removed from `overhang_boxes`.
def test_overhang_deeper_than_eight_is_refused(tmp_path, capsys):
    shape = [box("Body", [2, 2, 2], [14, 14, 14]), box("Leaf", [14, 2, 2], [25, 14, 14])]
    code, out, _ = measure(tmp_path, capsys, shape, overhang=[{"cells": [[1, 0, 0]], "into": [0, 0, 0]}])
    assert code == 2
    ok = [shape[0], box("Leaf", [14, 2, 2], [24, 14, 14])]
    assert measure(tmp_path, capsys, ok, overhang=[{"cells": [[1, 0, 0]], "into": [0, 0, 0]}])[0] == 0


def ramp(name, element, offsets):
    keys = [{"frame": f, "elements": {element: {"offsetX": x}}} for f, x in offsets]
    return {"name": name, "code": name, "quantityframes": 10, "onAnimationEnd": "Repeat", "keyframes": keys}


def interpolated(keys, frame, face):
    for a, b in zip(keys, keys[1:]):
        if a["frame"] <= frame <= b["frame"]:
            t = (frame - a["frame"]) / (b["frame"] - a["frame"])
            return a["box"][face] + (b["box"][face] - a["box"][face]) * t
    raise AssertionError(frame)


# A tracked control's keys hold its box within TRACK_TOL of every frame of the clip and drop the frames a straight line
# between the kept ones holds. The clip rises 6 voxels over frames 0-6 in steps of 2 and falls back by frame 9.
# Mutations: `thin_keys` returning only the first and last key (the frame 6 peak is 6 voxels off); `thin_keys` keeping
# every frame (the frames 3 on the rising line stay, the count assertion fails).
def test_track_keys_hold_every_frame_within_a_quarter_voxel(tmp_path, capsys):
    shape = two_cells(box("A", [4, 4, 4], [6, 6, 6]))
    path = ramp("slide", "A", [(0, 0), (3, 3), (6, 6), (9, 0)])
    code, out, plan = measure(tmp_path, capsys, shape, [path], controls=[ctl("a", "A", track=True)])
    assert code == 0, out
    row = [c for c in plan["planned"]["controls"] if c["id"] == "a"][0]
    keys = row["track"]["keys"]["slide"]
    assert [k["frame"] for k in keys] == [0, 6, 9]
    expect = lambda f: 4 + (f if f <= 6 else 6 * (9 - f) / 3)
    for f in range(10):
        assert abs(interpolated(keys, f, "x1") - expect(f)) <= 0.25
        assert abs(interpolated(keys, f, "x2") - (expect(f) + 2)) <= 0.25


def tracked_pair(tmp_path, capsys, **spec):
    shape = two_cells(box("A", [4, 4, 4], [8, 8, 8]), box("B", [6, 6, 6], [10, 10, 10]))
    animations = [ramp("slide", "A", [(0, 0), (5, 4), (9, 0)])]
    controls = [ctl("a", "A", track=True), ctl("b", "B")]
    return measure(tmp_path, capsys, shape, animations, controls=controls, **spec)


# A tracked box and a static one that overlap are neither a failure nor cut: the static box keeps its one piece and the
# tracked control writes none. Mutation: `by_class` returning one group of every control (the pair overlaps, the plan
# fails and the static box is cut).
def test_tracked_and_static_boxes_that_overlap_neither_fail_nor_cut(tmp_path, capsys):
    code, out, plan = tracked_pair(tmp_path, capsys)
    assert code == 0, out
    assert not plan["planned"]["failures"]
    assert [e for _, e in control_boxes(plan, "b")] == [(6, 6, 6, 10, 10, 10)]
    assert control_boxes(plan, "a") == []


# A control named in `cutBy` has its box cut at the facing plane of the named control's box. The part runs from x 2 to
# 14 and the post covers it from x 6 on in every other axis, so only the cut at x 6 loses nothing outside the post: one
# piece whose high x is the post's face. Mutation: the cut written on the next axis (`hi[(axis + 1) % 3]` in `cut_by`: the
# piece keeps its high x of 14).
def test_cut_by_gives_one_piece_ending_at_the_parts_face(tmp_path, capsys):
    shape = two_cells(box("Bed", [2, 4, 2], [14, 6, 14]), box("Post", [6, 2, 2], [16, 12, 14]))
    code, out, plan = measure(tmp_path, capsys, shape, controls=[ctl("bed", "Bed", cutBy=["post"]), ctl("post", "Post")])
    assert code == 0, out
    got = [e for _, e in control_boxes(plan, "bed")]
    assert got == [(2, 4, 2, 6, 6, 14)]


# `cutBy` names a part as well as a control: the bed is cut at the facing plane of the part's box and the cells inside
# the part are not its lost parts. Mutations: `by_id` in `cut_by` leaving out parts (`it["kind"] not in ("door",
# "part")`: the id names nothing, SpecError); `lost_parts` ceding to `items` only (`[*items, *parts]` read `[*items]`:
# the bed's parts are reported uncovered).
def test_cut_by_a_part_gives_one_piece_ending_at_the_parts_face(tmp_path, capsys):
    shape = two_cells(box("Bed", [2, 4, 2], [14, 6, 14]), box("Post", [6, 2, 2], [16, 12, 14]))
    code, out, plan = measure(tmp_path, capsys, shape, controls=[ctl("bed", "Bed", cutBy=["post"]), part("post", "Post"), BODY])
    assert code == 0, out
    assert [e for _, e in control_boxes(plan, "bed")] == [(2, 4, 2, 6, 6, 14)]


# With several planes to cut at, `cutBy` takes the one that keeps the most volume: the post inside the bed's span
# leaves 192 voxels at x 10, 48 at x 12, 72 at z 5 and 168 at z 7. Mutation: `kept > best[0]` read as `kept < best[0]`
# in `cut_by` (the cut at x 12 keeps 48 and its piece starts at x 12).
def test_cut_by_cuts_on_the_axis_that_loses_least(tmp_path, capsys):
    shape = two_cells(box("Bed", [2, 4, 2], [14, 6, 14]), box("Post", [10, 2, 5], [12, 12, 7]))
    plan = measure(tmp_path, capsys, shape, controls=[ctl("bed", "Bed", cutBy=["post"]), ctl("post", "Post")])[2]
    assert [e for _, e in control_boxes(plan, "bed")] == [(2, 4, 2, 10, 6, 14)]


# A tracked control's rest box is its drawn extent snapped out to whole voxels, and every key carries the same margin
# per face, so frame 0 of a clip is the rest box and the clip's travel is kept. Mutations: `track_plan` writing
# `it["raw"]` (x1 4.3, not 4); `track_plan` padding the box but not the keys (frame 0's x1 4.3 is not the box's 4).
def test_track_writes_the_snapped_box_and_pads_every_key(tmp_path, capsys):
    shape = two_cells(box("A", [4.3, 4, 4], [7.6, 8, 8]))
    path = ramp("slide", "A", [(0, 0), (9, 3)])
    code, out, plan = measure(tmp_path, capsys, shape, [path], controls=[ctl("a", "A", track=True)])
    assert code == 0, out
    track = [c for c in plan["planned"]["controls"] if c["id"] == "a"][0]["track"]
    assert track["box"] == {"x1": 4, "y1": 4, "z1": 4, "x2": 8, "y2": 8, "z2": 8}
    keys = track["keys"]["slide"]
    assert keys[0]["box"] == track["box"]
    assert keys[-1]["box"]["x1"] - keys[0]["box"]["x1"] == 3
    assert keys[-1]["box"]["x2"] - keys[0]["box"]["x2"] == 3


def measured_cells(tmp_path, capsys, element, travel, track):
    code, out, plan = measure(tmp_path, capsys, two_cells(element), [ramp("slide", "A", [(0, 0), (5, travel), (9, 0)])],
                              controls=[ctl("a", "A", track=track)])
    assert code == 0, out
    row = [c for c in plan["planned"]["controls"] if c["id"] == "a"][0]
    return sorted((e["x"], e["y"], e["z"]) for e in plan["attributes"]["fillerOffsets"]), row["home"], row["touches"]


# A tracked control measures the cells, home and touches of the same control untracked while its clip stays in the cells
# it holds at rest: the rod's rest part claims cell (0, 1, 0), which its half-voxel slide does not leave. A clip that
# carries it into cell (1, 1, 0) claims that cell for the untracked control only. Mutations: the claims in `build`
# skipping tracked controls (cell (0, 1, 0) is lost and becomes a touch); `prepare_controls` bounding a tracked
# control over all its runs (`pose_list(sh, runs, ...)`: the tracked control claims (1, 1, 0) too).
def test_tracked_control_measures_its_static_cells_where_its_track_stays(tmp_path, capsys):
    rod = box("A", [4, 4, 4], [5.5, 22, 4.5])
    tracked, static = (measured_cells(tmp_path, capsys, rod, 0.5, t) for t in (True, False))
    assert tracked == static
    assert tracked[0] == [(0, 1, 0), (1, 0, 0)]
    block = box("A", [4, 14, 4], [8, 19, 8])
    tracked, static = (measured_cells(tmp_path, capsys, block, 14, t)[0] for t in (True, False))
    assert (1, 1, 0) in static and tracked == [c for c in static if c != (1, 1, 0)]


def part(pid, element, **kw):
    return {"id": pid, "glyph": pid[0].upper(), "kind": "part", "elements": [element], **kw}


BODY = part("body", "Body")


# A control a part's boxes close in on every face is still reached: a part never hides a control. The block part is cut
# around the knob, so its pieces cover the knob's top and every side. Mutation: parts kept among the hiding boxes in
# `class_failures` (the knob is named unreached, exit 1).
def test_a_control_behind_a_parts_box_only_is_reached(tmp_path, capsys):
    shape = two_cells(box("Block", [2, 2, 2], [14, 12, 14]), box("Knob", [6, 4, 6], [10, 6, 10]))
    code, out, plan = measure(tmp_path, capsys, shape, controls=[ctl("knob", "Knob"), part("block", "Block"), BODY])
    assert code == 0, out
    assert plan["planned"]["failures"] == []


def post_over_rail():
    return two_cells(box("C1", [2, 4, 2], [4, 6, 4]), box("C2", [10, 4, 2], [12, 6, 4]), box("Post", [6, 4, 2], [8, 12, 4]))


# A part without a verb is boxed in its cell, listed in the plan with kind part, and collides. Mutations: a verbless part
# put into `decorative` in prepare_controls (no box, the plan lists it for removal); `collides` defaulting to False for a
# part (its voxels leave the collision boxes).
def test_a_part_is_boxed_without_a_verb_and_still_collides(tmp_path, capsys):
    shape = two_cells(box("Anvil", [4, 2, 4], [10, 6, 10]))
    code, out, plan = measure(tmp_path, capsys, shape, controls=[part("anvil", "Anvil"), BODY])
    assert code == 0, out
    assert plan["planned"]["decorative"] == []
    assert [(c["id"], c["kind"]) for c in plan["planned"]["controls"]] == [("anvil", "part"), ("body", "part")]
    assert [e for _, e in control_boxes(plan, "anvil")] == [(4, 2, 4, 10, 6, 10)]
    held = [b for b in plan["planned"]["principal"]["collisionBoxes"] if b["y2"] >= 6 / 16 - 1e-6]
    assert held and all(b["x1"] <= 10 / 16 and b["x2"] >= 4 / 16 for b in held)


# A part whose drawing reaches one voxel into a neighbour cell nothing else fills, or lies wholly in a farther one, claims no
# cell; the cell stays undeclared (the parts do not collide, as a colliding voxel would hold it). Mutations: parts left
# in the `claimed` comprehension of `build`; a part's home cell forced in `build`.
def test_a_part_claims_no_cell(tmp_path, capsys):
    shape = [box("Body", [0, 0, 0], [16, 2, 16]), box("Anvil", [10, 2, 4], [17, 6, 10]), box("Knob", [36, 2, 4], [37, 3, 6])]
    code, out, plan = measure(tmp_path, capsys, shape, controls=[part("anvil", "Anvil", collides=False), part("knob", "Knob", collides=False), BODY])
    assert code == 0, out
    assert declared(plan) == set()
    assert [e for _, e in control_boxes(plan, "anvil")] == [(10, 2, 4, 16, 6, 10)]
    assert control_boxes(plan, "knob") == []


# A control whose box lies across a part's drawing keeps the box it has without the part, and the part is cut round
# it. Mutations: the kind term dropped from the sort key of `cut_controls` (the smaller part is placed first and cuts the
# control); parts let into the cutters of a control.
def test_parts_are_cut_around_controls_and_never_cut_them(tmp_path, capsys):
    controls = [ctl("rail", "C1", elements=["C1", "C2"])]
    _, _, alone = measure(tmp_path, capsys, post_over_rail(), controls=controls)
    code, out, plan = measure(tmp_path, capsys, post_over_rail(), controls=[*controls, part("post", "Post"), BODY])
    assert code == 0, out
    rail = [e for _, e in control_boxes(plan, "rail")]
    assert rail == [e for _, e in control_boxes(alone, "rail")] == [(2, 4, 2, 12, 6, 4)]
    post = [e for _, e in control_boxes(plan, "post")]
    assert post == [(6, 6, 2, 8, 12, 4)]
    assert not any(layout.overlap((r[:3], r[3:]), (p[:3], p[3:])) for r in rail for p in post)


# A control sunk into a part, such as a pad on an anvil, is no failure. Mutation: the take-in check of
# `structure_failures` run over the parts as well as the controls (the anvil's cut cells read as taken in).
def test_a_control_on_a_part_is_no_failure(tmp_path, capsys):
    shape = two_cells(box("Anvil", [2, 2, 2], [14, 8, 14]), box("Pad", [6, 6, 6], [10, 10, 10]))
    code, out, plan = measure(tmp_path, capsys, shape, controls=[ctl("pad", "Pad"), part("anvil", "Anvil"), BODY])
    assert plan["planned"]["failures"] == []
    assert code == 0, out


def has_boxes_of_its_own(entry):
    named = [c["box"] for c in entry.get("controls", [])]
    return "selectionBoxes" in entry and all(b in named for b in entry["selectionBoxes"])


# A block with a part writes selectionBoxes in every declared cell as its control and part boxes only, [] where it holds
# none. Mutation: the base boxes kept in `apply_controls` when a part exists.
def test_a_block_with_parts_writes_only_named_selection(tmp_path, capsys):
    shape = two_cells(box("Anvil", [4, 2, 4], [10, 6, 10]))
    code, out, plan = measure(tmp_path, capsys, shape, controls=[part("anvil", "Anvil")], claim=[[1, 0, 0]], noCollide=["Body"])
    assert code == 0, out
    rows = {(e["x"], e["y"], e["z"]): e for e in plan["attributes"]["fillerOffsets"]}
    assert set(rows) == {(1, 0, 0)}
    assert rows[(1, 0, 0)]["selectionBoxes"] == []
    assert has_boxes_of_its_own(plan["planned"]["principal"]) and len(plan["planned"]["principal"]["selectionBoxes"]) == 1


# A block without a part measures as it did before: the stored cells, principal and fillerOffsets of the fixture, taken
# before parts existed. Mutation: the parts branch of `apply_controls` applied whatever the items.
def test_a_block_without_parts_is_unchanged(tmp_path, capsys):
    stored = json.loads((Path(__file__).parent / "fixtures" / "layout" / "roofed-plan.json").read_text())
    code, out, plan = measure(tmp_path, capsys, roofed(), controls=[ctl("a", "Top", elements=["Top", "Leg"]), ctl("b", "B")])
    assert code == 0, out
    assert plan["planned"]["cells"] == stored["cells"]
    assert plan["planned"]["principal"] == stored["principal"]
    assert plan["attributes"] == stored["attributes"]


# A spec stage reaches the plan row; a row without one has no key. Mutation: the stage key
# dropped from the plan row.
def test_spec_stage_reaches_the_plan(tmp_path, capsys):
    shape = two_cells(box("Anvil", [4, 2, 4], [10, 6, 10]), box("Wheel", [12, 2, 4], [14, 6, 6]))
    code, out, plan = measure(tmp_path, capsys, shape, controls=[part("anvil", "Anvil", stage=4), ctl("wheel", "Wheel"), BODY])
    assert code == 0, out
    rows = {c["id"]: c for c in plan["planned"]["controls"]}
    assert rows["anvil"]["stage"] == 4 and "stage" not in rows["wheel"]
    assert measure(tmp_path, capsys, shape, controls=[part("anvil", "Anvil", stage=-1)])[0] == 2


# Two exclusive controls are never cut round one another: the larger keeps one box, its snapped bounds. Mutation: the
# `apart` test of the `placed` cutters in `cut_controls` removed (the larger one's box is cut into three).
def test_cells_exclusive_control_is_not_cut_round_the_other(tmp_path, capsys):
    controls = [ctl("a", "Top", elements=["Top", "Leg"], exclusiveWith=["b"]), ctl("b", "B", exclusiveWith=["a"])]
    code, out, plan = measure(tmp_path, capsys, roofed(), controls=controls)
    assert code == 0, out
    assert [e for _, e in control_boxes(plan, "a")] == [(2, 2, 2, 14, 10, 14)]
    assert [e for _, e in control_boxes(plan, "b")] == [(8, 4, 8, 10, 6, 10)]


# The smaller of two exclusive controls is not re-snapped to a quarter voxel for the larger one's part beside it.
# Mutation: the `apart` test of the `later` cells in `cut_controls` removed (the cock's box starts at x 2.25).
def test_cells_exclusive_control_is_not_resnapped_thin_for_the_other(tmp_path, capsys):
    shape = two_cells(box("Glass", [0, 4, 4], [2.25, 12, 6]), box("Foot", [0, 4, 11], [4, 6, 12]), box("Cock", [2.3, 6, 5.5], [3.3, 7, 6.5]))
    controls = [ctl("gauge", "Glass", elements=["Glass", "Foot"], exclusiveWith=["cock"]), ctl("cock", "Cock", exclusiveWith=["gauge"])]
    code, out, plan = measure(tmp_path, capsys, shape, controls=controls)
    assert code == 0, out
    assert control_boxes(plan, "cock")[0][1][0] == 2


# A larger control's element whose snapped bounds reach the smaller exclusive control's box, though it draws no cell
# there, is not a cutter of that box. Mutation: the `apart` test of the later-element cutters in `cut_controls`
# removed (the cock's box starts at x 3).
def test_cells_exclusive_control_is_not_cut_round_the_others_element(tmp_path, capsys):
    shape = two_cells(box("Glass", [0, 4, 4], [2.05, 12, 6]), box("Foot", [0, 4, 11], [4, 6, 12]), box("Cock", [2.3, 6, 5.5], [3.3, 7, 6.5]))
    controls = [ctl("gauge", "Glass", elements=["Glass", "Foot"], exclusiveWith=["cock"]), ctl("cock", "Cock", exclusiveWith=["gauge"])]
    code, out, plan = measure(tmp_path, capsys, shape, controls=controls)
    assert code == 0, out
    assert control_boxes(plan, "cock")[0][1][0] == 2


def piece(cid, lo, hi, **kw):
    lo, hi = np.array(lo, float), np.array(hi, float)
    return {"id": cid, "kind": "control", "parts": {(0, 0, 0): (lo, hi)}, "pieces": {(0, 0, 0): layout.one_snap(lo, hi)}, "raw": (lo, hi),
            "cells": {}, "elements": [cid.upper()], "exclusive": set(), **kw}


# Two exclusive controls whose snapped boxes overlap though their bounds do not stay at 1 voxel. Mutation: the `apart`
# test of `fine_snap` removed (both are re-snapped to a quarter voxel).
def test_exclusive_pair_is_not_fine_snapped():
    a, b = piece("a", (2, 4, 4), (3.4, 6, 6), exclusive={"b"}), piece("b", (3.6, 4, 4), (6, 6, 6), exclusive={"a"})
    layout.fine_snap([a, b])
    assert "grid" not in a and "grid" not in b
    c, d = piece("c", (2, 4, 4), (3.4, 6, 6)), piece("d", (3.6, 4, 4), (6, 6, 6))
    layout.fine_snap([c, d])
    assert c["grid"] == layout.ONE_GRID_THIN and d["grid"] == layout.ONE_GRID_THIN


# Two exclusive controls drawing the same voxels are not nested by design and their boxes may overlap. Mutations: the
# `apart` argument of `structure_failures` left out of its `reach_failures` call (the case exits 1 on a nested failure);
# the `apart` test of the pair loop in `reach_failures` removed (the direct call reports the overlap).
def test_cells_exclusive_controls_sharing_parts_are_not_nested(tmp_path, capsys):
    shape = two_cells(box("A", [15.4, 4, 7], [16.6, 10, 9]), box("B", [16, 6, 8], [18, 12, 10]))
    code, out, plan = measure(tmp_path, capsys, shape, controls=[ctl("a", "A", exclusiveWith=["b"]), ctl("b", "B", exclusiveWith=["a"])])
    assert code == 0 and plan["planned"]["failures"] == [], out
    apart = frozenset({frozenset(("a", "b"))})
    boxes = {"a": ((0, 0, 0), (4, 4, 4)), "b": ((2, 2, 2), (6, 6, 6))}
    assert len(layout.reach_failures(boxes, [])[1]) == 1
    assert layout.reach_failures(boxes, [], apart=apart)[1] == []


def shell(*boxes, cid="shell", **kw):
    return {**column(*boxes, cid=cid), "exclusive": set(), **kw}


ROOF_AND_WALLS = [((5, 6, 5), (11, 8, 11)), ((10, 2, 5), (12, 6, 11)), ((4, 2, 5), (6, 6, 11)), ((6, 2, 4), (10, 6, 6)), ((6, 2, 10), (10, 6, 12))]


# A control walled in by an exclusive control's boxes is still reached. Mutation: the `apart` test of `theirs` in
# `structure_failures` removed (the lever is reported out of reach).
def test_cells_exclusive_control_does_not_hide_the_other():
    lever = {**column(((6, 2, 6), (10, 6, 10)), cid="lever"), "exclusive": {"shell"}}
    wall = shell(*ROOF_AND_WALLS, exclusive={"lever"})
    assert layout.structure_failures({"items": [lever, wall]}, {(0, 0, 0): []}) == []
    plain = {**lever, "exclusive": set()}
    far = shell(*ROOF_AND_WALLS)
    assert any("lever" in f and "cannot be reached" in f for f in layout.structure_failures({"items": [plain, far]}, {(0, 0, 0): []}))


# The same through `reach_failures`, which the oneCell plans call. Mutation: the `apart` test of the hiding boxes in
# `reach_failures` removed (the lever is reported out of reach).
def test_reach_failures_ignore_the_boxes_of_exclusive_controls():
    controls = {"lever": ((6, 2, 6), (10, 6, 10)), **{f"w{i}": b for i, b in enumerate(ROOF_AND_WALLS)}}
    apart = frozenset(frozenset(("lever", f"w{i}")) for i in range(len(ROOF_AND_WALLS)))
    assert layout.reach_failures(controls, [], apart=apart)[1] == []
    assert any("lever" in f and "cannot be reached" in f for f in layout.reach_failures(controls, [])[1])


# A oneCell plan applies it too. Mutation: the `apart` argument left out of `one_report`'s `reach_failures` call (the
# overlap is reported).
def test_one_cell_exclusive_controls_may_overlap(tmp_path, capsys):
    shape = [box("Body", [2, 0, 2], [14, 2, 14]), box("A", [4, 2, 4], [8, 8, 8]), box("B", [6, 2, 6], [10, 8, 10])]
    both = [ctl("a", "A", exclusiveWith=["b"]), ctl("b", "B")]
    code, out, plan = measure(tmp_path, capsys, shape, oneCell=True, controls=both)
    assert code == 0 and plan["planned"]["oneCell"]["failures"] == [], out
    code, out, plan = measure(tmp_path, capsys, shape, oneCell=True, controls=[ctl("a", "A"), ctl("b", "B")])
    assert any("nested by design" in f for f in plan["planned"]["oneCell"]["failures"])


# Base boxes are not cut back for a control that only an exclusive control walls in. Mutation: the `apart` test of
# `theirs` in `trim_base` removed (the roof is cut).
def test_trim_base_ignores_the_boxes_of_an_exclusive_control():
    lever = {**column(((6, 2, 6), (10, 6, 10)), cid="lever"), "exclusive": {"shell"}}
    sides = shell(*ROOF_AND_WALLS[1:], exclusive={"lever"})
    fitted = {(0, 0, 0): [ROOF_AND_WALLS[0]]}
    assert layout.trim_base({"items": [lever, sides]}, fitted) == [] and fitted == {(0, 0, 0): [ROOF_AND_WALLS[0]]}
    lever["exclusive"], sides["exclusive"] = set(), set()
    assert layout.trim_base({"items": [lever, sides]}, fitted) != []


# A control that others still hide after the base is cut has the boxes of a larger control over its face cut, and those
# of an exclusive larger control are left. Mutations: the `apart` test of the larger controls in `trim_base` removed (the
# exclusive control's boxes are cut too); the `apart` test of `now` removed (the lever stays hidden by the exclusive
# control and nothing is cut).
def test_trim_base_cuts_only_the_boxes_of_controls_not_exclusive():
    lever = {**column(((6, 2, 6), (10, 6, 10)), cid="lever"), "rank": 0, "exclusive": {"twin"}}
    big = {**column(*ROOF_AND_WALLS, cid="big"), "rank": 1, "exclusive": set()}
    twin = {**column(*ROOF_AND_WALLS, cid="twin"), "rank": 2, "exclusive": {"lever"}}
    done = layout.trim_base({"items": [lever, big, twin]}, {(0, 0, 0): []})
    assert done == ["lever: boxes of big cut back to the top face (6, 2, 6)-(10, 6, 10)"]
    assert len(big["struct"]) == 8 and len(twin["struct"]) == 5


# A control cut off by the box bound is named as uncovered, not as lost to an exclusive control's box. Mutation: the
# `apart` test of `lost_parts` removed (the part is reported lost to the twin).
def test_lost_parts_do_not_go_to_an_exclusive_control():
    key = layout.encode(np.array([[20, 20, 20]]))
    lone = {**column(((0, 0, 0), (2, 2, 2)), cid="lone"), "cells": {"P": key}, "exclusive": {"twin"}}
    twin = {**column(((4, 4, 4), (6, 6, 6)), cid="twin"), "cells": {}, "exclusive": {"lone"}}
    assert layout.lost_parts(lone, [lone, twin]) == {None: ["P"]}
    twin["exclusive"] = lone["exclusive"] = set()
    assert layout.lost_parts(lone, [lone, twin]) == {"twin": ["P"]}


# The plan's control rows carry exclusiveWith on both rows when the spec names it on one. Mutations: the key left out of
# the row in `build` (neither row has it); the reverse link left out of `prepare_controls` (the second row lacks it).
def test_spec_exclusive_with_reaches_the_plan(tmp_path, capsys):
    code, out, plan = measure(tmp_path, capsys, roofed(), controls=[ctl("a", "Top", elements=["Top", "Leg"], exclusiveWith=["b"]), ctl("b", "B")])
    assert code == 0, out
    rows = {c["id"]: c for c in plan["planned"]["controls"]}
    assert rows["a"]["exclusiveWith"] == ["b"] and rows["b"]["exclusiveWith"] == ["a"]
    assert "exclusiveWith" not in measure(tmp_path, capsys, roofed(), controls=[ctl("a", "Top"), ctl("b", "B")])[2]["planned"]["controls"][0]


# An exclusiveWith that is not a list of other control ids is refused. Mutation: the clause removed from
# `prepare_controls` (an unknown id, the row's own id and a string pass).
def test_spec_exclusive_with_names_other_control_rows(tmp_path, capsys):
    for bad in (["nobody"], ["a"], "b"):
        code, out, _ = measure(tmp_path, capsys, roofed(), controls=[ctl("a", "Top", exclusiveWith=bad), ctl("b", "B")])
        assert code == 2 and "exclusiveWith" in out and "other control ids" in out, (bad, out)


# An exclusiveWith that pairs a control with a part or a door is refused, whichever row names the other. Mutation: the
# clause removed from `prepare_controls` (both cases pass).
def test_spec_exclusive_with_refuses_parts_and_doors(tmp_path, capsys):
    anvil = ctl("anvil", "B", kind="part", verb=None)
    code, out, _ = measure(tmp_path, capsys, roofed(), controls=[ctl("a", "Top", exclusiveWith=["anvil"]), anvil])
    assert code == 2 and "pairs a part or a door" in out, out
    code, out, _ = measure(tmp_path, capsys, roofed(), controls=[ctl("a", "Top"), {**anvil, "exclusiveWith": ["a"]}])
    assert code == 2 and "pairs a part or a door" in out, out


# A oneCell part is cut around the controls' boxes like a multi-cell one: a Cover whose bounds hold the lever's box
# reports no overlap and none of its boxes meets the lever's. Mutation: `prepare_controls` skipping `cut_controls`
# when `one` is set (exit 1, selection boxes overlap).
def test_one_cell_part_is_cut_around_a_control(tmp_path, capsys):
    shape = lever_with(box("Cover", [5, 4, 5], [11, 6, 11]))
    code, out, plan = measure(tmp_path, capsys, shape, controls=[ctl("lever", "Lever"), part("cover", "Cover"), BODY], oneCell=True)
    assert code == 0, out
    sel = one_plan(plan)["selection"]
    lever = extent(next(s for s in sel if s["id"] == "lever")["box"])
    covers = [extent(s["box"]) for s in sel if s["id"] == "cover"]
    assert len(covers) > 1
    for c in covers:
        assert not all(min(c[k + 3], lever[k + 3]) - max(c[k], lever[k]) > 0 for k in range(3))


# A oneCell part walled and roofed in by controls is not reported unreached, while a control in its place is. Mutation:
# `parts=` dropped from the `reach_failures` call of `one_report` (the part exits 1 as hidden).
def test_one_cell_part_is_never_reported_unreached(tmp_path, capsys):
    shape = [box("Body", [2, 0, 2], [14, 2, 14]), box("Post", [7, 2, 7], [9, 6, 9]), box("W1", [5, 2, 5], [6, 6, 11]),
             box("W2", [10, 2, 5], [11, 6, 11]), box("W3", [6, 2, 5], [10, 6, 6]), box("W4", [6, 2, 10], [10, 6, 11]),
             box("Roof", [5, 6, 5], [11, 8, 11])]
    walls = [ctl(w.lower(), w) for w in ("W1", "W2", "W3", "W4", "Roof")]
    code, out, _ = measure(tmp_path, capsys, shape, controls=[*walls, ctl("post", "Post")], oneCell=True)
    assert code == 1 and "Post" in out and "post" in out, out
    code, out, plan = measure(tmp_path, capsys, shape, controls=[*walls, part("post", "Post"), BODY], oneCell=True)
    assert code == 0, out
    assert any(s["id"] == "post" and s["kind"] == "part" for s in one_plan(plan)["selection"])


# A control row's `box` is its selection box in place of its elements' bounds, in a plan of several cells and in a oneCell
# block, and the row may name no element. Mutation: the `box` key ignored in `given_box` (return None: the boxes
# come out 1 voxel wide at the drawing).
def test_control_box_replaces_the_element_bounds(tmp_path, capsys):
    shape = two_cells(box("A", [15.4, 4, 7], [16.6, 10, 9]))
    code, out, plan = measure(tmp_path, capsys, shape, controls=[ctl("a", "A", box=[[10, 3, 5], [20, 12, 12]])])
    assert code == 0, out
    assert [e for _, e in control_boxes(plan, "a")] == [(10, 3, 5, 16, 12, 12), (0, 3, 5, 4, 12, 12)]
    code, out, plan = measure(tmp_path, capsys, lever_with(), controls=[ctl("m", "Lever", elements=[], box=[[3, 2, 3], [5, 7, 5]])], oneCell=True)
    assert code == 0, out
    assert [extent(s["box"]) for s in one_plan(plan)["selection"] if s["id"] == "m"] == [(3, 2, 3, 5, 7, 5)]


# A given box is checked like any other: one that holds a control's drawn parts fails as taking them in. Mutation: the
# controls with no element left out of `controls` in `one_report` (the case exits 0).
def test_given_control_box_is_checked(tmp_path, capsys):
    controls = [ctl("lever", "Lever"), ctl("m", "Lever", elements=[], box=[[5, 1, 5], [11, 10, 11]])]
    code, out, _ = measure(tmp_path, capsys, lever_with(), controls=controls, oneCell=True)
    assert code == 1 and "m's box takes in lever's parts: Lever" in out, out


# A control `box` that is not two corners of three numbers, or has x1 at or past x2 on any axis, or sits on a door, is a
# bad spec naming the control. Mutation: the validation removed from `given_box` (each case exits 0 or crashes).
def test_bad_control_box_exits_two(tmp_path, capsys):
    for bad in ("big", [[0, 0, 0]], [[0, 0, 0], [1, 1]], [[0, 0, 0], [0, 4, 4]], [[0, 5, 0], [4, 3, 4]], [[0, 0, 4], [4, 4, 4]],
                [[0, 0, 0], [4, 4, "x"]]):
        code, out, _ = measure(tmp_path, capsys, lever_with(), controls=[ctl("lever", "Lever", box=bad)], oneCell=True)
        assert code == 2 and "control lever: box" in out, (bad, out)
    shape, clips = framed(12)
    code, out, _ = measure(tmp_path, capsys, shape, clips, controls=[{**DOOR, "box": [[0, 0, 0], [4, 4, 4]]}])
    assert code == 2 and "control hatch: box" in out, out


# A oneCell plan with a part has no base selection boxes, so a part standing in the drawing's body is no overlap.
# Mutation: `build` passing the fitted base boxes to `one_report` when a part is present (the selection lists base boxes).
def test_one_cell_plan_with_a_part_has_no_base_boxes(tmp_path, capsys):
    shape = lever_with(box("Slab", [4, 1, 4], [8, 3, 8]))
    code, out, plan = measure(tmp_path, capsys, shape, controls=[ctl("lever", "Lever"), part("slab", "Slab")], oneCell=True)
    assert code == 0, out
    assert {s["kind"] for s in one_plan(plan)["selection"]} == {"control", "part"}


APART = [box("Left", [1, 6, 6], [3, 8, 8]), box("Right", [13, 6, 6], [15, 8, 8])]
PULL = {"id": "lever", "glyph": "L", "elements": ["Left", "Right"], "verb": "pulls it"}


def lever_boxes(tmp_path, capsys, **extra):
    plan = measure(tmp_path, capsys, APART, turning("Left", "Right"), controls=[dict(PULL, **extra)])[2]
    return [k["box"] for k in plan["planned"]["principal"]["controls"] if k["id"] == "lever"]


# A control row with fit "elements" has one box per element ref, each the snapped bounds of its group, and none over the
# gap; without fit the row has the one hull. Mutation: the `groups` branch of prepare_controls removed (one hull box).
def test_fit_elements_boxes_each_group(tmp_path, capsys):
    hull = lever_boxes(tmp_path, capsys)
    assert len(hull) == 1 and (hull[0]["x1"], hull[0]["x2"]) == (0.0625, 0.9375)
    for fit in ("hull", "elements"):
        got = lever_boxes(tmp_path, capsys, fit=fit)
        assert len(got) == (2 if fit == "elements" else 1)
    spans = sorted((b["x1"], b["x2"]) for b in got)
    assert spans == [(0.0625, 0.1875), (0.8125, 0.9375)]
    assert not any(b["x1"] < 0.5 < b["x2"] for b in got)


LEAVES = [box("Wall", [0, 0, 14], [16, 16, 16]), box("LeafA", [1, 4, 0], [3, 8, 2]), box("LeafB", [11, 4, 0], [13, 8, 2])]
SLIDE = [{"name": "slide", "code": "slide", "quantityframes": 10, "onAnimationEnd": "Repeat",
          "keyframes": [{"frame": f, "elements": {n: {"offsetY": y} for n in ("LeafA", "LeafB")}} for f, y in ((0, 0), (5, 6), (9, 0))]}]
TWIN = {"id": "twin", "glyph": "D", "kind": "door", "elements": ["LeafA", "LeafB"], "verb": "opens it", "shut": "rest", "open": "slide@5"}


# A door with fit "elements" has one shut box and one open box per group; the hull door has one shut box. Mutation:
# the `gels` lists in the door branch of prepare_controls emptied (a single hull shut and open box).
def test_fit_elements_door_boxes_each_group(tmp_path, capsys):
    one = measure(tmp_path, capsys, LEAVES, SLIDE, controls=[TWIN])[2]["planned"]["principal"]["doors"][0]
    two = measure(tmp_path, capsys, LEAVES, SLIDE, controls=[dict(TWIN, fit="elements")])[2]["planned"]["principal"]["doors"][0]
    assert len(one["shut"]) == 1
    assert sorted((b["x1"], b["x2"]) for b in two["shut"]) == [(0.0, 0.25), (0.625, 0.875)]
    assert len(two["open"]) == 2 and sorted(b["x1"] for b in two["open"]) == [0.0, 0.625]
    assert len(two["opening"]) == 1


# The cells a fit row claims are those its group boxes meet: the cell between two apart elements is not declared, and
# the hull row declares it. Mutation: `reached_cells` read as the hull pieces in build's claimed set (the middle cell
# is declared).
def test_fit_elements_claims_only_cells_its_boxes_meet(tmp_path, capsys):
    far = [box("Left", [1, 6, 6], [3, 8, 8]), box("Right", [37, 6, 6], [39, 8, 8])]
    plan = measure(tmp_path, capsys, far, turning("Left", "Right"), controls=[PULL])[2]
    assert declared(plan) == {(1, 0, 0), (2, 0, 0)}
    plan = measure(tmp_path, capsys, far, turning("Left", "Right"), controls=[dict(PULL, fit="elements")])[2]
    assert declared(plan) == {(2, 0, 0)}
    assert plan["planned"]["controls"][0]["touches"] == []


# A fit value other than hull or elements, fit with a box, and fit with one ref each exit 2. Mutation: the value
# check removed (the unknown value builds); the `box` test removed (the box row builds); the ref count test removed
# (the one-ref row builds).
@pytest.mark.parametrize("extra", [{"fit": "parts"}, {"fit": "elements", "box": [[1, 6, 6], [3, 8, 8]]},
                                   {"fit": "elements", "elements": ["Left"]}, {"fit": "elements", "elements": ["Left", "-Right"]}])
def test_bad_fit_exits_two(tmp_path, capsys, extra):
    assert measure(tmp_path, capsys, APART, turning("Left", "Right"), controls=[dict(PULL, **extra)])[0] == 2


# `track` or `cutBy` on a fit "elements" row and `track` on a row with a `box` each exit 2, and the same rows without
# them build. Mutations: the fit test read as `track and fitting == "elements"` (the cutBy row builds); the box test
# removed (the tracked box row builds).
@pytest.mark.parametrize("extra", [{"fit": "elements", "track": True}, {"fit": "elements", "cutBy": ["post"]},
                                   {"track": True, "elements": [], "box": [[1, 6, 6], [3, 8, 8]]}])
def test_track_or_cut_by_on_a_fit_or_box_row_exits_two(tmp_path, capsys, extra):
    shape = [*APART, box("Post", [6, 0, 6], [10, 8, 10])]
    post = ctl("post", "Post")
    assert measure(tmp_path, capsys, shape, turning("Left", "Right"), controls=[dict(PULL, **extra), post])[0] == 2
    plain = {k: v for k, v in extra.items() if k not in ("track", "cutBy")}
    assert measure(tmp_path, capsys, shape, turning("Left", "Right"), controls=[dict(PULL, **plain), post])[0] in (0, 1)


# Two groups of one fit row may overlap and share drawn voxels without the plan failing. Mutation: the same-row test
# removed from `split` in structure_failures (the groups are named nested by design, exit 1).
def test_fit_elements_groups_of_one_row_may_overlap(tmp_path, capsys):
    shape = [box("Left", [1, 6, 6], [9, 8, 8]), box("Right", [7, 6, 6], [15, 8, 8]), box("Base", [0, 0, 0], [16, 2, 16])]
    code, _, plan = measure(tmp_path, capsys, shape, turning("Left", "Right"), controls=[dict(PULL, fit="elements")])
    assert code == 0 and plan["planned"]["failures"] == [] and len(plan["planned"]["principal"]["controls"]) == 2


KNOB = box("Knob", [1, 10, 1], [3, 12, 4])
TURN = {"id": "knob", "glyph": "K", "kind": "control", "elements": ["Knob"], "verb": "turns it"}


def cut_plan(tmp_path, capsys, door=(), knob=()):
    spec = [dict(TWIN, elements=["LeafA"], **dict(door)), dict(TURN, **dict(knob))]
    return measure(tmp_path, capsys, LEAVES + [KNOB], SLIDE, controls=spec)


def span(boxes, axis):
    return min(b[axis + "1"] for b in boxes), max(b[axis + "2"] for b in boxes)


# A door row with cutAround has its open boxes carved around the named control's box and its shut boxes around nothing
# the control does not reach; without it the open box runs through the control's box. Mutation: the door branch of
# `cut_around` returning the open boxes uncarved (the open box is whole).
def test_cut_around_carves_a_doors_open_boxes(tmp_path, capsys):
    _, _, plain = cut_plan(tmp_path, capsys)
    _, _, cut = cut_plan(tmp_path, capsys, door={"cutAround": ["knob"]})
    whole = plain["planned"]["principal"]["doors"][0]
    carved = cut["planned"]["principal"]["doors"][0]
    knob = cut["planned"]["principal"]["controls"][0]["box"]
    assert len(whole["open"]) == 1 and len(carved["open"]) == 4
    assert not any(b["x1"] < knob["x2"] and knob["x1"] < b["x2"] and b["y1"] < knob["y2"] and knob["y1"] < b["y2"]
                   and b["z1"] < knob["z2"] and knob["z1"] < b["z2"] for b in carved["open"])
    assert span(carved["open"], "x") == span(whole["open"], "x") and carved["shut"] == whole["shut"]
    assert carved["opening"] == whole["opening"]


# A control row with cutAround has its box carved around the named door's open and shut boxes; the door's boxes are
# never cut by the control. Mutation: the control branch of `cut_around` cutting around `shut[n]` alone, not `shut[n] +
# ajar[n]` (the box keeps the open leaf's volume).
def test_cut_around_carves_a_controls_box_around_a_door(tmp_path, capsys):
    _, _, plain = cut_plan(tmp_path, capsys)
    code, out, cut = cut_plan(tmp_path, capsys, knob={"cutAround": ["twin"]})
    assert code == 0, out
    before = plain["planned"]["principal"]["controls"][0]["box"]
    after = cut["planned"]["principal"]["controls"][0]["box"]
    assert before["z1"] < 0.125 <= after["z1"] and after["z2"] == before["z2"]
    assert cut["planned"]["principal"]["doors"][0]["open"] == plain["planned"]["principal"]["doors"][0]["open"]


# cutAround that names itself, a part, an unknown id or a non-string exits 2 naming the row. Mutations in prepare_controls:
# the whole check removed (every row builds); the `kinds[i] != "part"` test removed (the part row builds); `i != cid`
# removed (the self-naming row builds).
@pytest.mark.parametrize("bad", [["knob"], ["nobody"], [3], ["slab"]])
def test_bad_cut_around_exits_two(tmp_path, capsys, bad):
    spec = [dict(TWIN, elements=["LeafA"]), dict(TURN, cutAround=bad), part("slab", "LeafB")]
    code, out, _ = measure(tmp_path, capsys, LEAVES + [KNOB], SLIDE, controls=spec)
    assert code == 2 and "cutAround" in out, (bad, out)


def id_less(entry):
    named = [c["box"] for c in entry.get("controls", [])]
    return [b for b in entry["selectionBoxes"] if b not in named]


# A part row gives one selection box in a cell however many pieces it draws there: the bounds of the two blocks. Mutation:
# a part's refs made fit groups in `prepare_controls` (`fitting == "elements" or kind == "part"`: two boxes).
def test_a_part_of_two_pieces_gives_one_box_in_its_cell(tmp_path, capsys):
    shape = two_cells(box("A", [2, 4, 2], [5, 8, 5]), box("B", [10, 4, 10], [13, 8, 13]))
    code, out, plan = measure(tmp_path, capsys, shape, controls=[part("pair", "A", elements=["A", "B"]), BODY])
    assert code == 0, out
    assert [e for _, e in control_boxes(plan, "pair")] == [(2, 4, 2, 13, 8, 13)]


# A part across cells gives in each cell the bounds of what it draws there, not its hull cut at the cell: an L of a post
# in the west cell and a foot running on into the east cell gives the foot's end alone in the east cell, no box over the
# air beside the post. Mutation: `drawn_pieces` skipped in `prepare_controls` (the east box rises to the post's top, y 2
# to 14).
def test_a_part_across_cells_gives_its_drawn_bounds_in_each_cell(tmp_path, capsys):
    frame = two_cells(box("Foot", [2, 2, 4], [20, 4, 8]), box("Post", [2, 4, 4], [4, 14, 8]))
    code, out, plan = measure(tmp_path, capsys, frame, controls=[part("frame", "Foot", elements=["Foot", "Post"]), BODY])
    assert code == 0, out
    assert sorted(e for _, e in control_boxes(plan, "frame")) == [(0, 2, 4, 4, 4, 8), (2, 2, 4, 16, 14, 8)]


# A control meeting the L's foot cuts the drawn bounds in each cell, not the hull: a knob in the air above the foot in
# the east cell leaves the east box the foot's end alone. Mutation: `hull_boxes` returning the hull of the pieces (three
# boxes over the air up to y 14 in the east cell).
def test_a_control_over_a_part_across_cells_cuts_its_drawn_bounds(tmp_path, capsys):
    frame = two_cells(box("Foot", [2, 2, 4], [20, 4, 8]), box("Post", [2, 4, 4], [4, 14, 8]), box("Knob", [17, 8, 4], [19, 10, 8]))
    controls = [ctl("knob", "Knob"), part("frame", "Foot", elements=["Foot", "Post"]), BODY]
    code, out, plan = measure(tmp_path, capsys, frame, controls=controls)
    assert code == 0, out
    assert sorted(e for _, e in control_boxes(plan, "frame")) == [(0, 2, 4, 4, 4, 8), (2, 2, 4, 16, 14, 8)]


# An instrument keeps its covering slab in each cell, the gap between its pieces included: the two rims of a wheel 22
# voxels apart give the hull cut at the cell edge, x 4 to 16 and 0 to 12. Mutation: an instrument's refs made fit groups
# in `prepare_controls` (`fitting == "elements" or kind == "instrument"`: x 4 to 6 and 10 to 12).
def test_an_instrument_keeps_its_slab_over_the_gap_in_each_cell(tmp_path, capsys):
    rims = [box("Floor", [0, 0, 0], [32, 2, 16]), box("RimW", [4, 4, 6], [6, 12, 10]), box("RimE", [26, 4, 6], [28, 12, 10])]
    gauge = {"id": "wheel", "glyph": "G", "kind": "instrument", "elements": ["RimW", "RimE"], "verb": "shows the speed"}
    code, out, plan = measure(tmp_path, capsys, rims, controls=[gauge])
    assert code == 0, out
    assert sorted(e for _, e in control_boxes(plan, "wheel")) == [(0, 4, 6, 12, 12, 10), (4, 4, 6, 16, 12, 10)]


# A declared cell with no box writes `collisionBoxes: []` and `selectionBoxes: []` in a plan without parts: the cell
# drawn only by a rail that never collides. Mutation: the `coll == []` branch of `apply_controls` removed (no
# selectionBoxes key).
def test_a_declared_cell_with_no_box_writes_empty_lists(tmp_path, capsys):
    shape = [box("Body", [0, 0, 0], [16, 16, 16]), box("Rail", [16, 0, 0], [32, 16, 16])]
    code, out, plan = measure(tmp_path, capsys, shape, noCollide=["Rail"])
    assert code == 0, out
    row = entry(plan, (1, 0, 0))
    assert (row["collisionBoxes"], row["selectionBoxes"]) == ([], [])


# A collision box of a declared cell that no selection box meets fails the plan with an `unselected` row naming the cell
# and the colliding elements: the body slab once its part row is gone. Mutation: `unselected_boxes` returning {} (exit 0,
# no row).
def test_a_collision_box_no_selection_meets_is_unselected(tmp_path, capsys):
    shape = two_cells(box("Anvil", [4, 2, 4], [10, 6, 10]))
    code, out, plan = measure(tmp_path, capsys, shape, controls=[part("anvil", "Anvil"), BODY])
    assert code == 0, out
    assert not any("unselected" in c for c in plan["planned"]["cells"])
    code, out, plan = measure(tmp_path, capsys, shape, controls=[part("anvil", "Anvil")])
    assert code == 1
    assert (cells(plan)[(1, 0, 0)]["unselected"], cells(plan)[(1, 0, 0)]["unselectedBy"]) == (1, ["Body"])
    assert "unselected (1, 0, 0): 1 collision boxes no selection box meets: Body" in out


# A selection box written past 0..16 in a neighbour cell selects the collision it reaches over; the cell's own empty
# selection does not. Mutation: `unselected_boxes` reading only each cell's own selection boxes (cell (0, 0, 0) listed).
def test_a_selection_box_from_a_neighbour_cell_selects():
    hang = {"x1": -0.25, "y1": 0, "z1": 0, "x2": 0.5, "y2": 1, "z2": 1}
    entries = {(0, 0, 0): {"selectionBoxes": []}, (1, 0, 0): {"selectionBoxes": [hang]}}
    collision = {(0, 0, 0): [((12, 0, 0), (16, 4, 4))], (1, 0, 0): [((0, 0, 0), (8, 16, 16))]}
    assert layout.unselected_boxes(entries, collision) == {}
    assert layout.unselected_boxes({**entries, (1, 0, 0): {"selectionBoxes": []}}, collision) == {
        (0, 0, 0): [((12, 0, 0), (16, 4, 4))], (1, 0, 0): [((0, 0, 0), (8, 16, 16))]}


def six_cap(monkeypatch):
    monkeypatch.setattr(layout, "cell_fit", lambda mask, forb: layout.cell_boxes(mask, forb, 8) + (8,))


# A cell without a door writes at most four selection boxes with no id, joined clear of its control box, whether it
# holds a control or is selected by its collision; collision keeps the six (the fit's cap raised to eight). Mutation:
# the `cap_base` join in `apply_controls` skipped (six boxes with no id).
def test_a_cell_writes_at_most_four_boxes_with_no_id(tmp_path, capsys, monkeypatch):
    six_cap(monkeypatch)
    code, out, plan = measure(tmp_path, capsys, spotted(), turning("Wheel"), controls=[WHEEL])
    p = plan["planned"]["principal"]
    wheel = extent(p["controls"][0]["box"])
    assert code == 0, out
    assert len(p["collisionBoxes"]) == 6 and len(id_less(p)) == 4
    assert not any(layout.overlap((b[:3], b[3:]), (wheel[:3], wheel[3:])) for b in map(extent, id_less(p)))
    cubes = [box(f"C{i}", list(lo), list(hi)) for i, (lo, hi) in enumerate(SIX)]
    code, out, plan = measure(tmp_path, capsys, cubes)
    p = plan["planned"]["principal"]
    assert code == 0, out
    assert len(p["collisionBoxes"]) == 6 and len(p["selectionBoxes"]) == 4


# A door cell may write as many boxes with no id as it has collision boxes, every other cell four. Mutation: the door
# term of `base_cap` removed (the door cell reads 4).
def test_a_door_cell_caps_at_its_collision_count():
    six = [((0, 0, 0), (1, 1, 1))] * 6
    assert layout.base_cap({"doors": [{}]}, six) == 6 and layout.base_cap({}, six) == 4
    assert layout.base_cap({"doors": [{}]}, six[:2]) == 4


L1 = ((0, 0, 0), (1, 1, 1))
L2 = ((2, 0, 0), (3, 1, 1))
L3 = ((1, 0, 0), (2, 5, 1))


# The pair whose join adds least is joined; a join over a `clear` box is never made, nor with `disjoint` one over another
# box; when no pair may join the smallest box goes. Mutations: the `clear` test dropped from `cap_base` (the join over
# the control is made); the `disjoint` test dropped (L1 and L2 join over L3); the fallback dropping the largest box
# (`max` for `min`: L1 stays, not L2).
def test_cap_base_joins_the_cheapest_allowed_pair():
    assert layout.cap_base([L1, L2, L3], 2, []) == [((0, 0, 0), (3, 1, 1)), L3]
    assert layout.cap_base([L1, L2, L3], 2, [], disjoint=True) == [((0, 0, 0), (2, 5, 1)), L2]
    assert layout.cap_base([L1, L2], 1, [((1, 0, 0), (2, 1, 1))]) == [L2]
    assert layout.cap_base([L1, L2, L3], 3, [((9, 9, 9), (10, 10, 10))]) == sorted([L1, L2, L3])


# A join of base boxes keeps clear of the cell's control boxes and of its doors' openings. Mutation: the openings left
# out of `kept_clear` (only the control box is returned).
def test_base_joins_keep_clear_of_controls_and_openings():
    opening = {"x1": 0.25, "y1": 0, "z1": 0, "x2": 0.75, "y2": 0.75, "z2": 0.125}
    knob = ((1, 1, 1), (2, 2, 2))
    assert layout.kept_clear({"doors": [{"opening": [opening]}]}, [knob]) == [knob, ((4, 0, 0), (12, 12, 2))]


# A part row marked `reading` keeps its hull cut at each cell, the gap between its pieces included: two blocks in two
# cells give x 2 to 16 and 0 to 14; without the key the row gives the bounds of what it draws, x 2 to 4 and 12 to 14.
# Mutation: `reading` ignored in `prepare_controls` (the reading row gives the drawn bounds).
def test_a_reading_part_keeps_its_slab_over_the_gap(tmp_path, capsys):
    shape = lambda: two_cells(box("A", [2, 4, 4], [4, 8, 8]), box("B", [28, 4, 4], [30, 8, 8]))
    rows = lambda **kw: [part("disc", "A", elements=["A", "B"], **kw), BODY]
    code, out, plan = measure(tmp_path, capsys, shape(), controls=rows(reading=True))
    assert code == 0, out
    assert sorted(e for _, e in control_boxes(plan, "disc")) == [(0, 4, 4, 14, 8, 8), (2, 4, 4, 16, 8, 8)]
    code, out, plan = measure(tmp_path, capsys, shape(), controls=rows())
    assert code == 0, out
    assert sorted(e for _, e in control_boxes(plan, "disc")) == [(2, 4, 4, 4, 8, 8), (12, 4, 4, 14, 8, 8)]


# A `reading` key that is not a bool, or on a row that is not a part, exits 2. Mutations: the check dropped (the
# instrument row measures with exit 0); the bool test dropped (the string "false" measures as true).
def test_reading_is_a_bool_and_only_on_a_part_row(tmp_path, capsys):
    shape = two_cells(box("A", [2, 4, 4], [4, 8, 8]))
    bad = [{"id": "g", "kind": "instrument", "elements": ["A"], "verb": "read", "reading": True}, BODY]
    code, out, _ = measure(tmp_path, capsys, shape, controls=bad)
    assert code == 2 and "reading" in out, out
    code, out, _ = measure(tmp_path, capsys, shape, controls=[part("disc", "A", reading="false"), BODY])
    assert code == 2 and "reading" in out, out


# Two parts in one cell: the frame's joined box is cut clear of the lump's box, not swallowing it. Mutation: the other
# parts' boxes dropped from the cutters of a part's joined box in `apply_controls` (the frame is one box over the lump).
def test_a_parts_joined_box_is_cut_clear_of_another_part_in_its_cell(tmp_path, capsys):
    shape = [box("Base", [0, 0, 0], [16, 2, 16]), box("Post", [0, 2, 0], [2, 14, 2]), box("Lump", [6, 2, 6], [10, 6, 10])]
    code, out, plan = measure(tmp_path, capsys, shape, controls=[part("frame", "Base", elements=["Base", "Post"]), part("lump", "Lump")])
    assert code == 0, out
    lump = part_boxes(plan, "lump")
    assert len(lump) == 1
    frame = part_boxes(plan, "frame")
    assert len(frame) > 1
    assert not [f for f in frame for l in lump if all(f[k + "1"] < l[k + "2"] and l[k + "1"] < f[k + "2"] for k in "xyz")]


def unit(*b):
    return {"x1": b[0] / 16, "y1": b[1] / 16, "z1": b[2] / 16, "x2": b[3] / 16, "y2": b[4] / 16, "z2": b[5] / 16}


def stacked(*extra):
    return [box("Body", [0, 0, 0], [16, 32, 16]), *extra]


def nested():
    """`framed(12)` with a wicket set in the hatch: shape, clips and the two door rows, the wicket `within` the hatch."""
    shape, _ = framed(12)
    shape.append(box("Wicket", [6, 6, 2], [10, 10, 3]))

    def swing(name, element, x):
        keys = [{"frame": f, "elements": {element: {"offsetX": v, "offsetY": 0, "offsetZ": 0}}} for f, v in ((0, 0), (5, x), (9, 0))]
        return {"name": name, "code": name, "quantityframes": 10, "onAnimationEnd": "Repeat", "keyframes": keys}

    wicket = {"id": "wicket", "glyph": "W", "kind": "door", "elements": ["Wicket"], "verb": "opens the peep",
              "shut": "rest", "open": "wink@5", "within": "hatch"}
    return shape, [swing("swing", "Hatch", 4), swing("wink", "Wicket", 3)], [DOOR, wicket]


# A door's `within` reaches its measured doors record; a door set in none carries none.
# Mutation: the `within` key not written into the measured record (the wicket's record lacks it).
def test_a_door_within_another_carries_it_to_the_plan(tmp_path, capsys):
    shape, clips, controls = nested()
    code, out, plan = measure(tmp_path, capsys, shape, clips, controls=controls)
    assert code == 0, out
    doors = {d["control"]: d for d in plan["planned"]["principal"]["doors"]}
    assert doors["wicket"]["within"] == "hatch" and "within" not in doors["hatch"]


# `within` names another door and only a door takes it; each case passes only its own clause. Mutations: the
# `isinstance` clause dropped (a list is a TypeError, not a refusal); the row-kind clause dropped (a control within the
# hatch passes); the named-kind clause dropped (a door within a control passes); the self clause dropped (a door within
# itself passes).
def test_spec_within_names_another_door(tmp_path, capsys):
    shape, clips, (hatch, wicket) = nested()
    shape.append(box("Knob", [1, 13, 2], [3, 15, 4]))
    knob = ctl("knob", "Knob")
    for rows in ([hatch, {**wicket, "within": ["hatch"]}, knob],
                 [hatch, wicket, {**knob, "within": "hatch"}],
                 [hatch, {**wicket, "within": "knob"}, knob],
                 [hatch, {**wicket, "within": "wicket"}, knob]):
        code, out, _ = measure(tmp_path, capsys, shape, clips, controls=rows)
        assert code == 2 and "is not a door set in another door" in out, (rows, out)
    assert measure(tmp_path, capsys, shape, clips, controls=[hatch, wicket, knob])[0] in (0, 1)


def shipped(tmp, capsys, *flags, **spec):
    """`measure` of a two-cell shape against tmp/l.json; returns (exit code, printed text, the file's text)."""
    shape = two_cells(box("Knob", [18, 4, 6], [22, 8, 10]))
    (tmp / "copy.json").write_text(json.dumps({"textures": {"iron": "x"}, "elements": shape}))
    (tmp / "spec.json").write_text(json.dumps({"copy": "copy.json", "layout": "l.json", **spec}))
    code = layout.cli(["measure", str(tmp / "spec.json"), "--exmods", str(tmp), *flags])
    return code, capsys.readouterr().out, (tmp / "l.json").read_text()


STALE = json.dumps({"schema": 1, "cells": [{"at": [1, 0, 0], "collision": []}]})


# Fails when --check writes the layout or exits 0 on a difference, or a plain measure leaves the file or does not
# agree with what it wrote.
def test_measure_checks_and_rewrites_a_shipped_layout(tmp_path, capsys):
    (tmp_path / "l.json").write_text(STALE)
    code, out, text = shipped(tmp_path, capsys, "--check")
    assert code == 1 and text == STALE and "layout: cell (1, 0, 0) collision" in out, out
    code, out, text = shipped(tmp_path, capsys)
    assert code == 0 and text != STALE, out
    assert shipped(tmp_path, capsys, "--check")[0] == 0


# Fails when a measure that fails rewrites the layout.
def test_a_failed_measure_leaves_the_layout(tmp_path, capsys):
    (tmp_path / "l.json").write_text(STALE)
    code, out, text = shipped(tmp_path, capsys, controls=[ctl("knob", "Knob", box=[[0, 0, 0], [1, 1, 1]]), ctl("two", "Knob", box=[[0, 0, 0], [1, 1, 1]])])
    assert code == 1 and text == STALE and "left as it is" in out, out


# Fails when --check exits 0 over a layout that holds what a refused measure planned.
def test_check_fails_on_a_refused_measure(tmp_path, capsys):
    rows = [ctl(i, "Knob", box=[[0, 0, 0], [1, 1, 1]]) for i in ("knob", "two")]
    (tmp_path / "l.json").write_text(STALE)
    shipped(tmp_path, capsys, "--out", str(tmp_path / "p.json"), controls=rows)
    plan = json.loads((tmp_path / "p.json").read_text())
    held = asset.remeasured(json.loads(STALE), asset.plan_attributes(plan))[0]
    (tmp_path / "l.json").write_text(json.dumps(held))
    code, out, _ = shipped(tmp_path, capsys, "--check", controls=rows)
    assert code == 1 and "as measured" in out, out


# A control box crossing a face into a declared cell is written in that cell too, same id, cut at the face, as a
# control box and a selection box beside the cell's own; the home row keeps the part inside its cell. Mutation:
# `reach_pieces` writing nothing to the neighbour (the cell above holds no knob box).
def test_a_control_box_past_a_face_is_written_in_the_cell_it_reaches():
    knob = {"id": "knob", "box": unit(4, 8, 4, 12, 24, 12)}
    extra = {(0, 0, 0): {"controls": [knob], "selectionBoxes": [knob["box"]]}, (0, 1, 0): {}}
    full = unit(0, 0, 0, 16, 16, 16)
    assert layout.reach_pieces(extra, {(0, 0, 0), (0, 1, 0)}, {(0, 1, 0): [full]}) == []
    assert extra[(0, 0, 0)] == {"controls": [{"id": "knob", "box": unit(4, 8, 4, 12, 16, 12)}],
                                "selectionBoxes": [unit(4, 8, 4, 12, 16, 12)]}
    assert extra[(0, 1, 0)] == {"controls": [{"id": "knob", "box": unit(4, 0, 4, 12, 8, 12)}],
                                "selectionBoxes": [full, unit(4, 0, 4, 12, 8, 12)]}


# A door leaf proud of the wall that reaches half a cell up is written in both cells, its shut, open and opening boxes
# each, and is not a failure: after the cut no piece is past a cell on two axes. Mutation: `reach_pieces` leaving
# doors alone (the cell above holds no door, the home row keeps y 8..24 and the box fails on two axes).
def test_a_door_leaf_proud_of_the_wall_is_written_in_both_cells():
    leaf = lambda lo, hi: [unit(-3, lo, 0, 0, hi, 2)]
    door = {"control": "hatch", "opening": leaf(8, 24), "open": leaf(8, 24), "shut": leaf(8, 24), "openCollides": False}
    extra = {(0, 0, 0): {"doors": [door]}, (0, 1, 0): {}}
    assert layout.reach_pieces(extra, {(0, 0, 0), (0, 1, 0)}, {}) == []
    assert extra[(0, 0, 0)]["doors"] == [{**door, "opening": leaf(8, 16), "open": leaf(8, 16), "shut": leaf(8, 16)}]
    assert extra[(0, 1, 0)]["doors"] == [{**door, "opening": leaf(0, 8), "open": leaf(0, 8), "shut": leaf(0, 8)}]


# A box past a face on one axis and past another face on a second lies past a cell on two axes: the plan fails and names
# the cell, the id and the box. A box past one axis only passes. Mutation: the guard loop at the end of `reach_pieces`
# removed (exit 0).
def test_a_box_past_the_cell_on_two_axes_fails_the_plan(tmp_path, capsys):
    shape = stacked(box("Knob", [6, 4, 6], [10, 8, 10]))
    corner = ctl("knob", "Knob", box=[[-1, 17, 4], [0, 20, 12]], home=[0, 0, 0])
    code, out, plan = measure(tmp_path, capsys, shape, controls=[corner])
    assert code == 1 and any("control box of knob in [0, 0, 0] lies past the cell on two axes" in f for f in plan["planned"]["failures"]), out
    flat = ctl("knob", "Knob", box=[[-1, 4, 4], [0, 8, 12]], home=[0, 0, 0])
    code, out, _ = measure(tmp_path, capsys, shape, controls=[flat])
    assert code == 0, out


# Fails when --check without a layout in the spec measures.
def test_check_needs_a_layout(tmp_path, capsys):
    (tmp_path / "spec.json").write_text(json.dumps({"copy": "copy.json"}))
    assert layout.cli(["measure", str(tmp_path / "spec.json"), "--exmods", str(tmp_path), "--check"]) == 2
    assert "--check needs" in capsys.readouterr().out
