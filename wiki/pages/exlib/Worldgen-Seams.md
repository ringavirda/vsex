# Worldgen Seams

Vintage Story places ore as discs: a flat sheet at one height, or at a fixed fraction of the terrain
height. A sheet cannot slope, so it cannot crop out at one end and lie deep at the other, which is
how a coal seam or an ironstone bed lies in real ground. exlib adds a deposit generator, `exlib-seam`,
that places an inclined, layered body. A mod uses it by shipping a deposit file. There is no C# to
write and no reference to this library; the mod only lists exlib as a dependency so the generator is
registered before the deposit files are read.

## Joining

Put a deposit file in your mod's `assets/<domain>/worldgen/seams/` and name the generator in it. The
file is a vanilla deposit file in form, but vanilla's deposit pass never reads that folder: exlib places
seams in a pass of its own, after vanilla's deposits. Everything that is not a vanilla variant field goes
under `attributes`.

```json
[
  {
    "code": "ironstone",
    "handbookPageCode": "block-iiex:ore-ironstone",
    "generator": "exlib-seam",
    "triesPerChunk": 0.0076,
    "scaleWithWorldheight": false,
    "withOreMap": true,
    "oreMapScale": 2,
    "oreMapContrast": 1,
    "oreMapSub": -50,
    "attributes": {
      "inBlock": { "code": "game:rock-*", "name": "rock",
                   "allowedVariants": ["claystone", "shale", "sandstone", "conglomerate"] },
      "footprint": {
        "run": { "dist": "uniform", "avg": 160, "var": 0 },
        "strike": { "dist": "uniform", "avg": 96, "var": 0 },
        "exponent": 4, "taperFull": 0.6, "taperZero": 1.0
      },
      "dip": { "dist": "uniform", "avg": 0.3, "var": 0 },
      "anchor": "sealevel",
      "yCropRel": { "dist": "uniform", "avg": 1.115, "var": 0.065 },
      "minCover": 0,
      "propickDepth": 48,
      "layers": [
        { "block": "iiex:seamore-ironstone", "offset": 0,
          "thickness": { "dist": "uniform", "avg": 3, "var": 1 },
          "surfaceBlock": "iiex:looseore-ironstone-free", "surfaceBlockChance": 0.08, "propick": true,
          "outcrop": { "block": "game:ore-{grade}-limonite-{rock}", "grades": ["poor", "medium"],
                       "depth": { "dist": "uniform", "avg": 3, "var": 0 } } }
      ],
      "worldScale": { "code": "iiexBulkOre", "values": { "off": 0, "sparse": 0.5, "normal": 1, "rich": 2 } }
    }
  }
]
```

The variant fields outside `attributes` (`triesPerChunk`, the ore map fields, `handbookPageCode`,
`addHandbookAttributes`) keep their vanilla meaning. The generator reads `attributes` strictly: a
member it does not know is logged as an error and the deposit does not spawn, so a typo shows in the
log and not as a missing seam. A deposit with no `inBlock`, no footprint `run` or `strike`, or no
layer is refused the same way.

## How a body lies

A body is a superellipse in plan, `run` blocks long down the dip and `strike` blocks across it, turned
to a random dip direction. Its base is a tilted plane that drops `dip` blocks for each block of run
down the dip. Each layer is laid on that plane, upward from the layer below it, and a layer block is
placed only where the host rock at that height is one `inBlock` allows and only at or below the rock
surface. The ground therefore cuts the layers' updip ends, and the line where a layer meets the ground
is its outcrop.

All of a body's values are drawn once per body, so a body is the same from whichever chunk generates
it. `run` and `strike` are cut to 640 blocks, a longer value with a warning in the log. exlib's
seam pass scans a chunk range of its own, the half diagonal of the longest body in chunks and never
below three, with its own random from the world seed, so a seam draws nothing from vanilla's
deposits and vanilla's range stays at three chunks. The pass runs in the vegetation pass, after
vanilla's rivulets and before its sunlight, so every vanilla pass that reads a column's blocks
(underground structures, ponds, rivulets) has run before a seam block is laid, and vanilla picks
every site and block as it would without the seams.

## Attributes

A number given as `{ "dist", "avg", "var" }` is a vanilla distribution: `avg` the middle, `var` the
spread, `dist` its shape (`uniform` for a spread evenly about `avg`).

| Name | Unit | Default | Meaning |
|---|---|---|---|
| `inBlock` | block code | required | The host rock the layers replace. `code` is a wildcard, `name` the placeholder its match fills in layer block codes, `allowedVariants` the matches that host the body. |
| `footprint.run` | blocks | required | Whole length along the dip, at most 640. |
| `footprint.strike` | blocks | required | Whole length along the strike, at most 640. |
| `footprint.exponent` | number | 2 | Superellipse exponent; 2 is an ellipse, larger is squarer. |
| `footprint.taperFull` | 0 to 1 | 0.4 | Normalised distance from the centre inside which the layers keep their full thickness. |
| `footprint.taperZero` | 0 to 1 | 0.9 | Normalised distance at which the thickness reaches nothing. |
| `dip` | blocks per block | 0 | Drop per block of run down the dip. 0 lies flat. |
| `roll` | object | none | Slow waves in the base height; see Roll and swell. |
| `swell` | object | none | Slow waves in the thickness of every layer; see Roll and swell. |
| `anchor` | `sealevel` or `surface` | `sealevel` | What the base height is measured from. |
| `yCropRel` | fraction of sea level | 1 | Anchor `sealevel`: the base height at the updip end. |
| `depth` | blocks | 0 | Anchor `surface`: blocks below the terrain surface of each column. |
| `minCover` | blocks | 0 | Rock kept above every layer block; 0 lets the body crop out. |
| `propickDepth` | blocks | 48 | How far below the pick the prospecting reading looks. |
| `withLastLayerBlockCallback` | bool | false | Runs the lowest block of each column through the block's own placement callback. |
| `worldScale` | object | none | A world creation setting that scales the tries; see World scale. |
| `formerCode` | deposit code | none | The `code` the deposit had before it was renamed; see Renaming a seam. |
| `provinceChance` | table | none | Chance 0 to 1 that a body is kept, by geologic province code. A province not listed keeps its bodies. |
| `layers` | list | required | The beds, bottom first. |

Each layer:

| Name | Unit | Default | Meaning |
|---|---|---|---|
| `block` | block code | required | The block placed; `{rock}` (the `inBlock` `name`) is filled from the host. A layer whose block does not exist for a host leaves that rock in place, with one warning in the log. |
| `offset` | blocks | 0 | Host rock left between this layer's base and the top of the layer below, or the base plane for the first layer. |
| `thickness` | blocks | 1 | Blocks across the bed. |
| `surfaceBlock` | block code | none | A loose sign block set in the free cell above the column's terrain height when the block there is solid on top, so it never replaces a block. |
| `surfaceBlockChance` | 0 to 1 | 0 | Scales the chance of a sign; it falls to nothing as the layer lies deeper below the ground. |
| `propick` | bool | true | Whether the layer counts in the prospecting pick's quantity. A floor of fire clay sets it false. |
| `outcrop` | object | none | The weathered strip, below. |

## Roll and swell

Without them a body is a tilted plane with layers of one thickness. `roll` and `swell` each take an
`amplitude` and a `wavelength` in blocks (default 100); an amplitude of 0, or no object, leaves the body as
it was.

| Name | Unit | Meaning |
|---|---|---|
| `roll.amplitude` | blocks | Peak of a smooth noise added to the base height, so the sheet rises and falls by up to this much about its plane. |
| `swell.amplitude` | 0 to 1 | Peak share of the thickness the noise adds or takes away: 0.5 makes a 3-block bed 1.5 to 4.5 along its length. A layer of at least 1 block never drops under 1. |
| `roll.wavelength`, `swell.wavelength` | blocks | Distance between the noise's lattice points, about the length of one rise and fall. |

Both noises are a function of the body's seed and the world column, never of the chunk being generated,
so every chunk that meets a body reads the same height and thickness and a body does not tear at a
chunk border. The `dip`, `run` and `strike` distributions vary a body from its neighbours: a `var` above 0
draws each body's value once.

## World scale

`worldScale` names a world creation setting by `code` and gives a multiplier for each of its values.
exlib multiplies the deposit's `triesPerChunk` by the multiplier of the value the world was created
with, so a mod declares the setting in its own mod info and writes the multipliers into the file; it
runs no code. A value the table does not list counts as 1 and is logged. A multiplier of 0 places
nothing, and the prospecting pick then reads nothing for the deposit. Vanilla's own deposit spawn rate
still applies on top.

## Renaming a seam

A map region saves each seam's ore map under the deposit's `code`, so a renamed seam finds no map in
the regions of an existing world. Give the old code as `formerCode`: where a region has a map under it
and none under the new code, the map is read under the new one, for chunks made later and for the
prospecting pick. New regions draw their ore map noise from the former code, so the map runs on across
the old regions' borders, and readings an ore map saved under it keep their handbook link. Keep the
game-domain `ore-<formerCode>` lang key for those readings.

## The outcrop strip

Where a layer with an `outcrop` meets the ground, its first blocks are written as the `outcrop` block
instead of the layer block. `block` takes `{grade}` and `{rock}`; the body picks one of `grades` once,
and the rock is the host. `hosts` lists the
rocks that have the strip; in any other host the layer block stands, and without the list every host has
it. The strip runs `depth` blocks down the layer, scaled by the climate at the
body's centre: hotter and drier ground weathers deeper, cold wet ground gives a thin strip or none,
from nothing up to 5/3 of `depth`. A body that never meets the ground has no strip.

## What the prospecting pick reads

Vanilla measures how much of the column near the pick lies in the deposit's height band, which for a
tilted body measures the host rock and not the seam. The seam generator instead reads the ore map
factor times the share of the `propickDepth` blocks below the pick that are host rock, so the word
tracks the chance of a body under the probe. The ppt figure is that factor times the expected seam
blocks per chunk column, counting only layers with `propick` true. Where a world scale of 0 places
nothing, the deposit is not mentioned.

## Province chance

With `provinceChance`, a body is kept or dropped by the geologic province at its centre. The same body
gets the same answer from every chunk that generates it. The table gives each province's keep chance:
`{ "<province code>": 1, "<other code>": 0.33 }` keeps every body in the first and a third in the second.
