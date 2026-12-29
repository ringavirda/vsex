"""Basic shape hygiene: oversize elements, mismatched uv rects, missing textures, stray Root wrappers."""
from __future__ import annotations

from .. import geom
from ..shape import Shape
from . import Finding

# Owner shapes routinely box a rounded part (an octagon assembled from a flat plus a 45-degree
# corner piece, a chamfer, a fillet) a little larger than its "nominal" round size so the diagonal
# corner still reaches the intended edge; the uv rect is then set to the nominal, smaller size. That
# is a deliberate texture crop, not a defect, so the uv check tolerates a modest shortfall.
UV_TOL = 0.5


def check(shape: Shape, ctx) -> list:
    findings = []

    for el in shape.leaves():
        size = el.size
        over = [a for a in range(3) if size[a] > 16.001]
        if over:
            findings.append(Finding(
                "error", "sizes", "oversize", el.path,
                f"{el.path} has a dimension of {float(size[over[0]]):.3f} units, over the 16-unit block",
                {"size": size.tolist()},
            ))

        for face, spec in el.faces.items():
            if face not in geom.FACE_UV_AXES:
                continue
            uv = spec.get("uv")
            if uv:
                expected = geom.expected_uv_size(el, face)
                if int(spec.get("rotation", 0) or 0) % 180 == 90:
                    expected = (expected[1], expected[0])   # a quarter-turned texture swaps the rect's sides
                got = (abs(uv[2] - uv[0]), abs(uv[3] - uv[1]))
                if abs(got[0] - expected[0]) > UV_TOL or abs(got[1] - expected[1]) > UV_TOL:
                    findings.append(Finding(
                        "error", "sizes", "uv", el.path,
                        f"{el.path} {face} uv rect {got} does not match face size {expected}",
                        {"face": face, "uv": got, "expected": expected},
                    ))
            tex = str(spec.get("texture", "")).lstrip("#")
            if tex and tex not in shape.textures:
                findings.append(Finding(
                    "error", "sizes", "missing_texture", el.path,
                    f"{el.path} {face} references undeclared texture key {tex!r}",
                    {"face": face, "texture": tex},
                ))

    for el in shape.elements:
        if el.name == "Root" and el.children:
            findings.append(Finding(
                "warn", "sizes", "root_wrapper", el.path,
                f"{el.path} is a top-level group named Root with children",
            ))

    return findings
