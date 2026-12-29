import json

from vsshape.shape import Shape, edit_number

from conftest import shape_fixture


def test_load_owner_cylinder_tree():
    shape = Shape.load(shape_fixture("item-lathed-cylinder.json"))
    assert len(shape.leaves()) == 8
    assert shape.find("Cube2").path == "Cylinder/Cube4/Cube2"
    assert shape.find("Cylinder/Cube4/Cube2").name == "Cube2"
    assert shape.textures["cast-iron1"] == "iiex:block/metal/castiron"


def test_edit_number_changes_only_that_number(scratch_copy):
    p = scratch_copy("item-lathed-cylinder.json")
    before = p.read_text(encoding="utf-8")
    edit_number(p, "Cube2", "rotationY", -45.0)
    after = p.read_text(encoding="utf-8")
    assert json.loads(after)["elements"][0]["children"][0]["children"][0]["rotationY"] == -45.0
    diff = [(a, b) for a, b in zip(before.splitlines(), after.splitlines()) if a != b]
    assert len(diff) == 1 and "rotationY" in diff[0][0]
    assert len(before.splitlines()) == len(after.splitlines())


def test_save_roundtrip_keeps_every_value(tmp_path):
    src = shape_fixture("item-lathed-cylinder.json")
    shape = Shape.load(src)
    out = tmp_path / "copy.json"
    shape.save(out)
    assert json.loads(out.read_text()) == json.loads(src.read_text())
    assert "\t" in out.read_text()


def _library(tmp_path):
    (tmp_path / "shapetool.json").write_text(
        '{ // registry\n "textures": { "wood": { "editable": "block/wood/planks/{wood}1",'
        ' "variants": { "wood": { "editable": "oak", "runtime": "{wood}" } } },'
        ' "iron": { "editable": "iiex:block/iron" } } }',
        encoding="utf-8")
    lib = tmp_path / "library" / "iiex"
    lib.mkdir(parents=True)
    out = lib / "cube.json"
    out.write_text(json.dumps({
        "textures": {"a": "wood", "b": "iron", "c": "game:block/stone", "d": "nokey"},
        "elements": [{"name": "C", "from": [0, 0, 0], "to": [16, 16, 16],
                      "faces": {"up": {"texture": "#a", "uv": [0, 0, 16, 16]}}}]}), encoding="utf-8")
    return out


# Fails when resolve_textures keeps the raw values: the key stays "wood".
def test_library_form_textures_resolve_through_the_registry(tmp_path):
    sh = Shape.load(_library(tmp_path))
    assert sh.textures == {"a": "block/wood/planks/oak1", "b": "iiex:block/iron",
                           "c": "game:block/stone", "d": "nokey"}
    assert sh.raw["textures"]["a"] == "wood"


# Mutation: find_registry also reading workbench/shapetool.json.
def test_only_shapetool_json_is_a_registry(tmp_path):
    out = _library(tmp_path)
    (tmp_path / "workbench").mkdir()
    (tmp_path / "shapetool.json").rename(tmp_path / "workbench" / "shapetool.json")
    assert Shape.load(out).textures["a"] == "wood"


# Fails when eyeview reads sh.raw["textures"]: the key does not name the red file and the face is mid grey.
def test_eyeview_colours_a_library_form_face(tmp_path):
    from PIL import Image
    import numpy as np
    from vsshape.views import eyeview
    root = tmp_path / "tex" / "block" / "wood" / "planks"
    root.mkdir(parents=True)
    Image.new("RGBA", (2, 2), (200, 10, 10, 255)).save(root / "oak1.png")
    sh = Shape.load(_library(tmp_path))
    img, _ = eyeview(sh, np.array([8.0, 40.0, 14.0]), np.array([8.0, 16.0, 8.0]),
                     size=(64, 64), roots={"game": str(tmp_path / "tex")})
    px = np.asarray(img)[32, 32].astype(int)
    assert px[0] > px[1] + 50
