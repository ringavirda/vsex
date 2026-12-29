import json
import subprocess

import pytest

from vsshape import cost
from vsshape.cli import main


def face(**kw):
    return {"texture": "#a", "uv": [0, 0, 1, 1], **kw}


def box(name, children=None, faces=None):
    return {"name": name, "from": [0, 0, 0], "to": [1, 1, 1], "faces": faces if faces is not None else {"north": face()},
            **({"children": children} if children else {})}


def clip(code, *names):
    return {"code": code, "keyframes": [{"frame": 0, "elements": {n: {"rotationX": 0} for n in names}}]}


def run(capsys, tmp_path, elements, animations=(), *args):
    f = tmp_path / "s.json"
    f.write_text(json.dumps({"textures": {"a": "x"}, "elements": elements, "animations": list(animations)}))
    code = main(["cost", str(f), *args])
    return code, capsys.readouterr().out.splitlines()


def test_counts_elements_faces_and_triangles(capsys, tmp_path):
    """Three elements, four faces. Fails when the walk skips children (elements 2) or triangles equal faces."""
    els = [box("a", [box("b")], {"north": face(), "south": face()}), box("c")]
    code, out = run(capsys, tmp_path, els)
    assert code == 0
    assert out[:3] == ["elements 3", "faces 4", "triangles 8"]


def test_disabled_and_untextured_faces_are_not_drawn(capsys, tmp_path):
    """Fails when drawn_faces counts every face key instead of enabled textured ones (faces 3)."""
    faces = {"north": face(), "south": face(enabled=False), "east": {"uv": [0, 0, 1, 1]}}
    _, out = run(capsys, tmp_path, [box("a", faces=faces)])
    assert "faces 1" in out


def test_moving_set_is_keyed_its_subtree_and_ancestors(capsys, tmp_path):
    """Keying M moves M, its child and its ancestor P; the sibling S stays. Fails when ancestors are left out (2)
    or the subtree is left out (2) or a static sibling counts (4)."""
    els = [box("P", [box("M", [box("kid")]), box("S")]), box("other")]
    _, out = run(capsys, tmp_path, els, [clip("spin", "M")])
    assert "clip spin: moving 3 / 5 (60%)" in out


def test_clips_are_counted_apart_and_filtered(capsys, tmp_path):
    """Fails when a clip counts another clip's keys (moving 2) or --clip is ignored."""
    els = [box("a"), box("b")]
    anims = [clip("one", "a"), clip("two", "a", "b")]
    _, out = run(capsys, tmp_path, els, anims, "--clip", "one")
    assert [l for l in out if l.startswith("clip")] == ["clip one: moving 1 / 2 (50%)"]


def test_joints_at_the_cap_exit_one(capsys, tmp_path):
    """Fails when the guard is `>` instead of `>=` (229 passes, 230 is refused)."""
    names = [f"e{i}" for i in range(230)]
    code, out = run(capsys, tmp_path, [box(n) for n in names], [clip("c", *names)])
    assert code == 1 and "joints 230 / 230" in out
    code, _ = run(capsys, tmp_path, [box(n) for n in names[:229]], [clip("c", *names[:229])])
    assert code == 0


def test_unreadable_file_exits_two(capsys, tmp_path):
    assert main(["cost", str(tmp_path / "missing.json")]) == 2


def test_bench_without_an_animbench_says_so(capsys, tmp_path, monkeypatch):
    """Fails when the guard is removed (the run goes on to build a project at "None") or the variable is ignored."""
    monkeypatch.delenv("VSSHAPE_ANIMBENCH", raising=False)
    code, out = run(capsys, tmp_path, [box("a")], [clip("c", "a")], "--bench")
    assert code == 2 and out == ["--bench needs the animbench project: pass --animbench DIR or set VSSHAPE_ANIMBENCH"]


@pytest.mark.parametrize("by_argument", [True, False])
def test_bench_runs_the_named_animbench(capsys, tmp_path, monkeypatch, by_argument):
    """Fails when --animbench or VSSHAPE_ANIMBENCH is ignored (exit 2, or another folder's dll)."""
    project = tmp_path / "bench"
    dll = project / "bin" / "Release" / "net10.0" / "animbench.dll"
    dll.parent.mkdir(parents=True)
    dll.write_bytes(b"")
    ran = []

    def fake(cmd, **kw):
        ran.append(cmd)
        return subprocess.CompletedProcess(cmd, 0, "c\t1\t2.5\n")

    monkeypatch.setattr(cost.subprocess, "run", fake)
    monkeypatch.delenv("VSSHAPE_ANIMBENCH", raising=False)
    args = ["--bench"]
    if by_argument:
        args += ["--animbench", str(project)]
    else:
        monkeypatch.setenv("VSSHAPE_ANIMBENCH", str(project))
    code, out = run(capsys, tmp_path, [box("a")], [clip("c", "a")], *args)
    assert code == 0 and ran == [["dotnet", str(dll), "c", str(tmp_path / "s.json")]]
    assert "clip c: moving 1 / 1 (100%), 2.5 us/frame" in out
