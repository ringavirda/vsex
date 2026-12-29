"""Whether a wooden-MP machine is drawn in vanilla's wood kit: no metal on its wood parts, shafts covered by their
stands, static bars inside the members turning on them, ends let into their members.

Reads the "woodkit" section of --spec (a per-machine checks JSON):

- kit: refs (as `pick` reads them) of the wood tier's stands, sills, legs, shafts, arms, pegs and gears.
- listed: refs of the metal kept as vanilla language (a beam's straps, iron pins): printed with their textures, not
  held.
- metal: texture-name prefixes that are metal.
- cover: the least cover, voxels.
- covers: objects {name, shaft: refs, stand: ref}: a shaft along x and one stand plank it passes through.
- bars (optional): objects {name, bar: ref, member: ref}: a static bar and one turning member that swings on it.
- seats (optional): objects {name, part: ref, into: ref, axis, least, most, frame}: a member's end let into the one it
  meets; with frame "into" the axes are the into element's own, for a part turned with it.
- sections (optional): objects {name, members: refs, across, deep}: frame members carrying iron.
- forbid (optional): objects {texture: prefix, allow: refs}: a texture kept off the whole shape but the elements
  `allow` names.

Holds:

- texture: no solid element under `kit` carries, on an enabled face, a texture starting with a `metal` prefix.
- forbid: no solid element outside a `forbid` entry's `allow` carries, on any face, a texture starting with its
  prefix.
- cover: at rest and at every frame of clip `cycle` (rest alone when the shape has none), the shaft's swept circle
  lies inside the plank's y-z section with `cover` or more to spare on every side, and the shaft's leaves span the
  plank's x. The circle's centre is the mean of the shaft leaves' box centres as posed (a cross is symmetric about
  its axis), its radius the farthest leaf corner from that centre.
- bar: at rest and at every frame of `cycle`, every corner of the bar's box (its longest side its axis), read in the
  member's own frame, lies inside the member's section across the bar's axis (0 or more to spare): the bar's corners
  never break out of the faces of the member turning on it.
- seat: at rest, the world boxes of part and into overlap `least`..`most` voxels deep along `axis` ("x", "y" or "z")
  and overlap across it: the end is housed in the member's face, neither stopped short nor run out through the far
  side. `vsshape check seat` measures a slanted end by its corners. With frame "into" both boxes are read in the
  into element's frame.
- section: every solid leaf under `members` has the wider side of its section (its box's two smaller sides) `across`
  or more and the narrower `deep` or more, voxels; a ref naming nothing is a fault.

Prints the listed metal, the kit count, one line per forbidden texture, cover, bar, seat and section with its least
margin (and pose), then the first 20 faults and their count. Exits 1 on a fault (a ref of covers, bars or seats
naming the wrong number of elements is one), 2 on a shape or spec that cannot be read or a spec with no "woodkit" section.
"""
from __future__ import annotations

import argparse

import numpy as np

from .. import anim, geom
from ..shape import Shape
from .common import load_spec, pick, solid

TOL = 1e-6


def textures(el) -> list[str]:
    return sorted({f["texture"].lstrip("#") for f in el.faces.values() if "texture" in f})


def cycle_poses(sh: Shape) -> list:
    """(label, pose or None) for rest and every frame of clip `cycle`."""
    try:
        n = int(anim.clip(sh, "cycle")["quantityframes"])
    except KeyError:
        return [("rest", None)]
    return [("rest", None)] + [(f"cycle f{f}", anim.pose_at(sh, "cycle", f)) for f in range(n)]


def hold_texture(sh: Shape, spec: dict, faults: list) -> None:
    for el in pick(sh, spec["listed"]):
        print(f"listed {el.path}: {', '.join(textures(el))}")
    kit = pick(sh, spec["kit"])
    for el in kit:
        metal = [t for t in textures(el) if any(t.startswith(m) for m in spec["metal"])]
        if metal:
            faults.append(f"texture {el.path}: {', '.join(metal)} on a wood-tier part")
    print(f"texture: {len(kit)} kit elements read")
    for rule in spec.get("forbid", []):
        allow = {e.path for e in pick(sh, rule["allow"])}
        hits = [el for el in sh.walk() if solid(el) and el.path not in allow
                and any(t.startswith(rule["texture"]) for t in textures(el))]
        for el in hits:
            faults.append(f"forbid {el.path}: {rule['texture']} outside {', '.join(rule['allow']) or 'nothing'}")
        print(f"forbid {rule['texture']}: {len(hits)} elements carry it outside {len(allow)} allowed")


def hold_covers(sh: Shape, spec: dict, poses: list, faults: list) -> None:
    for c in spec["covers"]:
        shaft, stand = pick(sh, c["shaft"]), pick(sh, [c["stand"]])
        if not shaft or len(stand) != 1:
            faults.append(f"cover {c['name']}: {len(shaft)} shaft leaves, {len(stand)} stand planks")
            continue
        least = (np.inf, None)
        for label, pose in poses:
            wm = geom.world_matrices(sh, pose)
            pts = np.vstack([geom.corners(wm[e.path], e.size) for e in shaft])
            mid = np.mean([(wm[e.path] @ np.append(e.size / 2, 1.0))[:3] for e in shaft], axis=0)
            r = float(np.max(np.hypot(pts[:, 1] - mid[1], pts[:, 2] - mid[2])))
            lo, hi = geom.aabb(geom.corners(wm[stand[0].path], stand[0].size))
            room = min(mid[1] - r - lo[1], hi[1] - mid[1] - r, mid[2] - r - lo[2], hi[2] - mid[2] - r)
            if room < least[0]:
                least = (room, label)
            if room < spec["cover"] - TOL:
                faults.append(f"cover {c['name']} at {label}: {room:.3f} round the swept r {r:.3f}")
            if pts[:, 0].min() > lo[0] + TOL or pts[:, 0].max() < hi[0] - TOL:
                faults.append(f"cover {c['name']} at {label}: shaft x {pts[:, 0].min():.2f}..{pts[:, 0].max():.2f} "
                              f"short of the plank's {lo[0]:.2f}..{hi[0]:.2f}")
        print(f"cover {c['name']}: least {least[0]:.3f} at {least[1]}, {len(poses)} poses")


def hold_bars(sh: Shape, spec: dict, poses: list, faults: list) -> None:
    for c in spec.get("bars", []):
        bar, member = pick(sh, [c["bar"]]), pick(sh, [c["member"]])
        if len(bar) != 1 or len(member) != 1:
            faults.append(f"bar {c['name']}: {len(bar)} bars, {len(member)} members")
            continue
        bar, member = bar[0], member[0]
        ax = int(np.argmax(bar.size))
        cross = [i for i in range(3) if i != ax]
        least = (np.inf, None)
        for label, pose in poses:
            wm = geom.world_matrices(sh, pose)
            pts = geom.corners(wm[bar.path], bar.size)
            inv = np.linalg.inv(wm[member.path])
            local = (inv @ np.hstack([pts, np.ones((len(pts), 1))]).T).T[:, :3]
            room = min(min(local[:, i].min(), member.size[i] - local[:, i].max()) for i in cross)
            if room < least[0]:
                least = (room, label)
            if room < -TOL:
                faults.append(f"bar {c['name']} at {label}: a corner {-room:.3f} out of the member's faces")
        print(f"bar {c['name']}: least {least[0]:.3f} at {least[1]}, {len(poses)} poses")


def hold_seats(sh: Shape, spec: dict, faults: list) -> None:
    rest = geom.world_matrices(sh)
    for c in spec.get("seats", []):
        part, into = pick(sh, [c["part"]]), pick(sh, [c["into"]])
        if len(part) != 1 or len(into) != 1:
            faults.append(f"seat {c['name']}: {len(part)} parts, {len(into)} members")
            continue
        if c.get("frame") == "into":
            inv = np.linalg.inv(rest[into[0].path])
            pts = geom.corners(rest[part[0].path], part[0].size)
            local = (inv @ np.hstack([pts, np.ones((len(pts), 1))]).T).T[:, :3]
            (plo, phi), (qlo, qhi) = (local.min(axis=0), local.max(axis=0)), (np.zeros(3), np.asarray(into[0].size))
        else:
            (plo, phi), (qlo, qhi) = [geom.aabb(geom.corners(rest[e.path], e.size)) for e in (part[0], into[0])]
        lap = np.minimum(phi, qhi) - np.maximum(plo, qlo)
        ax = "xyz".index(c["axis"])
        depth = float(lap[ax])
        across = min(float(lap[i]) for i in range(3) if i != ax)
        print(f"seat {c['name']}: {depth:.3f} deep along {c['axis']}, {across:.3f} across")
        if not c["least"] - TOL <= depth <= c["most"] + TOL or across <= TOL:
            faults.append(f"seat {c['name']}: {depth:.3f} deep (want {c['least']}..{c['most']}), {across:.3f} across")


def hold_sections(sh: Shape, spec: dict, faults: list) -> None:
    for c in spec.get("sections", []):
        members = pick(sh, c["members"])
        if not members:
            faults.append(f"section {c['name']}: no members")
            continue
        least = (np.inf, np.inf, None)
        for el in members:
            narrow, wide = sorted(float(v) for v in el.size)[:2]
            if (narrow, wide) < least[:2]:
                least = (narrow, wide, el.path)
            if wide < c["across"] - TOL or narrow < c["deep"] - TOL:
                faults.append(f"section {el.path}: {wide:.2f} x {narrow:.2f} (want {c['across']} x {c['deep']})")
        print(f"section {c['name']}: {len(members)} members, least {least[1]:.2f} x {least[0]:.2f} at {least[2]}")


def cli(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(prog="vsshape check woodkit", description=__doc__.split("\n")[0])
    ap.add_argument("shape")
    ap.add_argument("--spec", required=True, help="checks JSON with a \"woodkit\" section")
    a = ap.parse_args(argv)
    try:
        sh = Shape.load(a.shape)
        spec = load_spec(a.spec, "woodkit")
    except (OSError, ValueError) as e:
        print(e)
        return 2
    if spec is None:
        print(f"{a.spec}: no \"woodkit\" section")
        return 2
    faults: list[str] = []
    poses = cycle_poses(sh)
    hold_texture(sh, spec, faults)
    hold_covers(sh, spec, poses, faults)
    hold_bars(sh, spec, poses, faults)
    hold_seats(sh, spec, faults)
    hold_sections(sh, spec, faults)
    for f in faults[:20]:
        print("FAULT " + f)
    print(f"{len(faults)} faults")
    return 1 if faults else 0

