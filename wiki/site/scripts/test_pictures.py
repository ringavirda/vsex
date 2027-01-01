import json
import sys
from pathlib import Path

import numpy as np
import pytest
from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parent))
import pictures  # noqa: E402


def golden(tmp_path, stages, selective=("Base/*",)):
    data = {
        "shape": {"selectiveElements": list(selective)},
        "entityBehaviors": [{"name": "RightClickConstructable", "properties": {"stages": stages}}],
    }
    path = tmp_path / "g.json"
    path.write_text(json.dumps(data))
    return path


def test_stage_parts_accumulate_added_groups(tmp_path):
    path = golden(tmp_path, [
        {"requireStacks": [{}], "addElements": ["A"]},
        {"tool": "hammer", "addElements": ["B/*"]},
    ])
    assert pictures.stage_parts(path) == {0: ["Base/*", "A/*"], 1: ["Base/*", "A/*", "B/*"]}


def test_stage_parts_skip_stages_nothing_builds(tmp_path):
    path = golden(tmp_path, [{"addElements": ["A"]}, {"requireStacks": [{}], "addElements": ["B"]}])
    assert pictures.stage_parts(path) == {1: ["Base/*", "A/*", "B/*"]}


def test_stage_parts_drop_removed_groups(tmp_path):
    path = golden(tmp_path, [{"requireStacks": [{}], "removeElements": ["Base"], "addElements": ["A"]}])
    assert pictures.stage_parts(path) == {0: ["A/*"]}


@pytest.mark.parametrize("blocktype", ["g.json", "machine/g.json"])
def test_stage_parts_read_the_layout_for_a_stage_with_no_elements_of_its_own(tmp_path, blocktype):
    path = tmp_path / "blocktypes" / blocktype
    path.parent.mkdir(parents=True)
    path.write_text(json.dumps({
        "attributes": {"layout": "mod:machine/g"},
        "entityBehaviors": [{"name": "RightClickConstructable", "properties": {"stages": [
            {"name": "bed"}, {"name": "walls", "tool": "trowel"}]}}],
    }))
    layout = tmp_path / "layouts" / "machine" / "g.json"
    layout.parent.mkdir(parents=True)
    layout.write_text(json.dumps({"stages": [{"name": "bed", "elements": ["Bed"]}, {"name": "walls", "elements": ["Walls"]}]}))
    assert pictures.stage_parts(path) == {1: ["Bed/*", "Walls/*"]}


def test_stage_parts_read_a_golden_with_a_shape_per_type(tmp_path):
    path = tmp_path / "g.json"
    path.write_text(json.dumps({
        "shapebytype": {"*": {"base": "x"}},
        "entityBehaviors": [{"name": "RightClickConstructable", "properties": {"stages": [
            {"requireStacks": [{}], "addElements": ["A"]}]}}],
    }))
    assert pictures.stage_parts(path) == {0: ["A/*"]}


def test_aligned_moves_the_picture_to_where_it_lies_in_the_reference():
    ref = Image.new("RGBA", (40, 40), (0, 0, 0, 0))
    ref.paste(Image.new("RGBA", (6, 6), (255, 0, 0, 255)), (20, 24))
    ref.paste(Image.new("RGBA", (10, 3), (255, 0, 0, 255)), (10, 30))
    im = Image.new("RGBA", (30, 30), (0, 0, 0, 0))
    im.paste(Image.new("RGBA", (6, 6), (255, 0, 0, 255)), (10, 4))
    im.paste(Image.new("RGBA", (10, 3), (255, 0, 0, 255)), (0, 10))
    moved = pictures.aligned(im, ref)
    assert moved.size == ref.size
    assert np.array_equal(np.array(moved.getchannel("A")) > 0, np.array(ref.getchannel("A")) > 0)


def test_frame_scales_to_the_width_it_is_given():
    im = Image.new("RGBA", (50, 20), (255, 0, 0, 255))
    assert pictures.frame(im, (0, 0, 50, 20), 440).width == 440
    assert pictures.frame(im, (0, 0, 50, 20)).width == pictures.WIDTH


def test_distinct_drops_stages_that_look_like_the_one_before():
    a = Image.new("RGBA", (4, 4), (255, 0, 0, 255))
    b = Image.new("RGBA", (4, 4), (0, 255, 0, 255))
    assert pictures.distinct({3: a, 5: a.copy(), 6: b, 8: b.copy(), 9: a.copy()}) == [3, 6, 9]


def test_save_lowers_the_quality_until_the_file_fits(tmp_path, monkeypatch):
    rng = np.random.default_rng(1)
    im = Image.fromarray(rng.integers(0, 255, (120, 120, 4), dtype=np.uint8), "RGBA")
    monkeypatch.setattr(pictures, "MAX_BYTES", 25_000)
    pictures.save(im, "noisy", tmp_path)
    fitted = (tmp_path / "noisy.webp").stat().st_size
    monkeypatch.setattr(pictures, "MAX_BYTES", 10**9)
    pictures.save(im, "noisy", tmp_path)
    assert fitted <= 25_000 < (tmp_path / "noisy.webp").stat().st_size


def wiki_with(tmp_path, pages: dict[str, str], stations: tuple[str, ...] = ()):
    (tmp_path / "blocks").mkdir()
    slugs = "".join(f"        - slug: {s}\n" for s in pages)
    benches = "".join(f"        - slug: {s}\n" for s in stations)
    (tmp_path / "_pages.md").write_text(f"---\nkinds:\n  machines:\n    - group: G\n      pages:\n{slugs}  stations:\n    - group: S\n      pages:\n{benches}  parts:\n    - group: P\n      pages:\n        - slug: bolt\n---\n")
    for slug, front in pages.items():
        (tmp_path / "blocks" / f"{slug}.md").write_text(f"---\n{front}---\nText\n")
    return tmp_path


def test_every_machine_and_station_page_of_the_wiki_has_a_picture_entry():
    assert pictures.pages_without_pictures(pictures.OUT.parent) == []


def test_a_page_with_no_entry_is_named(tmp_path):
    wiki = wiki_with(tmp_path, {"lathe": "title: Lathe\n", "newmachine": "title: New\n"}, ("newstation", "ledger"))
    assert pictures.pages_without_pictures(wiki) == ["newmachine", "newstation"]


def test_a_part_page_needs_no_entry(tmp_path):
    assert pictures.pages_without_pictures(wiki_with(tmp_path, {"lathe": ""})) == []


def test_a_listed_kind_needs_its_own_entry(tmp_path):
    wiki = wiki_with(tmp_path, {"shankladle": "pictures:\n  molten-shankladle: [riveted, cast, gilded]\n"})
    assert pictures.pages_without_pictures(wiki) == ["shankladle-gilded"]


def test_the_stations_that_had_no_picture_are_drawn():
    files = pictures.picture_files()
    for name in ("takeoff", "chargingbox", "ladlesupport", "shankladle-riveted", "shankladle-cast", "beddingfloor-timber"):
        assert f"{name}.webp" in files


def test_the_anvil_is_drawn_with_its_face_and_the_ladle_in_both_constructions():
    assert pictures.MACHINES["castanvil"][1] == ["--variant=castanvil-iron"]
    riveted, cast = (pictures.MACHINES[f"shankladle-{k}"][1] for k in ("riveted", "cast"))
    assert "riveted" in riveted[0] and "cast" in cast[0]


def test_a_whole_run_draws_the_furnaces_and_their_stages():
    names = pictures.whole_run()
    assert "bf" in names and "cupola" in names
    assert "stages:puddlingtop" in names and "stages:puddlingpull" in names


def banded_shapes():
    return [pictures.source_shape(pictures.DEFAULT_TREE, f"furnace/bandedbrick{kind}") for kind in ("", "corner")]


def test_the_leaning_wall_comes_in_from_the_low_courses_to_the_high_ones():
    side = pictures.leaning_wall(*banded_shapes())["elements"][0]
    rows = [e for e in side["children"] if e["name"].startswith("Row")]
    assert (rows[0]["from"][1], rows[0]["from"][2]) == (0, -56)
    top = rows[-1]
    tilt = np.radians(top["rotationX"])
    height = top["children"][0]["to"][1]
    assert top["from"][1] + height * np.cos(tilt) == pytest.approx(80, abs=0.01)
    assert top["from"][2] + height * np.sin(tilt) == pytest.approx(-40, abs=0.01)
    for row in rows:
        ends = [x for brick in row["children"] for x in (brick["from"][0], brick["to"][0])]
        assert max(ends) == -min(ends) == pytest.approx(-row["from"][2] - 0.4)


def test_the_leaning_wall_keeps_its_brick_texture_inside_the_tile():
    side = pictures.leaning_wall(*banded_shapes())["elements"][0]
    for row in (e for e in side["children"] if e["name"].startswith("Row")):
        for brick in row["children"]:
            u0, v0, u1, v1 = brick["faces"]["north"]["uv"]
            assert 0 <= u0 < u1 <= 16 and 0 <= v0 < v1 <= 16
            assert u1 - u0 == pytest.approx(brick["to"][0] - brick["from"][0])


def test_every_leaning_course_has_its_band_and_an_eye_for_each_brick_between_the_corners():
    side = pictures.leaning_wall(*banded_shapes())["elements"][0]
    names = [c["name"] for e in side["children"] if e["name"].startswith("Course") for c in e["children"]]
    assert [sum(n.startswith(f"EyeNorth{c}_") for n in names) for c in range(5)] == [5, 5, 3, 3, 3]
    assert [f"Band{c}" in names for c in range(5)] == [True] * 5


@pytest.mark.parametrize("scene", ["cupola_scene", "coldblast_scene"])
def test_a_furnace_scene_stands_on_no_block_that_paints_over_its_brick(scene, tmp_path, monkeypatch):
    monkeypatch.setattr(pictures, "WORK", tmp_path)
    codes = [cell["code"] for cell in getattr(pictures, scene)()]
    assert not [c for c in codes if "firebox" in c or "cream" in c]


@pytest.mark.parametrize(("port", "turn", "kept"), [("CouplingN", 0, "LipS"), ("CouplingE", 0, "LipN"), ("EndN", 0, "LipN"), ("EndS", 0, "LipS"),
                                                     ("CouplingN", 180, "LipN")])
def test_a_shaft_end_keeps_the_lip_half_the_game_draws(port, turn, kept):
    def part(name):
        return {"name": name, "from": [0, 0, 0], "to": [1, 1, 1], "faces": {"up": {}}}

    shape = {"elements": [{"name": "Shaft", "children": [part(f"{port}LipN"), part(f"{port}LipS"), part("Bar")]}]}
    drawn, left_out = pictures.one_lip(shape, turn)
    assert [e["name"] for e in drawn["elements"][0]["children"] if e["faces"]] == [f"{port}{kept}", "Bar"]
    assert len(left_out) == 1


def test_a_single_lip_stays():
    shape = {"elements": [{"name": "CouplingNLipN"}]}
    assert pictures.one_lip(shape) == (shape, [])


def test_the_hollow_fire_wears_its_flue_only_on_the_stack():
    source = pictures.R / "mods/iiex/assets/iiex/shapes/furnace/hollowfire.json"

    def flue_groups(cells):
        name = next(c["shape"] for c in cells if "hollowfire" in c.get("shape", "")).split("pic-")[1]
        shape = pictures.drop(json.loads(source.read_text()), pictures.SHAPES[name][1])
        return sorted(
            child["name"] for top in shape["elements"] for child in top.get("children", [])
            if child["name"] in ("Flue", "FlueIrons"))

    assert flue_groups(pictures.hollowfire_scene()) == []
    assert flue_groups(pictures.smokestack_scene()) == ["Flue", "FlueIrons"]
