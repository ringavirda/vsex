# Shape tool

`exlib-shapes`, the .NET tool that renders Vintage Story shapes, blocks, items and multiblock
schematics to textured views with no game running, and the shape drawing tool (`gen`, `check`,
`show`, `answer`, `import`, `mirror`). The `exmod` CLI runs it as `exmod render`, `schematic`, `scene`, `block`,
`item`, `item-views`, `shapetool` and `asset`. It builds against the `ExlibAssets` project in `tools/assets`, the
lenient asset store and block/item catalogue shared with `exlib-verify`.

## Layout

```
ExlibShapes/            the tool: render, schematic, scene, block, item, item-views and serve
ExlibShapes.Core/       the shape model, reader and element transform, with no game or imaging dependency
ExlibShapes.Checks/     the shape checks
ExlibShapes.Generators/ the casting generator
ExlibShapes.Ops/        the gen, check, show, answer, import, mirror and asset verbs
viewer/                 the box editor's page (Vite, React, three.js), a client of the serve API
*.Tests/                the five test projects
boxedit                 builds what is stale and serves the box editor
tests/                  the tests of boxedit
```

## Asset commands

`exmod asset lang set|remove|rename` edits the language files of a mod's domain and leaves every other
character of them as it was. The languages are the `lang/*.json` files of the domain, `worldconfig-` ones
aside. `set` needs every language for a new key; on a present key it changes the languages given and lists
the others as out of date. `remove` refuses a key that the mod's JSON or handbook spells whole, and `remove`
and `rename` refuse one that a C# literal spells until `--code-seen` is given. C# is never written.
`exmod help asset` lists the options; the edits themselves are `ExlibAssets/Edits/`.

`exmod asset list|read|refs|check|set` work on the other files. `list` names each file, its kind and, for a
made one, what makes it: a shape with a row in `castings/runtime-provenance.jsonl`, a file a `defs/` file
expands to, or any other definition of a mod whose project sets `ExpandProviderDefinitions`; `set` refuses
those and lang files. `read` prints a value, or a shape element named by its path. `refs` prints what names a
file, code, job id, lang key or `shape#element`. `check` holds layouts, surfaces, jobs, job machines and defs
to their schemas in `lib/build/schemas`, and follows the references of every JSON file. `set` changes one
value by JSON pointer and refuses a change that adds a finding; taking away a name a C# literal spells needs
`--code-seen`. These commands read VintagestoryAPI from the game install.

`exmod asset box list|set|move|add|remove` edits the boxes of a layout file in sixteenths, with the box
editor's ops and refusals. A box is `x,y,z/collision/n`, `x,y,z/selection/n`, `x,y,z/particle/n` (`n` in file
order) or `x,y,z/controls/id[/n]`. It is one box in every list it stands in, so moving, setting or removing it
changes each of those entries and its particle record. `add` takes `collision`, `selection` or `control:ID`
and a `--stage A[-B]`. A change a blocktype that names the layout refuses is not written. Doors and
construction stages are listed and left to `set`.

`exmod asset element move|size|add|remove` and `exmod asset texture set|faces` change a shape, in the file's own
voxels relative to the parent. An element is named by its path from the root (`Vessel/Shell1`), or by a name one
element has. `move` shifts `from`, `to` and `rotationOrigin`; `size` sets `from` and `to` and shifts the children
back. A face whose uv is the face's size takes the new size (`--uv keep` leaves it), and one that was not is
listed `uv kept`. `add` copies the faces and flags of `--like`. `remove` is refused while a layout, surface, clip
or `selectiveElements` names the element or one below it; C# literals need `--code-seen`. Shapes the casting
generator made are refused. Overlaps, gaps and coplanar faces are not looked for.

`asset element rename FILE ELEMENT NEWNAME` and `asset element reparent FILE ELEMENT PARENT` (`/` for the root)
rewrite the element paths of layouts, surfaces, `selectiveElements` and `ignoreElements` that are the element or go
through it; a rename also renames the keys of the shape's own clips. `reparent` keeps the element where it stands and
is refused when an old or new ancestor is rotated or scaled. A layout or surface that also draws on another shape
with the same path is refused until `--with FILE` names that shape too. A wildcard that would name other elements
afterwards, and a leaf name a clip could not tell apart, are refused. C# literals need `--code-seen`; a made file is
listed `built`, not written. A shape in no mod is refused. Other mods' shapes and clips are not seen.

## Building and testing

From the root of the tree:

```sh
scripts/exmod.sh provision game -Version 1.22 -Kind client
scripts/exmod.sh build -Tests
scripts/exmod.sh test -NoBuild -Filter <expr>
python3 tools/shapes/tests/test_boxedit.py
```

The tests paint real blocks with the game's own textures, so they run against a client install
(`.game/1.22`), not a server one.

## The box editor page

`viewer/` is the page `serve --ui` serves: the textured mesh of a machine at a construction stage, its boxes by
kind, face handles that drag in whole sixteenths, add, delete, duplicate, kind and control binding, per-control
states, the compose list of a cell, and save. It holds no geometry rules; every edit is one op on the server.

Parts that replace each other share the stem of their control ids, and the plain one ends in `bare` (`y7bare`,
`y7hooped`, `y7banded`). The panel then gives the place one choice, and the mesh and the boxes are the chosen form's.

A machine that takes upgrades (the `refits` of its construction) has boxes of their own in the same layout file. To
edit those of the hollow fire's flue:

1. Run `python3 tools/shapes/boxedit --port 5190` (any free port) and open `http://127.0.0.1:5190/#/hollowfire`.
2. Leave the stage slider at the finished stage; an upgrade stands on no earlier one.
3. Under the slider is one row an upgrade, here `iiex:flue: off, mouth, hood, irons`. Press a stage. The machine is
   drawn with the upgrade built up to it, and the row says `edits go to its boxes only`.
4. Add, move, resize or delete boxes. An added box stands from the stage pressed. It takes the control the upgrade's
   other boxes in the cell belong to, unless they belong to several, that control is of a later stage, or the box
   cannot be selected.
5. For a box of the machine itself that the upgrade replaces, choose the box and set `Gone from` to the stage that takes
   it away. Nothing else of such a box can be changed here; press `off` to edit it for every state.
6. Save. The boxes are written with `stage` and `until` as `domain:refit/stage`.

A door leaf stands at every stage, so an upgrade adds none and none is gone from one. An upgrade that needs another
is offered once that one is complete, and pressing one takes off the other of its slot.

Faces, the other side of `Edit: Boxes | Faces` or the key A, shows no boxes but a square on each face of a cell that
stands against no other cell of the block: yellow where the layout lets a block be laid against that face, grey where
it does not. A click turns a square, the side panel names the cell and its faces, and Ctrl+Z and Ctrl+S act as they do
for boxes. A save writes the cell's `attachFaces`. A cell whose definition row has `allowAttach` or `attachFaces` must
have none in the layout.

A saved change of boxes or faces turns `LayoutProofGuards` red for a block with a record in
`mods/<mod>/tests/Data/layout-proof`. The guard writes no record over, so delete the block's record and write it anew:

```sh
rm mods/iiex/tests/Data/layout-proof/iiex/blocktypes/furnace/hollowfire.json
EXLIB_WRITE_GOLDENS=iiex/blocktypes/furnace/hollowfire scripts/exmod.sh test -Filter LayoutProofGuards
```

`tools/shapes/boxedit` builds the tool and the page when their sources are newer, then serves the tree it is in on
port 5180. By hand, from `tools/shapes`:

```sh
cd viewer
pnpm install --frozen-lockfile
pnpm build
pnpm test        # vitest: drag mapping, op payloads, state query
cd ..
dotnet ExlibShapes/bin/Release/net10.0/exlib-shapes.dll serve --ui viewer/dist
```

The editor also runs as a container (`compose.yaml`, port 5181, restarted by the Docker daemon) that serves the tree
it was built from. After a change to the editor, rebuild and restart it from `tools/shapes` with:

```sh
docker --context default compose up -d --build
```

The package version is the `"shapes"` value of `versions.json`.
