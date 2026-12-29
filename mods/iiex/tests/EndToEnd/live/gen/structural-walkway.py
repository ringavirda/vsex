"""Writes structural-walkway.json.

Usage: python3 -I structural-walkway.py <setups dir> [<out dir>]; the out dir defaults to the setups dir.
"""
import json, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import steps as S

SET = sys.argv[1]
OUT = sys.argv[2] if len(sys.argv) > 2 else SET

STRAIGHT = "iiex:castiron-railing-straight"
NEWEL = "iiex:castnewel"
RAKING = "iiex:castrailing-raking"
WRENCH = "game:wrench-iron"
FLOOR = "iiex:castiron-floor-fire"
STAIR = "iiex:castiron-stairs-fire-up-north-free"
GRATESTAIR = "iiex:castiron-gratestairs-north"

# Points on a floor's top, in sixteenths of the cell: the four edges and two corners.
N, E, S_, W = [8, 16, 1], [15, 16, 8], [8, 16, 15], [1, 16, 8]
NW, SE = [2, 16, 2], [14, 16, 14]

# The walkway's three cells: the floor each stands on and the railing cell above it.
CORNERED, BOTH, GRATED = [2, 1, 3], [4, 1, 3], [6, 1, 3]
# A flight of two cast stairs climbing north, and a grating stair.
FOOT, HEAD, OPEN = [9, 1, 6], [9, 2, 5], [11, 1, 6]


def up(at):
    return [at[0], at[1] + 1, at[2]]


def use(at, item=None, hit=None, **kw):
    """Returns a use of item (the held stack when None) on the block at, at the point hit."""
    d = {"at": at}
    if item:
        d["with"] = {"stack": item}
    if hit:
        d["hit"] = hit
    d["seconds"] = 0
    d.update(kw)
    return {"use": d}


def reads(at, **members):
    return [{"expect": {"at": at, "member": m.replace("_", "."), "equals": v}} for m, v in members.items()]


def take_off(at):
    """Returns the sneaking click of a wrench in the main hand on the cell at."""
    return S.interact(at, WRENCH, keys=["sneak"])


def count(item, n):
    return {"expect": {"code": item, "count": n}}


steps = [S.fill("game:rock-granite", [0, 0, 0], [13, 0, 8])]
steps += [
    S.place("floor1", FLOOR, CORNERED),
    S.place("floor2", FLOOR, BOTH),
    S.place("grating", "iiex:castiron-grating", GRATED),
]

# A corner: the second edge is refused until a newel stands where the two meet.
steps += [use(CORNERED, STRAIGHT, N)] + reads(up(CORNERED), Cell_Straight=1, Cell_Newels=0)
steps += [use(CORNERED, STRAIGHT, W, keep=True)] + reads(up(CORNERED), Cell_Straight=1) + [count(STRAIGHT, 1)]
steps += [{"select": {"slot": 1}}, use(CORNERED, NEWEL, NW), {"select": {"slot": 0}}]
steps += [use(CORNERED, hit=W)] + reads(up(CORNERED), Cell_Straight=9, Cell_Newels=1)
# The newel is the first part of the cell, and it cannot come off from between two railings.
steps += [take_off(up(CORNERED)), {"expect": {"refusal": {"lang": "game:ingameerror-iiex-railingneedsnewel"}}}]
steps += reads(up(CORNERED), Cell_Straight=9, Cell_Newels=1)

# Two opposite edges need no newel; the wrench takes the north railing back.
steps += [use(BOTH, STRAIGHT, N), use(BOTH, STRAIGHT, S_)] + reads(up(BOTH), Cell_Straight=5, Cell_Newels=0)
steps += [take_off(up(BOTH))] + reads(up(BOTH), Cell_Straight=4) + [count(STRAIGHT, 1)]

# On the grating: a newel alone, then a railing that runs into it.
steps += [use(GRATED, NEWEL, SE)] + reads(up(GRATED), Cell_Straight=0, Cell_Newels=4)
steps += [use(GRATED, STRAIGHT, E)] + reads(up(GRATED), Cell_Straight=2, Cell_Newels=4)

steps += [S.place("foot", STAIR, FOOT), S.place("head", STAIR, HEAD), S.place("open", GRATESTAIR, OPEN)]
# Left and right of a flight climbing north are its west and east halves; the foot of a tread is its south half.
steps += [use(FOOT, RAKING, [2, 8, 8]), use(HEAD, RAKING, [2, 8, 8])]
steps += reads(FOOT, Held_Rails=1) + reads(HEAD, Held_Rails=1)
# A back newel under a railed stair is refused; the foot's front newel and the head's back newel stand.
steps += [use(FOOT, NEWEL, [2, 8, 2], keep=True)] + reads(FOOT, Held_Back=0) + [count(NEWEL, 1)]
steps += [use(FOOT, hit=[2, 8, 14])] + reads(FOOT, Held_Front=1, Held_Back=0)
steps += [use(HEAD, NEWEL, [2, 8, 2])] + reads(HEAD, Held_Back=1)
# The open grating stair takes the right-hand railing and a newel at its foot.
steps += [use(OPEN, RAKING, [14, 8, 8]), use(OPEN, NEWEL, [14, 8, 14])]
steps += reads(OPEN, Held_Rails=2, Held_Front=2, Held_Back=0)

out = S.head(
    "structural-walkway",
    "Cast floors, a grating and stairs with their railings and newel posts, placed by hand. On a floor a straight"
    " railing goes to the north edge; the west edge is refused until a newel post stands at the corner they share, and"
    " the wrench then cannot take that post out from between them. On the next floor two railings stand on opposite"
    " edges with no post, and a sneaking wrench click gives one back. On the grating a post stands alone and takes a"
    " railing on the east edge. Two cast stairs climbing north carry a raking railing on the left; a post at the back of"
    " the lower one is refused while the stair above is railed, one stands at its foot and one at the head of the"
    " flight. A grating stair takes a railing and a post on the right.",
    between={"load": [WRENCH]},
)
out.update({
    "steps": steps,
    "seconds": 6,
    "record": {},
    "pack": S.pack("stacks", {WRENCH: 1}, grants=[
        {"code": STRAIGHT, "count": 6, "until": "POUR-MACH"},
        {"code": NEWEL, "count": 6, "until": "POUR-MACH"},
        {"code": RAKING, "count": 3, "until": "POUR-MACH"},
    ]),
})
with open(os.path.join(OUT, "structural-walkway.json"), "w") as f:
    json.dump(out, f, indent=2)
    f.write("\n")
