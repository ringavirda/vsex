"""Posed collision check: a mover's box must not intersect static geometry other than its named carriers."""
from __future__ import annotations

import numpy as np

from .. import geom
from ..shape import Shape
from . import Finding


def _subtree_leaves(root) -> list:
    out = [root] if root.is_leaf() else []
    for c in root.children:
        out.extend(_subtree_leaves(c))
    return out


def check(shape: Shape, ctx) -> list:
    if not ctx.clip or not ctx.movers:
        return []
    try:
        from .. import anim
    except ImportError:
        return [Finding("info", "sweep", "sweep_unavailable", "", "vsshape.anim is not available yet")]

    findings = []
    clip = anim.clip(shape, ctx.clip)
    frames = clip.get("quantityframes", 1)
    step = max(1, frames // 24)

    mover_subtrees: dict[str, list] = {}
    mover_paths: set[str] = set()
    for mover_name in ctx.movers:
        root = shape.find(mover_name)
        if root is None:
            continue
        leaves = _subtree_leaves(root)
        mover_subtrees[mover_name] = leaves
        mover_paths.update(l.path for l in leaves)

    static_leaves = [l for l in shape.leaves() if l.path not in mover_paths]

    clip = anim.Clip(anim.clip(shape, ctx.clip))
    for f in range(0, frames, step):
        poses = clip.pose(f)
        boxes = geom.element_boxes(shape, poses)
        for mover_name, leaves in mover_subtrees.items():
            allowed = set(ctx.movers.get(mover_name, []))
            hit: set[str] = set()
            for s in static_leaves:
                if any(s.name.startswith(a) for a in allowed):   # allowed entries are name prefixes (recipe parts carry suffixes)
                    continue
                sbox = boxes[s.path]
                # each leaf's own posed box: the union box of a subtree (a crosshead with its pin ends
                # and a long rod) would report hits none of its parts make
                for l in leaves:
                    vol = geom.overlap_volume(boxes[l.path], sbox)
                    if vol > 0.05 and s.path not in hit:
                        hit.add(s.path)
                        findings.append(Finding(
                            "error", "sweep", "intersects", s.path,
                            f"{mover_name} ({l.name}) intersects static {s.path} at frame {f}",
                            {"mover": mover_name, "leaf": l.path, "frame": f, "volume": vol},
                        ))

    return findings
