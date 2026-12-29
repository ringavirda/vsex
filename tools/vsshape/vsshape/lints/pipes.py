"""Probes a pipe run inward from a port face: flange present, bore continuous, tube section holds.

Only axis-aligned ports are probed (a diagonal `direction` cannot be turned into a perpendicular
station window); those report `diagonal_port` and are skipped.

`unfilled_flange` is checked at the single station where the flange ring ends, by comparing the
outer size there against the standard tube: a real flange-to-body transition (bolt heads included)
steps straight from the flange diameter to the tube diameter, so anything narrower at that station
is a gap left between the flange's inner face and the tube wall. An earlier version probed a fixed
radius for material at every station the outer read as flange-width; that over-fires whenever bolt
heads keep the outer bounding box wide for a station or two after the ring proper has ended (see
`networks/pipe/cast/pipe-block-cast-straight.json`), and under-fires when the ring's own wall
already covers the probe radius, which is always true while the ring exists.

A round run that turns through mitred pieces (mitrecheck's rings and mitres) ends the walk: when the port's line runs
on the axis of a ring that meets another at a mitre ahead, the walk and the dead-end probe stop at the first station
any leaf of that other piece reaches, so the turned pieces' plates, which run past their mitre, are never read as a
plug. Nothing is reported for the run past it; mitrecheck and a bore line judge the bend.

`face` probes the port's own face, which `check` leaves to the flange-width walk: a chest wider than the flange
ends that walk at its first station.
"""
from __future__ import annotations

import numpy as np

from .. import geom
from ..checks import mitrecheck
from ..shape import Shape
from . import Finding

STEP = 0.25
MAX_DIST = 64.0
WINDOW = 12.0
TOL = 0.05
# Bolt heads on a real flange sit a little proud of the flange ring itself; a station is still "the
# flange" as long as it is not wider than this past the nominal flange diameter.
FLANGE_MARGIN = 2.0


def _axis(direction: np.ndarray) -> int | None:
    idx = int(np.argmax(np.abs(direction)))
    if abs(direction[idx]) > 0.999 and np.all(np.abs(np.delete(direction, idx)) < 1e-6):
        return idx
    return None


def _cross_section(boxes, centre, axis, perp, t):
    """Leaf paths whose AABB is crossed by the plane `axis == t`, within a WINDOW x WINDOW box around centre."""
    lo_perp = centre[perp] - WINDOW / 2
    hi_perp = centre[perp] + WINDOW / 2
    hit = []
    for path, (lo, hi) in boxes.items():
        if lo[axis] - TOL <= t <= hi[axis] + TOL:
            if lo[perp[0]] <= hi_perp[0] and hi[perp[0]] >= lo_perp[0] and lo[perp[1]] <= hi_perp[1] and hi[perp[1]] >= lo_perp[1]:
                hit.append(path)
    return hit


def _outer(boxes, paths, perp):
    if not paths:
        return 0.0
    lo = np.min([boxes[p][0][perp] for p in paths], axis=0)
    hi = np.max([boxes[p][1][perp] for p in paths], axis=0)
    return float(np.max(hi - lo))


EPS = 0.01  # shrinks a box for point-containment tests, so a probe landing exactly on a wall's inner
            # face (the common case for a correctly-built bore) is not counted as blocked by it.


def _bore(boxes, paths, centre, axis, perp, t):
    """Largest 2r such that no leaf at this station contains the centreline point offset by r on either perp axis."""
    for r in np.arange(0.25, 8.0 + 1e-9, 0.25):
        for pa in perp:
            for sign in (1, -1):
                p = np.array(centre, float)
                p[pa] += sign * r
                p[axis] = t
                for path in paths:
                    lo, hi = boxes[path]
                    if np.all(p >= lo + EPS) and np.all(p <= hi - EPS):
                        return (r - 0.25) * 2
    return 8.0 * 2


def _mitre_cut(shape: Shape, mats: dict, centre: np.ndarray, d: np.ndarray) -> float:
    """Distance along `d` from `centre` to the first station a mitred neighbour of the ring the line runs on
    reaches; MAX_DIST when the line runs on no ring with a mitre ahead."""
    rs = mitrecheck.rings(shape, mats)
    runs = [r for r in rs if not mitrecheck.is_collar(r, rs)]
    cut = MAX_DIST
    for a, _, b, _, x, _ in mitrecheck.mitres(runs):
        if float((x - centre) @ d) <= 0:
            continue
        for on, other in ((a, b), (b, a)):
            if abs(float(on.u @ d)) < 0.999 or mitrecheck.axis_gap(on, centre) > mitrecheck.MEET:
                continue
            reach = min(float(np.min((geom.corners(mats[el.path], el.size) - centre) @ d))
                        for el in other.el.children if el.path in other.leaves)
            cut = min(cut, max(reach, 0.0))
    return cut


FACE_IN = 0.05   # depth inside the port's face the face probe samples at
FACE_RIM = 0.1   # its bore and flange circles stand this far inside the bore and the flange
FACE_BEARINGS = 16


def face(shape: Shape, port, section) -> list:
    """Probes a port's face across its bore and flange, FACE_IN inside the face: the centre and FACE_BEARINGS points
    on a circle FACE_RIM inside the bore must lie in no leaf (`face_bore`, error), and points on circles midway across
    the flange and FACE_RIM inside its edge must each lie in some leaf (`face_flange`, error). `section` gives the bore and flange across, in voxels; returns the findings, none for a diagonal port."""
    d = np.asarray(port.direction, float)
    if _axis(d) is None:
        return []
    perp = [np.eye(3)[a] for a in range(3) if a != _axis(d)]
    mats = geom.world_matrices(shape)
    leaves = shape.leaves()
    ang = np.linspace(0, 2 * np.pi, FACE_BEARINGS, endpoint=False)
    at = port.point + FACE_IN * d

    def held(p):
        return any(geom.point_in_element(p, el, mats[el.path]) for el in leaves)

    def circle(r):
        return [at + r * (np.cos(t) * perp[0] + np.sin(t) * perp[1]) for t in ang]
    findings = []
    plugged = [p for p in [at] + circle(section.bore / 2 - FACE_RIM) if held(p)]
    if plugged:
        findings.append(Finding("error", "pipes", "face_bore", "",
                                f"port at {port.point.tolist()} has {len(plugged)} of {FACE_BEARINGS + 1} bore points "
                                f"covered at its face, first {np.round(plugged[0], 3).tolist()}"))
    rims = circle((section.outer + section.flange) / 4) + circle(section.flange / 2 - FACE_RIM)
    bare = [p for p in rims if not held(p)]
    if bare:
        findings.append(Finding("error", "pipes", "face_flange", "",
                                f"port at {port.point.tolist()} has {len(bare)} of {len(rims)} flange points open "
                                f"at its face, first {np.round(bare[0], 3).tolist()}"))
    return findings


def check(shape: Shape, ctx) -> list:
    if not ctx.ports:
        return []
    findings = []
    boxes = geom.element_boxes(shape)
    mats = geom.world_matrices(shape)
    section = ctx.section

    for port in ctx.ports:
        axis = _axis(port.direction)
        if axis is None:
            findings.append(Finding(
                "warn", "pipes", "diagonal_port", "",
                f"port at {port.point.tolist()} has a non-axis-aligned direction; skipped",
            ))
            continue
        sign = 1.0 if port.direction[axis] > 0 else -1.0
        perp = [a for a in range(3) if a != axis]
        centre = np.array(port.point, float)

        flange_seen = False
        body_reached = False
        body_end_t = MAX_DIST
        miss_run = 0
        wide_run = 0.0
        last_flange_t = None
        reported = set()

        def report(kind, level, message, data=None):
            if kind in reported:
                return
            reported.add(kind)
            findings.append(Finding(level, "pipes", kind, "", message, data or {}))

        cut = _mitre_cut(shape, mats, centre, sign * np.eye(3)[axis])
        t = 0.0
        while t <= MAX_DIST and t < cut:
            station = centre + sign * t * np.eye(3)[axis]
            paths = _cross_section(boxes, station, axis, perp, station[axis])
            outer = _outer(boxes, paths, perp)

            if not paths:
                miss_run += STEP
                if miss_run >= 2.0 and not body_reached:
                    report("open_run", "warn", f"port at {port.point.tolist()} runs open for 2+ units at t={t:.2f}")
                    break
                t += STEP
                continue
            miss_run = 0.0

            if outer > section.flange + FLANGE_MARGIN:
                body_reached = True
                # the bore must stay open through the body's entry wall; beyond it the probe stops
                wall = min(boxes[p][1][axis] - boxes[p][0][axis] for p in paths)
                body_end_t = t + min(wall, 2.0)
                break

            if outer >= section.flange - TOL:
                flange_seen = True
                last_flange_t = t
            elif flange_seen and last_flange_t is not None and last_flange_t == t - STEP:
                # the station right where the flange ring ends: the tube must already fill its
                # opening (outer == section.outer). Landing narrower than that leaves a step of
                # missing material between the flange's inner face and the tube wall.
                if outer < section.outer - TOL:
                    report("unfilled_flange", "error",
                           f"port at {port.point.tolist()} tube does not fill the flange opening at t={t:.2f}, "
                           f"leaving it {section.outer - outer:.2f} units short",
                           {"outer": outer})

            if flange_seen and outer < section.flange - TOL:
                if outer < section.outer - TOL:
                    report("narrow", "error",
                           f"port at {port.point.tolist()} run is {outer:.2f} wide, narrower than the standard {section.outer}",
                           {"outer": outer})
                elif outer > section.outer + TOL:
                    # a joint collar is wider than the run for a unit or two; a long wide stretch is a wrong section
                    wide_run += STEP
                    if wide_run > 2.0:
                        report("wide", "warn",
                               f"port at {port.point.tolist()} run is {outer:.2f} wide, wider than the standard {section.outer}",
                               {"outer": outer})
                else:
                    wide_run = 0.0
                bore = _bore(boxes, paths, station, axis, perp, station[axis])
                if bore < section.bore - TOL:
                    report("blocked_bore", "error",
                           f"port at {port.point.tolist()} bore is {bore:.2f}, narrower than the standard {section.bore}",
                           {"bore": bore})

            t += STEP

        if not flange_seen:
            # searched the whole first 1.5 units without ever reaching the flange width.
            t2 = 0.0
            reached = False
            while t2 <= 1.5:
                station = centre + sign * t2 * np.eye(3)[axis]
                paths = _cross_section(boxes, station, axis, perp, station[axis])
                if _outer(boxes, paths, perp) >= section.flange - TOL:
                    reached = True
                    break
                t2 += STEP
            if not reached:
                report("no_flange", "warn", f"port at {port.point.tolist()} never reaches the {section.flange}-unit flange within 1.5 units")

        # centreline dead-end: the centreline must stay clear up to and through the body's entry wall.
        t3 = 0.0
        while t3 <= body_end_t and t3 < cut:
            p = centre + sign * t3 * np.eye(3)[axis]
            hit_el = None
            for el in shape.leaves():
                if geom.point_in_element(p, el, mats[el.path]):
                    hit_el = el
                    break
            if hit_el is not None:
                report("dead_end", "error", f"port at {port.point.tolist()} bore is blocked at {hit_el.path}", {"t": t3})
                break
            t3 += STEP

    return findings
