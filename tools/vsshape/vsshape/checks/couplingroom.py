"""Whether each shaft coupling (its box, lap and shoulder) turns clear of every part that does not turn with it.

A coupling is an element named Coupling<something> with no ancestor so named (couplingport's rule). It turns with
its nearest ancestor keyed in any clip or named by a --turning PATH:AXIS, about the axis that ancestor's keys turn it
most about, or the AXIS (x, y or z, in the ancestor's own frame) --turning gives (in the world, where a static
rotation of the ancestor or its parents lays that axis along another), through that ancestor's rotation origin. Each leaf of the coupling, sampled on a grid 0.05 apart at rest, sweeps the ring from
its least to its greatest distance from the axis over its span along the axis. Every element with a size that does
not share the turning ancestor is sampled on a grid --step apart at rest and at every whole frame of every clip; a
point within --clear of a leaf's ring in the plane through the axis is a fault.

Prints per coupling its axis, span and sweep, the nearest part within WINDOW and its distance, and each part at
fault with its pose. Exits 1 on a fault, 2 when a coupling has no keyed or named ancestor or a --turning PATH names no element.
"""
from __future__ import annotations

import argparse

import numpy as np

from .. import anim, geom
from ..shape import Shape
from .couplingport import ancestors, couplings

WINDOW = 1.0  # voxels past the sweep and the span within which the nearest part is looked for
RING_STEP = 0.05  # voxels between a coupling leaf's samples


def turn_axis(sh: Shape, name: str) -> int:
    """The axis (0 x, 1 y, 2 z), in the element's own frame, of the largest rotation any clip keys on `name`."""
    most = np.zeros(3)
    for clip in sh.animations:
        for kf in clip["keyframes"]:
            k = kf.get("elements", {}).get(name) or {}
            most = np.maximum(most, [abs(k.get("rotation" + a, 0.0) or 0.0) for a in "XYZ"])
    return int(np.argmax(most))


def rings(wm: dict, leaves, axis: int, centre) -> np.ndarray:
    """Per leaf, (lo, hi) along the axis and (least, greatest) distance from it of its grid points."""
    cross = [i for i in range(3) if i != axis]
    out = []
    for d in leaves:
        g = geom.sample_points(np.zeros(3), d.size, RING_STEP)
        w = (wm[d.path] @ np.c_[g, np.ones(len(g))].T).T[:, :3]
        r = np.hypot(*(w[:, i] - centre[i] for i in cross))
        out.append((w[:, axis].min(), w[:, axis].max(), r.min(), r.max()))
    return np.array(out)


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape check couplingroom")
    ap.add_argument("shape")
    ap.add_argument("--clear", type=float, default=0.02, help="least room, voxels (default 0.02)")
    ap.add_argument("--step", type=float, default=0.1, help="grid of the other parts' samples, voxels (default 0.1)")
    ap.add_argument("--turning", action="append", default=[], metavar="PATH:AXIS",
                    help="an element that turns about AXIS (x, y or z) though no clip keys it; repeatable")
    a = ap.parse_args(argv)
    sh = Shape.load(a.shape)
    named = {}
    for spec in a.turning:
        path, _, ax = spec.rpartition(":")
        if ax not in ("x", "y", "z") or not any(e.path == path for e in sh.walk()):
            print("--turning %s names no element and axis" % spec)
            return 2
        named[path] = "xyz".index(ax)
    keyed = set()
    poses = [("rest", None)]
    for clip in sh.animations:
        code = clip.get("code") or clip.get("name")
        keyed |= set(anim.keyframed_names(sh, code))
        last = max(k["frame"] for k in clip["keyframes"])
        poses += [("%s f%g" % (code, f), anim.pose_at(sh, code, f)) for f in np.arange(0.0, last + 0.001, 1.0)]
    wm0 = geom.world_matrices(sh, None)
    leaves = [e for e in sh.walk() if np.all(e.size > 0)]
    faults = 0
    for cpl in couplings(sh):
        turner = next((p for p in ancestors(cpl) if p.name in keyed or p.path in named), None)
        if turner is None:
            print("%s turns under no keyed or named ancestor" % cpl.path)
            return 2
        own_axis = named[turner.path] if turner.path in named else turn_axis(sh, turner.name)
        axis = int(np.argmax(np.abs(wm0[turner.path][:3, own_axis])))
        cross = [i for i in range(3) if i != axis]
        centre = (wm0[turner.path] @ np.r_[turner.origin - turner.frm, 1.0])[:3]
        own = [d for d in leaves if d.path.startswith(cpl.path + "/")]
        rg = rings(wm0, own, axis, centre)
        lo, hi, sweep = rg[:, 0].min(), rg[:, 1].max(), rg[:, 3].max()
        reach = sweep + WINDOW
        others = [d for d in leaves if d.path != turner.path and not d.path.startswith(turner.path + "/")]
        nearest, hits = (np.inf, None, None), {}
        for tag, pose in poses:
            wm = geom.world_matrices(sh, pose)
            for d in others:
                c = geom.corners(wm[d.path], d.size)
                if c[:, axis].max() < lo - WINDOW or c[:, axis].min() > hi + WINDOW or any(
                        c[:, i].max() < centre[i] - reach or c[:, i].min() > centre[i] + reach for i in cross):
                    continue
                g = geom.sample_points(np.zeros(3), d.size, a.step)
                w = (wm[d.path] @ np.c_[g, np.ones(len(g))].T).T[:, :3]
                z = w[:, axis][:, None]
                r = np.hypot(*(w[:, i] - centre[i] for i in cross))[:, None]
                dz = np.maximum(np.maximum(rg[:, 0] - z, z - rg[:, 1]), 0.0)
                dr = np.maximum(np.maximum(rg[:, 2] - r, r - rg[:, 3]), 0.0)
                gap = float(np.hypot(dz, dr).min())
                if gap < nearest[0]:
                    nearest = (gap, d.path, tag)
                if gap < a.clear and d.path not in hits:
                    hits[d.path] = (gap, tag)
        near = ("nearest %s %.2f off at %s" % (nearest[1], nearest[0], nearest[2]) if nearest[1]
                else "no part within %.2f" % WINDOW)
        print("%s: turns with %s about %s through (%s), span %.2f..%.2f, sweep %.2f; %s" % (
            cpl.path, turner.path, "xyz"[axis], ", ".join("%.2f" % centre[i] for i in cross), lo, hi, sweep, near))
        for path, (gap, tag) in sorted(hits.items()):
            print("  %s %.2f off its sweep at %s  FAULT" % (path, gap, tag))
        faults += len(hits)
    print("%d parts within %.2f of a coupling's sweep" % (faults, a.clear))
    return 1 if faults else 0
