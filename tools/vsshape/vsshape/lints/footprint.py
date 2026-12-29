"""Coverage of the machine's declared footprint cells (16-unit cubes) by leaf elements."""
from __future__ import annotations

import numpy as np

from .. import geom
from ..shape import Shape
from . import Finding

CELL = 16.0


def check(shape: Shape, ctx) -> list:
    if not ctx.footprint:
        return []
    findings = []
    boxes = geom.element_boxes(shape)
    occupied = set(ctx.footprint)

    for cx, cy, cz in ctx.footprint:
        lo = np.array([cx, cy, cz], float) * CELL
        hi = lo + CELL
        cell_box = (lo, hi)
        vol = 0.0
        touching_paths = []
        for path, box in boxes.items():
            ov = geom.overlap_volume(box, cell_box)
            if ov > 0:
                vol += ov
                touching_paths.append(path)
        coverage = min(1.0, vol / (CELL ** 3))
        if coverage < 0.05:
            findings.append(Finding(
                "warn", "footprint", "low_coverage", "",
                f"cell ({cx},{cy},{cz}) is only {100 * coverage:.1f}% covered",
                {"cell": (cx, cy, cz), "coverage": coverage},
            ))
        if ctx.pipe_prefixes and touching_paths and all(
            any(p.startswith(prefix) for prefix in ctx.pipe_prefixes) for p in touching_paths
        ):
            findings.append(Finding(
                "warn", "footprint", "pipe_only_cell", "",
                f"cell ({cx},{cy},{cz}) contains only pipe-tagged elements",
                {"cell": (cx, cy, cz)},
            ))

    for path, box in boxes.items():
        lo, hi = box
        lo_cells = np.floor(lo / CELL).astype(int)
        hi_cells = np.floor((hi - 1e-9) / CELL).astype(int)
        spills = []
        for cx in range(lo_cells[0], hi_cells[0] + 1):
            for cy in range(lo_cells[1], hi_cells[1] + 1):
                for cz in range(lo_cells[2], hi_cells[2] + 1):
                    if (cx, cy, cz) in occupied:
                        continue
                    clo = np.array([cx, cy, cz], float) * CELL
                    chi = clo + CELL
                    d = np.clip(np.minimum(hi, chi) - np.maximum(lo, clo), 0, None)
                    if np.all(d > 0) and np.max(d) > 0.25:
                        spills.append((cx, cy, cz))
        if spills:
            findings.append(Finding(
                "info", "footprint", "spill", path,
                f"{path} extends outside the declared footprint into {spills}",
                {"cells": spills},
            ))

    return findings
