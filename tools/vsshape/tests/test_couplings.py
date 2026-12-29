import json
import math

import numpy as np
import pytest

from vsshape import geom
from vsshape.checks import cli as check
from vsshape.recipes.couplings import half_lap
from vsshape.shape import Shape

CS = 'ExBlockDef.Create(api, "test/shafted").VariantGroup("orientation", "%s", "sn").NetworkOriented() ];\n'


def run(capsys, *argv):
    code = check([str(a) for a in argv])
    return code, capsys.readouterr().out


def box(name, frm, to, **extra):
    el = {"name": name, "from": list(frm), "to": list(to), "rotationOrigin": list(frm),
          "faces": {f: {"texture": "#iron", "uv": [0, 0, 1, 1]} for f in ("north", "east", "south", "west", "up",
                                                                          "down")}}
    el.update(extra)
    return el


def find(raw, name):
    stack = list(raw["elements"])
    while stack:
        e = stack.pop()
        if e["name"] == name:
            return e
        stack += e.get("children", [])
    raise KeyError(name)


def shafted(axis="z", frame=(), lever=False, root=True, span=(0, 16), cells=None):
    """A shaft 4 across on the axis through the cell's face centres, turned once over a 10-frame clip, with a
    half-lap coupling at both its ends; along z a frame bar y2..4 across the cell's north face ending on it, along x
    one across its west face. Along x the shaft runs from `span[0]` to `span[1]`, each coupling on the face of the cell `cells` gives for it
    (face to (x, y, z)), default the principal. With `lever`, a keyed bar outside the south box's sweep that swings into it by f5."""
    if axis == "z":
        shaft = box("Shaft1", [6, 6, 0], [10, 10, 16], rotationOrigin=[8, 8, 0])
        bar = box("Frame", [0, 2, 0], [16, 4, 4])
        faces = ("north", "south")
    else:
        shaft = box("Shaft1", [span[0], 6, 6], [span[1], 10, 10], rotationOrigin=[span[0], 8, 8])
        bar = box("Frame", [0, 2, 0], [4, 4, 16])
        faces = ("west", "east")
    group = {"name": "ShaftGroup", "from": [0, 0, 0], "to": [0, 0, 0], "children": [shaft]}
    els = [group, bar]
    turn = "rotation" + axis.upper()
    keys = [{"frame": 0, "elements": {"Shaft1": {turn: 0.0}}}, {"frame": 9, "elements": {"Shaft1": {turn: 324.0}}}]
    if lever:
        els.append(box("Lever", [0, 12, 17], [2, 13, 18]))
        keys[0]["elements"]["Lever"] = {"offsetX": 0.0, "offsetY": 0.0, "offsetZ": 0.0}
        keys.insert(1, {"frame": 5, "elements": {"Lever": {"offsetX": 5.0, "offsetY": 0.0, "offsetZ": 0.0}}})
        keys[2]["elements"]["Lever"] = {"offsetX": 0.0, "offsetY": 0.0, "offsetZ": 0.0}
    raw = {"textures": {"iron": "x", "cast-iron1": "x", "iron5": "x"},
           "elements": [{"name": "Root", "from": [0, 0, 0], "to": [0, 0, 0], "children": els}] if root else els,
           "animations": [{"code": "cycle", "quantityframes": 10, "keyframes": keys}]}
    for f in faces:
        half_lap(raw, "ShaftGroup/Shaft1", f, 4.0, axis, cell=(cells or {}).get(f, (0, 0, 0)))
    return raw


# A footprint-hosted port: the glyph 'm' hosts the east and west filler ports, 'I' is solid.
HOST_CS = """
  private static readonly FillerBehaviorSpec MpEast =
    FillerBehaviorSpec.Of<BEBehaviorMPFillerPort>("east");
  private static readonly FillerBehaviorSpec MpWest =
    FillerBehaviorSpec.Of<BEBehaviorMPFillerPort>("west");
  private static readonly IReadOnlyList<FillerCellSpec> Footprint =
    StructureFootprint.Layout(f =>
      f.Host('m', MpEast, MpWest)
        .Solid('I')
        .Layer(0, "m")
    );
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(domain, "forming", "test/shafted")
        .VariantGroup("type", "shafted")
        .FillerOffsets(Footprint)
        .SolidNonOpaque(),
    ];
"""


def write(tmp_path, raw, orient="ns", **ports):
    """The shape and a spec whose Block class takes axles on the `orient` faces, the spec's `faces` those two
    unless `ports` sets them; `ports` adds to or overrides the spec's "ports" (a `text` entry replaces the Block
    class source). Returns (shape, spec)."""
    cs, spec, shape = tmp_path / "Block.cs", tmp_path / "spec.json", tmp_path / "shape.json"
    cs.write_text(ports.pop("text", CS % orient))
    faces = {"ns": ["north", "south"], "we": ["west", "east"]}[orient]
    spec.write_text(json.dumps({"ports": {"cs": str(cs), "code": "test/shafted", "cell": [0, 0, 0], "faces": faces,
                                          **ports}}))
    shape.write_text(json.dumps(raw))
    return shape, spec


def port(capsys, tmp_path, raw, orient="ns", **ports):
    """Runs couplingport on `raw` against a Block class taking axles on the `orient` faces (`write`'s `ports`)."""
    shape, spec = write(tmp_path, raw, orient, **ports)
    return run(capsys, "couplingport", shape, "--spec", spec)


def leaf_boxes(tmp_path, raw, prefix):
    """World (lo, hi) of every leaf whose path holds `prefix`, at rest."""
    p = tmp_path / "boxes.json"
    p.write_text(json.dumps(raw))
    sh = Shape.load(p)
    wm = geom.world_matrices(sh)
    out = {}
    for e in sh.leaves():
        if prefix in e.path:
            c = geom.corners(wm[e.path], e.size)
            out[e.path] = (c.min(0), c.max(0))
    return out


def span(boxes, axis):
    return (min(lo[axis] for lo, _ in boxes.values()), max(hi[axis] for _, hi in boxes.values()))


# half_lap at d = 4 on the north face: the box 2.4 d across flats (4.8 out, plate 4 straight up), from 0.05 past the
# face to 4 past it; the key 0.3 over the box; the lap's full section to 1 past the face and its half to 3; the
# shoulder 0.35..0.88 inside, 2.45 out; 53 leaves. Mutations: BOX = 1.125 (the 2.25 d box); the lap's full
# section ended at END / 2; the Root look-through in _find() removed.
def test_half_lap_sizes(tmp_path):
    raw = shafted()
    boxes = leaf_boxes(tmp_path, raw, "CouplingN/")
    box_ = {p: b for p, b in boxes.items() if "/CouplingNBox/" in p}
    assert np.allclose(span(box_, 2), (-4.0, -0.05), atol=1e-3)
    up = boxes["Root/ShaftGroup/Shaft1/CouplingN/CouplingNBox/CouplingNBox5"]
    assert math.isclose(up[1][1], 8 + 4.8, abs_tol=1e-3)
    key = boxes["Root/ShaftGroup/Shaft1/CouplingN/CouplingNKey"]
    assert math.isclose(key[1][1], 8 + 4.8 + 0.3, abs_tol=1e-3) and np.allclose(span({0: key}, 2), (-3.9, -0.15))
    core_up = boxes["Root/ShaftGroup/Shaft1/CouplingN/CouplingNLap/CouplingNLapCoreUp"]
    core = boxes["Root/ShaftGroup/Shaft1/CouplingN/CouplingNLap/CouplingNLapCore"]
    assert np.allclose(span({0: core_up}, 2), (-1.0, 0.4)) and np.allclose(span({0: core}, 2), (-3.0, 0.4))
    lap = {p: b for p, b in boxes.items() if "/CouplingNLap/CouplingNLap" in p and "Core" not in p}
    assert math.isclose(max(hi[1] for _, hi in lap.values()), 8 + 2 * math.sqrt(2), abs_tol=1e-3)
    sho = {p: b for p, b in boxes.items() if "/CouplingNShoulder/" in p}
    assert np.allclose(span(sho, 2), (0.35, 0.88), atol=1e-3)
    assert len(boxes) == 53


# half_lap along x: the plates turn the right way about x, so the lap's half past its full section lies wholly
# under the axis at rest and plate 4 of the box stands straight up. Mutation: the sense taken +1 on every axis.
def test_half_lap_lies_level_on_an_x_shaft(tmp_path):
    raw = shafted("x")
    boxes = leaf_boxes(tmp_path, raw, "CouplingE/")
    past = [hi for p, (lo, hi) in boxes.items() if "/CouplingELap/" in p and hi[0] > 16 + 1.0 + 1e-3]
    assert past and max(h[1] for h in past) <= 8 + 1e-3
    up = boxes["Root/ShaftGroup/Shaft1/CouplingE/CouplingEBox/CouplingEBox5"]
    assert math.isclose(up[1][1], 8 + 4.8, abs_tol=1e-3)


# half_lap: a face not across the shaft's axis and a turned shaft are refused, and a missing path is a KeyError.
# Mutations: the face-axis test removed; the static-rotation test removed; the KeyError on a missing path dropped.
def test_half_lap_guards():
    raw = shafted(root=False)
    with pytest.raises(ValueError):
        half_lap(raw, "ShaftGroup/Shaft1", "east", 4.0, "z")
    find(raw, "ShaftGroup")["rotationY"] = 90.0
    with pytest.raises(ValueError):
        half_lap(raw, "ShaftGroup/Shaft1", "north", 4.0, "z")
    with pytest.raises(KeyError):
        half_lap(raw, "ShaftGroup/Shaft9", "north", 4.0, "z")


# half_lap with sides 8: eight plates in each round part, plate 1 turned 45 deg, the box's bore the octagon's.
# Mutation: sides hard-coded back to 16.
def test_half_lap_eight_sides():
    raw = shafted(root=False)
    c = half_lap(raw, "ShaftGroup/Shaft1", "south", 4.0, "z", name="Joint", sides=8)
    box_ = next(e for e in c["children"] if e["name"] == "JointBox")["children"]
    assert len(box_) == 8
    assert math.isclose(box_[1]["rotationZ"], 45.0)
    assert len(next(e for e in c["children"] if e["name"] == "JointShoulder")["children"]) == 8


# half_lap with straddle: the box runs 2 either side of the face at end 4, both laps and both swells inside it, the
# shoulders beyond. Mutation: the box taken from GAP to end as at a port.
def test_half_lap_straddles_the_face(tmp_path):
    raw = shafted()
    half_lap(raw, "ShaftGroup/Shaft1", "south", 4.0, "z", name="Joint", straddle=True)
    boxes = leaf_boxes(tmp_path, raw, "Joint/")
    lo, hi = span({p: b for p, b in boxes.items() if "/JointBox/" in p}, 2)
    assert math.isclose(lo, 16 - 2.0, abs_tol=1e-3) and math.isclose(hi, 16 + 2.0, abs_tol=1e-3)
    assert span({p: b for p, b in boxes.items() if "/JointLap/" in p}, 2)[0] < 16 - 2.0
    assert span({p: b for p, b in boxes.items() if "/JointLapB/" in p}, 2)[1] > 16 + 2.0
    assert span({p: b for p, b in boxes.items() if "/JointShoulderA/" in p}, 2)[1] < 16 - 2.0
    assert span({p: b for p, b in boxes.items() if "/JointShoulderB/" in p}, 2)[0] > 16 + 2.0


# half_lap with straddle: over the lap's length (1 either side of the face at d 4) the first shaft's lap lies wholly
# under the axis and the second's wholly over it. Mutation: the second shaft's lap laid as the first's, both under.
def test_half_lap_straddle_laps_meet_at_the_level_face(tmp_path):
    raw = shafted()
    half_lap(raw, "ShaftGroup/Shaft1", "south", 4.0, "z", name="Joint", straddle=True)
    boxes = leaf_boxes(tmp_path, raw, "Joint/")
    over = lambda tag: [b for p, b in boxes.items() if "/%s/" % tag in p  # noqa: E731
                        and b[0][2] < 17.0 - 1e-3 and b[1][2] > 15.0 + 1e-3]
    first, second = over("JointLap"), over("JointLapB")
    assert first and second
    assert max(hi[1] for _, hi in first) <= 8 + 1e-3
    assert min(lo[1] for lo, _ in second) >= 8 - 1e-3


# half_lap with straddle: each lap's plates pivot on one point of the axis, so the checks read each lap as one ring.
# Mutation: every plate pivoted on its own span's low end.
def test_half_lap_straddle_lap_plates_share_a_pivot():
    raw = shafted(root=False)
    c = half_lap(raw, "ShaftGroup/Shaft1", "south", 4.0, "z", name="Joint", straddle=True)
    for lap in ("JointLap", "JointLapB"):
        plates = [e for e in next(g for g in c["children"] if g["name"] == lap)["children"] if "Core" not in e["name"]]
        assert len({tuple(e["rotationOrigin"]) for e in plates}) == 1, lap


# half_lap: sides under 8 or not a multiple of 4 is refused. Mutations: each half of the test removed.
def test_half_lap_sides_guard():
    raw = shafted(root=False)
    for sides in (4, 10):
        with pytest.raises(ValueError):
            half_lap(raw, "ShaftGroup/Shaft1", "south", 4.0, "z", name="Bad", sides=sides)


# couplingport: both couplings at their faces, turning, on a Root-wrapped shape and on one without; along x with
# the "we" orientation. Mutation: the turns flag read from the coupling's own name only (its ancestor's keys
# ignored).
def test_couplingport_passes_both_faces(capsys, tmp_path):
    code, out = port(capsys, tmp_path, shafted())
    assert code == 0 and "2 connector faces, 0 skipped, 2 couplings; 0 at fault" in out
    code, out = port(capsys, tmp_path, shafted(root=False))
    assert code == 0
    code, out = port(capsys, tmp_path, shafted("x"), "we")
    assert code == 0 and "east  face centre (16, 8, 8)" in out


# couplingport: CouplingS 1 in from the south face, its box standing into the cell: no coupling at the face and
# one at no face. Mutation: the GAP test's lower bound (0.0 <=) removed.
def test_couplingport_box_into_the_cell(capsys, tmp_path):
    raw = shafted()
    c = find(raw, "CouplingS")
    for k in ("from", "to", "rotationOrigin"):
        c[k][2] -= 1.0
    code, out = port(capsys, tmp_path, raw)
    assert code == 1 and "no coupling  FAULT" in out and "CouplingS stands at no connector face" in out


# couplingport: CouplingN's box 1 farther out, its inner end off the face. Mutation: the GAP test's upper bound
# removed.
def test_couplingport_box_off_the_face(capsys, tmp_path):
    raw = shafted()
    c = find(raw, "CouplingNBox")
    for k in ("from", "to", "rotationOrigin"):
        c[k][2] -= 1.0
    code, out = port(capsys, tmp_path, raw)
    assert code == 1 and "north face centre (8, 8, 0): no coupling  FAULT" in out


# couplingport: a coupling on a second shaft where no axle couples. Mutation: the loop over couplings at no face
# removed.
def test_couplingport_extra_coupling(capsys, tmp_path):
    raw = shafted()
    find(raw, "ShaftGroup")["children"].append(box("Shaft2", [0, 12, 0], [4, 14, 16], rotationOrigin=[2, 13, 0]))
    half_lap(raw, "ShaftGroup/Shaft2", "north", 4.0, "z", name="CouplingX")
    code, out = port(capsys, tmp_path, raw)
    assert code == 1 and "CouplingX stands at no connector face  FAULT" in out


# couplingport: CouplingN moved, in place, to the top level, where nothing keyed carries it. Mutation: the turns
# flag taken as True.
def test_couplingport_still_coupling(capsys, tmp_path):
    raw = shafted(root=False)
    c = find(raw, "CouplingN")
    find(raw, "Shaft1")["children"].remove(c)
    for k in ("from", "to", "rotationOrigin"):
        c[k] = [c[k][i] + [6, 6, 0][i] for i in range(3)]
    raw["elements"].append(c)
    code, out = port(capsys, tmp_path, raw)
    assert code == 1 and "does not turn  FAULT" in out


# couplingport: CouplingN's box renamed: a coupling with no box. Mutation: the no-box fault's print and count
# removed.
def test_couplingport_boxless_coupling(capsys, tmp_path):
    raw = shafted()
    find(raw, "CouplingNBox")["name"] = "CouplingNSleeve"
    code, out = port(capsys, tmp_path, raw)
    assert code == 1 and "CouplingN has no box CouplingNBox  FAULT" in out


# couplingport: a source that declares the code with no oriented node, and a spec with no ports, are usage errors.
# Mutations: the NetworkOriented test removed; the missing-ports test removed.
def test_couplingport_usage_errors(capsys, tmp_path):
    shape, spec = write(tmp_path, shafted())
    (tmp_path / "Block.cs").write_text(CS.replace(".NetworkOriented()", "") % "ns")
    assert run(capsys, "couplingport", shape, "--spec", spec)[0] == 2
    bare = tmp_path / "bare.json"
    bare.write_text("{}")
    assert run(capsys, "couplingport", shape, "--spec", bare)[0] == 2


# couplingport on a footprint-hosted port: 'm' hosts east and west; both coupled passes. Mutations: host_faces()
# returning None (the host form unread); the spec field's name looked up in place of each argument's.
def test_couplingport_host_form(capsys, tmp_path):
    code, out = port(capsys, tmp_path, shafted("x"), "we", host="m", text=HOST_CS)
    assert code == 0 and "2 connector faces, 0 skipped, 2 couplings; 0 at fault" in out
    assert "west  face centre (0, 8, 8)" in out


# couplingport: the west face skipped with its reason and its coupling removed passes and prints the reason; with
# the skip gone the face is a fault; a coupling left at the skipped face stands at no connector face. Mutations:
# the skip branch removed; the skip printed without its reason; skipped faces left out of the coupled set.
def test_couplingport_skipped_face(capsys, tmp_path):
    raw = shafted("x")
    find(raw, "Shaft1")["children"] = [c for c in find(raw, "Shaft1")["children"] if c["name"] != "CouplingW"]
    skip = {"west": "opens onto the principal O"}
    code, out = port(capsys, tmp_path, raw, "we", host="m", text=HOST_CS, skip=skip)
    assert code == 0 and "west  skipped: opens onto the principal O" in out and "1 skipped, 1 couplings" in out
    code, out = port(capsys, tmp_path, raw, "we", host="m", text=HOST_CS)
    assert code == 1 and "west  face centre (0, 8, 8): no coupling  FAULT" in out
    code, out = port(capsys, tmp_path, shafted("x"), "we", host="m", text=HOST_CS, skip=skip)
    assert code == 1 and "CouplingW stands at no connector face  FAULT" in out


OUTER = {"west": (-1, 0, 0), "east": (1, 0, 0)}
DRIVE = {"west": (-1, 0, 0), "east": (2, 0, 0)}


# A footprint of memberships: 'm' hosts both mpenergy memberships, passing through, on either side of the principal.
MEMBER_CS = HOST_CS.replace("BEBehaviorMPFillerPort>(\"east\")", "BEBehaviorNetworkMember>(\"east\", "
                            "new { networkType = \"mpenergy\", passThrough = true })").replace(
    "BEBehaviorMPFillerPort>(\"west\")", "BEBehaviorNetworkMember>(\"west\", "
    "new { networkType = \"mpenergy\", passThrough = true })").replace(
    '.Layer(0, "m")', '.Origin(-1, -1).Layer(0, """\nI I I\nm O m\nI I I\n""")')


MULTILINE_CS = HOST_CS.replace('.Create(domain, "forming", "test/shafted")',
                            '.Create(\n          domain,\n          Codes.Forming,\n          "test/shafted"\n        )')
INLINE_MEMBER_CS = MEMBER_CS.replace(
    ".FillerOffsets(Footprint)",
    ".FillerOffsets(\n          StructureFootprint.Layout(f =>\n            f.Host('m', MpEast, MpWest)\n"
    "              .Origin(-1, 1)\n              .Slice(\n                0,\n                \"\"\"\n"
    "                I I I\n                m O m\n                I I I\n                \"\"\"\n"
    "              )\n          )\n        )").replace('("east"', '("north"').replace('("west"', '("south"')
SLICE_HOST_CS = HOST_CS.replace('.Host(\'m\', MpEast, MpWest)', ".Host('M', MpWest)").replace(
    '.Layer(0, "m")', '.Origin(-2, 1).Slice(0, """\n_ # M\np p 0\n""")')


# couplingport on a Create call split over lines: the code on its own line before the closing parenthesis, and an
# inline layout whose rows sit in a .Slice. Mutations: _definition()'s `\s*` before the closing parenthesis removed
# (the multi-line Create unread); _layout() returning None for an inline argument; `Slice` dropped from the layout
# pattern.
def test_couplingport_multiline_create(capsys, tmp_path):
    code, out = port(capsys, tmp_path, shafted("x"), "we", host="m", text=MULTILINE_CS)
    assert code == 0 and "2 connector faces, 0 skipped, 2 couplings; 0 at fault" in out


def test_couplingport_inline_layout(capsys, tmp_path):
    raw = shafted("z", cells={"north": (0, 0, -1), "south": (0, 0, 1)})
    shaft = find(raw, "Shaft1")
    shaft["from"][2], shaft["to"][2], shaft["rotationOrigin"][2] = -16, 32, -16
    for name, z in (("CouplingN", 0.0), ("CouplingS", 48.0)):
        for k in ("from", "to", "rotationOrigin"):
            find(raw, name)[k][2] = z
    code, out = port(capsys, tmp_path, raw, "ns", host="m", text=INLINE_MEMBER_CS)
    assert code == 0 and "2 connector faces, 0 skipped, 2 couplings; 0 at fault" in out
    assert "north (0, 0, -1) face centre (8, 8, -16)" in out and "south (0, 0, 1) face centre (8, 8, 32)" in out


# couplingport on a footprint-hosted port in a .Slice: the layout puts M at (0, 1, 0), as CellGrid.Resolve does for
# SliceX, and prints it; a spec cell elsewhere is a usage error. Mutations: the Slice cell read as a Layer's; the
# spec-cell test removed; the host cells not printed.
def test_couplingport_host_cell_from_the_layout(capsys, tmp_path):
    code, out = port(capsys, tmp_path, shafted("x"), "we", host="M", text=SLICE_HOST_CS, faces=["west"])
    assert code == 2 and "host 'M' stands in cell (0, 1, 0)" in out and "spec's cell [0, 0, 0] is not a cell" in out
    code, out = port(capsys, tmp_path, shafted("x"), "we", host="M", text=SLICE_HOST_CS, faces=["west"],
                     cell=[0, 1, 0])
    assert code == 1 and "host 'M' stands in cell (0, 1, 0)" in out
    assert "west  face centre (0, 24, 8): no coupling  FAULT" in out


# couplingport on memberships: 'm' cells at (-1,0,0) and (1,0,0), each passing through, so each has a west and an
# east face and only the outer one, its neighbour not a footprint cell, is a port. Both coupled passes, each
# printed with its cell. Mutations: member_ports() returning None (the form unread); passThrough's opposite face
# dropped; the neighbour test removed (the faces onto the principal need couplings too); the cell taken from the
# spec in place of the layout.
def test_couplingport_membership_form(capsys, tmp_path):
    raw = shafted("x", span=(-16, 32), cells=OUTER)
    code, out = port(capsys, tmp_path, raw, "we", host="m", text=MEMBER_CS)
    assert code == 0 and "2 connector faces, 0 skipped, 2 couplings; 0 at fault" in out
    assert "west (-1, 0, 0) face centre (-16, 8, 8)" in out and "east (1, 0, 0) face centre (32, 8, 8)" in out


# couplingport on memberships: with the east spec alone and no passThrough the only port is the east face of the
# east m cell (the east face of the west one meets the principal), so the west coupling stands at no port. A
# membership of another network declares nothing. Mutations: passThrough read as always set; the specs' faces read
# as none; the network type not tested; the passThrough opposite face dropped.
def test_couplingport_membership_faces(capsys, tmp_path):
    text = MEMBER_CS.replace(", passThrough = true", "").replace("f.Host('m', MpEast, MpWest)", "f.Host('m', MpEast)")
    raw = shafted("x", span=(-16, 32), cells=OUTER)
    code, out = port(capsys, tmp_path, raw, "we", host="m", text=text, faces=["east"])
    assert code == 1 and "1 connector faces" in out and "east (1, 0, 0) face centre (32, 8, 8)" in out
    assert "west (" not in out and "CouplingW stands at no connector face  FAULT" in out
    code, out = port(capsys, tmp_path, raw, "we", host="m", text=MEMBER_CS.replace("f.Host('m', MpEast, MpWest)",
                                                                                     "f.Host('m', MpEast)"))
    assert code == 0 and "2 connector faces, 0 skipped, 2 couplings; 0 at fault" in out
    code, out = port(capsys, tmp_path, raw, "we", host="m", text=text.replace('"mpenergy"', '"pipe"'))
    assert code == 2 and "declares no mpenergy port hosted on 'm'" in out


# couplingport on memberships: a coupling beyond a skipped face, centred across it, is that face's own (the mill's
# proposed drive cell); one off the axis still faults. Mutations: the tolerance removed (the coupling faults as
# standing at no face); the across test removed (the off-axis coupling passes); the skipped print without its reason.
def test_couplingport_membership_skipped_face(capsys, tmp_path):
    skip = {"east": "drive cell proposed"}
    raw = shafted("x", span=(-16, 48), cells=DRIVE)
    code, out = port(capsys, tmp_path, raw, "we", host="m", text=MEMBER_CS, skip=skip)
    assert code == 0 and "east (1, 0, 0) skipped: drive cell proposed" in out and "1 skipped, 2 couplings" in out
    code, out = port(capsys, tmp_path, raw, "we", host="m", text=MEMBER_CS)
    assert code == 1 and "east (1, 0, 0) face centre (32, 8, 8): no coupling  FAULT" in out
    for k in ("from", "to", "rotationOrigin"):
        find(raw, "CouplingE")[k][1] += 2.0
    code, out = port(capsys, tmp_path, raw, "we", host="m", text=MEMBER_CS, skip=skip)
    assert code == 1 and "CouplingE stands at no connector face  FAULT" in out


# couplingport: the spec disagreeing with the source is a usage error: faces the class does not declare, a glyph
# that hosts no port, a skip of an undeclared face, a skip with no reason. Mutations: the faces comparison
# removed; the host lookup ignoring the glyph; the skip's declared-face test removed; its reason test removed.
def test_couplingport_spec_against_the_source(capsys, tmp_path):
    raw = shafted("x")
    code, out = port(capsys, tmp_path, raw, "we", host="m", text=HOST_CS, faces=["west", "east", "north"])
    assert code == 2 and "differ from the faces" in out
    code, out = port(capsys, tmp_path, raw, "we", host="I", text=HOST_CS)
    assert code == 2 and "declares no mpenergy port hosted on 'I'" in out
    code, out = port(capsys, tmp_path, raw, "we", host="m", text=HOST_CS, skip={"north": "no axle"})
    assert code == 2 and "skip north: not a declared face" in out
    code, out = port(capsys, tmp_path, raw, "we", host="m", text=HOST_CS, skip={"west": " "})
    assert code == 2 and "skip west: no reason" in out


# couplingroom: the frame bar ending on the north face stands 0.05 off the box, the nearest part; along x the same
# about x. Mutation: turn_axis() returning 2 on every shaft.
def test_couplingroom_clear(capsys, tmp_path):
    shape, _ = write(tmp_path, shafted())
    code, out = run(capsys, "couplingroom", shape)
    assert code == 0 and "about z" in out and "nearest Root/Frame 0.05 off at rest" in out
    shape, _ = write(tmp_path, shafted("x"))
    code, out = run(capsys, "couplingroom", shape)
    assert code == 0 and "CouplingW: turns with Root/ShaftGroup/Shaft1 about x" in out


# couplingroom: the z shaft and its couplings turned -90 about y as a static rotation of ShaftGroup lie along x; the
# keys turn Shaft1 about its own z, so the coupling turns about world x. Mutation: the axis read from the keys alone
# (the static rotation ignored).
def test_couplingroom_statically_turned_shaft(capsys, tmp_path):
    raw = shafted()
    g = find(raw, "ShaftGroup")
    g["rotationOrigin"], g["rotationY"] = [8, 8, 8], -90.0
    code, out = run(capsys, "couplingroom", write(tmp_path, raw)[0])
    assert code == 0 and "CouplingN: turns with Root/ShaftGroup/Shaft1 about x through (8.00, 8.00)" in out


# couplingroom: CouplingN's box 1 into the cell, over the frame bar. Mutation: the fault test `gap < clear` made
# `gap < 0`.
def test_couplingroom_box_over_the_frame(capsys, tmp_path):
    raw = shafted()
    c = find(raw, "CouplingNBox")
    for k in ("from", "to", "rotationOrigin"):
        c[k][2] += 1.0
    code, out = run(capsys, "couplingroom", write(tmp_path, raw)[0])
    assert code == 1 and "Root/Frame 0.00 off its sweep at rest  FAULT" in out


# couplingroom: a keyed lever clear at rest swings into the south box's sweep, first at f3 on its way to f5.
# Mutation: the poses cut to rest alone.
def test_couplingroom_sweeps_the_clips(capsys, tmp_path):
    code, out = run(capsys, "couplingroom", write(tmp_path, shafted(lever=True))[0])
    assert code == 1 and "Root/Lever 0.00 off its sweep at cycle f3  FAULT" in out


# couplingroom: a coupling nothing keyed carries is a usage error. Mutation: the no-turner branch continuing.
def test_couplingroom_no_keyed_ancestor(capsys, tmp_path):
    raw = shafted()
    raw["animations"][0]["keyframes"] = [{"frame": 0, "elements": {}}]
    code, out = run(capsys, "couplingroom", write(tmp_path, raw)[0])
    assert code == 2 and "turns under no keyed or named ancestor" in out


def unkeyed_shaft(raw):
    """`raw` with the clips keying nothing, so Shaft1 turns only where --turning names it."""
    raw["animations"][0]["keyframes"] = [{"frame": 0, "elements": {}}]
    return raw


# couplingroom: --turning names the unkeyed shaft, so both couplings turn about z. Mutation: the flag parsed and
# ignored.
def test_couplingroom_turning_names_the_turner(capsys, tmp_path):
    shape = write(tmp_path, unkeyed_shaft(shafted()))[0]
    assert run(capsys, "couplingroom", shape)[0] == 2
    code, out = run(capsys, "couplingroom", shape, "--turning", "Root/ShaftGroup/Shaft1:z")
    assert code == 0 and "CouplingN: turns with Root/ShaftGroup/Shaft1 about z" in out


# couplingroom: the same with the frame bar's end inside the named turner's coupling sweep exits 1. Mutation: the
# named turner's coupling skipped.
def test_couplingroom_turning_sweeps_the_named_turner(capsys, tmp_path):
    raw = unkeyed_shaft(shafted())
    c = find(raw, "CouplingNBox")
    for k in ("from", "to", "rotationOrigin"):
        c[k][2] += 1.0
    code, out = run(capsys, "couplingroom", write(tmp_path, raw)[0], "--turning", "Root/ShaftGroup/Shaft1:z")
    assert code == 1 and "Root/Frame 0.00 off its sweep at rest  FAULT" in out


# couplingroom: a --turning path naming no element is a usage error. Mutation: the path check dropped.
def test_couplingroom_turning_unknown_path(capsys, tmp_path):
    shape = write(tmp_path, shafted())[0]
    code, out = run(capsys, "couplingroom", shape, "--turning", "Root/Nope:z")
    assert code == 2 and "names no element" in out


# facetcheck: the north port's half-lap pivots its two halves' plates at different z along the axis, which is one
# ring turned about z. Mutation: turned_sets keying the whole origin, the halves two open sets.
def test_facetcheck_reads_the_north_half_lap_as_one_ring(capsys, tmp_path):
    code, out = run(capsys, "facetcheck", write(tmp_path, shafted())[0])
    assert code == 0 and "0 open sets" in out
