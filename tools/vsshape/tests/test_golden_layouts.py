import json

import pytest

from vsshape import asset, layout
from vsshape.checks import footsweep
from vsshape.checks.common import LayoutFileError, filler_offsets, resolved_golden

LAYOUT = {
    "schema": 1,
    "controls": [{"id": "lid", "kind": "part", "stage": "top"}],
    "stages": [
        {"name": "base", "elements": ["Base"]},
        {"name": "top", "elements": ["Top"], "removes": ["Base/Cap"]},
    ],
    "cells": [
        {"at": [0, 0, 0], "collision": [{"box": [0, 0, 0, 16, 8, 16]}], "selection": [{"box": [0, 0, 0, 16, 8, 16]}]},
        {
            "at": [1, 0, 0],
            "collision": [{"box": [0, 0, 0, 16, 16, 16], "stage": "top"}],
            "controls": [{"id": "lid", "box": {"box": [0, 8, 0, 16, 16, 16], "stage": "top"}}],
        },
    ],
}
LONE = {"schema": 1, "cells": [{"at": [0, 0, 0], "collision": [{"box": [0, 0, 0, 16, 4, 16]}]}]}
BROKEN = {"schema": 1, "cells": [{"at": [0, 0, 0]}, {"at": [1, 0, 0], "collision": [{"box": [5, 0, 0, 5, 8, 16]}]}]}


def mod(tmp_path, layouts=None, **blocks):
    """A repository with one mod: layouts by name under assets, blocktype goldens under tests."""
    (tmp_path / ".git").mkdir(exist_ok=True)
    folder = tmp_path / "mods" / "demo"
    (folder / "assets" / "demo" / "layouts").mkdir(parents=True, exist_ok=True)
    (folder / "tests" / "goldens").mkdir(parents=True, exist_ok=True)
    for name, body in (layouts or {"box": LAYOUT}).items():
        (folder / "assets" / "demo" / "layouts" / f"{name}.json").write_text(json.dumps(body))
    paths = {}
    for name, definition in blocks.items():
        paths[name] = folder / "tests" / "goldens" / f"{name}.json"
        paths[name].write_text(json.dumps(definition))
    return paths


def block(**attributes):
    rows = [{"name": "ExRightClickConstructable", "properties": {"stages": [{"name": "base"}, {"name": "top"}]}}]
    return {"code": "x", "entityBehaviors": rows, "attributes": attributes}


# A layout block reads as the rows the layout stands for, in fractions of the cell with stages as indices.
# Mutation: the box scale 16 in `corners` changed to 8 (every fraction doubles).
def test_layout_block_reads_as_its_rows(tmp_path):
    g = mod(tmp_path, plain=block(layout="demo:box"))["plain"]
    data = resolved_golden(g)
    a = data["attributes"]
    assert "layout" not in a
    (row,) = a["fillerOffsets"]
    assert (row["x"], row["y"], row["z"]) == (1, 0, 0)
    assert row["collisionBoxes"] == [{"x1": 0, "y1": 0, "z1": 0, "x2": 1, "y2": 1, "z2": 1, "stage": 1}]
    assert row["controls"][0]["box"]["y1"] == 0.5
    assert a["principalCell"]["collisionBoxes"][0]["y2"] == 0.5
    assert a["controls"] == [{"id": "lid", "kind": "part", "alsoIds": [], "stage": 1}]


# A control keeps the elements its layout lists. Mutation: `elements` not copied in `_Join.control`.
def test_layout_control_keeps_its_elements(tmp_path):
    listed = {**LAYOUT, "controls": [{"id": "lid", "elements": ["Top", "-Top/Knob"]}]}
    g = mod(tmp_path, {"box": listed}, plain=block(layout="demo:box"))["plain"]
    assert resolved_golden(g)["attributes"]["controls"][0]["elements"] == ["Top", "-Top/Knob"]


# Each stage gets the elements its name draws. Mutation: `removeElements` not written in `draw`.
def test_stages_get_their_elements(tmp_path):
    g = mod(tmp_path, plain=block(layout="demo:box"))["plain"]
    stages = resolved_golden(g)["entityBehaviors"][0]["properties"]["stages"]
    assert stages[0] == {"name": "base", "addElements": ["Base"]}
    assert stages[1] == {"name": "top", "addElements": ["Top"], "removeElements": ["Base/Cap"]}


# A row beside the layout keeps its behaviour and takes the boxes. Mutation: the row's keys not copied in `write`.
def test_row_beside_layout_keeps_behaviour(tmp_path):
    g = mod(tmp_path, rowed=block(layout="demo:box", fillerOffsets=[{"x": 1, "y": 0, "z": 0, "behaviors": [{"name": "P"}]}]))["rowed"]
    (row,) = filler_offsets(g)
    assert row["behaviors"] == [{"name": "P"}] and row["collisionBoxes"][0]["y2"] == 1


# A missing file is an error naming it, never an empty drawing. Mutation: `_locate` returning None-path as empty
# layout (no raise at the end).
def test_missing_layout_names_the_file(tmp_path):
    g = mod(tmp_path, gone=block(layout="demo:nowhere"))["gone"]
    with pytest.raises(LayoutFileError) as e:
        filler_offsets(g)
    assert e.value.file == "demo:layouts/nowhere.json" and "no such file" in str(e.value)


# An invalid layout names its file and field. Mutation: `corners` failing with an empty field.
def test_invalid_layout_names_file_and_field(tmp_path):
    g = mod(tmp_path, {"bad": BROKEN}, bad=block(layout="demo:bad"))["bad"]
    with pytest.raises(LayoutFileError) as e:
        filler_offsets(g)
    assert e.value.file.endswith("layouts/bad.json") and e.value.field == "cells[1].collision[0].box"


# A principalCell beside a layout is refused. Mutation: "principalCell" dropped from the keys `write` refuses.
def test_principal_beside_layout_refused(tmp_path):
    g = mod(tmp_path, held=block(layout="demo:box", principalCell={}))["held"]
    with pytest.raises(LayoutFileError, match="attributes.principalCell"):
        filler_offsets(g)


# The attributesByType entry is laid over attributes and written back whole; a type with no layout is untouched.
# Mutation: the merged attributes written to `attributes` in place of the entry.
def test_type_entry_names_the_layout(tmp_path):
    g = mod(tmp_path, typed={**block(), "attributesByType": {"*-a": {"layout": "demo:box"}, "*-b": {"fillerOffsets": []}}})["typed"]
    assert len(filler_offsets(g, "*-a")) == 1 and filler_offsets(g, "*-b") == []
    assert "layout" not in resolved_golden(g, "*-a")["attributesByType"]["*-a"]
    assert resolved_golden(g, "*-a")["attributes"] == {}


# A layout of the principal alone has no fillers and a principal. Mutation: the principal's boxes dropped in `write`.
def test_principal_only_layout(tmp_path):
    g = mod(tmp_path, {"lone": LONE}, lone={"code": "x", "attributes": {"layout": "demo:lone"}})["lone"]
    data = resolved_golden(g)["attributes"]
    assert data["fillerOffsets"] == [] and data["principalCell"]["collisionBoxes"][0]["y2"] == 0.25
    assert "controls" not in data


# A golden with no layout is returned as the file holds it. Mutation: `resolved_golden` always rebuilding attributes.
def test_golden_without_layout_unchanged(tmp_path):
    old = {"code": "x", "attributes": {"fillerOffsets": [{"x": 2, "y": 0, "z": 0}]}}
    g = mod(tmp_path, old=old)["old"]
    assert resolved_golden(g) == old


# Footsweep's golden cells come from the layout, and its CLI exits 2 naming a missing file. Mutation: `golden_cells`
# reading `fillerOffsets` straight off the file.
def test_footsweep_reads_layout_cells(tmp_path, capsys):
    paths = mod(tmp_path, plain=block(layout="demo:box"), gone=block(layout="demo:nowhere"))
    assert footsweep.golden_cells(paths["plain"]) == {(1, 0, 0): [(0, 0, 0, 1, 1, 1)]}
    with pytest.raises(LayoutFileError):
        footsweep.golden_cells(paths["gone"])


# The layout tool's golden rows come from the layout. Mutation: `golden_entries` reading the file's own rows.
def test_layout_golden_rows_read_the_layout(tmp_path):
    g = mod(tmp_path, plain=block(layout="demo:box"))["plain"]
    assert list(layout.golden_entries(g, None)) == [(1, 0, 0)]


# to-asset over a golden that names a layout writes that layout back. Mutation: `run` reading the golden's own
# attributes.
def test_to_asset_reads_through_the_layout(tmp_path, capsys):
    g = mod(tmp_path, plain=block(layout="demo:box"))["plain"]
    assert asset.run([str(g), "--stages", "base,top"]) == 0
    got = json.loads(capsys.readouterr().out)
    assert got["cells"] == LAYOUT["cells"] and got["stages"] == LAYOUT["stages"]


FACES = {
    "schema": 1,
    "stages": LAYOUT["stages"],
    "cells": [{"at": [0, 0, 0], "attachFaces": "sn"}, {"at": [1, 0, 0], "attachFaces": "u"}],
}


# A cell's face letters go to its row, the principal's beside its boxes. Mutation: `row["attachFaces"]` not written
# in `_Join.write`, or `principalAttachFaces` not written.
def test_face_letters_read_as_the_rows_and_the_principals(tmp_path):
    g = mod(tmp_path, {"box": FACES}, plain=block(layout="demo:box"))["plain"]
    a = resolved_golden(g)["attributes"]
    assert a["principalAttachFaces"] == "sn"
    assert [row["attachFaces"] for row in a["fillerOffsets"]] == ["u"]


# Letters beside a row's own are refused. Mutation: the clash check dropped.
@pytest.mark.parametrize("key, value", [("attachFaces", "s"), ("allowAttach", True)])
def test_face_letters_beside_a_rows_own_refused(tmp_path, key, value):
    rows = [{"x": 1, "y": 0, "z": 0, key: value}]
    g = mod(tmp_path, {"box": FACES}, rowed=block(layout="demo:box", fillerOffsets=rows))["rowed"]
    with pytest.raises(LayoutFileError, match=r"cells \(1, 0, 0\)\.attachFaces"):
        resolved_golden(g)
