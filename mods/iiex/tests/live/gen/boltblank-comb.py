"""Writes boltblank-comb.json.

One iron ingot forged into the bolt blank comb plan on an iron anvil.

Usage: python3 -I boltblank-comb.py <setups dir> [<out dir>]; the out dir defaults to the setups dir.
"""
import json, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import steps as S

SET = sys.argv[1]
OUT = sys.argv[2] if len(sys.argv) > 2 else SET

ANVIL = S.at("anvil")
STEPS = [
    S.place("anvil", "game:anvil-iron", [2, 0, 2]),
    {"interact": {"at": ANVIL, "with": {"stack": "game:ingot-iron", "temperature": 1100}, "keys": ["sneak"], "returns": True}},
    {"call": {"at": ANVIL, "method": "Smith", "args": ["iiex:boltblank"]}},
    {"pickup": {"at": ANVIL, "code": "iiex:boltblank", "offHand": {"stack": "game:tongs"}}},
    {"expect": {"at": ANVIL, "member": "IsHot", "equals": False}},
    {"expect": {"code": "iiex:boltblank", "count": 8}},
]
DESC = (
    "One hot iron ingot is put on an iron anvil and forged into the bolt blank comb plan: four T blanks on a common bar, "
    "each standing for two bundles. The blanks are picked up and the anvil is left empty; the pack holds 8 iiex:boltblank. Stand-in: no piece is "
    "struck voxel by voxel; the call of Smith sets the anvil's voxels to the recipe's and runs CheckIfFinished."
)

out = S.head("boltblank-comb", DESC, lead={"plot": [8, 4, 8]})
out.update({"recipes": True, "load": ["game:anvil-iron", "game:ingot-iron", "game:tongs", "game:workitem-iron"]})
out.update({
    "steps": STEPS, "seconds": 6, "record": {},
    "pack": S.pack("stacks", {"game:ingot-iron": 1, "game:tongs": 1}),
})
with open(os.path.join(OUT, "boltblank-comb.json"), "w") as f:
    json.dump(out, f, indent=2)
    f.write("\n")
