import json
from pathlib import Path

import numpy as np
import pytest

from vsshape import figure
from vsshape.checks.common import pick
from vsshape.checks.joints import matches as joint_matches
from vsshape.cli import main
from vsshape.recipes.uvmap import UvMap
from vsshape.shape import Shape

FIX = Path(__file__).parent / "fixtures" / "checks"
TABLE = {"iron": "random", "leather": (2.0, 3.0, (90, 0))}


# UvMap: a random origin never lands on 0,0 where another fits. Mutation: the `if u0 or v0` guard removed.
def test_uvmap_random_origin_stays_inside_and_off_the_corner():
    m = UvMap(TABLE)
    seen = set()
    for _ in range(200):
        face = {"texture": "#iron"}
        m.place(face, 15.0, 15.0)
        u0, v0, u1, v1 = face["uv"]
        seen.add((u0, v0))
        assert (u0, v0) != (0.0, 0.0)
        assert 0 <= u0 and u1 <= 16 and 0 <= v0 and v1 <= 16
    assert len(seen) == 8


# UvMap: the same seed places the same faces the same way. Mutation: the generator seeded from the clock.
def test_uvmap_repeats_run_for_run():
    def draw():
        m = UvMap(TABLE)
        faces = [{"texture": "#iron"} for _ in range(20)]
        for f in faces:
            m.place(f, 3.0, 2.0)
        return [f["uv"] for f in faces]
    assert draw() == draw()


# UvMap: a created patterned face takes the table's origin and first rotation, the rect turned with it.
# Mutation: the rotation not applied before the rect is swapped.
def test_uvmap_patterned_created_face():
    face = {"texture": "#leather"}
    UvMap(TABLE).place(face, 4.0, 1.0)
    assert face["rotation"] == 90
    assert face["uv"] == [2.0, 3.0, 3.0, 7.0]


# UvMap: a "position" row is refused by place and fit, not read as an origin. Mutation: the check in _mode removed.
def test_uvmap_refuses_a_position_row():
    m = UvMap({**TABLE, "brick": "position"})
    with pytest.raises(ValueError, match="texture 'brick' is a position row"):
        m.place({"texture": "#brick"}, 4.0, 1.0)
    el = {"name": "B", "from": [0, 0, 0], "to": [4, 1, 1], "faces": {"north": {"texture": "#brick"}}}
    with pytest.raises(ValueError, match="texture 'brick' is a position row"):
        m.fit([el], {}, lambda els: iter(els))


# UvMap.resize: only faces whose size changed are placed again. Mutation: `if not same` made `if False`.
def test_uvmap_resize_keeps_faces_whose_size_holds():
    el = {"from": [0, 0, 0], "to": [2, 1, 1], "faces": {
        "north": {"texture": "#iron", "uv": [5, 5, 6, 6]}, "up": {"texture": "#iron", "uv": [7, 7, 8, 8]}}}
    UvMap(TABLE).resize(el, before=[1, 1, 1])
    assert el["faces"]["up"]["uv"] != [7, 7, 8, 8]
    assert abs(el["faces"]["up"]["uv"][2] - el["faces"]["up"]["uv"][0]) == 2
    el2 = {"from": [0, 0, 0], "to": [1, 1, 2], "faces": {"north": {"texture": "#iron", "uv": [5, 5, 6, 6]}}}
    UvMap(TABLE).resize(el2, before=[1, 1, 1])
    assert el2["faces"]["north"]["uv"] == [5, 5, 6, 6]


# UvMap.resize with no loaded size: a face keeps its uv while its own rect, turned with it, fits. Mutations: `same`
# forced False on that branch; the quarter-turn swap dropped.
def test_uvmap_resize_created_compares_the_faces_own_rects():
    el = {"from": [0, 0, 0], "to": [2, 1, 3], "faces": {
        "north": {"texture": "#iron", "uv": [5, 5, 7, 6]},
        "east": {"texture": "#iron", "uv": [4, 4, 5, 7], "rotation": 90},
        "up": {"texture": "#iron", "uv": [7, 7, 8, 8]}}}
    UvMap(TABLE).resize(el)
    assert el["faces"]["north"]["uv"] == [5, 5, 7, 6]
    assert el["faces"]["east"]["uv"] == [4, 4, 5, 7]
    u0, v0, u1, v1 = el["faces"]["up"]["uv"]
    assert (u1 - u0, v1 - v0) == (2, 3)


# UvMap.fit: fallen's face of the same size keeps its uv. Mutation: the size comparison dropped.
def test_uvmap_fit_keeps_fallens_faces():
    ref = {"Plate": {"faces": {"north": {"uv": [3, 4, 5, 5], "rotation": 0}}}}
    els = [{"name": "Plate", "from": [0, 0, 0], "to": [2, 1, 1],
            "faces": {"north": {"texture": "#iron"}, "up": {"texture": "#iron"}}}]
    UvMap(TABLE).fit(els, ref, lambda es: iter(es))
    assert els[0]["faces"]["north"]["uv"] == [3, 4, 5, 5]
    assert els[0]["faces"]["up"]["uv"] != [3, 4, 5, 5]


# pick: the ref forms. Mutation: "*NAME/" read as "*NAME".
def test_pick_ref_forms():
    sh = Shape.load(FIX / "bearing.json")
    names = lambda refs: sorted(e.name for e in pick(sh, refs))
    assert names(["Housing"]) == ["HBottom", "HNorth", "HSouth", "HTop"]
    assert names(["Housing", "-Housing/HTop"]) == ["HBottom", "HNorth", "HSouth"]
    assert names(["Housing#2"]) == ["HBottom", "HTop"]
    assert names(["*Shaft"]) == ["Shaft"]
    assert names(["*Housing/"]) == ["HBottom", "HNorth", "HSouth", "HTop"]
    assert names(["Root/Shaft="]) == ["Shaft"]


# joints patterns. Mutation: "PATH/" matched as the element itself.
def test_joint_patterns():
    assert joint_matches("Base/WheelBoss1/Cube", "Base/WheelBoss")
    assert joint_matches("A/B", "A/B=") and not joint_matches("A/B/C", "A/B=")
    assert joint_matches("A/B/C", "A/B/") and not joint_matches("A/B", "A/B/")
    assert joint_matches("X/Shaft2/Cube", "*Shaft2") and not joint_matches("X/Shaft20", "*Shaft2")


# figure: the scale figure's height and eye band. Mutation: EYE_Y moved.
def test_figure_height_and_eye():
    f = figure.figure(8, -8, "south")
    boxes = {k["name"]: (k["from"], k["to"]) for k in f["children"]}
    assert max(t[1] for _, t in boxes.values()) == pytest.approx(29.6)
    lo, hi = boxes["Eye"]
    assert (lo[1] + hi[1]) / 2 == pytest.approx(27.2)
    assert lo[2] == pytest.approx(-8 + 2.4) and hi[2] == pytest.approx(-8 + 2.6)


# figure: eye distance, sight angle and body band. Mutations: the distance taken to the box centre; the under-floor
# branch of body_band removed.
def test_figure_reach():
    d, ang = figure.reach([4, 24, 0], [12, 28, 4], 8, -8)
    assert d == pytest.approx(0.5)
    assert ang == pytest.approx(np.degrees(np.arctan2(-1.2, 10)))
    assert figure.body_band(27.2) == "at the eye"
    assert figure.body_band(40.0) == "+0.65 over the head"
    assert figure.body_band(-8.0) == "-0.50 under the floor"
    rows = figure.reach_table([("Lever", [4, 24, 0], [12, 28, 4])], {"front": (8, -8)})
    assert rows[2] == "| Lever | 1.50-1.75 | between shoulder and eye | 0.50, -7 deg |"


# figure CLI: composes the figure into a copy of the shape. Mutation: figures not appended.
def test_figure_cli_composes(tmp_path, capsys):
    out = tmp_path / "fig.json"
    assert main(["figure", str(FIX / "foot.json"), str(out), "--at", "8,-8,south", "--box", "Work:0,16,0:4,18,4"]) == 0
    d = json.loads(out.read_text())
    assert [e["name"] for e in d["elements"]] == ["Body", "ScaleFigure", "Work"]
    assert d["textures"]["figeye"] == "game:block/black"


# eyeview: a box in front of the eye covers pixels. Mutation: back-face test inverted.
def test_eyeview_covers_the_box(tmp_path, capsys):
    pytest.importorskip("PIL")
    out = tmp_path / "eye.png"
    assert main(["eyeview", str(FIX / "foot.json"), str(out), "--eye", "8,27.2,-40", "--target", "8,8,8",
                 "--size", "80,60"]) == 0
    text = capsys.readouterr().out
    share = float(text.split()[1].rstrip("%"))
    assert share > 1
    assert "not in view" not in text
    assert out.stat().st_size > 0


# eyeview: a face that crosses the eye plane is cut and still covers pixels. Mutation: skip a face with a corner
# within 0.5 of the eye plane, as before.
def test_eyeview_cuts_a_face_at_the_eye_plane(tmp_path, capsys):
    pytest.importorskip("PIL")
    shape = {"textures": {"t": "game:block/black"}, "elements": [{
        "name": "Wall", "from": [0, 0, 0], "to": [16, 16, 40], "faces": {"west": {"texture": "#t", "uv": [0, 0, 16, 16]}}}]}
    src = tmp_path / "wall.json"
    src.write_text(json.dumps(shape))
    out = tmp_path / "eye.png"
    assert main(["eyeview", str(src), str(out), "--eye=-4,8,30", "--target", "0,8,20", "--size", "80,60"]) == 0
    assert float(capsys.readouterr().out.split()[1].rstrip("%")) > 5


# sheet: lays renders side by side. Mutation: rows pasted at x 0 each time.
def test_sheet(tmp_path):
    Image = pytest.importorskip("PIL.Image")
    for job, col in (("r-a", (255, 0, 0)), ("r-b", (0, 0, 255))):
        d = tmp_path / job
        d.mkdir()
        Image.new("RGB", (10, 8), col).save(d / f"{job}-north.png")
        Image.new("RGB", (10, 8), col).save(d / f"{job}-east-f3.png")
    out = tmp_path / "sheet.png"
    assert main(["sheet", str(out), "north,east", str(tmp_path / "r-a"), str(tmp_path / "r-b")]) == 0
    im = Image.open(out)
    assert im.size == (3 * 30, 32)
    assert im.getpixel((15, 25)) == (255, 0, 0) and im.getpixel((45, 25)) == (0, 0, 255)


# dump: world boxes. Mutation: the rotation origin printed in local space.
def test_dump(capsys):
    assert main(["dump", str(FIX / "bearing.json"), "--prefix", "Housing", "--depth", "1"]) == 0
    out = capsys.readouterr().out
    assert "Housing/HTop" in out and "[   4.00   9.00   6.00]..[   8.00  11.00  10.00]" in out
