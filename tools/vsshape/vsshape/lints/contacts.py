"""World AABB contact graph: elements touching nothing, and children detached from a parent that draws faces."""
from __future__ import annotations

import numpy as np

from .. import geom
from ..shape import Shape
from . import Finding


def _zero_size_parent(el) -> bool:
    return el.parent is not None and float(np.max(np.abs(el.parent.size))) < 1e-9


def check(shape: Shape, ctx) -> list:
    findings = []
    boxes = geom.element_boxes(shape)
    leaves = shape.leaves()
    keyframed = _keyframed_names(shape)

    for el in leaves:
        box = boxes[el.path]
        # a shape of one leaf (an item drawn as one box) has nothing to touch
        if len(leaves) > 1 and not _zero_size_parent(el) and not any(
                geom.touching(box, boxes[p]) for p in boxes if p != el.path):
            findings.append(Finding(
                "error", "contacts", "floating", el.path, f"{el.path} touches no other element",
            ))
        parent = el.parent
        if parent is not None and parent.is_leaf() and parent.path in boxes:
            if not geom.touching(box, boxes[parent.path]) and not _touches_family(el, parent, boxes):
                # a child rides its parent's transform: detached from a rotated or animated parent it
                # will move where nothing carries it (teeth off a rim); under a static parent the
                # nesting is only naming
                moving = parent.is_rotated() or parent.name in keyframed
                findings.append(Finding(
                    "error" if moving else "warn", "contacts", "detached", el.path,
                    f"{el.path} does not touch its parent {parent.path}",
                ))
    return findings


def _keyframed_names(shape: Shape) -> set:
    names = set()
    for clip in shape.animations:
        for kf in clip.get("keyframes") or []:
            names.update((kf.get("elements") or {}).keys())
    return names


def _subtree_leaves(el) -> list:
    out = [el] if el.is_leaf() else []
    for c in el.children:
        out.extend(_subtree_leaves(c))
    return out


def _touches_family(el, parent, boxes) -> bool:
    """A sub-assembly is not detached if any of its own parts touches a sibling or an ancestor.

    Rims/teeth are the failure mode this rule targets: a tooth that only happens to brush against a
    neighbouring rim's tooth (a cousin, not a relative) is still detached from its own rim. A bored
    plate held by its own bolted straps (children reaching sideways to touch a sibling) is not.
    """
    candidates = [parent] + [c for c in parent.children if c is not el]
    ancestor = parent.parent
    while ancestor is not None:
        candidates.append(ancestor)
        ancestor = ancestor.parent
    candidate_boxes = [boxes[c.path] for c in candidates if c.is_leaf() and c.path in boxes]
    for leaf in _subtree_leaves(el):
        leaf_box = boxes.get(leaf.path)
        if leaf_box is None:
            continue
        if any(geom.touching(leaf_box, cb) for cb in candidate_boxes):
            return True
    return False
