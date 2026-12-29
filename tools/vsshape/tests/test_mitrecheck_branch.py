import json

import numpy as np

from vsshape.checks import cli as check

S8 = 2 * np.sqrt(2)  # an octagon of outer flat 2: its diagonal faces stand at |a| + |b| = 2 sqrt 2


def run(capsys, *argv):
    """Runs `vsshape check ARGV` and returns (exit code, printed text)."""
    code = check([str(a) for a in argv])
    return code, capsys.readouterr().out


def octagon_ring(name, at, ends, rot=None):
    """A group at `at` holding 8 chord plates about its local z, plate k turned 45k deg, bore flat 1, outer flat 2;
    `ends(k, dy)` gives plate k's (z0, z1), `dy` its greatest |local y| over its corners."""
    w = 2 * 2.0 * np.tan(np.pi / 8)
    g = {"name": name, "from": list(at), "to": list(at), "rotationOrigin": list(at), "children": []}
    g.update({"rotation" + k: v for k, v in (rot or {}).items()})
    for k in range(8):
        a = np.radians(45.0 * k)
        dy = max(abs(r * np.sin(a) + s * np.cos(a)) for r in (1.0, 2.0) for s in (-w / 2, w / 2))
        z0, z1 = ends(k, dy)
        p = {"name": f"{name}{k}", "from": [1.0, -w / 2, z0], "to": [2.0, w / 2, z1], "rotationOrigin": [0, 0, 0],
             "faces": {f: {"texture": "#iron", "uv": [0, 0, 1, 1]} for f in
                       ("north", "east", "south", "west", "up", "down")}, "children": []}
        if k:
            p["rotationZ"] = 45.0 * k
        g["children"].append(p)
    return g


def tee(ends):
    """An equal-bore tee: Run, an octagon 4 across bored 2, along x through (y 8, z 8) across the cell, both ends ports;
    Branch, the same octagon along z on (x 8, y 8) from the north face, plate k ending at z `ends(k, dy)`."""
    body = octagon_ring("Run", [16, 8, 8], lambda k, dy: (0.0, 16.0), rot={"Y": -90})
    branch = octagon_ring("Branch", [8, 8, 0], lambda k, dy: (0.0, ends(k, dy)))
    return {"textures": {"iron": "x"}, "elements": [body, branch]}


def on_body(k, dy):
    """Plate k's end on the run's outer surface at its corner farthest out in y: no gap anywhere along it."""
    return 8.0 - min(2.0, S8 - dy)


def mitre_out(capsys, tmp_path, raw, *args):
    p = tmp_path / "tee.json"
    p.write_text(json.dumps(raw))
    return run(capsys, "mitrecheck", p, *args)


# mitrecheck --branch-seat: an equal-bore tee whose plates each end on the run's surface is closed, though the
# plain seat on the plane at its farthest plate's end reads it open. Mutation: the --branch-seat end judged by
# judge_seat (the closed tee reads open).
def test_branch_seat_closes_an_equal_bore_tee(capsys, tmp_path):
    code, out = mitre_out(capsys, tmp_path, tee(on_body), "--branch-seat", "Branch:hi", "--joints", 1)
    assert code == 0
    assert "seat   Branch hi  at (8.00, 8.00, 7.17)" in out and "open 0" in out
    assert "2 rings: 3 ports, 0 collars; 1 joints judged, 0 open" in out
    code, out = mitre_out(capsys, tmp_path, tee(on_body))
    assert code == 1 and "1 joints judged, 1 open" in out


# mitrecheck --branch-seat: the same tee stopped 0.3 short of the run is open, each plate 0.3 short of its end on the
# run's surface (the surface inside the sampled window past the x flats' ends) and all of them on one plane 0.3 short
# of the run's nearest point (z 5.7, the surface past the whole window). Mutation: a line meeting no body counted
# closed (`not len(hit) or hit[0] > run` as `len(hit) and hit[0] > run`; the plane goes green).
def test_branch_seat_finds_a_branch_short_of_its_body(capsys, tmp_path):
    for ends in (lambda k, dy: on_body(k, dy) - 0.3, lambda k, dy: 5.7):
        code, out = mitre_out(capsys, tmp_path, tee(ends), "--branch-seat", "Branch:hi")
        assert code == 1
        assert "seat   Branch hi" in out and "1 joints judged, 1 open" in out


# mitrecheck --branch-seat: diagonals stopped 0.05 short of the run's bore (z 6.95) leave a slit under the run's
# diagonal faces beside the y flats, up to 0.15 wide, the run's surface inside the sampled window; the first open
# point is on a diagonal's outer face. Mutation: `hit[0] > run` dropped from judge_branch_seat (a body anywhere on the
# line closes it).
def test_branch_seat_finds_a_slit_against_a_diagonal_face(capsys, tmp_path):
    raw = tee(lambda k, dy: 6.95 if k % 2 else on_body(k, dy))
    code, out = mitre_out(capsys, tmp_path, raw, "--branch-seat", "Branch:hi")
    assert code == 1 and "1 joints judged, 1 open" in out
    first = [float(v) for v in out.split("first (")[1].split(")")[0].split(", ")]
    dy, dz = abs(first[1] - 8.0), first[2]
    assert dz == 6.94 and 0.83 < dy < 1.95


# mitrecheck --branch-seat: an end that is no seat (here a port) is reported and fails; a malformed one exits 2.
# Mutation: the unmatched --branch-seat test dropped from cli().
def test_branch_seat_names_a_seat_end(capsys, tmp_path):
    code, out = mitre_out(capsys, tmp_path, tee(on_body), "--branch-seat", "Branch:lo")
    assert code == 1 and "no seat end Branch:lo to judge as a branch" in out
    code, out = mitre_out(capsys, tmp_path, tee(on_body), "--branch-seat", "Branch")
    assert code == 2 and "--branch-seat Branch: expected RING:lo or RING:hi" in out
