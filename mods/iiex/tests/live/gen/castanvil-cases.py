"""Writes castanvil-cases.json and castanvil-break.json.

Both chain after play-castanvil, whose recorded ends carry the spare iron face, the steel anvil's standing block and
the tools; the rough casting is granted and the cold anvils the cases need are placed from codes.

Usage: python3 -I castanvil-cases.py <setups dir> [<out dir>]; the out dir defaults to the setups dir.
"""
import json, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import steps as S

SET = sys.argv[1]
OUT = sys.argv[2] if len(sys.argv) > 2 else SET

AFTER = {"iiex/setups/play-castanvil": 1}
LEAD = {"timeout": 600, "plot": [36, 24, 68], "ground": 2}
TONGS = {"stack": "game:tongs"}


def at(i):
    return {"of": i}


class Cases:
    """The steps of one file and the helpers that lay an anvil, put work on it and read its state."""

    def __init__(self):
        self.steps = []
        self.add = self.steps.append

    def stand(self, cell):
        self.add({"stand": {"at": [cell[0], 1, cell[2] + 2]}})

    def put(self, i, code, cell):
        self.add(S.place(i, code, cell))
        self.add({"expect": {"at": at(i), "block": code}})

    def select(self, slot):
        self.add({"select": {"slot": slot}})

    def hot(self, i, stack, **kw):
        """Clicks `stack` at 1100 C onto anvil `i` by sneak and right click; `kw` adds keys of the interact."""
        d = {"at": at(i), "with": {"stack": stack, "temperature": 1100}, "keys": ["sneak"], "face": "u", "returns": True}
        d.update(kw)
        self.add({"interact": d})

    def sneak(self, i, stack, keep=False, **kw):
        d = {"at": at(i), "with": {"stack": stack}, "keys": ["sneak"], "face": "u", "returns": True}
        if keep:
            d["keep"] = True
        d.update(kw)
        self.add({"interact": d})

    def smith_part(self, part):
        self.hot("anvil-bench", "game:ingot-iron")
        self.add({"call": {"at": at("anvil-bench"), "method": "Smith", "args": [part]}})

    def take_work(self, i):
        """Takes the work off anvil `i` with an empty hand and tongs in the off hand."""
        self.select(7)
        self.add({"interact": {"at": at(i), "offHand": TONGS, "face": "u", "keep": True, "returns": True}})

    def hammer(self, i, sneak, **kw):
        d = {"at": at(i), "with": {"stack": "game:hammer-iron"}, "control": "key", "seconds": 2, "returns": True}
        if sneak:
            d["keys"] = ["sneak"]
        d.update(kw)
        self.add({"interact": d})

    def work(self, i, empty):
        self.add({"expect": {"at": at(i), "member": "IsHot", "equals": not empty}})

    def loose(self, i, loose):
        self.add({"expect": {"at": at(i), "member": "KeyLoose", "equals": loose}})

    def info(self, i, key):
        self.add({"expect": {"at": at(i), "info": {"lang": "iiex:castanvil-info-" + key}}})

    def held(self, slot, code, count):
        self.add({"expect": {"slot": slot, "code": code, "count": count}})


def cases():
    c = Cases()
    add = c.add
    add(S.fill("game:rock-granite", [0, 0, 0], [12, 0, 10]))
    add(S.place("bench", "iiex:crafting-workbench-n", [3, 1, 0]))
    add({"complete": {"of": "bench"}})
    add(S.place("anvil-bench", "game:anvil-iron", [6, 1, 0]))

    # The spare rough casting planed on the bench into the bare anvil of cases 1 and 3
    add(S.craft("iiex:castanvil-bare", at=at("bench")))
    c.stand([0, 1, 4])
    c.put("bare", "iiex:castanvil-bare", [0, 1, 4])

    # 1: a copper ingot on the bare anvil
    c.hot("bare", "game:ingot-copper")
    c.work("bare", True)
    c.info("bare", "bare")

    # 3: the key before a plate, smithed from an iron ingot on the bench anvil
    c.smith_part("iiex:anvilkey")
    c.select(0)
    c.sneak("bare", "iiex:anvilkey", keep=True)
    c.held(0, "iiex:anvilkey", 1)
    c.info("bare", "bare")
    c.loose("bare", False)

    # 2: a face seated and a key slid in, the key not driven
    c.stand([4, 1, 4])
    c.put("fitting", "iiex:castanvil-bare", [4, 1, 4])
    c.smith_part("iiex:anvilkey")
    c.select(0)
    c.sneak("fitting", "iiex:anvilface-iron")
    c.info("fitting", "seated")
    c.sneak("fitting", "iiex:anvilkey")
    c.loose("fitting", True)
    c.hot("fitting", "game:ingot-copper")
    c.work("fitting", True)
    c.loose("fitting", True)
    c.info("fitting", "keyloose")
    c.select(0)
    c.hammer("fitting", False)
    add({"expect": {"at": at("fitting"), "block": "iiex:castanvil-iron"}})
    c.loose("fitting", False)
    c.hot("fitting", "game:ingot-copper")
    c.work("fitting", False)

    # 6: a crucible steel ingot on the vanilla tin bronze anvil
    c.stand([8, 1, 8])
    add(S.place("bronze", "game:anvil-tinbronze", [8, 1, 8]))
    c.hot("bronze", "iiex:ingot-cruciblesteel", returns=False)
    c.work("bronze", True)

    # The standing steel anvil
    c.stand([8, 1, 4])
    c.put("steel", "iiex:castanvil-steel", [8, 1, 4])

    # 4: a second face, smithed from an iron ingot, on a faced anvil
    c.smith_part("iiex:anvilface-iron")
    c.select(0)
    c.sneak("steel", "iiex:anvilface-iron", keep=True)
    add({"expect": {"at": at("steel"), "block": "iiex:castanvil-steel"}})
    c.held(0, "iiex:anvilface-iron", 1)

    # 7: the same ingot on the steel anvil, smithed into the steel face
    c.select(1)
    c.hot("steel", "iiex:ingot-cruciblesteel")
    c.work("steel", False)
    add({"call": {"at": at("steel"), "method": "Smith", "args": ["iiex:anvilface-steel"]}})
    c.work("steel", True)

    # 8: an ingot aimed at the horn is face work
    c.select(2)
    c.hot("steel", "game:ingot-copper", control="horn")
    c.work("steel", False)
    add({"expect": {"at": at("steel"), "member": "HornSlot.Empty", "equals": True}})
    c.take_work("steel")
    c.work("steel", True)

    # 9: a second blank on a taken horn
    c.select(3)
    add({"interact": {"at": at("steel"), "control": "horn", "keys": ["sneak"], "keep": True, "with": {"stack": "game:rod-iron", "temperature": 20}}})
    add({"call": {"at": at("steel"), "method": "SeatPicked", "args": ["player", "iiex:castanvil-horn/hoop"], "returns": True}})
    add({"expect": {"at": at("steel"), "member": "HornSlot.Empty", "equals": False}})
    c.select(4)
    add({"interact": {"at": at("steel"), "control": "horn", "keys": ["sneak"], "keep": True, "returns": True, "with": {"stack": "game:metalplate-iron", "temperature": 20}}})
    add({"expect": {"at": at("steel"), "member": "HornSlot.StackSize", "equals": 1}})
    c.held(4, "game:metalplate-iron", 1)
    c.select(5)
    add({"interact": {"at": at("steel"), "control": "horn"}})
    add({"expect": {"at": at("steel"), "member": "HornSlot.Empty", "equals": True}})
    add({"expect": {"code": "game:rod-iron", "count": 1}})

    # 5: a knock-out with work on the anvil
    c.select(2)
    c.hot("steel", "game:ingot-copper")
    c.select(0)
    c.hammer("steel", True)
    add({"expect": {"at": at("steel"), "block": "iiex:castanvil-steel"}})
    c.work("steel", False)
    c.take_work("steel")
    c.work("steel", True)
    c.select(0)
    c.hammer("steel", True)
    add({"expect": {"at": at("steel"), "block": "iiex:castanvil-bare"}})
    c.loose("steel", True)
    add({"interact": {"at": at("steel"), "control": "key", "returns": True}})
    c.loose("steel", False)
    add({"interact": {"at": at("steel"), "face": "u", "returns": True}})
    c.info("steel", "bare")
    return c.steps


def breaking():
    c = Cases()
    add = c.add
    add(S.fill("game:rock-granite", [0, 0, 0], [4, 0, 6]))
    c.stand([0, 1, 4])
    c.put("half", "iiex:castanvil-bare", [0, 1, 4])
    c.select(0)
    c.sneak("half", "iiex:anvilface-iron")
    c.info("half", "seated")
    add({"break": {"at": at("half"), "take": True}})
    add({"expect": {"drops": [{"code": "iiex:anvilface-iron", "count": 1}, {"code": "iiex:castanvil-bare", "count": 1}]}})
    return c.steps


CASES_DESC = (
    "The cast anvil's refusals, the vanilla anvil's tier and the horn. A second rough casting is planed on the bench into "
    "a bare anvil; a key or face is smithed from an iron ingot on the bench anvil before each case that holds one, the smith called in place of "
    "the hammer blows. A hot copper ingot on the bare anvil is refused for want of a face; the key before a plate is refused with the "
    "key still in hand. On a second bare anvil the face is seated and the key slid in; a copper ingot is refused while the "
    "key is loose, the hammer on the key drives it (iiex:castanvil-iron) and the same ingot is then taken. A hot crucible "
    "steel ingot is refused on vanilla's tin bronze anvil. On the standing steel anvil a second face is refused, the same "
    "ingot is taken and smithed into the steel face, a copper ingot aimed at the horn is face work and not horn work, a "
    "second blank on a taken horn is refused, and a knock-out with work on the anvil is refused until the work is taken, "
    "when the hammer frees the key, the empty hand takes the key and the face and the anvil is bare. Each refusal is a "
    "click the block answers true and leaves its block, members and held stack as they were. Stand-ins: the smith and the "
    "horn's picker are called on the entity. The pack takes 1 run of play-castanvil; the ingots, the plate, the rod and "
    "the tin bronze anvil are gathered, the rough casting is granted as a second pour of play-castanvil's, and the crucible steel ingot is granted until CR1."
)
BREAK_DESC = (
    "The cast anvil broken by the player with a face seated and no key: the player takes iiex:anvilface-iron and "
    "iiex:castanvil-bare from the drops. The pack takes 1 run of play-castanvil."
)


def write(name, desc, steps, pack, lead, live=None):
    out = S.head(name, desc, lead=lead, live=live)
    out.update({"steps": steps, "seconds": 6, "record": {}, "pack": pack})
    with open(os.path.join(OUT, name + ".json"), "w") as f:
        json.dump(out, f, indent=2)
        f.write("\n")


write(
    "castanvil-cases", CASES_DESC, cases(),
    S.pack(
        "stacks",
        {"game:ingot-copper": 3, "game:ingot-iron": 3, "game:metalplate-iron": 1, "game:rod-iron": 1, "game:anvil-tinbronze": 1},
        after=AFTER,
        grants=[
            {"code": "iiex:castanvil-rough", "count": 1, "until": "CASTANVIL-2"},
            {"code": "iiex:ingot-cruciblesteel", "count": 1, "until": "CR1"},
        ],
    ),
    LEAD,
)
write("castanvil-break", BREAK_DESC, breaking(), S.pack("stacks", {}, after=AFTER), LEAD, live="player break")
