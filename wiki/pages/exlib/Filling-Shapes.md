# Filling shapes

A filling is the shape a sand station draws once a pattern is pressed into it: the sand around the casting, and
under one group, the places the metal stands. A casting job names it in `show.filling`; see
[A pattern for a station](Extending-Processes#a-pattern-for-a-station). It is an ordinary vanilla shape file.

## The Metal group

The top-level element `Metal` holds the metal as boxes. The game never draws it: the station reads it, and draws
metal in those boxes through the surfaces file its station kind names. Its children are placed from the group's
`from`, in voxels of the shape's north frame.

| element | meaning |
|---|---|
| `Metal/Piece<n>` | the casting of piece n; n counts from 1 in pressing order |
| `Metal/Tap`, `Metal/Tap2` | metal standing in the pouring cup of the first and of the second face |
| `Metal/Runner<k>`, `Metal/Sprue`, `Metal/Riser<k>` | metal standing in the feed |
| `Metal/Gate<k>Into<n>` | the gate into piece n |

A second box of one part is an element of its own with a trailing `_b`, `_c` and so on. The box flask of the
[SashWeights](https://github.com/ringavirda/vsex/tree/main/lib/samples/SashWeights) sample has four pieces and no
feed (`impression-sashweight.json`, the group alone):

```json
{
  "name": "Metal",
  "from": [0, 0, 0],
  "to": [0, 0, 0],
  "children": [
    { "name": "Piece1", "from": [2, 3, 5], "to": [3, 4, 11] },
    { "name": "Piece2", "from": [5, 3, 5], "to": [6, 4, 11] },
    { "name": "Piece3", "from": [8, 3, 5], "to": [9, 4, 11] },
    { "name": "Piece4", "from": [11, 3, 5], "to": [12, 4, 11] }
  ]
}
```

`FillingShape.TryRead`, in `ExpandedLib.Industry.Casting`, reads a filling. It is refused, with the file and the
element named, when:

- `Metal` appears twice, or the group or a box in it is turned;
- a child has a name not in the table above, stands twice, has children of its own, or has no volume (`from`
  lies below `to` on each axis);
- a piece number from 1 to the highest is missing, or the pieces do not share one floor and one top;
- a gate names a piece that is not there, or `Tap2` stands without `Tap`.

When the world loads, the filling of every pattern is also checked against the blocks that stand as its station:
each texture code a drawn face takes must be one the block has (its `all` covers any), and every box of metal
must stand inside the cells of the block.

## The right-hand filling

A station whose block sets `sandStation.feedSides` is fed from either side. The filling fed from the right is a
second file, the same name with `-right`, holding its own `Metal`. It must be there for such a station.

## Surfaces

The station kind names the surfaces file in `surface`, so a filling needs none of its own. exlib's is
`exlib:casting/filling`:

```json
{
  "schema": 1,
  "regions": [
    {
      "name": "piece",
      "elements": ["Metal/Piece{n}"],
      "fill": { "value": "level", "from": 0, "rise": 1 },
      "material": "metal",
      "temperature": "temperature"
    },
    {
      "name": "feed",
      "elements": ["Metal/*"],
      "fill": { "value": "level", "from": 0, "rise": 1 },
      "material": "metal",
      "temperature": "temperature"
    }
  ]
}
```

The format is on [Helpers and Renderers](Helpers-and-Renderers#surface-files).

## The flasks

The station of a box flask in the sample, a whole file (`config/jobmachines/boxflask.json`):

```json
{
  "schema": 1,
  "machine": "sashweights:boxflask",
  "name": "sashweights:castingstation-boxflask",
  "action": "sashweights:jobmachine-boxflask-action",
  "blocks": ["sashweights:boxflask"],
  "department": "foundry",
  "work": "casting",
  "data": {
    "moulds": ["open"],
    "sand": {
      "base": "sashweights:block/boxflask/sand-base",
      "half": "sashweights:block/boxflask/sand-half",
      "item": "game:sand-*"
    },
    "surface": "exlib:casting/filling"
  }
}
```

iiex adds four flasks a pattern of another mod can be cast in. Sizes are in voxels, 16 to a block, in the north
frame with the principal cell at 0 to 16; `from` and `to` are the corners of the rammed sand as x, y, z, and half
is the top of the half-height sand.

| station | cells (x, y, z) | sand from | sand to | size (x, y, z) | half | moulds | fed from the right |
|---|---|---|---|---|---|---|---|
| `smallflask` | 1 x 1 x 1 | 2, 2, 2 | 14, 14, 14 | 12 x 12 x 12 | 8 | open | no |
| `floorflask` | 2 x 1 x 2 | 2, 2, -14 | 30, 14, 14 | 28 x 12 x 28 | 8 | open | yes |
| `pitflask` | 2 x 3 x 2 | 2, -30, -14 | 30, 14, 14 | 28 x 44 x 28 | -8 | open | yes |
| `longflask` | 2 x 1 x 5 | 2, -14, -63.6 | 30, -2, 15.6 | 28 x 12 x 79.2 | -8 | open, closed | yes |

The long flask's ends, `z` -63.6 to -62 and 14 to 15.6, hold the runners of its two pouring faces: a casting
stands within `z` -62 to 14, 76 voxels. A closed mould is parted at `y` -8.
