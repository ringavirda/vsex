import json

import pytest

from vsshape import asset, layout


def corners(*v, **extra):
    return {**dict(zip(asset.CORNERS, [x / 16 for x in v])), **extra}


BODY = (0, 0, 0, 16, 9, 8)
BLADE = (0, 5, 8, 15, 10, 11)


def stages(*elements):
    rows = [{"addElements": e} for e in elements]
    return [{"name": asset.CONSTRUCTION, "properties": {"stages": rows}}]


def golden(**attributes):
    return {
        "shape": {"base": "x:y", "selectiveElements": ["Base/*"]},
        "attributes": {
            "fillerOffsets": [
                {
                    "x": -1,
                    "y": 0,
                    "z": 0,
                    "allowAttach": True,
                    "collisionBoxes": [corners(*BODY), corners(*BLADE, stage=1)],
                    "selectionBoxes": [corners(*BODY)],
                    "controls": [{"id": "blades", "box": corners(*BLADE, stage=1)}],
                },
                {"x": 0, "y": 1, "z": 0, "collisionBoxes": [], "selectionBoxes": []},
                {"x": 0, "y": 2, "z": 0},
            ],
            "principalCell": {"collisionBox": corners(-1, 0, 3, 16, 13, 16)},
            "controls": [{"id": "blades", "kind": "control", "alsoIds": ["die"], "stage": 1}],
            **attributes,
        },
        "entityBehaviors": stages(["Base"], ["Cutter/A", "Cutter/B"]),
    }


def plan():
    row = golden()["attributes"]["fillerOffsets"][0]
    boxes = [corners(*BODY), corners(*BLADE)]
    row.update(collisionBoxes=boxes, selectionBoxes=boxes, controls=[{"id": "blades", "box": corners(*BLADE)}])
    rest = golden()["attributes"]["fillerOffsets"][1:]
    return {
        "schema": "layout-recap/1",
        "attributes": {"fillerOffsets": [row, *rest]},
        "planned": {
            "principal": golden()["attributes"]["principalCell"],
            "controls": [
                {"id": "blades", "kind": "control", "alsoIds": ["die"], "stage": 1},
                {"id": "unplaced", "kind": "control"},
            ],
        },
    }


def run(tmp_path, capsys, source, *args, **files):
    path = tmp_path / "source.json"
    path.write_text(json.dumps(source))
    for name, data in files.items():
        (tmp_path / name).write_text(json.dumps(data))
        args = (*args, f"--{name}", str(tmp_path / name))
    code = layout.cli(["to-asset", str(path), *args])
    out, err = capsys.readouterr()
    return code, json.loads(out) if out else None, err


# Fails when a control's stage index is not written as its name, a box loses its stage or its sixteenths.
def test_a_table_becomes_cells_controls_and_stages(tmp_path, capsys):
    code, made, err = run(tmp_path, capsys, golden(), "--stages", "base,cutter")
    assert code == 0
    assert made == {
        "schema": 1,
        "controls": [{"id": "blades", "kind": "control", "alsoIds": ["die"], "stage": "cutter"}],
        "stages": [{"name": "base", "elements": ["Base"]}, {"name": "cutter", "elements": ["Cutter/A", "Cutter/B"]}],
        "cells": [
            {"at": [0, 0, 0], "collision": [{"box": [-1, 0, 3, 16, 13, 16]}]},
            {
                "at": [-1, 0, 0],
                "collision": [{"box": list(BODY)}, {"box": list(BLADE), "stage": "cutter"}],
                "selection": [{"box": list(BODY)}],
                "controls": [{"id": "blades", "box": {"box": list(BLADE), "stage": "cutter"}}],
            },
            {"at": [0, 1, 0], "collision": [], "selection": []},
            {"at": [0, 2, 0]},
        ],
    }
    assert err == 'definition keeps (-1, 0, 0): {"allowAttach": true}\n'


# Fails when a later control's own box stays a selection box of the cell or its collision stands from the start.
def test_a_plan_gives_the_file_its_table_gives(tmp_path, capsys):
    table = run(tmp_path, capsys, golden(), "--stages", "base,cutter")[1]
    made = run(tmp_path, capsys, plan(), "--stages", "base,cutter", definition=golden())[1]
    assert made == table


# Fails when a plan control that only a track carries is left out, its track is written into the file, or the report
# that its boxes go in `moving` is dropped.
def test_a_tracked_plan_control_is_declared_without_its_track(tmp_path, capsys):
    source = plan()
    box = corners(*BODY)
    voxels = dict(zip(asset.CORNERS, [1, 2, 3, 4, 5, 6]))
    source["planned"]["controls"][1]["track"] = {"box": voxels, "keys": {"run": [{"frame": 2, "box": voxels}]}}
    source["planned"]["principal"] = {"collisionBox": box}
    _, made, err = run(tmp_path, capsys, source, "--stages", "base,cutter", definition=golden())
    assert made["controls"][1] == {"id": "unplaced", "kind": "control"}
    assert "control unplaced: its boxes go in `moving`" in err


# Fails when a door's leaves stay in cell units, or a removed element or reach is dropped.
def test_doors_reaches_and_removed_elements(tmp_path, capsys):
    leaf = corners(0, 0, 0, 16, 16, 2)
    door = {"control": "lid", "shut": [leaf], "open": [], "opening": [leaf], "openCollides": True, "within": "hatch"}
    source = golden(
        fillerOffsets=[{"x": 0, "y": 0, "z": 1, "doors": [door], "reach": [{"x": 0, "y": 1, "z": 0, "collisionBoxes": [leaf]}]}],
        controls=[{"id": "lid", "kind": "door", "alsoIds": [], "stage": 0}],
    )
    source["entityBehaviors"][0]["properties"]["stages"][1]["removeElements"] = ["Base/Jig"]
    made = run(tmp_path, capsys, source, "--stages", "base,cutter")[1]
    slab = [0, 0, 0, 16, 16, 2]
    assert made["cells"][1] == {
        "at": [0, 0, 1],
        "doors": [{"control": "lid", "shut": [slab], "open": [], "opening": [slab], "openCollides": True, "within": "hatch"}],
        "reach": [{"at": [0, 1, 0], "collision": [{"box": slab}]}],
    }
    assert made["controls"] == [{"id": "lid", "kind": "door"}]
    assert made["stages"][1]["removes"] == ["Base/Jig"]


# Fails when a type's own attributes do not go over the shared ones.
def test_a_type_is_merged_over_the_shared_attributes(tmp_path, capsys):
    source = golden()
    source["attributesByType"] = {"*-pit": {"fillerOffsets": [{"x": 3, "y": 0, "z": 0}]}}
    made = run(tmp_path, capsys, source, "--stages", "base,cutter", "--type", "*-pit")[1]
    assert [c["at"] for c in made["cells"]] == [[0, 0, 0], [3, 0, 0]]
    assert made["controls"][0]["id"] == "blades"


# Fails when the shape's elements are not compared with the first stage's.
def test_selective_elements_that_differ_are_named(tmp_path, capsys):
    source = golden()
    source["shape"]["selectiveElements"] = ["Base/*", "Legs/*"]
    code, _, err = run(tmp_path, capsys, source, "--stages", "base,cutter")
    assert code == 0
    assert "only the shape ['Legs/*'], only the stage []" in err


# Each case is refused by one check alone; it fails when that check is removed.
@pytest.mark.parametrize(
    "source, names, says",
    [
        (golden(), "base", "2 stages, --stages names 1"),
        (golden(), "base,base", "one name a stage"),
        ({**golden(), "schema": "layout-recap/2"}, "base,cutter", "not 'layout-recap/1'"),
        (golden(fillerOffsets=[{"x": 1, "y": 0, "z": 0, "glow": 1}]), "base,cutter", "no layout key for glow"),
        (golden(principalCell={"collisionBox": corners(*BODY, tint=1)}), "base,cutter", "a box holds tint"),
        (golden(principalCell={"collisionBox": corners(*BODY, stage=7)}), "base,cutter", "stage 7 has no name"),
    ],
)
def test_a_source_a_layout_cannot_hold_exits_two(tmp_path, capsys, source, names, says):
    code, made, err = run(tmp_path, capsys, source, "--stages", names)
    assert code == 2 and made is None
    assert says in err


# Fails when the file goes to standard output with --out given, or its folder is not made.
def test_out_writes_the_file(tmp_path, capsys):
    out = tmp_path / "layouts" / "forming" / "x.json"
    code, made, _ = run(tmp_path, capsys, golden(), "--stages", "base,cutter", "--out", str(out))
    assert code == 0 and made is None
    assert json.loads(out.read_text())["schema"] == 1


# Fails when a control's element references are left out, or keep the plan's Root/ before a top-level element.
def test_a_plan_control_keeps_its_elements_as_paths(tmp_path, capsys):
    source = plan()
    source["planned"]["controls"][0]["elements"] = ["Root/Blade", "-Root/Blade/Edge", "Base/Cube1"]
    made = run(tmp_path, capsys, source, "--stages", "base,cutter", definition=golden())[1]
    assert made["controls"][0]["elements"] == ["Blade", "-Blade/Edge", "Base/Cube1"]


def layout_file(**cells):
    return {
        "schema": 1,
        "controls": [{"id": "blades", "kind": "control", "elements": ["Old"]}],
        "stages": [{"name": "base", "elements": ["Base"]}, {"name": "cutter", "elements": ["Cutter"]}],
        "cells": [{"at": [-1, 0, 0], **cells}, {"at": [5, 0, 0], "collision": []}],
    }


WRONG = [{"box": [0, 0, 0, 1, 1, 1]}]


# Fails when an unmarked value is not rewritten, a box list holding a pinned box is, a cell no longer measured
# stays, a measured one is not added, or a control keeps its old elements.
def test_remeasured_takes_the_unmarked_values():
    held = layout_file(collision=WRONG, selection=[{"box": [0, 0, 0, 2, 2, 2], "pinned": True}])
    attributes = asset.plan_attributes(plan())
    attributes["controls"][0]["elements"] = ["Root/Blade"]
    made, changed = asset.remeasured(held, attributes)
    by_at = {tuple(c["at"]): c for c in made["cells"]}
    assert by_at[(-1, 0, 0)]["collision"] == [{"box": list(BODY)}, {"box": list(BLADE), "stage": "cutter"}]
    assert by_at[(-1, 0, 0)]["selection"] == [{"box": [0, 0, 0, 2, 2, 2], "pinned": True}]
    assert (5, 0, 0) not in by_at and (0, 1, 0) in by_at
    assert made["controls"][0]["elements"] == ["Blade"]
    assert "cell (-1, 0, 0) selection" not in changed and "cell (5, 0, 0) is no longer measured" in changed


# Fails when a `pinned` or an `emptied` cell takes the measure.
@pytest.mark.parametrize("mark", ["pinned", "emptied"])
def test_remeasured_keeps_a_marked_cell(mark):
    held = layout_file(**{mark: True, "collision": WRONG})
    made, changed = asset.remeasured(held, asset.plan_attributes(plan()))
    assert made["cells"][0] == held["cells"][0]
    assert not [c for c in changed if c.startswith("cell (-1, 0, 0)")]


# A door's measure carries no stage, so the held one stands; a stage the measure does carry is taken.
# Fails when the absent stage is written over the held one, or a measured stage is ignored.
def test_remeasured_keeps_a_stage_the_measure_lacks():
    held = {"schema": 1, "cells": [], "controls": [{"id": "door", "kind": "door", "stage": "door"},
                                                   {"id": "cope", "kind": "part", "stage": "base"}]}
    measured = {"controls": [{"id": "door", "kind": "door"}, {"id": "cope", "kind": "part", "stage": 1}],
                "principalCell": {}, "fillerOffsets": []}
    held["stages"] = [{"name": "base", "elements": []}, {"name": "door", "elements": []}]
    made, changed = asset.remeasured(held, measured)
    assert [c["stage"] for c in made["controls"]] == ["door", "door"]
    assert "control door stage" not in changed and "control cope stage" in changed


# Fails when digits past the fourth decimal count as a difference, or a change in the fourth does not.
def test_comparable_rounds_to_four_decimals():
    held = [{"box": [6.0, 0, 0, 10, 12.66670036315918, 16]}]
    assert asset.comparable("collision", held) == asset.comparable("collision", [{"box": [6, 0, 0, 10, 12.6667, 16]}])
    assert asset.comparable("collision", held) != asset.comparable("collision", [{"box": [6, 0, 0, 10, 12.6668, 16]}])


# Fails when box order alone counts as a difference.
def test_remeasured_of_its_own_result_differs_in_nothing():
    attributes = asset.plan_attributes(plan())
    made = asset.remeasured(layout_file(collision=WRONG), attributes)[0]
    made["cells"][0]["collision"].reverse()
    assert asset.remeasured(made, attributes) == (made, [])
