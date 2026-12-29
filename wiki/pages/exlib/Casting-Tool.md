# The casting tool

`exlib-shapes gen` makes the shapes of a cast part from the drawing of the part or of the machine it belongs
to: the casting, its pattern, core boxes and cores where it is cored, and the filling a sand station draws.
It reads and writes plain files and needs no game install.

## For another mod

For a mod whose casting is poured at a station read from a machine file, see [Stations](#stations):

- `gen` makes the casting, its pattern and, where it is cored, the core boxes and cores.
- `gen` makes a plain filling: the rammed sand with the impression of the casting, and the channels of the pour
  cut into it. An open pour has one tap and a runner, or two taps with a runner between them in a flask that also
  takes a closed mould; a closed pour has a sprue and a runner. Gates lead to the pieces the runner does not enter.
- `check` runs the gates over what `gen` wrote:

```sh
exlib-shapes check out/items
```

It does not finish a filling:

- A filling `gen` writes has no `Metal` group, so the station refuses a casting job that names it. Add the group by
  hand, as [Filling Shapes](Filling-Shapes) describes.
- It lays no risers. A casting that asks for one is refused.
- It takes nothing over from a filling drawn by hand, and writes none of the `-right` filling of a station fed from
  either side.

## Install

With the .NET 10 SDK:

```sh
dotnet tool install -g ExpandedLib.Shapes
```

The steps below need version 0.4.0 or later.

## The sample, step by step

The sample [BaggeBlower](https://github.com/ringavirda/vsex/tree/main/lib/samples/BaggeBlower) holds a blowing
machine's drawing and its casting files. It pours at the flasks of
[Iron Industry Expanded](https://github.com/ringavirda/vsex/tree/main/mods/iiex).
What a player does with it is on [the machine's page](/current/bbm/machines/blower/).

1. Copy the sample's folder to a place of your own, as `BaggeBlower`.
2. Unzip the Iron Industry Expanded mod file into a folder `iiex` beside it, so that `iiex/assets` exists.
3. Save this as `BaggeBlower/shapetool.json`:

```json
{
  "lint": "structural",
  "textures": {
    "cast-iron1": { "editable": "iiex:block/metal/castiron", "runtime": "iiex:block/metal/castiron", "class": "plain" },
    "cast-iron-turned1": { "editable": "iiex:block/metal/castiron-turned", "runtime": "iiex:block/metal/castiron-turned", "class": "plain" },
    "iron": { "editable": "block/metal/plate/iron", "runtime": "game:block/metal/plate/iron", "class": "plain" },
    "wood": { "editable": "block/wood/planks/generic", "runtime": "game:block/wood/planks/generic", "class": "patterned" },
    "sand": { "editable": "block/stone/sand/andesite", "runtime": "game:block/stone/sand/andesite", "class": "plain" },
    "runner": { "editable": "block/clay/vessel/sides/burned", "runtime": "game:block/clay/vessel/sides/burned", "class": "patterned" }
  },
  "roles": {
    "cast": "cast-iron1",
    "fastener": "iron",
    "finished.turn": "cast-iron-turned1",
    "finished.bore": "cast-iron-turned1",
    "finished.plane": "cast-iron-turned1",
    "finished.drill": "cast-iron-turned1",
    "finished.slot": "cast-iron-turned1",
    "finished.thread": "cast-iron-turned1",
    "pattern": "wood",
    "corebox": "wood",
    "core": "sand",
    "sand": "sand",
    "runner": "runner"
  },
  "steps": {
    "drill": { "machines": ["drillpress"], "hand": "handdrill" },
    "plane": { "machines": ["planer", "shaper"], "hand": "chipfile" },
    "slot": { "machines": ["shaper", "planer"], "hand": "chiselfile" },
    "bore": { "machines": ["boringmachine", "lathe"], "hand": "boringbar" },
    "turn": { "machines": ["lathe"] },
    "thread": { "machines": ["vice"], "hand": "chipfile" }
  },
  "stations": {}
}
```

4. In the `BaggeBlower` folder, run one command for each casting file:

```sh
exlib-shapes gen castings/barrel.json --root out --shapes assets/bbm/shapes/block --runtime out/runtime --with ../iiex
exlib-shapes gen castings/blower.json --root out --shapes assets/bbm/shapes/block --runtime out/runtime --with ../iiex
exlib-shapes gen castings/piston.json --root out --shapes assets/bbm/shapes/block --runtime out/runtime --with ../iiex
exlib-shapes gen castings/crankwheel.json --root out --shapes assets/bbm/shapes/block --runtime out/runtime --with ../iiex
```

`out/items` then holds each shape for editing, with its record beside it, and `out/runtime` holds the shapes
with the texture paths the game loads. A line is printed for each shape: its name, its kind and its file.

## What `gen` takes

| argument | meaning |
|---|---|
| `SPEC` | a machine file or a blank file |
| `--root DIR` | where the editable shapes and their records go |
| `--shapes DIR` | the folder the shape paths of the casting files are read from; the `--root` folder when left out |
| `--runtime DIR` | also write the shapes the game loads; files there are overwritten without asking |
| `--settings FILE` | the settings; `shapetool.json` of the casting file's folder or one above it when left out |
| `--domain MOD` | the mod domain of the runtime textures; the `modid` of the casting file's mod when left out |
| `--with MODDIR` | one other mod's folder, for its casting stations |

Keep a filling you drew by hand out of the `--runtime` folder. A shape under `--root` is written again only
while it is byte for byte what `gen` wrote.

The exit code is 0 when everything was made, 1 when it failed, 2 for a wrong command line and 3 when the
tool has a question.

## Casting files

A machine file names the machine's drawing and lists its castings. A casting takes `groups` of that drawing.
It can instead name a shape of its own, such as the shape of the finished item:

```json
{ "item": "cast-probe-wheel", "source": { "shape": "crankwheelblank.json", "groups": ["Hub", "Arms", "Rim"] },
  "station": "floor",
  "lie": { "x": { "axis": "-y", "offset": 31.5 }, "y": { "axis": "x", "offset": -62.5 }, "z": { "axis": "z", "offset": -12.99 } } }
```

A blank file names its shape under `form`. All these paths are read from the `--shapes` folder.

## Part records

Beside a drawing `name.json` lies its record, `name.part.json`. It gives the drawing's file name in `shape`,
the SHA-256 of its bytes in `shapeSha`, and every element of the drawing in `elements`. An element that is
metal gets a `stage`:

```json
{ "schema": 1, "shape": "pistonblank.json", "shapeSha": "65640b80...",
  "elements": { "Rim": {}, "Rim0": { "stage": "cast" } } }
```

| stage | meaning |
|---|---|
| `cast` | part of the casting |
| `worked` | fitted or finished after casting |
| `fastener` | a bolt, nut or rivet |

The tool asks about each element that has no stage, and makes nothing from a casting with such an element until
the record gives it one. Write the stage in the record, or let `answer` write it, with the drawing, the element and
the stage, and the `--with` of the `gen` run:

```sh
exlib-shapes answer pistonblank.json Rim0 cast --spec castings/piston.json --with ../iiex --root out --shapes assets/bbm/shapes/block
```

`answer --spec` takes any question `gen` prints the same way. When the drawing changes, the record's `shapeSha` no longer matches and the tool says so, with the new value.

## Stations

A casting file names a station. The tool takes it from `stations` in `shapetool.json`, and else from the
casting stations of your mod or of the `--with` mod. These are the machines of `config/jobmachines` whose `work` is
`casting`, as [A casting station kind](Extending-Processes#a-casting-station-kind) declares them; a station's code
is the machine's `machine` key less the domain.

Your mod is searched before the `--with` mod. Within a mod the machine whose code is the name is taken first, and
else the one whose code is the name followed by `flask`, so `floor` is `iiex:floorflask`.

A station read from a machine has no inlet and no drop. `check` then leaves out the gates of the pour, and
`pieces`, and prints `SKIP <gate>: station 'floor' has no inlet and no drop` for each. A skipped gate is not
counted as a pass and does not change the exit code; the last line gives the number skipped.

From a station's sand shapes come the sand volume, the floor and, for a station that takes a closed mould, the
parting. The rest has fixed values, in voxels:

| value | used |
|---|---|
| margin | 1 |
| runner depth, gate width | 1, 1 |
| taps | 2 x 2 at x 7 to 9, against both ends of the sand, 2 deep |
| sprue | 2 x 2, 4 short of the south end |
| head | 1.5 high, on a station with no closed mould whose sand lies below its cell |
| risers | none |
| ladle units a voxel | 2.5 |

A station of the same name in `shapetool.json` replaces all of it.
