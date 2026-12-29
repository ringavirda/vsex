import json

import numpy as np

from vsshape import geom
from vsshape.cli import main
from vsshape.shape import Shape


def box(name, frm, to, **kw):
    return {"name": name, "from": frm, "to": to, "faceData": {}, **kw}


def run(capsys, tmp_path, elements, *args):
    f = tmp_path / "s.json"
    f.write_text(json.dumps({"textures": {}, "elements": elements}))
    code = main(["mass", str(f), *args])
    return code, capsys.readouterr().out.splitlines()


def test_single_box_is_eight_vx3_and_twenty_u(capsys, tmp_path):
    code, out = run(capsys, tmp_path, [box("a", [0, 0, 0], [2, 2, 2])])
    assert code == 0
    assert out[:2] == ["8.0 vx3", "20 u"]


def test_overlap_counts_once(capsys, tmp_path):
    """Two 2x2x2 boxes overlapping by half give 12 vx3. Fails when the union is replaced by a sum (16 vx3)."""
    els = [box("a", [0, 0, 0], [2, 2, 2]), box("b", [1, 0, 0], [3, 2, 2])]
    _, out = run(capsys, tmp_path, els)
    assert out[:2] == ["12.0 vx3", "30 u"]


def test_rotated_element_gives_its_true_volume(capsys, tmp_path):
    el = box("a", [0, 0, 0], [4, 4, 4], rotationY=45, origin=[2, 2, 2])
    _, out = run(capsys, tmp_path, [el])
    assert abs(float(out[0].split()[0]) - 64) / 64 < 0.02


def test_group_excludes_elements_outside_the_prefix(capsys, tmp_path):
    els = [box("in", [0, 0, 0], [2, 2, 2]), box("out", [5, 0, 0], [7, 2, 2])]
    _, out = run(capsys, tmp_path, els, "--group", "in")
    assert out[:2] == ["8.0 vx3", "20 u"]


def test_group_takes_its_subtree_and_not_a_sibling_sharing_its_name(capsys, tmp_path):
    # Fails if: --group goes back to a plain string prefix (LifterBoss joins Lifter: 16.0 vx3)
    els = [box("Lifter", [0, 0, 0], [2, 2, 2], children=[box("Neck", [0, 2, 0], [2, 3, 2])]),
           box("LifterBoss", [5, 0, 0], [7, 2, 2])]
    _, out = run(capsys, tmp_path, els, "--group", "Lifter")
    assert out[:2] == ["12.0 vx3", "30 u"]


def test_by_group_prints_each_top_group_and_the_union_total(capsys, tmp_path):
    els = [box("a", [0, 0, 0], [2, 2, 2]), box("b", [1, 0, 0], [3, 2, 2])]
    _, out = run(capsys, tmp_path, els, "--by-group")
    assert "a 8.0 vx3" in out and "b 8.0 vx3" in out and "total 12.0 vx3" in out


def _read(capsys, tmp_path, elements, *args):
    _, out = run(capsys, tmp_path, elements, *args)
    return float(out[0].split()[0]), out


def test_default_reading_of_a_rotated_box_is_within_a_tenth_of_a_percent(capsys, tmp_path):
    # Fails if: the default goes back to a fixed 0.25 step (reads 119.6, 0.3% low, on this box)
    el = box("a", [0, 0, 0], [4, 6, 5], rotationY=22.5, origin=[2, 3, 2.5])
    vol, out = _read(capsys, tmp_path, [el])
    assert abs(vol - 120) / 120 < 0.001
    assert out[3].startswith("step ") and "forced" not in out[3]


def test_forced_step_is_reported_and_used(capsys, tmp_path):
    el = box("a", [0, 0, 0], [4, 6, 5], rotationY=22.5, origin=[2, 3, 2.5])
    vol, out = _read(capsys, tmp_path, [el], "--step", "1")
    assert out[3] == "step 1 (forced)"
    assert abs(vol - 120) > 1


def test_union_of_overlapping_boxes_off_the_grid(capsys, tmp_path):
    # Fails if: the overlap is summed, or an element's grid range starts a cell late
    els = [box("a", [0.1, 0, 0], [3.3, 2, 2]), box("b", [2.15, 0.5, 0.25], [5.05, 3, 1.75])]
    exact = 3.2 * 2 * 2 + 2.9 * 2.5 * 1.5 - (3.3 - 2.15) * 1.5 * 1.5
    vol, _ = _read(capsys, tmp_path, els)
    assert abs(vol - exact) / exact < 0.02


def _whole_grid_volume(shape, step):
    lo, hi, mats, els = None, None, geom.world_matrices(shape), list(shape.walk())
    pts = np.concatenate([geom.corners(mats[e.path], e.size) for e in els])
    lo, hi = geom.aabb(pts)
    axes = [np.arange(lo[a] + step / 2, hi[a], step) for a in range(3)]
    grid = np.stack(np.meshgrid(*axes, indexing="ij"), axis=-1).reshape(-1, 3)
    hom = np.concatenate([grid, np.ones((len(grid), 1))], axis=1)
    inside = np.zeros(len(grid), bool)
    for e in els:
        loc = (np.linalg.inv(mats[e.path]) @ hom.T).T[:, :3]
        inside |= np.all((loc >= -1e-9) & (loc <= e.size + 1e-9), axis=1)
    return float(inside.sum() * step**3)


def test_restricted_fill_equals_the_whole_grid_method(tmp_path):
    # Fails if: an element's index range is cut one cell short
    els = [box("a", [0, 0, 0], [4, 3, 5], rotationY=22.5, origin=[2, 0, 2.5]),
           box("b", [1, 1, 1], [6, 2.5, 3], rotationX=30, rotationZ=10, origin=[3, 1.5, 2])]
    f = tmp_path / "s.json"
    f.write_text(json.dumps({"textures": {}, "elements": els}))
    shape = Shape.load(str(f))
    for step in (0.5, 0.2):
        assert geom.union_volume(shape, None, step) == _whole_grid_volume(shape, step)
