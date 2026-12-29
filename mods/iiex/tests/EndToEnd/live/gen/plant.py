"""The casting plant's layout for the setup generators beside it.

A generator imports this module by putting its own folder on sys.path. The plant is a set of named groups of rows
(LAYOUT); a Plant lays chosen groups into a Plan's step list at an origin, every cell of the plant shifted by it.
Cells are [x, y, z] block positions; the rows' cells are the plant's own, taken from the origin (0, 0, 0).
"""
import collections

import steps as S

FU, CN, PL = "iiex:furnace-", "iiex:molten-canal-", "iiex:pipe-riveted-"
# Farthest a canal piece is laid from a stand, in blocks, short of the picking range.
REACH = 3.5
CF = CN
FAM = [PL + "straight-*", PL + "bend-*", PL + "tjunction-*"]
CFAM = [CF + "straight-fire-*", CF + "bend-fire-*", CF + "tjunction-fire-*"]
DIAGRAM_FLASK = "iiex:diagram-molten-smallflask"
DIAGRAM_BED = "iiex:diagram-molten-sandbed"
GRANITE, SAND = "game:rock-granite", "game:sand-granite"
# the sand the diagram's click pays at a floor flask's pit, a pit flask's and a casting bed's; the long flask's pays 1
FLOOR_SAND, PIT_SAND, BED_SAND = 2, 4, 24

# the two brick courses between the cupola's hearth and its top, from the bottom, rows north to south, columns west to
# east; # is brick, c the charge
CUPOLA_SHELL = [["###", "#c#", "###"]] * 2
SHELL_Y = 4
CUPOLA_BRICK = "game:refractorybricks-good-tier1"

# the granite round the long flask's pit, one course on the ground, open at the launder cell on its south side
LONG_RING = [
    ("fill", GRANITE, (21, 1, 32), (24, 1, 32)),
    ("fill", GRANITE, (21, 1, 33), (21, 1, 38)),
    ("fill", GRANITE, (24, 1, 33), (24, 1, 38)),
    ("fill", GRANITE, (23, 1, 38), (23, 1, 38)),
]

# Row kinds: fill (code, from, to); place (id, code, cell); complete (id); stage (id, currentStage); stand (cell);
# main (id, code, from, to, open face of each end: a run of the riveted main); take (cell: the world breaks it); canal
# (id, from, to[, ns]: a run of straight canal cells); tee (id, cell, open faces); bed (id, east cell x, z of the casting bed's mouth); carve (same);
# pit (id, cell, diagram[, sand]: a use of the diagram aimed at the cell); flask (id, stand cell, pit cell[, work cell]: a
# floor flask drawn at the pit and completed, worked from the work cell, the stand cell when absent); block (cell,
# code) and blockof (id, code): expects of the block there; shell: the bricks of the cupola's two wall courses;
# hoops: a wide hoop used on each of them at its north-west corner; dig (id, from, to: the cells
# of the ground cleared); bend (id, cell, open faces: a placed bend); pitat (id, cell, face, diagram: a use of the
# diagram aimed at a face of the cell); complete takes a last stage index as a third item and then expects it.
LAYOUT = {
    "table": [("place", "table", "iiex:crafting-designtable-n", (0, 1, 0))],
    "bench": [("place", "bench", "iiex:crafting-workbench-n", (3, 1, 0))],
    "anvil-bench": [("place", "anvil-bench", "game:anvil-iron", (6, 1, 0))],
    "ground": [("fill", GRANITE, (0, 0, 0), (35, 0, 47))],
    "wheel": [
        ("place", "wheel", "game:waterwheel-3m-south", (10, 2, 36)),
        ("stage", "wheel", 6),
    ],
    "axle-line": [
        ("place", "axle-1", "game:woodenaxle-ns", (10, 2, 35)),
        ("place", "turn", "game:angledgears-su", (10, 2, 33)),
        ("place", "rise", "game:woodenaxle-ud", (10, 3, 33)),
        ("place", "rise-turn", "game:angledgears-nd", (10, 4, 33)),
        ("place", "axle-4", "game:woodenaxle-ns", (10, 4, 32)),
        ("place", "axle-3", "game:woodenaxle-ns", (10, 4, 31)),
        ("place", "blower-a", FU + "twintubblower-w", (10, 3, 30)),
        ("complete", "blower-a"),
    ],
    "helve-bed": [("fill", GRANITE, (8, 1, 34), (11, 1, 34))],
    "helve": [
        ("place", "anvil", "game:anvil-iron", (8, 2, 34)),
        ("place", "toggle", "game:woodentoggle-ns", (10, 2, 34)),
        ("place", "base", "game:helvehammerbase-west", (11, 2, 34)),
    ],
    "cupola-drive": [
        ("place", "axle-cu-1", "game:woodenaxle-ns", (10, 2, 37)),
        ("place", "axle-cu-2", "game:woodenaxle-ns", (10, 2, 38)),
        ("place", "axle-cu-3", "game:woodenaxle-ns", (10, 2, 39)),
        ("place", "blower-cu", FU + "twintubblower-e", (10, 1, 40)),
        ("complete", "blower-cu"),
    ],
    "cupola-drive-cut": [
        ("place", "axle-cu-1", "game:woodenaxle-ns", (10, 2, 37)),
        ("place", "transmission-cu", "game:transmission-ns", (10, 2, 38)),
        ("place", "clutch-cu", "game:clutch-west", (11, 2, 38)),
        ("place", "axle-cu-3", "game:woodenaxle-ns", (10, 2, 39)),
        ("place", "blower-cu", FU + "twintubblower-e", (10, 1, 40)),
        ("complete", "blower-cu"),
    ],
    # A row joins one already laid, since a pipe is placed by clicking its neighbour; m2-14-4-43 is the exception,
    # as a click on the bend below it sets it facing north.
    "main": [
        ("place", "m-13-2-40", PL + "bend-uw", (13, 2, 40)),
        ("place", "m-13-3-40", PL + "bend-de", (13, 3, 40)),
        ("main", "blast-cu", "straight-we", (14, 3, 40), (22, 3, 40), "w", "e"),
        ("place", "m-23-3-40", PL + "tjunction-swn", (23, 3, 40)),
        ("main", "blast-cu-n1", "straight-ns", (23, 3, 39), (23, 3, 39), "s", "n"),
        ("place", "m-23-3-38", PL + "bend-se", (23, 3, 38)),
        ("main", "blast-cu-n2", "straight-we", (24, 3, 38), (24, 3, 38), "w", "e"),
        ("place", "m-25-3-38", PL + "bend-ws", (25, 3, 38)),
        ("main", "blast-cu-s1", "straight-ns", (23, 3, 41), (23, 3, 41), "n", "s"),
        ("place", "m-23-3-42", PL + "bend-en", (23, 3, 42)),
        ("main", "blast-cu-s2", "straight-we", (24, 3, 42), (24, 3, 42), "w", "e"),
        ("place", "m-25-3-42", PL + "bend-nw", (25, 3, 42)),
    ],
    "second-set": [
        ("main", "blast-a-e", "straight-ns", (14, 3, 41), (14, 3, 42), "n", "s"),
        ("place", "m2-14-4-43", PL + "bend-dw", (14, 4, 43)),
        ("place", "m2-14-3-43", PL + "bend-un", (14, 3, 43)),
        ("main", "blast-a-s", "straight-we", (13, 4, 43), (5, 4, 43), "e", "w"),
        ("place", "m2-4-4-43", PL + "bend-en", (4, 4, 43)),
        ("main", "blast-a-w", "straight-ns", (4, 4, 42), (4, 4, 31), "s", "n"),
        ("place", "m2-4-4-30", PL + "bend-se", (4, 4, 30)),
        ("main", "blast-a-n", "straight-we", (5, 4, 30), (7, 4, 30), "w", "e"),
    ],
    "cupola": [
        ("place", "cupola", FU + "cupolahearth-n", (25, 1, 40)),
        ("shell",),
        ("hoops",),
        ("place", "door-cu", FU + "cupolatop-n", (26, 6, 40)),
        ("complete", "cupola"),
        ("complete", "door-cu"),
    ],
    "iron-start": [
        ("place", "iron-start", CF + "start-fire-w", (23, 1, 40)),
        ("place", "ladle-tap", CF + "tap-fire-s", (20, 1, 39)),
    ],
    "floor-flask": [
        ("fill", GRANITE, (17, 1, 35), (17, 1, 38)),
        ("fill", GRANITE, (20, 1, 35), (20, 1, 37)),
        ("fill", GRANITE, (18, 1, 35), (19, 1, 35)),
        ("fill", GRANITE, (19, 1, 38), (19, 1, 38)),
        ("place", "floor-end", CF + "straight-fire-ns", (18, 1, 38)),
        ("flask", "floor-flask", (18, 1, 34), (18, 0, 36)),
        ("block", (18, 1, 37), "iiex:casting-floorflask-floor-*"),
    ],
    "long-flask": [
        *LONG_RING,
        ("stand", (24, 2, 35)),
        ("place", "long-end", CF + "straight-fire-ns", (22, 1, 38)),
        ("pit", "long", (22, 0, 37), DIAGRAM_FLASK),
        ("block", (22, 2, 37), "iiex:casting-longflask-fire-n"),
    ],
    "iron-canal": [
        ("bed", "iron-bed", 16, 31),
        ("canal", "stem-c", (17, 1, 40), (17, 1, 40)),
        ("canal", "long-feed", (22, 1, 39), (22, 1, 39), True),
        ("canal", "floor-feed", (18, 1, 39), (18, 1, 39), True),
        ("canal", "trunk", (16, 1, 32), (16, 1, 39)),
        ("tee", "tee-long", (22, 1, 40), "wne"),
        ("tee", "tee-floor", (18, 1, 40), "wne"),
        ("tee", "tee-tap", (20, 1, 40), "wne"),
        ("tee", "tee-a", (16, 1, 40), "nes"),
        ("tee", "tee-b", (19, 1, 40), "esw"),
        ("tee", "tee-c", (21, 1, 40), "esw"),
        ("block", (22, 1, 40), CF + "tjunction-fire-wne"),
        ("block", (20, 1, 40), CF + "tjunction-fire-wne"),
        ("block", (19, 1, 40), CF + "tjunction-fire-esw"),
        ("block", (21, 1, 40), CF + "tjunction-fire-esw"),
        ("block", (16, 1, 40), CF + "tjunction-fire-nes"),
        ("block", (18, 1, 40), CF + "tjunction-fire-wne"),
        ("blockof", "long", "iiex:casting-longflask-fire-n"),
    ],
    "stubs": [
        ("fill", GRANITE, (14, 1, 43), (14, 1, 44)),
        ("fill", GRANITE, (17, 1, 43), (17, 1, 44)),
        ("fill", GRANITE, (20, 1, 43), (20, 1, 44)),
        ("fill", GRANITE, (24, 1, 43), (24, 1, 44)),
        ("fill", GRANITE, (14, 1, 45), (24, 1, 45)),
        ("fill", GRANITE, (21, 1, 44), (21, 1, 44)),
        ("fill", GRANITE, (15, 1, 42), (15, 1, 42)),
        ("fill", GRANITE, (18, 1, 42), (18, 1, 42)),
        ("fill", GRANITE, (22, 1, 42), (22, 1, 42)),
        ("fill", GRANITE, (23, 1, 42), (23, 1, 42)),
        ("canal", "stub-a", (16, 1, 41), (16, 1, 42)),
        ("canal", "stub-b", (19, 1, 41), (19, 1, 42)),
        ("canal", "stub-c", (21, 1, 41), (21, 1, 42)),
        ("bend", "stub-c-end", (21, 1, 43), "en"),
        ("flask", "flask-a", (16, 1, 46), (15, 0, 43)),
        ("flask", "flask-b", (19, 1, 46), (18, 0, 43)),
        ("flask", "flask-c", (23, 1, 46), (22, 0, 43), (22, 1, 46)),
        ("carve", 16, 31),
    ],
    "slag": [
        ("place", "slag-start", CF + "start-fire-e", (27, 1, 40)),
        ("place", "slag-bend", CF + "bend-fire-nw", (31, 1, 40)),
        ("bed", "slag-bed", 31, 38),
        ("canal", "slag-a", (28, 1, 40), (30, 1, 40)),
        ("canal", "slag-b", (31, 1, 39), (31, 1, 39), True),
        ("carve", 31, 38),
    ],
    "small-ground": [
        ("fill", GRANITE, (0, 0, 0), (17, 0, 47)),
        ("fill", GRANITE, (18, 0, 0), (19, 0, 35)),
        ("fill", GRANITE, (18, 0, 38), (19, 0, 47)),
        ("fill", GRANITE, (20, 0, 0), (35, 0, 47)),
        ("dig", "pit-dig", (18, -1, 36), (19, -1, 37)),
    ],
    "small-pit": [
        ("fill", GRANITE, (17, 1, 35), (17, 1, 38)),
        ("fill", GRANITE, (20, 1, 35), (20, 1, 37)),
        ("fill", GRANITE, (18, 1, 35), (19, 1, 35)),
        ("fill", GRANITE, (19, 1, 38), (19, 1, 38)),
        ("stand", (18, 1, 34)),
        ("pitat", "pit", (17, 0, 36), "e", DIAGRAM_FLASK),
        ("complete", "pit"),
        ("block", (18, 1, 37), "iiex:casting-floorflask-pit-*"),
    ],
    "small-canal": [
        ("bed", "iron-bed", 16, 31),
        ("canal", "stem-c", (17, 1, 40), (17, 1, 40)),
        ("tee", "tee-stub-b", (19, 1, 40), "esw"),
        ("tee", "tee-stub-c", (21, 1, 40), "esw"),
        ("canal", "coupling-feed", (22, 1, 39), (22, 1, 39), True),
        ("canal", "pit-feed", (18, 1, 38), (18, 1, 39)),
        ("canal", "trunk", (16, 1, 32), (16, 1, 39)),
        ("tee", "tee-coupling", (22, 1, 40), "wne"),
        ("tee", "tee-tap", (20, 1, 40), "wne"),
        ("tee", "tee-pit", (18, 1, 40), "wne"),
        ("bend", "bend-a", (16, 1, 40), "en"),
        ("block", (22, 1, 40), CF + "tjunction-fire-wne"),
        ("block", (20, 1, 40), CF + "tjunction-fire-wne"),
        ("block", (19, 1, 40), CF + "tjunction-fire-esw"),
        ("block", (21, 1, 40), CF + "tjunction-fire-esw"),
        ("block", (18, 1, 40), CF + "tjunction-fire-wne"),
        ("block", (16, 1, 40), CF + "bend-fire-en"),
    ],
    "small-stubs": [
        ("fill", GRANITE, (17, 1, 43), (17, 1, 44)),
        ("fill", GRANITE, (20, 1, 43), (20, 1, 44)),
        ("fill", GRANITE, (24, 1, 43), (24, 1, 44)),
        ("fill", GRANITE, (17, 1, 45), (24, 1, 45)),
        ("fill", GRANITE, (21, 1, 44), (21, 1, 44)),
        ("fill", GRANITE, (18, 1, 42), (18, 1, 42)),
        ("fill", GRANITE, (22, 1, 42), (23, 1, 42)),
        ("canal", "stub-b", (19, 1, 41), (19, 1, 42)),
        ("canal", "stub-c", (21, 1, 41), (21, 1, 42)),
        ("bend", "stub-c-end", (21, 1, 43), "en"),
        ("flask", "flask-b", (19, 1, 46), (18, 0, 43)),
        ("flask", "flask-c", (23, 1, 46), (22, 0, 43), (22, 1, 46)),
    ],
    "coupling-flask": [
        ("place", "coupling", "iiex:casting-smallflask-n", (22, 1, 38)),
    ],
}

# The plant's cells that steps outside LAYOUT work at, by name.
CELLS = {
    "ladle": (20, 1, 39),
    "ladle-stand": (20, 1, 36),
    "tap-stand": (24, 1, 43),
    "iron-tap": (24, 2, 40),
    "drop": (18, 1, 37),
    "tee-long": (22, 1, 40),
    "long-feed": (22, 1, 39),
    "long-end": (22, 1, 38),
    "tee-a": (16, 1, 40),
    "trunk-end": (16, 1, 39),
    "iron-start": (23, 1, 40),
    "long-stand": (24, 2, 35),
    "long-cut-stand": (22, 1, 42),
    "trunk-cut-stand": (17, 1, 41),
    "feed-stand": (20, 1, 41),
}

# Every cell the iron canal's run to the flasks holds after a pour, and the stands it is chiselled from.
CHIP = [(23, 1, 40), (22, 1, 40), (21, 1, 40), (20, 1, 40), (19, 1, 40), (18, 1, 40), (17, 1, 40), (16, 1, 40),
        (18, 1, 39), (18, 1, 38), (16, 1, 41), (16, 1, 42), (19, 1, 41), (19, 1, 42), (21, 1, 41), (21, 1, 42), (21, 1, 43)]
CHIP_STANDS = ((17, 1, 41), (20, 1, 41))

# The same for the small-flask layout: the canal's run along z 40, the three launder cells, the trunk to the casting bed,
# the two stubs to the floor flasks.
SMALL_CHIP = [(23, 1, 40), (22, 1, 40), (21, 1, 40), (20, 1, 40), (19, 1, 40), (18, 1, 40), (17, 1, 40), (16, 1, 40),
              (22, 1, 39), (20, 1, 39), (18, 1, 39), (18, 1, 38)] + [(16, 1, z) for z in range(39, 31, -1)] + [
              (19, 1, 41), (19, 1, 42), (21, 1, 41), (21, 1, 42), (21, 1, 43)]
SMALL_CHIP_STANDS = ((17, 1, 41), (20, 1, 41), (15, 1, 34), (15, 1, 38))

# What the plant hands on standing, by block code and count: the cupola's parts and wall courses, its tub set and main, the
# helve and anvil, the canals and canal tap, the floor flasks and the long flask.
STANDING = [
    (FU + "cupolahearth-n", 1), (FU + "cupolatop-n", 1), *collections.Counter(code for _, _, _, code in S.hooped_cupola_bricks(CUPOLA_SHELL)).items(),
    (FU + "twintubblower-e", 1), ("game:woodenaxle-ns", 3),
    (PL + "tjunction-swn", 1), (PL + "bend-se", 1), (PL + "bend-ws", 1), (PL + "bend-en", 1), (PL + "bend-nw", 1),
    (PL + "straight-we", 11), (PL + "straight-ns", 2),
    ("game:helvehammerbase-west", 1), ("game:woodentoggle-ns", 1), ("game:anvil-iron", 1),
    (CN + "start-fire-w", 1), (CN + "start-fire-e", 1), (CN + "straight-fire-ns", 21), (CN + "straight-fire-we", 4),
    (CN + "bend-fire-en", 1), (CN + "bend-fire-nw", 1), (CN + "tjunction-fire-wne", 3), (CN + "tjunction-fire-esw", 2),
    (CN + "tjunction-fire-nes", 1), (CN + "tap-fire-s", 1),
    ("iiex:casting-floorflask-floor-n", 1), ("iiex:casting-floorflask-floor-e", 1), ("iiex:casting-floorflask-floor-s", 2),
    ("iiex:casting-longflask-fire-n", 1),
]


def standing():
    """Returns STANDING as a flat list of codes, each repeated by its count."""
    return [c for c, n in STANDING for _ in range(n)]


class Plant:
    """Lays groups of LAYOUT into a Plan's steps at an origin.

    plan: the S.Plan the steps go to. origin: (x, y, z) added to every cell of the plant, (0, 0, 0) by default.
    placed: tees and one-cell canals are placed as blocks, not made by a run (a live run refuses a face with no
    neighbour), False by default.
    flasks: ids of the floor flasks laid so far, in laying order. fstand: flask id -> the cell to stand at to work it."""

    def __init__(self, plan, origin=(0, 0, 0), placed=False):
        self.plan = plan
        self.origin = tuple(origin)
        self.placed = placed
        self.flasks = []
        self.fstand = {}

    def c(self, cell):
        """Returns the plant cell shifted to the origin, as a list."""
        return [a + o for a, o in zip(cell, self.origin)]

    def cell(self, name):
        """Returns the named cell of CELLS shifted to the origin."""
        return self.c(CELLS[name])

    def chip(self):
        """Returns CHIP shifted to the origin."""
        return [self.c(x) for x in CHIP]

    def chip_stands(self):
        """Returns CHIP_STANDS shifted to the origin."""
        return [self.c(x) for x in CHIP_STANDS]

    def small_chip(self):
        """Returns SMALL_CHIP shifted to the origin."""
        return [self.c(x) for x in SMALL_CHIP]

    def small_chip_stands(self):
        """Returns SMALL_CHIP_STANDS shifted to the origin."""
        return [self.c(x) for x in SMALL_CHIP_STANDS]

    def lay(self, *groups):
        """Appends the steps of each named group of LAYOUT, in the order given."""
        for g in groups:
            for row in LAYOUT[g]:
                getattr(self, "_" + row[0])(*row[1:])

    def raw(self, steps):
        """Appends steps written at the origin (0, 0, 0) as they are shifted: every at, from and to that is a cell."""
        self.plan.steps.extend(self._shift(s) for s in steps)

    def _shift(self, v):
        if isinstance(v, dict):
            return {k: self.c(x) if k in ("at", "from", "to") and self._is_cell(x) else x if k in ("cell", "hit") else self._shift(x)
                    for k, x in v.items()}
        if isinstance(v, list):
            return [self._shift(x) for x in v]
        return v

    @staticmethod
    def _is_cell(v):
        return isinstance(v, list) and len(v) == 3 and all(isinstance(x, (int, float)) for x in v)

    def _add(self, step):
        place = step.get("place")
        if place and place["code"].startswith(CF) and isinstance(place["at"], list):
            near = next((x["stand"]["at"] for x in reversed(self.plan.steps) if "stand" in x), None)
            x, y, z = place["at"]
            if near is None or sum(d * d for d in (x - near[0], y - near[1] - 1, z - near[2])) > REACH * REACH:
                self.plan.add({"stand": {"at": [x, y, z - 3]}})
        self.plan.add(step)

    def _fill(self, code, a, b):
        self._add(S.fill(code, self.c(a), self.c(b)))

    def _place(self, i, code, cell):
        if code.startswith(PL):
            arms = "".join(f for f in "nesw" "ud" if f in code.rsplit("-", 1)[1])
            self._add({"place": {"id": i, "code": code, "arms": arms, "at": self.c(cell)}})
            return
        self._add(S.place(i, code, self.c(cell)))

    def _complete(self, i, to=None):
        if to is None:
            self._add({"complete": {"of": i}})
            return
        self._add({"complete": {"of": i, "to": to}})
        self._add({"expect": {"at": {"of": i}, "member": "ExRightClickConstructable.CurrentCompletedStage", "equals": to}})

    def _take(self, cell):
        self._add({"break": {"at": self.c(cell), "by": "world"}})

    def _dig(self, i, a, b):
        self._add({"dig": {"id": i, "from": self.c(a), "to": self.c(b)}})

    def _bend(self, i, cell, faces):
        self._add(S.place(i, CF + "bend-fire-" + faces, self.c(cell)))

    def _pitat(self, i, cell, face, diagram):
        self._add({"use": {"id": i, "at": self.c(cell), "face": face, "with": {"stack": diagram},
                           "offHand": {"stack": SAND, "count": PIT_SAND}, "seconds": 0}})

    def _stage(self, i, n):
        self._add({"set": {"at": {"of": i}, "tree": {"currentStage": n}}})

    def _stand(self, cell):
        self._add({"stand": {"at": self.c(cell)}})

    def _block(self, cell, code):
        self._add({"expect": {"at": self.c(cell), "block": code}})

    def _blockof(self, i, code):
        self._add({"expect": {"at": {"of": i}, "block": code}})

    def _main(self, i, code, a, b, o1, o2):
        a, b = self.c(a), self.c(b)
        self._add({"run": {"id": i, "code": PL + code, "from": a, "to": b, "family": FAM,
                           "open": [{"at": a, "face": o1}, {"at": b, "face": o2}]}})

    def _canal(self, i, a, b, ns=False):
        if a[2] == b[2] and not ns:
            lo, hi = (a, b) if a[0] <= b[0] else (b, a)
            fl, fh = "w", "e"
        else:
            lo, hi = (a, b) if a[2] <= b[2] else (b, a)
            fl, fh = "n", "s"
        lo, hi = self.c(lo), self.c(hi)
        code = CF + ("straight-fire-ns" if fl == "n" else "straight-fire-we")
        if self.placed and lo == hi:
            self._add(S.place(i, code, lo))
            return
        self._add({"run": {"id": i, "code": code, "from": lo, "to": hi, "family": CFAM,
                           "open": [{"at": lo, "face": fl}, {"at": hi, "face": fh}]}})

    def _tee(self, i, at, faces):
        at = self.c(at)
        if self.placed:
            self._add(S.place(i, CF + "tjunction-fire-" + faces, at))
            return
        self._add({"run": {"id": i, "code": CF + "straight-fire-ns", "from": at, "to": at, "family": CFAM,
                           "open": [{"at": at, "face": f} for f in faces]}})

    def _pit(self, i, cell, diagram, sand=1):
        self._add({"use": {"id": i, "at": self.c(cell), "with": {"stack": diagram},
                           "offHand": {"stack": SAND, "count": sand}, "seconds": 0}})

    def _flask(self, i, stand, cell, work=None):
        self._stand(stand)
        self._pit(i, cell, DIAGRAM_FLASK, FLOOR_SAND)
        self._complete(i)
        self.flasks.append(i)
        self.fstand[i] = self.c(work or stand)

    def _bed(self, i, ex, ez):
        self._fill(GRANITE, (ex - 1, 1, ez - 6), (ex - 1, 1, ez - 1))
        self._fill(GRANITE, (ex + 4, 1, ez - 6), (ex + 4, 1, ez))
        self._fill(GRANITE, (ex - 1, 1, ez - 7), (ex + 4, 1, ez - 7))
        self._fill(GRANITE, (ex + 1, 1, ez), (ex + 3, 1, ez))
        self._stand((ex + 1, 1, ez + 3))
        self._place(i + "-end", CF + "straight-fire-ns", (ex, 1, ez))
        self._pit(i, (ex, 0, ez - 1), DIAGRAM_BED, BED_SAND)

    def _carve(self, ex, ez):
        self._add({"interact": {"at": self.c((ex, 1, ez - 1)), "control": "basin", "returns": True}})
        self._add({"interact": {"at": self.c((ex + 2, 1, ez - 1)), "control": "row1", "returns": True}})
        self._add({"interact": {"at": self.c((ex + 2, 1, ez - 2)), "control": "row2", "returns": True}})

    def _shell(self):
        for y, layer in enumerate(CUPOLA_SHELL):
            for r, row in enumerate(layer):
                for c, ch in enumerate(row):
                    if ch == "#":
                        self._place("cb-%d-%d-%d" % (c, SHELL_Y + y, r), CUPOLA_BRICK, (24 + c, SHELL_Y + y, 39 + r))

    def _hoops(self):
        for y in range(len(CUPOLA_SHELL)):
            at = self.c((24, SHELL_Y + y, 39))
            self._add({"use": {"at": at, "with": {"stack": "iiex:hoop"}, "offHand": {"stack": "game:hammer-iron"}, "seconds": 0}})
            self._add({"expect": {"at": at, "block": "iiex:hoopedbrick-corner-tier1-*"}})


# The cupola's tap turned north into the long flask's launder, on the ground of "ground": the bend, one feed cell, the
# flask's end cell and the flask.
LAYOUT["long-pour"] = [
    ("bend", "long-bend", (22, 1, 40), "en"),
    ("canal", "long-feed", (22, 1, 39), (22, 1, 39), True),
    *LONG_RING,
    ("place", "long-end", CF + "straight-fire-ns", (22, 1, 38)),
    ("place", "long", "iiex:casting-longflask-fire-n", (22, 2, 37)),
]
CELLS["castanvil"] = (8, 1, 0)
CELLS["clutch-stand"] = (12, 1, 38)
CELLS["clutch-a-stand"] = (12, 1, 32)


# "main" with a tee at its first cell, the run from "second-set" joining it from the south.
LAYOUT["main-twin"] = [row for main in LAYOUT["main"] for row in ([
    ("place", "m-14-3-40", PL + "tjunction-esw", (14, 3, 40)),
    ("main", "blast-cu", "straight-we", (15, 3, 40), (22, 3, 40), "w", "e"),
] if main[1] == "blast-cu" else [main])]


# "axle-line" for a plant with no helve: the helve's toggle is otherwise the link between axle-1 and the turn gear.
# In the order a hand's clicks take: the turn gear takes its angle from the axles standing at it, and a gear is refused
# against an axle with no block beside it. A rock with no solid neighbour breaks at the first change beside it, so each
# support stands on the ground.
_ROW = {r[1]: r for r in LAYOUT["axle-line"] if r[0] == "place"}
LAYOUT["axle-line-alone"] = [
    ("fill", GRANITE, (10, 1, 34), (10, 1, 34)),
    ("fill", GRANITE, (9, 1, 33), (9, 3, 33)),
    ("fill", GRANITE, (9, 1, 32), (9, 4, 32)),
    _ROW["axle-1"],
    ("place", "axle-2", "game:woodenaxle-ns", (10, 2, 34)),
    _ROW["rise"],
    _ROW["turn"],
    _ROW["axle-4"],
    _ROW["rise-turn"],
    _ROW["axle-3"],
    _ROW["blower-a"],
    ("complete", "blower-a"),
]

# "axle-line-alone" after "wheel-axle", for a hand: the axle the wheel is clicked on goes on the race wall before the
# wheel, and every other part with no block beside its cell gets one to click, which stays: the blower falls without it.
LAYOUT["wheel-axle"] = [_ROW["axle-1"]]
LAYOUT["axle-line-on"] = [row for r in LAYOUT["axle-line-alone"] if r != _ROW["axle-1"] for row in (
    [("fill", GRANITE, (10, 3, 32), (10, 3, 32)), r] if r == _ROW["axle-4"] else
    [("fill", GRANITE, (10, 1, 30), (10, 2, 30)), r] if r == _ROW["blower-a"]
    else [r])]
# "second-set" with a block west of the upper bend while it is placed, taken once the bend below holds it: a bend with
# no joint falls.
LAYOUT["second-set-on"] = [row for r in LAYOUT["second-set"] for row in (
    [("fill", GRANITE, (13, 4, 43), (13, 4, 43)), r] if r[:2] == ("place", "m2-14-4-43") else
    [r, ("take", (13, 4, 43))] if r[:2] == ("place", "m2-14-3-43") else [r])]
# "long-pour" with a block on the ring beside the long flask's cell while it is placed.
LAYOUT["long-pour-on"] = [row for r in LAYOUT["long-pour"] for row in (
    [("fill", GRANITE, (21, 2, 37), (21, 2, 37)), r, ("take", (21, 2, 37))] if r[:2] == ("place", "long") else [r])]

# "axle-line" with a vanilla transmission and clutch in the north end, so the second tub set can be cut like the cupola's.
LAYOUT["axle-line-cut"] = [
    ("place", "transmission-a", "game:transmission-ns", (10, 4, 32)) if r[:2] == ("place", "axle-4") else r
    for r in LAYOUT["axle-line"]
]
LAYOUT["axle-line-cut"].insert(5, ("place", "clutch-a", "game:clutch-west", (11, 4, 32)))
