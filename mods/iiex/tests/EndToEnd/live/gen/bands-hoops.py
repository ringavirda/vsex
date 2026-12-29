"""Writes bands-hoops.json.

Usage: python3 -I bands-hoops.py <setups dir> [<out dir>]; the out dir defaults to the setups dir.
"""
import json, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import steps as S

SET = sys.argv[1]
OUT = sys.argv[2] if len(sys.argv) > 2 else SET

BRICK = "game:refractorybricks-good-tier1"
HAMMER = {"stack": "game:hammer-iron"}
# The west edge of each 3 x 3 course, both laid from z 2 at y 1.
BANDED, HOOPED = 2, 8


def cells(x):
    """Returns (ring cell, plot cell) for the eight bricks of the course whose west edge is x."""
    return [((c, r), [x + c, 1, 2 + r]) for c, r in S.HOOP_CELLS]


def course(x, code):
    """Returns the steps expecting every brick of the course at x to be code, a callable of the ring cell."""
    return [{"expect": {"at": at, "block": code(ring)}} for ring, at in cells(x)]


def laid_and_taken(x, item, code):
    """Returns the steps that try the item on the course at x without a hammer, lay it with one, and take it back
    with the crowbar; code gives the block a ring cell holds once laid."""
    at = [x, 1, 3]
    return (
        [{"use": {"at": at, "with": {"stack": item}, "seconds": 0, "keep": True}}]
        + course(x, lambda ring: BRICK)
        + [{"expect": {"code": item, "count": 1}},
           {"use": {"at": at, "offHand": HAMMER, "seconds": 0}}]
        + course(x, code)
        + [S.interact(at, "game:crowbar-iron", seconds=1)]
        + course(x, lambda ring: BRICK)
        + [{"expect": {"code": item, "count": 1}}]
    )


steps = [S.fill("game:rock-granite", [0, 0, 0], [12, 0, 6])]
steps += [S.fill(BRICK, at, at) for x in (BANDED, HOOPED) for _, at in cells(x)]
steps += laid_and_taken(BANDED, "iiex:band", lambda ring: "iiex:bandedbrick-*")
steps += laid_and_taken(HOOPED, "iiex:hoop", lambda ring: "iiex:hoopedbrick-%s-tier1-%s" % S.HOOP_CELLS[ring])

out = S.head(
    "bands-hoops",
    "A band and a hoop on two 3 x 3 courses of tier 1 refractory brick. On each course the band or hoop is first"
    " clicked on a brick with the off hand empty, and every brick stays plain with the item still in hand. With a hammer"
    " in the off hand the same click bands the west course and hoops the east one. A crowbar held on a brick for a"
    " second takes the band or hoop off the whole course, which is plain brick again, and the item comes back to the"
    " hotbar.",
    between={"load": ["game:hammer-iron", "game:crowbar-iron"]},
)
out.update({
    "steps": steps,
    "seconds": 6,
    "record": {},
    "pack": S.pack("stacks", {"game:crowbar-iron": 1}, grants=[
        {"code": "iiex:band", "count": 1, "until": "BANDHORN"},
        {"code": "iiex:hoop", "count": 1, "until": "BANDHORN"},
        {"code": "game:hammer-iron", "count": 1, "until": "IG32t"},
    ]),
})
with open(os.path.join(OUT, "bands-hoops.json"), "w") as f:
    json.dump(out, f, indent=2)
    f.write("\n")
