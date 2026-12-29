"""Writes order-ledger.json.

Usage: python3 -I order-ledger.py <setups dir> [<out dir>]; the out dir defaults to the setups dir.
"""
import json, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import steps as S

SET = sys.argv[1]
OUT = sys.argv[2] if len(sys.argv) > 2 else SET

LEDGER = S.at("ledger")
CANDLES = {"of": "ledger", "cell": [1, 1, 0]}
PACKET = 1002
# LedgerVerb
ADD_HEAD, SET_TEXT, ENTER, TICK, TAKE, COMPLETE, REMOVE = 0, 3, 5, 6, 7, 9, 10
BEARING = "iiex:bearing-plain"
CANAL = "iiex:molten-canal-straight-red-ns"
LINE = "Foundry|Work|iiex:castbearingblock"
TITLE = "Breast wheel bearings"
MAX_OPEN = 30


def varint(n):
    """The protobuf varint of n, 0 or more."""
    out = []
    while n > 0x7F:
        out.append(n & 0x7F | 0x80)
        n >>= 7
    return out + [n]


def press(verb, *clicks, number=0, key="", count=0, title=""):
    """A window step pressing one LedgerRequest as the window sends it, a number at 0 left out and a text written even empty; clicks are the controls that send it."""
    data = []
    for field, value in ((1, verb), (2, number), (3, key), (4, count), (5, title), (6, "")):
        if value == 0:
            continue
        if isinstance(value, str):
            text = value.encode("utf-8")
            data += [field << 3 | 2] + varint(len(text)) + list(text)
        else:
            data += [field << 3] + varint(value)
    return {"window": {"at": LEDGER, "press": {"id": PACKET, "data": data, "clicks": list(clicks)}}}


def tab(index):
    return {"in": "tabs", "row": index}


BILL, ORDERS = tab(0), tab(1)


def put(slot, stack, count=1):
    return {"window": {"at": LEDGER, "put": {"slot": slot, "stack": stack, "count": count}}}


def member(name, value):
    return {"expect": {"at": LEDGER, "member": name, "equals": value}}


def tree(key, **test):
    return {"expect": dict({"at": LEDGER, "tree": "lg_book." + key}, **test)}


def refused(code):
    return {"expect": {"refusal": {"lang": "ingameerror-iiex-ledger-" + code}}}


def counts(opened, history):
    return [member("OpenCount", opened), member("HistoryCount", history)]


steps = [
    S.craft("iiex:crafting-officetable-n", with_={"P": "game:plank-oak", "N": "game:metalnailsandstrips-iron"}),
    {"expect": {"code": "iiex:crafting-officetable-n", "count": 1}},
    S.place("ledger", "iiex:crafting-officetable-n", [0, 0, 0]),
    {"expect": {"at": [1, 0, 0], "block": "exlib:structurefiller"}},
    {"complete": {"of": "ledger", "to": 1}},
    S.interact(LEDGER, "game:book-normal-brickred"),
    {"expect": {"at": [0, 0, 0], "block": "iiex:crafting-ledger-n"}},
    member("IsConstructed", True),
    {"expect": {"at": LEDGER, "help": [{"lang": "iiex:blockhelp-officetable-takeoff"}, {"lang": "iiex:blockhelp-ledger-open"}]}},
    {"window": {"at": LEDGER, "open": True}},
    put(0, "iiex:diagram-bearing-plain"),
    press(ADD_HEAD, "more", "add", key=BEARING, count=2),
    tree("drafts.0.heads.0.code", equals=BEARING),
    tree("drafts.0.heads.0.count", equals=2),
    {"window": {"at": LEDGER, "take": {"slot": 0}}},
    put(0, "iiex:diagram-molten-canal"),
    tree("drafts.0.heads.0.count", equals=2),
    press(ADD_HEAD, {"in": "makes", "row": CANAL}, *["variant"] * 5, "more", "more", "more", "add", key=CANAL, count=4),
    tree("drafts.0.heads.1.code", equals=CANAL),
    tree("drafts.0.heads.1.count", equals=4),
    press(SET_TEXT, {"in": "title", "text": TITLE}, ORDERS, title=TITLE),
    press(ENTER, BILL, "enter"),
    refused("nomedium"),
    *counts(0, 0),
    member("Book._drafts.Count", 1),
    put(1, "game:charcoal", 2),
    press(ENTER, "enter"),
    *counts(1, 0),
    member("LastTitle", TITLE),
    member("Book._drafts.Count", 0),
    tree("orders.0.number", equals=1),
    tree("orders.0.author", matches=".+"),
    press(TICK, ORDERS, {"in": "order", "row": "iiex:castbearingblock", "zone": "tick"}, number=1, key=LINE),
    tree("orders.0.ticks.0.key", equals=LINE),
    tree("orders.0.ticks.0.by", matches=".+"),
    press(TAKE, "take", number=1),
    tree("orders.0.taker", matches=".+"),
    press(COMPLETE, "complete", number=1),
    *counts(0, 1),
    tree("orders.0.completedBy", matches=".+"),
    press(REMOVE, "remove", number=1),
    *counts(0, 0),
    {"window": {"at": LEDGER, "take": {"slot": 0}}},
    put(0, "iiex:diagram-bearing-plain"),
    press(ADD_HEAD, BILL, "add", key=BEARING, count=1),
    press(ENTER, "enter"),
    *counts(1, 0),
    press(ADD_HEAD, "add", key=BEARING, count=1),
    press(ENTER, "enter"),
    refused("nomedium"),
    *counts(1, 0),
    # one stick for each order the book still takes, and one over
    put(1, "game:charcoal", MAX_OPEN),
    press(ENTER, "enter"),
]
for _ in range(MAX_OPEN - 2):
    steps += [press(ADD_HEAD, "add", key=BEARING, count=1), press(ENTER, "enter")]
steps += [
    *counts(MAX_OPEN, 0),
    press(ADD_HEAD, "add", key=BEARING, count=1),
    press(ENTER, "enter"),
    refused("full"),
    *counts(MAX_OPEN, 0),
    member("Book._drafts.Count", 1),
    press(REMOVE, ORDERS, "open", {"in": "orders", "row": 0}, "remove", number=2),
    press(ENTER, BILL, "enter"),
    *counts(MAX_OPEN, 0),
    {"window": {"at": LEDGER, "close": True}},
    {"interact": {"at": LEDGER, "with": {"stack": "game:candle", "count": 3}, "returns": True}},
    member("CandlesFitted", True),
    {"ignite": {"at": CANDLES}},
    member("Lit", True),
    {"interact": {"at": CANDLES, "returns": True}},
    member("Lit", False),
]

out = {
    "setup": "order-ledger",
    "description": "The Order Ledger by the player walk of its design page: the office table crafted from the grid, placed and topped, a book from the hand making it the ledger, a plain bearing and four red canal straights drafted over a swapped diagram, the order refused without charcoal and entered with two, one stick taken an order, its bearing block line ticked, the order taken, completed and removed, a third order refused once the charcoal is out, the book filled to 30 open orders and the next refused with nothing taken, and three candles fitted, lit and put out. No step reads what the client draws: the Makes list, the bill and its chart, the rows and greyed buttons of the Orders tab, the sticks and candles in the shape. The key ticked is the one the window would send for that line; the server takes any. The handbook page and a second player's refusals are not run.",
    "mods": ["iiex"],
    "load": ["game:book-normal-brickred"],
    "game": "1.22",
    "ground": 1,
    "steps": steps,
    "seconds": 6,
    "record": {},
}
json.dump(out, open(os.path.join(OUT, "order-ledger.json"), "w"), indent=2)
