"""Shared step and file helpers for the setup generators beside it.

A generator is run as `python3 -I <name>.py <setups dir> [<out dir>]` and imports this module by putting its own
folder on sys.path. Cells are [x, y, z] block positions in a setup's layout; a step is the dict one entry of a
setup's "steps" holds (the step vocabulary is the live-setups skill's, Writing).
"""
import glob
import json
import os
import re


# Farthest a canal piece is laid from the last stand, in blocks, short of the picking range.
REACH = 3.5


def stand_for(steps, cell):
    """Returns the stand step that brings a canal piece laid at cell into reach, or None when the last stand in steps
    already reaches it or there is none (the player then stands beside the cell).

    steps: the step list so far. cell: the [x, y, z] the piece is laid in."""
    near = next((s["stand"]["at"] for s in reversed(steps) if "stand" in s), None)
    if near is None:
        return None
    x, y, z = cell
    if sum(d * d for d in (x - near[0], y - near[1] - 1, z - near[2])) <= REACH * REACH:
        return None
    return {"stand": {"at": [x, y, z - 3]}}


def at(of):
    """Returns the position form that names a placed block: {"of": <id>}.

    of: the id a place, run or legend entry gave the block."""
    return {"of": of}


def shake_long(fid, **kw):
    """Returns the empty-hand interact step that shakes out the long flask fid, aimed at its sand: its principal cell
    holds no box but a cramp's.

    kw: further keys of the interact entry."""
    return {"interact": {"at": {"of": fid, "cell": [0, -1, 0]}, "control": "sand", "keep": True, "returns": True, **kw}}


def ram(steps, flask):
    """Returns the green sand click that fills a flask, in a list, or an empty list when steps already fill it: the
    sand stays in a flask that is shaken out.

    steps: the step list so far. flask: the position the click aims at, as in interact."""
    click = {"interact": {"at": flask, "with": {"stack": "iiex:greensand"}, "returns": True}}
    return [] if click in steps else [click]


def interact(pos, stack, **kw):
    """Returns an interact step that clicks pos with stack in hand.

    pos: a cell or an `at` form. stack: the item code held. kw: further keys of the interact entry (face, keys,
    ...); `returns` is True unless a face is given, and kw overrides it."""
    d = {"at": pos, "with": {"stack": stack}}
    if "face" not in kw:
        d["returns"] = True
    d.update(kw)
    return {"interact": d}


# The point, in sixteenths of the cell, a hand fit aims at for the canal face of each letter.
FACE_HITS = {"n": [8, 8, 0], "e": [16, 8, 8], "s": [8, 8, 16], "w": [0, 8, 8]}


def plate_fit(pos, face, stack=None):
    """Returns the fit step that drives a canal plate at the face of the piece at pos.

    pos: a cell or an `at` form. face: n, e, s or w. stack: the plate's item code; None drives the held plate."""
    d = {"at": pos, "hit": FACE_HITS[face]}
    if stack:
        d["stack"] = stack
    return {"fit": d}


def place(i, code, cell, **kw):
    """Returns a place step.

    i: the id later steps name it by. code: the block code. cell: the [x, y, z] it stands in. kw: keys added to the
    step itself, beside `place`."""
    d = {"place": {"id": i, "code": code, "at": cell}}
    d.update(kw)
    return d


def fit(of, hit, stack, **kw):
    """Returns a fit step that fits stack onto the placed block of(an id) at the hit point.

    of: the id of the block. hit: the point on the cell's face in sixteenths of the cell. stack: the item code fitted,
    the hammer in the off hand and the companion and keys drawn from the pack. kw: further keys of the fit entry."""
    d = {"at": at(of), "hit": hit, "stack": stack}
    d.update(kw)
    return {"fit": d}


def fill(code, a, b):
    """Returns a fill step of code over the box from cell a to cell b, both included."""
    return {"fill": {"code": code, "from": a, "to": b}}


def craft(out, times=None, **kw):
    """Returns a craft step.

    out: the output code. times: how many crafts, left out when None or 0. kw: further keys of the craft entry
    (at, with); `with_` is written as `with`."""
    c = {"output": out}
    if times:
        c["times"] = times
    if "with_" in kw:
        kw["with"] = kw.pop("with_")
    c.update(kw)
    return {"craft": c}


def thread(blanks, cell=(0, -1, 0)):
    """Returns a use step that threads blanks bolt blanks with the iron screw plate held and the blanks in the off
    hand, one bundle per 2 s of hold and half a second over, and gives the pack the bolts.

    blanks: how many blank bundles. cell: the [x, y, z] the hold aims at; the screw plate threads whatever it aims at."""
    secs = blanks * 2 + 0.5
    return {"use": {"at": list(cell), "with": {"stack": "iiex:screwplate-iron"},
                    "offHand": {"stack": "iiex:boltblank", "count": blanks},
                    "seconds": int(secs) if secs == int(secs) else secs},
            "gives": {"iiex:bolt": blanks}}


SCREWPLATE_BLANKS = 24


def threads(blanks, cell=(0, -1, 0)):
    """Returns the use steps that thread blanks bolt blanks in uses of at most SCREWPLATE_BLANKS, as many as one iron
    screw plate (100 durability, 4 a part) threads before it breaks."""
    out = []
    while blanks > 0:
        n = min(blanks, SCREWPLATE_BLANKS)
        out.append(thread(n, cell))
        blanks -= n
    return out


HOOP_CELLS = {
    (0, 0): ("corner", "w"), (2, 0): ("corner", "n"), (2, 2): ("corner", "e"), (0, 2): ("corner", "s"),
    (1, 0): ("face", "n"), (1, 2): ("face", "s"), (0, 1): ("face", "w"), (2, 1): ("face", "e"),
}


def structure(steps):
    """Returns the block codes a step list lays as cells of a structure: those placed between a `place` and the
    `complete` of the same id, the placed block itself and any block that is itself completed left out."""
    windows = {}
    done = set()
    closed = []
    for s in steps:
        if "place" in s:
            i = s["place"].get("id")
            for laid in windows.values():
                laid.append((i, s["place"]["code"]))
            if i:
                windows[i] = []
        elif "complete" in s:
            of = s["complete"]["of"]
            done.add(of)
            if of in windows:
                closed += windows.pop(of)
    return {c for i, c in closed if i not in done}


def _base(code):
    return re.sub(r"-[nsewud]{1,2}$", "", code)


def relaid(setups, name):
    """Returns the block codes, orientation dropped, that any setup downstream of `name` places itself.

    setups: the folder of setup files. name: a setup's name without .json. A setup is downstream when `name` is
    in its pack's `after` chain, at any depth."""
    files = {}
    for f in glob.glob(os.path.join(setups, "*.json")):
        files[os.path.basename(f)[:-5]] = json.load(open(f))

    def reaches(n, seen):
        for a in files[n].get("pack", {}).get("after", {}):
            a = a.rsplit("/", 1)[-1]
            if a == name or (a in files and a not in seen and reaches(a, seen | {a})):
                return True
        return False

    codes = set()
    for n, model in files.items():
        if reaches(n, {n}):
            codes |= {_base(s["place"]["code"]) for s in model.get("steps", []) if "place" in s}
    return codes


def cells(entries, standing_at, setups, name):
    """Returns the standing entries of the setup `name`: structure material no later setup re-lays given a cell,
    "code@x,y,z", the rest bare codes.

    entries: block codes or code patterns (`*` matches any run of characters), in the order they are given a cell.
    standing_at: a recording's pack.standingAt, the "code@x,y,z" entries of the blocks the run left standing. An
    entry that gets a cell takes the first of those, in sorted order, whose code it matches and that no earlier
    entry took; one with none left is an error.
    setups: the folder of setup files; structure material is what structure() reads from the steps of any of them,
    and relaid() the codes a setup starting from `name` places."""
    laid = set()
    for f in glob.glob(os.path.join(setups, "*.json")):
        laid |= structure(json.load(open(f)).get("steps", []))
    again = relaid(setups, name)
    left = sorted(standing_at)
    out = []
    for e in entries:
        pat = re.compile(re.escape(e).replace("\\*", ".*") + "$")
        kin = re.compile(re.escape(_base(e)).replace("\\*", ".*") + "$")
        if not any(pat.match(c) for c in laid) or any(kin.match(c) for c in again):
            out.append(e)
            continue
        for i, s in enumerate(left):
            if pat.match(s.rsplit("@", 1)[0]):
                out.append(left.pop(i))
                break
        else:
            raise SystemExit(f"no standing block of {e} left in the recording")
    return out


def hooped_cupola_bricks(layers):
    """Returns the hooped brick a cupola's hooped shell holds in each brick cell: a list of (c, y, r, code).

    layers: the 3 x 3 layers of the cupola's brick courses as rows of glyphs, `#` a brick cell (any other glyph is
    skipped); c is the column and r the row in the layer, y the layer's index. A brick on the ring takes the kind and
    side a hoop gives it: a corner or a face of the side its open faces name."""
    out = []
    for y, layer in enumerate(layers):
        for r, row in enumerate(layer):
            for c, ch in enumerate(row):
                if ch == "#":
                    kind, side = HOOP_CELLS[(c, r)]
                    out.append((c, y, r, "iiex:hoopedbrick-%s-tier1-%s" % (kind, side)))
    return out


def head(setup, description, lead=None, between=None, live=None):
    """Returns the start of a setup file: setup, live, description, lead, mods ["iiex"], between, game "1.22".

    setup: the file's name without .json. live: why the setup runs live, left out when None. description: the file's prose. lead: keys written before mods (timeout,
    plot). between: keys written between mods and game (load). The caller adds the keys that follow."""
    d = {"setup": setup}
    if live:
        d["live"] = live
    d["description"] = description
    d.update(lead or {})
    d["mods"] = ["iiex"]
    d.update(between or {})
    d["game"] = "1.22"
    return d


def pack(scope, gathered, after=None, **rest):
    """Returns a file's pack: scope, after, gathered, then rest in call order.

    scope: "all" or "stacks". gathered: item code -> count of stacks the player starts with. after: the setups
    whose recorded end this one starts from, name -> count, left out when None. rest: grants, ends and the like;
    a value of None leaves the key out."""
    d = {"scope": scope}
    if after:
        d["after"] = after
    d["gathered"] = gathered
    d.update({k: v for k, v in rest.items() if v is not None})
    return d


class Plan:
    """The step list of one setup and the builders that share its hotbar and cupola state.

    steps: the list the builders append to. sl: hotbar slots, "tool" (the slot of the working tools) and "rest"
    (the slot held between uses). home: product code -> hotbar slot its castings are shaken out into. held:
    product code -> castings counted in hand. The attributes below start None and are set by the generator when
    its cells exist:
      door: id of the cupola's top, which holds its charging door.
      floor: a clear floor cell a box is filled over; a box is not filled aimed at a door.
      pool: an `expect` form (at, member) that reads the cupola's liquid iron in units.
      flasks: ids of the floor flasks, in the order a tap fills them.
      fstand: flask id -> cell to stand at to work it.
      hearth: id of the cupola's hearth, read for the taps' state.
      tap_at: the cell of the iron tap. tap_stand: the cell to stand at to open it.
      minpour: the lowest flask temperature in C a pour may arrive at.
      chip_cells, chip_stands: the canal cells a chip clears and the cells it is chiselled from.
      drop: the cell the shaken-out castings and the chipped bits are put down at.
      bit, bitbox: the code of the returned bits and the units a box of them holds.
      bit_slots: hotbar slots the chipped bits are stowed from.
    """

    def __init__(self):
        self.steps = []
        self.sl = {"tool": 5, "rest": 0}
        self.home = {}
        self.held = {}
        self.door = self.floor = self.pool = self.flasks = self.fstand = None
        self.tap_at = self.tap_stand = self.minpour = None
        self.hearth = "cupola"
        self.chip_cells = self.chip_stands = self.drop = None
        self.bit = self.bitbox = self.bit_slots = None

    def add(self, s, **kw):
        """Appends step s with kw merged into it, to the step list; a canal piece placed out of reach of the last stand
        gets a stand step first."""
        d = dict(s)
        d.update(kw)
        place = d.get("place")
        if place and place["code"].startswith("iiex:molten-canal-") and isinstance(place["at"], list):
            if (st := stand_for(self.steps, place["at"])) is not None:
                self.steps.append(st)
        self.steps.append(d)

    def grab(self, fn, *a):
        """Runs fn(*a) and returns the steps it added, leaving the step list as it was."""
        saved, self.steps = self.steps, []
        fn(*a)
        got, self.steps = self.steps, saved
        return got

    def door_lever(self, want):
        """Pulls the door's lever and expects the door open (True) or shut (False)."""
        self.add({"interact": {"at": {"of": self.door}, "control": "tunneldoor", "returns": True}})
        self.add({"expect": {"at": {"of": self.door}, "member": "IsOpen", "equals": want}})

    def charge(self, boxes):
        """Empties charging boxes into the open door and waits for each tank to drain.

        boxes: a list of (item code, count) the player fills a box with and tips in, in order."""
        first = True
        for i, (code, n) in enumerate(boxes):
            u = {"at": self.floor, "face": "u", "offHand": {"stack": code, "count": n}, "seconds": 0, "keep": True}
            if first:
                u["with"] = {"stack": "iiex:chargingbox"}
                first = False
            self.add({"use": u})
            self.add({"interact": {"at": {"of": self.door}, "control": "tunneldoor", "keep": i < len(boxes) - 1, "returns": True}})
            self.add({"wait": {"until": {"at": {"of": self.door}, "member": "TankCount", "equals": 0}, "max": 120}})

    def light(self):
        """Opens the iron tap from tap_stand, holds the lit torch to it until the bed behind it takes fire, and plugs it
        with 4 fire clay."""
        self.add({"stand": {"at": self.tap_stand}})
        self.add({"interact": {"at": self.tap_at, "face": "w", "control": "irontap", "returns": True, "with": {"stack": "iiex:tool-rabble"}}})
        self.add({"use": {"at": self.tap_at, "face": "w", "with": {"stack": "game:torch-basic-lit-up"}, "keys": ["sneak"], "seconds": 4.2}})
        self.add({"interact": {"at": self.tap_at, "face": "w", "control": "irontap", "with": {"stack": "game:clay-fire", "count": 4}, "returns": True}})

    def feed(self):
        """Opens the door, tips in one box of 12 coke and shuts it."""
        self.door_lever(True)
        self.charge([("game:coke", 12)])
        self.door_lever(False)

    def soak(self, until, half=7, rounds=4):
        """Advances time until `until` holds, feeding coke to keep the cupola burning between the halves of each wait.

        until: an `until` form. half: hours advanced before and after the feed. rounds: the most repeats."""
        self.add({"select": {"slot": self.sl["tool"]}})
        self.add({"repeat": {"until": until, "max": rounds,
                             "steps": [{"advance": {"hours": half}}] + self.grab(self.feed) + [{"advance": {"hours": half}}]}})
        self.add({"select": {"slot": self.sl["rest"]}})

    def chip(self, cells=None, stow=None, tongs=False):
        """Chisels the set iron out of canal cells and stows the bits.

        cells: the cells to clear, chip_cells when None. stow: hotbar slots whose stack is put down at drop, the
        lowest free slots up to bit_slots of them when None. tongs: the stowed slots are selected with tongs in the
        off hand, for bits still too hot to hold."""
        self.add({"select": {"slot": self.sl["tool"]}})
        for c in cells or self.chip_cells:
            st = min(self.chip_stands, key=lambda p: (p[0] - c[0]) ** 2 + (p[2] - c[2]) ** 2)
            self.add({"stand": {"at": st}})
            self.add({"interact": {"at": c, "with": {"stack": "game:chisel-iron"}, "offHand": {"stack": "game:hammer-iron"}, "returns": True}})
            self.add({"expect": {"at": c, "member": "Solidified", "equals": False}})
        for n in stow or [n for n in range(8) if n not in self.home.values()][:self.bit_slots]:
            self.add({"select": {"slot": n, "offHand": {"stack": "game:tongs"}} if tongs else {"slot": n}})
            self.add({"interact": {"at": self.drop}})
        self.add({"select": {"slot": self.sl["rest"]}})

    def tap(self, pieces, left):
        """One tap fills every rammed flask: pieces is a list of (pattern, units, product), one a floor flask.

        pieces: per flask, (pattern code without iiex:pattern-, units of metal it takes, the product code) and an
        optional fourth, the impressions pressed (1 when absent). left: (min, max) units of iron the cupola's pool
        holds after the tap. Each flask's fill temperature (the station's _fillTemperature, which the game compares to the
        pattern's minPourTemp for a misrun) is checked against minpour. Ends with the flasks shaken out one casting at a time into the lowest free hotbar slot and the
        canal chipped."""
        flasks = [(f, (pc + (1,))[:4]) for f, pc in zip(self.flasks, pieces)]
        for fid, (pattern, units, product, n) in flasks:
            F = {"of": fid}
            self.add({"stand": {"at": self.fstand[fid]}})
            self.add(craft("iiex:greensand", with_={"S": "game:sand-granite", "C": "game:clay-blue"}))
            for click in ram(self.steps, F):
                self.add(click)
            self.add({"expect": {"at": F, "member": "Sand", "equals": "Full"}})
            for _ in range(n):
                self.add({"interact": {"at": F, "with": {"stack": "iiex:pattern-" + pattern}, "returns": True}})
            self.add({"expect": {"at": F, "member": "HasImpression", "equals": True}})
        self.add({"stand": {"at": self.tap_stand}})
        self.add({"interact": {"at": self.tap_at, "face": "w", "control": "irontap", "returns": True, "with": {"stack": "iiex:tool-rabble"}}})
        for fid, (pattern, units, product, n) in flasks:
            self.add({"wait": {"until": {"at": {"of": fid}, "member": "BEBehaviorMoltenCell.CellAmount", "min": units}, "max": 90}})
        self.add({"interact": {"at": self.tap_at, "face": "w", "control": "irontap", "with": {"stack": "game:clay-fire", "count": 4}, "returns": True}})
        self.add({"expect": {"at": {"of": self.hearth}, "member": "IronHole.IsPlugged", "equals": True}})
        self.add({"expect": dict(self.pool, min=left[0], max=left[1])})
        for fid, (pattern, units, product, n) in flasks:
            self.add({"expect": {"at": {"of": fid}, "member": "BEBehaviorMoltenCell.CellAmount", "equals": units}})
            self.add({"expect": {"at": {"of": fid}, "member": "_fillTemperature", "min": self.minpour}})
        self.soak({"at": {"of": flasks[-1][0]}, "member": "BEBehaviorMoltenCell.IsHardened", "equals": True})
        for fid, piece in flasks:
            self.soak({"at": {"of": fid}, "member": "BEBehaviorMoltenCell.IsHardened", "equals": True})
        for fid, (pattern, units, product, n) in flasks:
            self.add({"stand": {"at": self.fstand[fid]}})
            free = min(n for n in range(8) if n not in self.home.values())
            self.add({"select": {"slot": free}})
            self.home.setdefault(product, free)
            self.add({"interact": {"at": {"of": fid}, "keep": True, "returns": True}})
            self.held[product] = self.held.get(product, 0) + n
            self.add({"expect": {"code": product, "count": self.held[product]}})
            self.add({"expect": {"at": {"of": fid}, "member": "BEBehaviorMoltenCell.CellAmount", "equals": 0}})
        for slot in sorted(self.home.values()):
            self.add({"select": {"slot": slot}})
            self.add({"interact": {"at": self.drop}})
        self.home.clear()
        self.held.clear()
        self.soak({"at": self.chip_cells[0], "member": "IsHardened", "equals": True})
        self.chip()

    def top(self, boxes, lo, hi, bits=0, rounds=12):
        """Charges more boxes of pigs into the lit cupola and waits for the pool to reach lo.

        boxes: boxes of 10 pigs after the 12 coke. lo, hi: the units of liquid iron the pool must then hold, lo
        waited for over at most `rounds` hours. bits: boxes of returned bits (bitbox units each)."""
        self.add({"select": {"slot": self.sl["tool"]}})
        self.door_lever(True)
        self.charge([("game:coke", 12)] + [("iiex:pig", 10)] * boxes + [(self.bit, self.bitbox)] * bits)
        self.door_lever(False)
        self.add({"select": {"slot": self.sl["rest"]}})
        self.add({"repeat": {"until": dict(self.pool, min=lo), "max": rounds, "steps": [{"advance": {"hours": 1}}]}})
        self.add({"expect": dict(self.pool, min=lo, max=hi)})

    def start(self, boxes, bits, lo, hi):
        """Charges a cold, empty cupola with coke, pigs and returned bits, lights it and waits for the pool to reach lo: 24 coke for the bed first.

        boxes: boxes of 10 pigs. bits: boxes of returned bits (bitbox units each). lo, hi: the units of liquid iron
        the pool must then hold, lo waited for over at most 12 hours."""
        self.add({"select": {"slot": self.sl["tool"]}})
        self.door_lever(True)
        self.charge([("game:coke", 12)] * 2 + [("iiex:pig", 10)] * boxes + [(self.bit, self.bitbox)] * bits)
        self.door_lever(False)
        self.light()
        self.add({"select": {"slot": self.sl["rest"]}})
        self.add({"repeat": {"until": dict(self.pool, min=lo), "max": 12, "steps": [{"advance": {"hours": 1}}]}})
        self.add({"expect": dict(self.pool, min=lo, max=hi)})
