"""Square tubes, flanges and the bodies (elbow, tee) that join them.

Axis convention throughout the toolkit: a bare letter "x"/"y"/"z" names an axis; an optional
leading "-" gives a direction along it ("-z" = toward north). `axis_vector` turns either spelling
into a unit vector; `axis_letter` strips the sign.
"""
from __future__ import annotations

import numpy as np

from .core import Group
from ..shape import Element

AXIS = {"x": np.array([1.0, 0.0, 0.0]), "y": np.array([0.0, 1.0, 0.0]), "z": np.array([0.0, 0.0, 1.0])}
AXES = ("x", "y", "z")


def axis_letter(axis: str) -> str:
    """'x', '+x' or '-x' -> 'x'; anything else is an error rather than a face that silently stays closed."""
    letter = axis.lstrip("+-")
    if letter not in AXES:
        raise ValueError(f"unknown axis {axis!r}")
    return letter


def axis_vector(axis: str) -> np.ndarray:
    sign = -1.0 if axis.startswith("-") else 1.0
    return sign * AXIS[axis_letter(axis)].copy()


def _idx(axis: str) -> int:
    return AXES.index(axis_letter(axis))


# side-name letters used by both pipes and rings, keyed by the axis the drum/tube/ring runs along;
# "p" is the first non-axis coordinate (x before y before z), "q" the second.
_SIDE_NAMES = {
    "x": {"p_pos": "U", "p_neg": "D", "q_neg": "N", "q_pos": "S"},   # p = y, q = z
    "y": {"p_pos": "E", "p_neg": "W", "q_neg": "N", "q_pos": "S"},   # p = x, q = z
    "z": {"p_pos": "E", "p_neg": "W", "q_neg": "D", "q_pos": "U"},   # p = x, q = y
}
_LETTER_PRIORITY = {"U": 0, "D": 0, "N": 1, "S": 1, "E": 2, "W": 2}


def _plane_axes(axis: str) -> tuple[int, int]:
    d = _idx(axis)
    others = [i for i in range(3) if i != d]
    return others[0], others[1]


def _side_names(axis: str) -> dict:
    return _SIDE_NAMES[axis_letter(axis)]


def _diag_name(a: str, b: str) -> str:
    return "".join(sorted((a, b), key=lambda c: _LETTER_PRIORITY[c]))


def tube(g: Group, name, start, axis: str, length: float, tex, outer: float = 6.0, wall: float = 1.0,
         parent: Element | None = None, omit=()) -> list[Element]:
    """4 walls of a hollow square tube; `start` is the centre of the entry cross-section, the tube
    runs `length` toward +axis (positive) or -axis (negative). `omit` lists sides to leave out as
    signed axes ('-y' drops the bottom wall) for a sleeve another pipe enters through."""
    start = np.asarray(start, float)
    d = _idx(axis)
    p, q = _plane_axes(axis)
    r = outer / 2.0
    lo_ax, hi_ax = (start[d], start[d] + length) if length >= 0 else (start[d] + length, start[d])
    lo_p, hi_p = start[p] - r, start[p] + r
    lo_q, hi_q = start[q] - r, start[q] + r
    names = _side_names(axis)

    def box(p_lo, p_hi, q_lo, q_hi):
        frm = np.zeros(3)
        to = np.zeros(3)
        frm[d], to[d] = lo_ax, hi_ax
        frm[p], to[p] = p_lo, p_hi
        frm[q], to[q] = q_lo, q_hi
        return frm, to

    out = []
    spec = [
        (names["q_neg"], box(lo_p, hi_p, lo_q, lo_q + wall)),
        (names["q_pos"], box(lo_p, hi_p, hi_q - wall, hi_q)),
        (names["p_neg"], box(lo_p, lo_p + wall, lo_q + wall, hi_q - wall)),
        (names["p_pos"], box(hi_p - wall, hi_p, lo_q + wall, hi_q - wall)),
    ]
    skip = {_face_key(o) for o in omit}
    side_key = {names["q_neg"]: (AXES[q], -1), names["q_pos"]: (AXES[q], 1), names["p_neg"]: (AXES[p], -1), names["p_pos"]: (AXES[p], 1)}
    for side, (frm, to) in spec:
        if side_key[side] in skip:
            continue
        el = g.cube(f"{name}{side}", frm, to, tex) if parent is None else \
            g.cube_abs_child(parent, f"{name}{side}", frm, to, tex)
        out.append(el)
    return out


def flange(g: Group, name, face_centre, axis: str, tex, outer: float = 8.0, opening: float = 6.0,
           thickness: float = 1.0, bolts: bool = True, into: float = 1, parent: Element | None = None) -> list[Element]:
    """A ring of 4 bars in the plane at `face_centre`, extending `thickness` toward `into * axis`,
    plus (if `bolts`) 4 bolt heads on the outer face at the mid-sides, after `pipe-block-cast-straight`."""
    face_centre = np.asarray(face_centre, float)
    d = _idx(axis)
    p, q = _plane_axes(axis)
    ro, ri = outer / 2.0, opening / 2.0
    sign = 1.0 if into >= 0 else -1.0
    lo_ax, hi_ax = (face_centre[d], face_centre[d] + sign * thickness) if sign > 0 else (face_centre[d] + sign * thickness, face_centre[d])
    lo_p, hi_p = face_centre[p] - ro, face_centre[p] + ro
    lo_q, hi_q = face_centre[q] - ro, face_centre[q] + ro
    names = _side_names(axis)

    def box(p_lo, p_hi, q_lo, q_hi):
        frm = np.zeros(3)
        to = np.zeros(3)
        frm[d], to[d] = lo_ax, hi_ax
        frm[p], to[p] = p_lo, p_hi
        frm[q], to[q] = q_lo, q_hi
        return frm, to

    out = []
    bars = [
        (names["q_neg"], box(lo_p, hi_p, lo_q, face_centre[q] - ri)),
        (names["q_pos"], box(lo_p, hi_p, face_centre[q] + ri, hi_q)),
        (names["p_neg"], box(lo_p, face_centre[p] - ri, face_centre[q] - ri, face_centre[q] + ri)),
        (names["p_pos"], box(face_centre[p] + ri, hi_p, face_centre[q] - ri, face_centre[q] + ri)),
    ]
    for side, (frm, to) in bars:
        el = g.cube(f"{name}{side}", frm, to, tex) if parent is None else \
            g.cube_abs_child(parent, f"{name}{side}", frm, to, tex)
        out.append(el)

    if bolts:
        bolt_size = 1.0
        outer_face = face_centre[d] + sign * thickness
        for side, off_p, off_q in ((names["q_neg"], 0.0, -(ro - bolt_size / 2.0)),
                                    (names["q_pos"], 0.0, ro - bolt_size / 2.0),
                                    (names["p_neg"], -(ro - bolt_size / 2.0), 0.0),
                                    (names["p_pos"], ro - bolt_size / 2.0, 0.0)):
            frm = np.zeros(3)
            to = np.zeros(3)
            frm[d], to[d] = (outer_face, outer_face + sign * 0.6) if sign > 0 else (outer_face - 0.6, outer_face)
            cp, cq = face_centre[p] + off_p, face_centre[q] + off_q
            frm[p], to[p] = cp - bolt_size / 2.0, cp + bolt_size / 2.0
            frm[q], to[q] = cq - bolt_size / 2.0, cq + bolt_size / 2.0
            bname = f"{name}Bolt{side}"
            el = g.cube(bname, frm, to, tex) if parent is None else g.cube_abs_child(parent, bname, frm, to, tex)
            out.append(el)
    return out


def wall_with_hole(g: Group, name, frm, to, hole_centre, hole_size, axis: str, tex,
                    parent: Element | None = None) -> list[Element]:
    """A plate normal to `axis`, from `frm` to `to`, as up to 4 strips around a square hole; a hole
    flush with an edge of the plate leaves no strip on that side."""
    frm = np.asarray(frm, float)
    to = np.asarray(to, float)
    hole_centre = np.asarray(hole_centre, float)
    d = _idx(axis)
    p, q = _plane_axes(axis)
    hp, hq = hole_size / 2.0, hole_size / 2.0
    lo_p, hi_p = hole_centre[p] - hp, hole_centre[p] + hp
    lo_q, hi_q = hole_centre[q] - hq, hole_centre[q] + hq
    if lo_p < frm[p] - 1e-9 or hi_p > to[p] + 1e-9 or lo_q < frm[q] - 1e-9 or hi_q > to[q] + 1e-9:
        raise ValueError(f"wall_with_hole {name!r}: the {hole_size} hole at {hole_centre.tolist()} does not fit inside the plate")
    names = _side_names(axis)

    def box(p_lo, p_hi, q_lo, q_hi):
        b_frm = frm.copy()
        b_to = to.copy()
        b_frm[p], b_to[p] = p_lo, p_hi
        b_frm[q], b_to[q] = q_lo, q_hi
        return b_frm, b_to

    out = []
    strips = [
        (names["q_neg"], box(frm[p], to[p], frm[q], lo_q)),
        (names["q_pos"], box(frm[p], to[p], hi_q, to[q])),
        (names["p_neg"], box(frm[p], lo_p, lo_q, hi_q)),
        (names["p_pos"], box(hi_p, to[p], lo_q, hi_q)),
    ]
    for side, (b_frm, b_to) in strips:
        if np.any(b_to - b_frm < 1e-9):
            continue    # the hole reaches this edge of the plate: no strip there
        el = g.cube(f"{name}{side}", b_frm, b_to, tex) if parent is None else \
            g.cube_abs_child(parent, f"{name}{side}", b_frm, b_to, tex)
        out.append(el)
    return out


def port(g: Group, name, face_centre, axis_into_body: str, run_length: float, tex_pipe, tex_collar,
          collar_at=None, parent: Element | None = None) -> list[Element]:
    """Flange at `face_centre` (facing out of the body), a tube of `run_length` running into the
    body, and a brass collar (outer 7, bore 6, length 1.5) at `collar_at` (default: the far end)."""
    face_centre = np.asarray(face_centre, float)
    vin = axis_vector(axis_into_body)
    letter = axis_letter(axis_into_body)
    out = []
    out += flange(g, f"{name}Flange", face_centre, letter, tex_pipe, into=-1.0 if axis_into_body.startswith("-") else 1.0, parent=parent)
    signed_length = run_length if not axis_into_body.startswith("-") else -run_length
    out += tube(g, f"{name}Run", face_centre, letter, signed_length, tex_pipe, parent=parent)
    far_end = face_centre + vin * run_length
    collar_centre = np.asarray(collar_at, float) if collar_at is not None else far_end
    from .rings import collar as _collar
    out += _collar(g, f"{name}Collar", collar_centre, letter, 7.0, 6.0, 1.5, tex_collar, parent=parent)
    return out


def _face_key(axis: str) -> tuple[str, int]:
    """'-y' -> ('y', -1), 'z' or '+z' -> ('z', +1)."""
    return axis_letter(axis), (-1 if axis.startswith("-") else 1)


def corner_walls(g: Group, name, lo, hi, open_faces, wall: float, tex, parent: Element | None = None) -> list[Element]:
    """Walls of a box from `lo` to `hi` on every face not in `open_faces` (a set of (axis, sign)), built so
    that no two walls overlap: a later axis' walls stop at the walls of earlier axes."""
    lo = np.asarray(lo, float)
    hi = np.asarray(hi, float)
    out: list[Element] = []
    for ai, axis in enumerate(AXES):
        for sign in (-1, 1):
            if (axis, sign) in open_faces:
                continue
            frm = lo.copy()
            to = hi.copy()
            if sign < 0:
                to[ai] = lo[ai] + wall
            else:
                frm[ai] = hi[ai] - wall
            for bi, other in enumerate(AXES[:ai]):
                if (other, -1) not in open_faces:
                    frm[bi] = max(frm[bi], lo[bi] + wall)
                if (other, 1) not in open_faces:
                    to[bi] = min(to[bi], hi[bi] - wall)
            ename = f"{name}{axis.upper()}{'Lo' if sign < 0 else 'Hi'}"
            el = g.cube(ename, frm, to, tex) if parent is None else g.cube_abs_child(parent, ename, frm, to, tex)
            out.append(el)
    return out


def elbow(g: Group, name, corner, axis_in: str, axis_out: str, tex, outer: float = 6.0, wall: float = 1.0,
          parent: Element | None = None) -> list[Element]:
    """A corner cube of the pipe section, open on the face the run arrives through (`axis_in`, the side
    the arriving pipe lies on, e.g. '-y' for a riser coming up from below) and the face it leaves through
    (`axis_out`, e.g. '-z' toward north); walled on the other four without overlaps."""
    corner = np.asarray(corner, float)
    r = outer / 2.0
    return corner_walls(g, name, corner - r, corner + r, {_face_key(axis_in), _face_key(axis_out)}, wall, tex, parent)


def tee(g: Group, name, centre, axis_run: str, axis_branch: str, tex, outer: float = 6.0, wall: float = 1.0,
        parent: Element | None = None) -> list[Element]:
    """A body cube open on both faces of `axis_run` and on the `axis_branch` face (the side the branch
    lies on, e.g. '-x' for a header arriving from the west), walled elsewhere without overlaps."""
    centre = np.asarray(centre, float)
    r = outer / 2.0
    run = axis_letter(axis_run)
    open_faces = {(run, -1), (run, 1), _face_key(axis_branch)}
    return corner_walls(g, name, centre - r, centre + r, open_faces, wall, tex, parent)


def sleeve(g: Group, name, face_centre, axis_into_body: str, length: float = 5.0, tex="iron5", outer: float = 8.0, bore: float = 6.0,
           parent: Element | None = None, omit=()) -> list[Element]:
    """The owner's machine-port dressing: a wrought 8x8 sleeve, 1 thick, running `length` from the block
    face into the body around the cast pipe (horizontal engine SteamFlange*, fluid pump IntakeFlange*)."""
    face_centre = np.asarray(face_centre, float)
    letter, sign = _face_key(axis_into_body)
    return tube(g, name, face_centre, letter, sign * length, tex, outer=outer, wall=(outer - bore) / 2.0, parent=parent, omit=omit)

