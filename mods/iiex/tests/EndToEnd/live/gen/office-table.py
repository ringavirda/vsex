"""Writes office-table.json.

Usage: python3 -I office-table.py <setups dir> [<out dir>]; the out dir defaults to the setups dir.
"""
import json, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import steps as S

SET = sys.argv[1]
OUT = sys.argv[2] if len(sys.argv) > 2 else SET

TABLE = S.at("table")
CANDLES = {"of": "table", "cell": [1, 1, 0]}
# the cell over the left half, which only the drawing table takes
OVER = [0, 1, 0]
PACKET = 1002
# LedgerVerb
ADD_HEAD, ENTER = 0, 5
BEARING = "iiex:bearing-plain"
BOOK = "iiex:orderbook"


def press(verb, click, key="", count=0):
    """A window step pressing one LedgerRequest of verb as the window sends it, a number at 0 left out and a text written even empty; key at most 127 bytes and click the button that sends it."""
    text = key.encode("utf-8")
    data = [1 << 3, verb] if verb else []
    data += [3 << 3 | 2, len(text)] + list(text)
    if count:
        data += [4 << 3, count]
    data += [5 << 3 | 2, 0, 6 << 3 | 2, 0]
    return {"window": {"at": TABLE, "press": {"id": PACKET, "data": data, "clicks": [click]}}}


def window(**does):
    return {"window": dict({"at": TABLE}, **does)}


def enter(sticks):
    return [
        window(open=True),
        window(put={"slot": 0, "stack": "iiex:diagram-bearing-plain", "count": 1}),
        window(put={"slot": 1, "stack": "game:charcoal", "count": sticks}),
        press(ADD_HEAD, "add", key=BEARING, count=1),
        press(ENTER, "enter"),
    ]


def member(name, value):
    return {"expect": {"at": TABLE, "member": name, "equals": value}}


def stands(code):
    return {"expect": {"at": [0, 0, 0], "block": f"iiex:{code}-n"}}


def refused(code):
    return {"expect": {"refusal": {"lang": "ingameerror-iiex-officetable-" + code}}}


def select(**which):
    return {"select": which}


def sneak(**kw):
    """An empty-handed sneak click; keep leaves what it gives in the active slot."""
    return {"interact": dict({"at": TABLE, "keys": ["sneak"], "returns": True}, **kw)}


steps = [
    S.craft("iiex:crafting-officetable-n", with_={"P": "game:plank-oak", "N": "game:metalnailsandstrips-iron"}),
    S.place("table", "iiex:crafting-officetable-n", [0, 0, 0]),
    {"complete": {"of": "table", "to": 1}},
    {"interact": {"at": TABLE, "with": {"stack": "game:candle", "count": 3}, "returns": True}},
    member("CandlesFitted", True),
    {"ignite": {"at": CANDLES}},
    member("Lit", True),
    S.interact(TABLE, "game:book-normal-brickred"),
    stands("crafting-ledger"),
    member("Lit", True),
    *enter(2),
    member("OpenCount", 1),
    {"expect": {"at": TABLE, "tree": "lg_book.orders.0.number", "equals": 1}},
    select(slot=9),
    sneak(),
    refused("clear"),
    stands("crafting-ledger"),
    select(slot=8),
    window(open=True),
    window(take={"slot": 0}),
    select(slot=7),
    window(take={"slot": 1}),
    window(close=True),
    select(slot=9),
    sneak(keep=True),
    stands("crafting-officetable"),
    {"expect": {"code": BOOK, "count": 1}},
    {"fill": {"code": "game:rock-granite", "from": OVER, "to": OVER}},
    select(slot=2),
    S.interact(TABLE, "game:plank-oak"),
    refused("blocked"),
    stands("crafting-officetable"),
    {"break": {"at": OVER, "by": "world"}},
    select(slot=1),
    {"interact": {"at": [0, -1, 0], "with": {"stack": "game:metalnailsandstrips-iron"}, "keep": True}},
    select(slot=2),
    S.interact(TABLE, "game:plank-oak"),
    stands("crafting-designtable"),
    select(slot=9),
    sneak(keep=True),
    stands("crafting-officetable"),
    select(code=BOOK),
    {"interact": {"at": TABLE, "returns": True}},
    stands("crafting-ledger"),
    member("Lit", True),
    *enter(1),
    member("OpenCount", 2),
    {"expect": {"at": TABLE, "tree": "lg_book.orders.1.number", "equals": 2}},
    window(close=True),
    {"break": {"at": TABLE, "by": "world"}},
    {"expect": {"at": [0, 0, 0], "block": "game:air"}},
]

out = {
    "setup": "office-table",
    "description": "One office table through both of its finishes: crafted, placed and topped, candles fitted and lit on the bare table, a book making it the order ledger, an order entered, a take-off refused while the slots are filled, then taken off as an order book, the board refused by a block over the left half, the drawing table built and taken apart, the order book put back, the next order numbered 2 and the ledger broken. No step reads what the client draws, nor what the break drops.",
    "mods": ["iiex"],
    "load": ["game:book-normal-brickred"],
    "game": "1.22",
    "ground": 1,
    "steps": steps,
    "seconds": 6,
    "record": {},
}
json.dump(out, open(os.path.join(OUT, "office-table.json"), "w"), indent=2)
