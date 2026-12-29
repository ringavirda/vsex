"""Unrolls the uv of every round run of boxes on a plain or wood texture so one texture runs on round it unbroken
and in one direction (see checks/uvwrapcheck.py for what a round run is, and its --directed verdict for what the
result is judged by).

A run is unrolled when every texture key of its faces is a "random" row (a plain texture) or a "wood" row of the
texture table (recipes/uvmap.py ROW_KINDS, bearings/README.md section 4), by uvmap.unroll in directed mode. A run
with an "aligned" or "position" row, a key the table does not hold, a face without a uv, one that unroll refuses
or whose result does not pass the directed verdict, is left as it is and listed with its texture and the reason. The origin
of a run is drawn from a seed taken from the run's place in the shape, so the same file always writes the same
rects. Without --write nothing is written; --write changes only the uv and rotation values of the faces it
touches, in place, every other byte of the file as it was; --out PATH writes the changed copy there instead
(one FILE only). A run with no outward face is left and listed. A file that raises is listed with its error and left
unwritten, the others are still done, and the exit code is 1 if any errored.
"""
from __future__ import annotations

import argparse
import collections
import json
import re
import sys
import zlib
from pathlib import Path

from . import geom
from .checks.uvwrapcheck import round_runs, verdict_directed
from .recipes.uvmap import SEED, Directed, row_kind, unroll
from .shape import Shape


class _Node:
    __slots__ = ("kind", "a", "b", "items")

    def __init__(self, kind, a, b=0, items=None):
        self.kind, self.a, self.b, self.items = kind, a, b, items

    def get(self, key):
        """(key start, key end, value node) of the member `key` of an object node, else None."""
        for k, ka, kb, v in self.items:
            if k == key:
                return ka, kb, v
        return None


_TOKEN = re.compile(r'\s*(?:("(?:[^"\\]|\\.)*")|(-?\d+(?:\.\d+)?(?:[eE][-+]?\d+)?|true|false|null)|([{}\[\],:]))')


def _parse(text: str) -> _Node:
    """The spans of every value of the JSON `text`: objects as nodes of (key, key start, key end, value) members,
    arrays as nodes of value nodes, scalars as nodes spanning their token."""
    pos = 0

    def tok():
        nonlocal pos
        m = _TOKEN.match(text, pos)
        if m is None:
            raise ValueError(f"not JSON at {pos}")
        pos = m.end()
        kind = 0 if m.group(1) else 1 if m.group(2) else 2
        return m.group(kind + 1), m.start(kind + 1), m.end(kind + 1)

    def value(t):
        s, a, b = t
        if s == "{":
            items = []
            t = tok()
            while t[0] != "}":
                if t[0] == ",":
                    t = tok()
                key, ka, kb = t
                tok()
                items.append((json.loads(key), ka, kb, value(tok())))
                t = tok()
            return _Node("o", a, t[2], items)
        if s == "[":
            items = []
            t = tok()
            while t[0] != "]":
                if t[0] == ",":
                    t = tok()
                items.append(value(t))
                t = tok()
            return _Node("a", a, t[2], items)
        return _Node("s", a, b)

    return value(tok())


def _bind(raws, arr, out):
    for raw, node in zip(raws, arr.items):
        out[id(raw)] = node
        kids = node.get("children")
        if kids is not None:
            _bind(raw["children"], kids[2], out)


def _number(old: str, value: float) -> str:
    """`value` written in the style of the token `old`: an integer where it was one and the value is whole."""
    value = round(value, 4)
    if "." not in old and "e" not in old.lower() and value == int(value):
        return str(int(value))
    return repr(float(value))


def _edits(text: str, node: _Node, spec: dict) -> list[tuple[int, int, str]]:
    """The (start, end, new text) of each uv number and the rotation number of the face object `node` that differs
    from `spec`, a rotation key absent from the face being inserted after its uv."""
    out = []
    ka, kb, uv = node.get("uv")
    for tok, new in zip(uv.items, spec["uv"]):
        old = text[tok.a:tok.b]
        if abs(float(old) - new) > 1e-9:
            out.append((tok.a, tok.b, _number(old, new)))
    rot = spec.get("rotation", 0)
    cur = node.get("rotation")
    if cur is not None:
        old = text[cur[2].a:cur[2].b]
        if abs(float(old) - rot) > 1e-9:
            out.append((cur[2].a, cur[2].b, _number(old, rot)))
    elif rot:
        prev = max(text.rfind(",", 0, ka), text.rfind("{", 0, ka))
        lead = text[prev + 1:ka]
        out.append((uv.b, uv.b, "," + lead + '"rotation"' + text[kb:uv.a] + str(int(rot))))
    return out


def _same(a, b) -> bool:
    if isinstance(a, dict):
        return isinstance(b, dict) and a.keys() == b.keys() and all(_same(a[k], b[k]) for k in a)
    if isinstance(a, list):
        return isinstance(b, list) and len(a) == len(b) and all(_same(x, y) for x, y in zip(a, b))
    if isinstance(a, (int, float)) and not isinstance(a, bool):
        return isinstance(b, (int, float)) and abs(a - b) < 1e-6
    return a == b


def unrolled(text: str, tex: float = 16.0) -> tuple[str, dict]:
    """(the text with its round runs unrolled, report) for the shape JSON `text`, its textures `tex` voxels across.

    The report holds "runs", "unrolled", "faces" (faces whose uv or rotation changed) and "left", a Counter of
    (texture keys, reason) over the runs left as they were, and "detail", (parent path, members, reason or "") per run
    largest run first."""
    sh = Shape(json.loads(text, object_pairs_hook=collections.OrderedDict))
    wm = geom.world_matrices(sh)
    before = {}
    report = {"runs": 0, "unrolled": 0, "faces": 0, "left": collections.Counter(), "detail": []}
    for parent, members, _, d, faces in sorted(round_runs(sh, wm, nested=False), key=lambda r: -len(r[4])):
        report["runs"] += 1
        keys = sorted({f[2].texture for f in faces})
        label = ",".join("#" + k for k in keys) or "-"
        kinds = {row_kind(k) for k in keys}
        run = [(f[1].raw, f[2].face) for f in faces]
        if not faces:
            reason = "no outward face"
        elif None in kinds:
            reason = "not in the table"
        elif kinds - {"random", "wood"}:
            reason = sorted(kinds - {"random", "wood"})[0] + " row"
        elif any("uv" not in el["faces"][face] for el, face in run):
            reason = "a face has no uv"
        else:
            reason = ""
        if not reason:
            saved = [json.loads(json.dumps(el["faces"][face])) for el, face in run]
            seed = zlib.crc32(f"{parent}|{faces[0][1].path}".encode()) ^ SEED
            try:
                unroll(run, 0, tex=tex, seed=seed, directed=Directed([wm[f[1].path] for f in faces], d, "wood" in kinds))
            except ValueError as e:
                reason = str(e)
            else:
                placed = [(f[0], f[1], {q.face: q for q in geom.face_quads(f[1], wm[f[1].path])}[f[2].face], f[3])
                          for f in faces]
                if not verdict_directed(placed, d, tex)[0]:
                    reason = "its faces do not meet within 0.01"
                    for (el, face), was in zip(run, saved):
                        el["faces"][face].clear()
                        el["faces"][face].update(was)
        report["detail"].append((parent, len(members), reason))
        if reason:
            report["left"][(label, reason)] += 1
            continue
        report["unrolled"] += 1
        for (el, face), was in zip(run, saved):
            before[(id(el), face)] = (el, face, was)
    nodes = {}
    root = _parse(text)
    _bind(sh.raw.get("elements") or [], root.get("elements")[2], nodes)
    edits = []
    for el, face, was in before.values():
        spec = el["faces"][face]
        if spec.get("uv") == was.get("uv") and spec.get("rotation", 0) == was.get("rotation", 0):
            continue
        edit = _edits(text, nodes[id(el)].get("faces")[2].get(face)[2], spec)
        if edit:
            report["faces"] += 1
            edits += edit
    out = text
    for a, b, new in sorted(edits, reverse=True):
        out = out[:a] + new + out[b:]
    if not _same(json.loads(out), json.loads(json.dumps(sh.raw))):
        raise RuntimeError("the patched text does not read back as the unrolled shape")
    return out, report


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape uvunroll", description=__doc__.split("\n")[0])
    ap.add_argument("files", nargs="+")
    ap.add_argument("--write", action="store_true", help="change the uv and rotation values in place")
    ap.add_argument("--tex", type=float, default=16.0, help="texture size in voxels")
    ap.add_argument("--out", help="write the changed copy to this path (one FILE)")
    a = ap.parse_args(argv)
    if a.out and (len(a.files) != 1 or a.write):
        print("--out takes one FILE and not --write", file=sys.stderr)
        return 2
    errors = 0
    for path in a.files:
        try:
            raw = Path(path).read_bytes()
            out, rep = unrolled(raw.decode("utf-8"), a.tex)
        except Exception as e:
            errors += 1
            print(f"{path}: error {type(e).__name__}: {e}")
            continue
        print(f"{path}: {rep['runs']} runs, {rep['unrolled']} unrolled, {sum(rep['left'].values())} left, "
              f"{rep['faces']} faces changed")
        for (label, reason), n in sorted(rep["left"].items()):
            print(f"  left  {label}  {reason}  {n} runs")
        if a.out:
            Path(a.out).write_bytes(out.encode("utf-8"))
        elif a.write and out.encode("utf-8") != raw:
            Path(path).write_bytes(out.encode("utf-8"))
    if errors:
        print(f"{errors} files errored")
    return 1 if errors else 0
