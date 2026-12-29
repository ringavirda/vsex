"""Writes puddling-mirrored.json: the steps of puddling-furnace.json on the furnace's other hand.

Usage: python3 -I puddling-mirrored.py <setups dir> [<out dir>]; the out dir defaults to the setups dir.
"""
import json, os, sys

SET = sys.argv[1]
OUT = sys.argv[2] if len(sys.argv) > 2 else SET

# The platform is x 0..17 and keeps its place; the table and the bench, both north of z 3, stay where they are.
WIDTH = 17
NORTH = 3
PARTS = {"iiex:furnace-puddling%s-n" % part: "iiex:furnace-puddling%smirror-n" % part
         for part in ("hearth", "firebox", "roof")}
FACES = {"e": "w", "w": "e"}


def across(cell):
    """Returns the cell the other hand has for a cell of the furnace."""
    return [WIDTH - cell[0]] + cell[1:] if cell[2] >= NORTH else cell


def mirrored(node):
    """Returns a step's node with its cells, its east and west faces and the three parts it places in the other hand."""
    if isinstance(node, list):
        return [mirrored(n) for n in node]
    if not isinstance(node, dict):
        return node
    out = {k: mirrored(v) for k, v in node.items()}
    if isinstance(out.get("at"), list):
        out["at"] = across(out["at"])
    if "face" in out:
        out["face"] = FACES.get(out["face"], out["face"])
    if "from" in out and out["from"][2] >= NORTH:
        a, b = across(out["from"]), across(out["to"])
        out["from"], out["to"] = [b[0]] + a[1:], [a[0]] + b[1:]
    if "id" in out:
        out["code"] = PARTS.get(out["code"], out["code"])
    return out


with open(os.path.join(SET, "puddling-furnace.json")) as f:
    out = json.load(f)
out["setup"] = "puddling-mirrored"
out["description"] = (
    "The puddling furnace of the other hand, its fire end on the right as the player faces the door, one heat from the"
    " player's hands. The steps are those of puddling-furnace with every cell of the furnace reflected from east to"
    " west; the design table and the workbench stand where they do there, and the bench makes the drawn hearth, the"
    " one item both hands are placed from. The furnace forms, takes its casing's ironwork, melts 4 pigs into 300 u of"
    " bath, brings it to nature, gives six puddled balls to the paddle and runs 75 u of cinder into the ladle."
)
out["steps"] = mirrored(out["steps"])
with open(os.path.join(OUT, "puddling-mirrored.json"), "w") as f:
    json.dump(out, f, indent=2)
    f.write("\n")
