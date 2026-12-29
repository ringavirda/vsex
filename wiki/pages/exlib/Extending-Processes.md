# Extending Processes

The machines in Iron Industry Expanded and Steel Industry Expanded do not know what they make. A
shear knows how to crop a piece of stock into shorter pieces, and a rolling mill knows how to thin a
bar a gauge at a time, but neither names a single product in its C#. What a machine can turn out is
read at world load from a catalogue, and a catalogue is a table any mod can add rows to.

That matters the moment you want your own metal worked by someone else's machine. A machine that
named its outputs in code could only learn about your bronze by being edited: you fork the mod, or
you ship a second machine that does the same job for your own items. Neither survives the other
mod's next release.

exlib does the reading for those machines. At world load it reads every mod's files under one asset
path, merges them into one registry - an in-memory table the game holds for the session - and names
every clash in the log instead of resolving it silently. A product you declare can even have its
item built for you, in your own domain: the part of an asset code before the colon, which is your
mod id.

So extending a machine is one JSON file in your own `assets/` tree. No reference to this library, no
patch against another mod, no C#. The catalogue machinery belongs to exlib rather than to those
mods, so a machine of your own can own a catalogue on the same terms; the last sections show that.

Samples: [SashWeights](https://github.com/ringavirda/vsex/tree/main/lib/samples/SashWeights)
declares a casting station and pattern in JSON, and
[WasherPunch](https://github.com/ringavirda/vsex/tree/main/lib/samples/WasherPunch) holds a press
working job files and a drilling machine taking jobs from JSON and from C#.

> **Tooling carries its own spec. The machine reads it and names no product.**

## The two shapes

A machine's catalogue takes one of two shapes, and the process decides which. A machine that takes a
piece, does one job to it and hands back a product reads job files. A machine that walks a piece
down a ladder of states, each state the input to the next, reads a process route.

| Shape | Means | Machines |
|---|---|---|
| **Terminal** | one input, one job, one output - x a count | the shear and the fastener benches, which read [job files](Production-Machines) |
| **Sequence** | a ladder the work walks, carrying state between steps | the rolling mill, which reads process routes |

The count is what keeps a terminal job from being a plain one-to-one recipe. The shear crops one rod
into four rods, so a job that could name only one output could not express the crop table at all.

Both shapes are merged catalogues. Your file and the family's land in the same registry, so adding a
machine and adding a stock family cost the same - neither is a patch against the other.

---

## Terminal: job files

A job says what one machine turns an input into. Drop a file at
`assets/<yourdomain>/config/jobs/<anything>.json`, one job a file; the folders below that path are yours
to name. The shear and the fastener benches read the `strokes` work:

```json
{
  "schema": 1,
  "id": "yourmod:shear/bronzestrip-bronzerivet",
  "machine": "iiex:shear",
  "inputs": [{ "type": "item", "code": "yourmod:bronzestrip" }],
  "outputs": [{ "type": "item", "code": "yourmod:bronzerivet", "quantity": 6 }]
}
```

The fields every job shares, what a fault logs and the keys of `strokes` are under
[Jobs](Production-Machines#jobs). A file still under `config/processjobs/` is not read, and each one logs an
error that names this page, as does each item type that still carries a `machinejob` attribute.

### A staged job crops; a whole-item job converts

Whether the job's `work` has a `stage` decides what the shear does to the input. Leave it out and the job
takes a finished item and turns it into another one. Name a `stage`, with its `family`, and the job takes a
piece part way through a rolling mill's ladder - stock at a particular gauge, on a particular branch - and
crops pieces off it while the input itself survives:

```json
{
  "schema": 1,
  "id": "yourmod:shear/bronzebar-bronzerod",
  "machine": "iiex:shear",
  "inputs": [{ "type": "item", "code": "yourmod:bronzebar" }],
  "outputs": [{ "type": "item", "code": "yourmod:bronzerod", "quantity": 4 }],
  "work": { "stage": 2.0, "family": "grooved" }
}
```

| Job | The input | The output's `quantity` reads as |
|---|---|---|
| **staged** (`stage` present) | **survives**, still stock at the same gauge, with one more crop tallied against it | the whole piece's yield |
| **whole-item** (no `stage`) | **consumed** | what one conversion produces |

Your `quantity` is your number and nothing checks it against geometry. What a piece divides into is a
design choice, not something exlib can calculate for you. Two things follow from that, and both
matter before you pick a number:

- **The count stays live.** The piece tallies crops *taken*, so raising a `quantity` from 4 to 6 gives
  every piece already in a player's world the two extra crops rather than stranding it on the old
  number.
- **A part-worked piece cannot re-enter a sequence.** Crop a bar twice and the rolling mill refuses
  it until it is cut out. The tally is against *that stage's* count, so a part piece carried to the
  next stage would be worth the next stage's whole count again. Finish the cut, then roll the pieces
  on.

---

## Sequence: a process route

A route is one stock family's ladder: every gauge a piece of it can be worked to, and which tooling
takes it there. A stock family is the piece itself, `bronzebar` and every state it passes through on
the way to a plate or a rod, rather than the item codes along the way. Drop a file at
`assets/<yourdomain>/config/processroutes/<anything>.json`.

```json
{
  "schema": 1,
  "family": "bronzebar",
  "shape": "yourmod:item/bronze-bar",
  "stages": [
    { "thickness": 2.50, "element": "Grooved250",  "acceptedBy": ["grooved", "flat"] },
    { "thickness": 2.00, "element": "Grooved200",  "acceptedBy": ["grooved"], "code": "yourmod:bronzerod" }
  ]
}
```

`family` is the name the registry merges on. `shape` is the shape file the stages are drawn from.
Each entry in `stages` is one state a piece can be in: `thickness` is its gauge in block-space
units, `element` names the element of that shape file that draws it, and `acceptedBy` lists the
machine families that take it - the tooling a machine can be fitted with, such as grooved or flat
rolls.

`code` present means a stopping point: the piece can be claimed at that gauge, and an item is
generated for it. `code` absent means a render-only intermediate, the same piece at a different
gauge, drawn from the stack's own thickness. One field drives the item catalogue, the machine's
stopping points and the held-item appearance together.

`acceptedBy` is what makes the ladder a graph rather than a line. A stage several families accept is
a fork: the same piece at the same gauge continues one way on grooved rolls and another on flat
ones. That is the mill's whole point, and a line could not express it.

Declare one rung per gap, not one per pass. A gap does cost two trips - in, turned, and back - but
the mill lands the half-step between them by arithmetic, and you do not declare it.
`3.00 -> 2.75 -> 2.50` is the *walk*; `2.50` is the *rung*. Declare the half-steps and the mill will
offer them as gaps of their own, which is a barrel with twice the grooves you meant.

A gauge no rung names is drawn by scaling the family's base shape, so an undeclared half-step still
looks part-worked in the hand.

### Why `config/` and not an item attribute

An itemtype is the JSON declaration the game builds an item from, and the obvious home for a ladder
would be an attribute on the family's own itemtype. It cannot live there. Items are generated from
stopping points, and that has to happen before the game builds itemtypes: you cannot build an
itemtype from data that lives on an itemtype. A file under `config/` is read in time; an attribute
is not.

One consequence follows. A JSON patch - the game's own mechanism for editing another mod's
JSON at load - lands after generation has run, so patching the family's catalogue adds a route but
no item to go with it. To add a stopping point, ship your own file; the merge puts it in the same
family.

The same caveat applies to metals. A JSON patch to `config/metals/` does reach `MetalRegistry` at
`AssetsFinalize`, the load phase that runs once every mod's assets are read and patched, but it
emits no item family: generation (`MetalFamilyEmitter`) runs at `AssetsLoaded` 0.04, before the
patcher. Ship your own `config/metals/` file instead.

---

## What gets built for you

A stage naming a `code` becomes an itemtype automatically, so for most routes the catalogue file is
the only thing you ship.

- The item belongs to your domain, not the framework's: the owning domain is read off the code you
  declared.
- Everything else has a default. A sparse declaration still yields an item that loads and is
  reachable: the family's shape drawn at the stage's `element`, a stack size, a creative-tab entry.
- `"generate": false` says the code already exists. The stage is wired to that item and nothing is
  built - what you want when the route ends at an item you declared yourself.
- The `game:` domain is never built into. Pointing a stage at a vanilla item such as `game:rod-iron`
  wires it up and generates nothing; declare `"generate": false` anyway to say so deliberately and
  keep the line out of the log.

Lang keys are the one part that is not automatic. A lang key is the display name the game looks up
for an item, and an item with no `item-<code>` entry in your `lang/en.json` shows its raw code in
the tooltip instead of a name. Ship your own strings.

A generated code is save data. Once an item exists in someone's world, the rule that produced its
code is frozen for as long as that save lives. That is why you state the code yourself and exlib
never computes one from the family and the gauge.

### Renames are declared, not detected

```json
{ "code": "yourmod:nailplate", "formerCodes": ["yourmod:oldnailplate"] }
```

Rename a stopping point and every stack of the old item already in a player's world points at a code
nothing declares any more. exlib sees only the current catalogue, so a code that vanished and one
that appeared are indistinguishable from a rename unless you say so. Declare the old code in
`formerCodes` and the stacks are rewritten to the new one at server start, with no migration of your
own to write - see [Migrations and Healing](Migrations-and-Healing).

---

## Shapes: both conventions work

`element` is optional, and both ways of writing a stage's model are supported.

A shape file is what the game draws the item from, and the parts inside it are named elements. With
`element` present, the stage is one element of a shared family shape file. That is right for a
progression: thickness falls and length grows across the elements, and a reader can check the whole
relationship at a glance in one file. With `element` absent, the whole shape file is the stage,
which is right for a finished product with a model of its own.

Drawing one element of a file means naming it in `selectiveElements`, and the engine matches those
names by a per-segment prefix rule rather than exactly. Naming an ancestor keeps more than you
intended, and naming an element exactly drops its children. The generated item writes your
`element` as `element/*`, the element with its children, so a stage names the bare element. Flat,
distinctly-named top-level elements are safe.

By convention an element drawn off the shared origin is not a stage. It is another machine's output,
and it belongs in that machine's registry.

---

## Casting, moulds and stock

Three catalogues in the industry layer (`ExpandedLib.Industry`, the separate `exlib.industry.dll`) open
sand casting, tool moulds and the mill's stock to another mod. They follow the same rules as the job
table: a file in any domain, a `schema` of 1, unknown keys reported, and **the first declaration of a
code stands** while a different redeclaration is reported in the log. Codes are strings
shared across mods, so a pattern in your domain can be cast at a station another mod declared; a station's
code carries its domain, such as `yourmod:boxflask`. Every
registry has a `Contributors` for C#, as described under the next sections.

### A casting station kind

A casting station is a machine of the [job work](Production-Machines) `casting`: a `config/jobmachines/*.json`
file in any domain, whose key with its domain is the station's code. This is the SashWeights sample's
`boxflask`:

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

`moulds` lists `open` and `closed` and is `["open"]` when absent; `sand` names the two shapes a rammed cell shows
and, in `item`, the moulding sand the station is rammed with; `item` is required and a wildcard such as
`game:sand-*` names a family. `surface` is required too: the surfaces file the metal of the station's fillings is
drawn by; `exlib:casting/filling` is the one exlib ships. `name` is the lang key of the station as a sentence
names it (the form that follows "in the"), and the first of `blocks` is the code wildcard of the blocks that
stand as the station. The `config/castingstations` files are not read.

A station from C# is a machine of the same work, declared with `JobRegistry.DefineMachine` from a
`JobRegistry.Contributors` entry. `CastingWork.Stations` lists the stations and `CastingWork.TryStation` looks one up
by its code.

### A station block

The block a player rams, presses and pours into is `BlockSandStation`, and an
open station needs no C#: the block names the station's code in `sandStation.station` (a word without a domain
that no station declares means iiex's) and carries a molten cell for the
cavity. This is the SashWeights sample's `boxflask.json`, a plank box one block wide:

```json
{
  "code": "boxflask",
  "class": "exlib.BlockSandStation",
  "entityClass": "exlib.BlockEntitySandStation",
  "shape": { "base": "sashweights:block/boxflask/shell" },
  "drawtype": "json",
  "textures": {
    "planks": { "base": "game:block/wood/planks/oak1" },
    "sand": { "base": "game:block/stone/sand/andesite" }
  },
  "attributes": {
    "sandStation": { "station": "sashweights:boxflask" }
  },
  "behaviors": [{ "name": "MoltenBurn" }],
  "entityBehaviors": [
    { "name": "exlib.BEBehaviorMoltenCell", "properties": { "capacity": 60 } }
  ],
  "selectionbox": { "x1": 0, "y1": 0, "z1": 0, "x2": 1, "y2": 0.375, "z2": 1 },
  "collisionbox": { "x1": 0, "y1": 0, "z1": 0, "x2": 1, "y2": 0.375, "z2": 1 }
}
```

`capacity` is the cavity's units: the pattern's pieces times the units each piece holds. The player rams the
box with the kind's sand (right-click with `sand.item`), presses the pattern into it once per piece, pours
metal in from a crucible or a launder, and an empty hand shakes the cooled casting out. The station never refuses a
metal; the pattern's `metals` and `minPourTemp` decide what comes out. The block's `textures` name every texture the pressed
filling uses, here `sand`; a missing one is reported at load as `invalid filling`.

Two optional block attributes refine it. `sandStation.cup` is a box in voxels, `[x1, y1, z1, x2, y2, z2]` facing
north, that a carried pour lands in; on an open mould it may also start on any pressed piece. A `side` variant on the
block puts a launder on the opposite face; without one the station takes no launder feed.

A filling's top-level elements named `Tap...` are the taps of the first launder face, and `Tap2...` those of the
second, drawn only while a molten cell stands across that face. A launder's metal runs over them, and on a block
without `sandStation.cup` a carried pour lands in one of them, between its foot and the station's rim, or on a
pressed piece of an open mould; a filling that draws none takes a pour anywhere on the block.

A pattern whose entry names a `core` takes one dry core in each piece before the metal comes: right-click the
station with it. A core is an item with the attribute `sandcore`, `"dry"` or `"green"`; a green core is refused,
and so is one of another code than the pattern's.

A station of more than one block lists its other cells in `fillerOffsets`, offsets from its principal facing
north, or in a layout. Every cell takes the clicks and shows the help. With `sandStation.feedSides` a canal may
stand at either of two cells of the launder face: the principal must then be the left one seen from the canal,
and the cell to its right one of the station's own.

```json
"attributes": {
  "sandStation": { "station": "openflask", "feedSides": true },
  "fillerOffsets": [ { "x": 1, "y": 0, "z": 0 }, { "x": 0, "y": 0, "z": -1 }, { "x": 1, "y": 0, "z": -1 } ]
}
```

A station broken while its metal is liquid spills it at the lowest course of its cells. The metal lies as a puddle
when a loaded mod has a puddle block, as Iron Industry Expanded does, and is lost otherwise.

A station that acts on its own, such as a flask with a cope that lifts, is C#: derive `BlockEntitySandStation` and
override the members that mark each step, such as `OnStationInteract` for a verb of your own,
`IntakeAllowed`, `OnMetalMoved` and `OnShakenOut`. A block class over `BlockSandStation` gives its help lines lang
keys of its own by `HelpFamily`. A block naming a kind that no mod registered, or one without
the molten cell, is reported at load as `invalid sand station block`.

### A station a diagram lays in a pit

In Iron Industry Expanded a diagram aimed at a dug pit places a station there and takes its first sand from the
off hand. A block is offered this way by naming a `pit`:

```json
"attributes": {
  "pit": { "diagram": "iiex:diagram-molten-smallflask", "sand": 2, "name": "yourmod:pit-longbox" }
}
```

`diagram` is the full code of the diagram item held in the main hand, one of iiex's or your own of class
`iiex.ItemDiagram`. `sand` is the number of `game:sand-*` blocks the click pays, at least 1. A pit without
either is left out and the log names the block. `name` is optional: the lang key
of the form as a sentence names it. Without it the form takes the name of the kind in `sandStation.station`, and
without a registered kind the block's own name. The block derives from `BlockFilledMegastructure`, and the pit is
its own footprint: the lowest layer of its cells is the floor, and the depth is the number of layers from there
up that hold the same cells. Side variants count once. Of two blocks that name the same diagram and a pit of the
same width, length and depth, the first by block code stands and the log warns of both.

A `BlockSandStation` with a `pit` keeps to it. It is placed only where every cell has solid ground under it and a
solid block along each outer side, or a molten canal at a launder face; and it breaks when the pit opens. A refused
site is its `SiteRefusal`, `exlib-sandstation-badpit`, which a block class over it may override with its own code.
What it gives back when broken or blown up depends on how it was placed. `FirstSand` records the kind of sand a
diagram click paid on the block's `ExRightClickConstructable`: a station with that record drops no block of itself,
and the sand comes back at the salvage ratio. A station with no record, placed by hand or from a block that has no
such behaviour, drops itself. While that construction is not complete the station takes no moulding sand.

### A pit flask of four cells

The SashWeights sample's second station, `pitbox`, is a flask of 2 x 2 cells with a pit and a cored pattern, in
JSON alone. The block, `blocktypes/pitbox.json`:

```json
"class": "exlib.BlockSandStation",
"entityClass": "exlib.BlockEntitySandStation",
"attributes": {
  "sandStation": { "station": "pitbox" },
  "fillerOffsets": [ { "x": 1, "y": 0, "z": 0 }, { "x": 0, "y": 0, "z": -1 }, { "x": 1, "y": 0, "z": -1 } ],
  "pit": { "diagram": "iiex:diagram-molten-sandbed", "sand": 2 }
},
"entityBehaviors": [
  { "name": "exlib.BEBehaviorMoltenCell", "properties": { "capacity": 120 } },
  { "name": "ExRightClickConstructable", "properties": {
    "stages": [ { "name": "sand", "requireStacks": [
      { "type": "block", "code": "game:sand-*", "quantity": 2, "name": "sashweights:ingredient-sand",
        "allowedVariants": [ "andesite", "granite", "basalt" ], "storeWildCard": "rock" } ] } ],
    "placedKeys": [ "rock" ] } }
]
```

The sample makes it on the grid from four planks. It stands only in a hole 2 x 2 and one deep. Placed by hand
and broken it gives back the flask; laid by the diagram it gives back the two sand blocks instead. `allowedVariants` is cut short here; the file lists every rock. `diagram`
names Iron Industry Expanded's sand bed diagram, read as the section above says. The one construction stage is what placing pays,
so the station takes moulding sand at once. The shell and the fillings are drawn from the principal's cell, so
they run from 0 to 32 voxels east and from 16 to -16 north.

The pattern, `itemtypes/pattern-eyeweight.json`, names the station and the core:

```json
"stations": [
  { "size": "pitbox", "shape": "sashweights:block/pitbox/impression-sashweight",
    "pieces": 8, "fill": "rows", "core": "sashweights:core-sashweight" }
]
```

The core, `itemtypes/core-sashweight.json`, is an item with `"attributes": { "sandcore": "dry" }`. The filling's
`Metal` group holds `Piece1` to `Piece8`, and `capacity` is eight pieces of 15 units.

### A pattern for a station

A pattern is any item that a casting job names in `needs.tool`; its code and domain do not matter. A block is no
pattern: no station takes it. Each job casts one pattern at one station, so a pattern taken by two stations has two
jobs. This one is cast at `iiex:smallflask`, a station declared by another mod, from a domain of its own:

```json
{
  "schema": 1,
  "id": "yourmod:smallflask/latchpin",
  "machine": "iiex:smallflask",
  "inputs": [{ "type": "metal", "code": "castiron", "quantity": 10 }],
  "outputs": [{ "type": "item", "code": "yourmod:latchpin", "quantity": 2 }],
  "needs": { "tool": "yourmod:pattern-latchpin" },
  "show": { "filling": "yourmod:block/smallflask/impression-latchpin" },
  "work": { "metals": ["game:ingot-iron"], "fill": "chain" }
}
```

The keys of the job and of its `work` are on [Production-Machines](Production-Machines). `work.metals` is optional:
the item codes of the molten metals that cast the piece, each with its domain and no wildcards. A cast of any other
metal shakes out as that metal's own bits; players within 8 blocks are warned once as it first enters, and the block
info says the same. Without it any metal casts.

iiex writes the process text of a casting at its own flasks from the job; a casting at another station has none.

A `mold` attribute casts nothing. The load reports
`<item code>: the mold attribute casts nothing, write a casting job, see Extending-Processes (A pattern for a station)`
for every item that carries one, whether or not a job names it. To convert such a pattern, write one job for each entry
of `mold.stations`:

| in `mold` | in the job |
|---|---|
| `stations[].size` | `machine`, the station's full code, such as `iiex:smallflask` |
| `stations[].pieces` | `outputs[0].quantity` |
| `units` times `pieces` | `inputs[0].quantity`, with `inputs[0].code` the metal's key, such as `castiron` |
| `output.type`, `output.code` | `outputs[0].type`, `outputs[0].code` |
| `minPourTemp` | `needs.temperature`; 0, or absent, for none |
| `metals` | `work.metals` |
| `stations[].shape` | `show.filling` |
| `stations[].mould`, `fill`, `core`, `share`, `exposure`, `right` | `work` |

`shape` is the filling: the rammed sand with the impression in it. The metal is drawn in the same file, as boxes
under a top-level group named `Metal`:

```json
{
  "name": "Metal",
  "from": [0, 0, 0],
  "to": [0, 0, 0],
  "children": [
    { "name": "Piece1", "from": [3, 2, 5], "to": [4, 3, 11] },
    { "name": "Piece2", "from": [8, 2, 5], "to": [9, 3, 11] }
  ]
}
```

`Piece<n>` is the cavity of the n-th piece in pressing order. Another box of the same piece is an element of its own
with a letter behind the name, `Piece1_b`, so a casting of three bars is one piece of three boxes: `pieces`, the units
it holds and the item it gives are those of one. The station draws every box of each pressed piece and the metal rises
in all of them at once. All pieces of a filling have one floor and one top.

`Tap`, `Tap2`, `Runner<k>`, `Gate<k>Into<n>`, `Sprue` and `Riser<k>` are the cuts the metal runs through beside the
pieces, each from the cut's floor to the sand's top; a gate names the piece it runs into. The station draws metal in
them from the first pour to the shake-out, at the casting's temperature: first on the way to the piece that fills, then
in the other runners while the first piece fills, each gate with its piece, all at one height that rises with the metal
in the pieces. They hold no units. A launder face
no canal has fed draws nothing in its tap and runners. Under a cope only the pouring box, the sprue and the risers are drawn. With no cuts
metal is drawn in the pieces and, while it is poured, at the station's own inlet.

The boxes stand unturned, have no children and need no faces: the game never draws the group itself.

On a station with `feedSides` the filling has a twin, the same file name with `-right` behind it, for a canal at the
right cell, with a `Metal` group of its own. The job's `work.right` gives what else changes there: any of `pieces`,
`fill`, `share` and `exposure`. What it leaves out stays as the job has it.

A pattern holds no boxes: the `Metal` group of the filling holds them. `fill` is `chain`, `pairs` or `rows` (an even
piece count), `mould` is `open` unless the station takes `closed`, and `share` is the units of head metal returned as
scrap. A job at a machine no mod declares, a mould the station does not take or metal that cannot be read is reported
as the jobs load, with the file, and the job casts nothing.

### A diagram on the drawing table

The drawing table of Iron Industry Expanded lists every diagram item under a trade. An add-on puts its diagram under
a trade of its own with a `design` attribute on the item:

```json
"attributes": { "design": { "trade": "yourmod:name" } }
```

The trade takes its name from the lang key `yourmod:diagramtrade-name`, and its insignia from a 5 x 5 texture at
`assets/yourmod/textures/gui/diagram/insignia/trade/name.png`. Without the texture the place of the insignia stays
empty.

### An oversize mould

An oversize tool mould says so on its block, or its `tooltype` variant is listed in
`config/moldfits/*.json`:

```json
{ "schema": 1, "oversize": ["anvilbody"] }
```

The block attribute decides first: `"moldFit": "oversize"` or `"moldFit": "small"` on the block's
`attributes` overrides any listing. Lists from every file and contributor are joined. `MoldFits.IsOversize`
and `MoldFits.IsSmall` answer for any block. Iron Industry Expanded lists `anvil` and `helvehammer`; its canal
tap takes an oversize mould, and its clay heat gate judges a small one. From C#:

```csharp
MoldFitRegistry.Contributors.Register(api =>
    MoldFitRegistry.Shared.Contribute(new MoldFitSet(MoldFitSet.CurrentSchema, ["anvilbody"])));
```

### A stock form

`config/stockforms/*.json` declares the forms a roll set's `accepts` names and the feedstock the mill
deck converts. A form needs four numbers above zero: the shape's width, thickness and length in
voxels and the widest it spreads. `spreadExponent` is the share of the reduction that goes sideways (the
width at a gauge is `w0 * (t0/t)^e`), 0 or more, 0 when absent. The file is schema 1
(`build/schemas/stockforms.1.json` in the package). A file may open with `dependsOn`, a list of
`{ "modid": "x", "invert": false }`: it is skipped unless every `modid` named is loaded, and `invert` asks for
the mod's absence, as in a vanilla patch.

```json
{
  "schema": 1,
  "forms": [
    {
      "name": "bronzebar",
      "baseWidth": 4,
      "baseThickness": 2,
      "maxWidth": 12,
      "baseLength": 20,
      "spreadExponent": 0.5,
      "shape": "yourmod:item/bronzebar",
      "baseElement": "bar",
      "formerNames": ["oldbronzebar"]
    }
  ],
  "feedstock": [
    { "offered": "yourmod:ingot-bronze", "entersAs": "yourmod:bronzebar" }
  ]
}
```

`shape`, `baseElement` and `formerNames` are optional; a former name resolves a piece already in a world.
Four more keys are optional. `setSpread` maps a roll set family to the exponent the form takes on it, any
number: -1 narrows the width with the thickness. `broadsideOn` lists the families that take the form
across the barrel, its length as width, with no spread. `pile` is true for a pile of bars that the first
pass welds into one piece. `item` is the full code of the stock item the form is, `<domain>:stock-<name>`
in the file's domain when absent; a form declared from C# has only the `item` it names.
A form redeclared differently, a former name that belongs to another form, and an offered code with a
second target are each reported, and the first stands. From C#:

```csharp
StockFormRegistry.Contributors.Register(api =>
    StockFormRegistry.Shared.Contribute(new StockFormSet(
        StockFormSet.CurrentSchema,
        [new StockForm("bronzebar", 4f, 2f, 12f, 20f, 0.5f)],
        [new FeedstockEntry("yourmod:ingot-bronze", "yourmod:bronzebar")])));
```

A definition provider runs before the catalogue has loaded. `StockFormSet.Read(source, json)` reads one
file's text as the loader does, `source` being `<domain>:<path>`, and registers nothing; it throws
`FormatException` on a malformed file.

### A roll set

Iron Industry Expanded's rolling mill takes any collectible of any domain that carries a `rollset` attribute:

```json
"attributes": {
  "rollset": {
    "family": "cross",
    "accepts": ["bloom"],
    "barrelWidth": 24,
    "rollRadius": 3.7,
    "minTorque": 0.3
  }
}
```

`family` picks the set's branch of a stage route and `accepts` names stock forms. `barrelWidth` and
`rollRadius` are in voxels and above 0; `minTorque` is 0 when absent. A set of a family the mill has no drawn
rolls for is drawn from the collectible's own shape (a block from its default mesh), with the middle of its
bounds at the `rolls` seat of `config/jobmachines/rollingmill.json`; it does not spin. The seat turns the shape 90
degrees about z, so author the two rolls standing: both axes along y, at the same z, 8 voxels apart in x, 24 voxels
long as the mill's own rolls are, which fits between the housings. A new family ships its words in the `iiex` domain: `rollingmill-set-<family>`,
`processtext-set-<family>`, `processtext-action-roll-<family>` and `processtext-action-rollcut-<family>`.

`RollSetSpec`, `RollSetItem` and `RollSets` (namespace `ExpandedLib.Industry.Forming`) read the attribute;
`RollSets.Of(world)` lists every roll set the world holds.

What the mill makes is also filed as jobs of the `rolling` work (`RollingWork`), derived at load and never
written as files: one for each stock form and roll set family, from the form's item to the thinnest stopping
point of the family's branch. The mill's process lines and bill read them. A job's `work` block holds
`setFamily`, `from` and `to` (gauges in voxels) and `feeds` (passes through the rolls); its schema keeps it
off the job text (`IJobWorkSchema.PrintsJobs`), and the bills list its jobs after the other jobs. A schema may also
keep its jobs out of the bills (`BillsJobs`). A job's id is `<domain>:<mill>/<form>-<family>`: the roll set's domain
and the path of the mill's machine code. Where two rolling machines share that path, a job of a domain other than the
machine's has `<mill>-<machine's domain>` in its place.

### The cut of a bench stroke

`StrokeCut` (namespace `ExpandedLib.Industry.Benches`) gives a cut's arc and torque on a stroke counted in
radians of the input shaft.

| Type (`ExpandedLib.Industry.Benches`) | What it is |
|---|---|
| `BlockEntityMpBench` | abstract block entity of a stroke bench: its drive on an `mpshaft` run and a stroke counted in shaft angle; a subclass gives `StrokeRad`, `CompleteStroke`, `StandingNm` and `LoadTorque` |
| `BenchCut` | what one stroke does to the piece (a cut, an upset or a thread), its arc and its energy |
| `BenchFeed`, `BenchDecision`, `BenchVerdict` | whether a fastener bench takes a blank, and why not |
| `StrokesWork`, `StrokeJob`, `StrokeJobs` | the [`strokes` work schema](Production-Machines) of a bench's job files and the lookup of the job for a piece |

### Machining

A machine tool does a cut: a piece in, a worked piece out, the metal between them taken off as cuttings. Three
declarations make one, a cutting material, a machine and its jobs, each from JSON in `config/` or from C# through a
`Contributors` seam, and each needs `ExpandedLib.Industry`.

A cutting material (`config/cuttingmaterials/*.json`) gives a metal's density in kg/m3 and the energy to cut a
kilogram of it in J/kg, one figure for a rotary cut and one for a reciprocating one. The library ships
`castiron` and `wroughtiron` with Hartig's figures; a mod adds a metal when it has a sourced figure.

The file's shape is `{ "schema": 1, "materials": [ { "code", "density", "energy": { "rotary", "reciprocating" }, "handPower": { "rotary", "reciprocating" } } ] }`; `handPower` is the sustained power in W of a man at each motion.

A machine tool is a `config/jobmachines` file whose `work` is `machining`, and each cut is a `config/jobs` file that
names it ([the `machining` schema](Production-Machines)). The file's `data` gives the steps the machine does, its
`seats` the points a piece is held at, and its `blocks` the blocks that work it. Such a block's
entity derives from `BlockEntityMachineTool`, which holds the piece, the tool and the progress and reads the shaft run
it sits on. The cut is a production tick every quarter second in the
[`loaded` fast-forward mode](Production-Machines): sleep speeds it, and time the chunk was unloaded or a jump of the
calendar gives it nothing. A machine that is not ready to produce, as before its last construction stage, cuts nothing;
its drive reading and the lapse of holds go on. Its `BeforeCut(dt)` hook runs on the server at the start of every cut
tick of a ready machine, before holds lapse and before any credit; a derived block entity that returns false credits nothing for that tick
and `IsCutting` reads false, while the holds and the run stay.
A piece part cut keeps its progress when `TakeWork` takes it out and when the machine is broken, and a finished job's
output takes the heat of the piece it was cut from.

A piece is held at the seat the first job taking it names in `show.seat`, else at the `outputSeat`, or `seat`, of the
first job making it; a piece whose job shows no seat is not drawn. `show.carrier` is the shape asset of a part drawn
with the piece in that seat and turning with it, such as the carrier a lathe holds the piece in; a carrier that does not
resolve logs one warning and draws nothing. `show.hide` lists elements of the piece's shape, each a path from the root,
that are left out with their children while the piece is mounted, from its mesh and its selection box; a block, and an
item that meshes itself as an `IContainedMeshSource`, is drawn whole. `show.outputTurn` turns the finished part in its seat. `MountClip` on the
block entity reports the animation clip (`show.clip`) that shows the mounted piece's cut and how far along it is: the
clip of the current job at its progress (on a job with `turnAt`, from 0 to 1 for each side, so the clip is one side's
bore played twice), or, for a finished piece, the clip of the job that made it at 1; it is null when the work slot is
empty or no such job names a clip.

A machine's `data.pieceControl` names a control of the block: `BlockEntityMachineTool` implements `IControlBoxSource`
and answers that control with the mounted piece's boxes, the job's `show.boxes` when it has them and otherwise the hull
of the piece's shape placed by the seat, moved as the mounted job's clip poses the seat's parent element at
`PieceFraction`; `ClipFrames(clip)` gives a clip's frame count. The box is empty while the work slot is empty, for a
piece with no seat and for any other control. `ProgressRate` is the progress gained per real second over the last cut
tick, 0 while not cutting, and is synced with the state. A derived block entity overrides `OnJobDone(MachiningJob)` to
act when a job finishes, after its output is in the work slot.

A machine's `data.spindle` (`{"axis": "x", "through": [0, 18.5, 8], "degPerSecond": 90}`) is the line its mounted piece turns
about: the axis in the block's own frame, a point on it in voxels and the rate in degrees a second. A mounted piece is
drawn in the chunk mesh, at rest at its seat.

A seat may name a `parent`, a shape element of the block (`"seats": { "bed": { "origin": [6, 10, 12], "parent":
"MovableBed" } }`). `MachiningChecks.Riding` tests that each parent of a seat a job uses names an element of the shape
of a block working the machine that a clip animates, itself or through an ancestor.

A machine tool with a `BEBehaviorMotion` (page Motion) overrides `PieceByMotion` to true and hands `PieceAttachments` to
its `MotionSetup.Attachments`. The piece and its carrier are then drawn by that behaviour in place of the chunk mesh, and
a piece on a parented seat rides that element, so a piece on a moving bed moves with the bed. A spindle turns them about
its line by `BlockEntityMachineTool.SpindleAngleRad`, as the lathe does from its drive node; while that is null they turn
at the spindle's rate as the machine cuts and stand where they are otherwise. `MachineAnchors.Compose` takes the spindle
and an angle in radians: the block's rotation about its centre, the turn about the line, then the anchor's placement.
`PieceKey` changes whenever the attachments do: call `Refresh` on the behaviour when it does.

A machine's `data.feed` is `held` or `self`; left out it is `held`, and any other word refuses the machine. A held
machine cuts only while a player holds its feed control: the block calls `Hold(playerUid)` on the block entity at the
start of the interaction and on every step, and `Release(playerUid)` when it stops or is cancelled. A hold that is
not refreshed for a second lapses on the next cut tick, and a loaded machine starts with no holds. `TryStart` refuses
a held machine. Released, the cut stops where it is and keeps its progress. A `self` machine is started and stopped by the
block with `TryStart` and `Stop`, and cuts by itself in between. `IsCutting` is true while the last tick paid the cut,
and a block entity overrides `OnCuttingChanged(bool)` to follow it on the client.

A job names one input, which may be a wildcard, one output, the step that cuts it and the mass `removed` in kg. Left
out, the mass comes from the `materialUnits` attribute of the input and output. A cut that cannot be worked out, as for
an unknown material or no mass to derive, is reported at load with the job's file.

With `work.strokes`, a whole number of 1 or more, the cut is counted in strokes of the machine and ends on the last. The
machine's `data.stroke` gives the `turns` of the drive one stroke takes (1 when absent) and `index`, the part of the
stroke clip at which a stroke is counted, on the way back of the tool; a stroke begun part way is not counted.
`StrokesDone` is the whole strokes, `Progress` the strokes over the job's, and the block info shows the stroke count.
`StrokesAt` gives a client the count at the angle it draws, so a piece indexes with the drawn stroke, and a machine whose
clip plays back as the drive's angle grows answers -1 for `StrokeSense`. Game time does not move such a job, and a drive that stands holds it.

```json
{
  "schema": 1,
  "id": "yourmod:drill/plate",
  "machine": "yourmod:drill",
  "inputs": [{ "type": "item", "code": "game:metalplate-iron" }],
  "outputs": [{ "type": "item", "code": "yourmod:drilledplate-iron" }],
  "show": { "seat": "table" },
  "work": { "step": "drill", "material": "wroughtiron", "removed": 1.5 }
}
```

A job takes its energy as the removed mass times the material's figure for the step's motion. That period energy
sets the load torque, the tool's wear and the sheds, and its time on the machine is scaled to the game:
`sqrt(E / P / 30) / 10` real seconds at the step's power P, never under 1 s or over 12 s. A cut runs at the rated
speed in that many seconds; a slower shaft stretches it and a shaft that cannot carry the torque stalls it. Progress on a job without `strokes` counts game time while the machine is loaded: sleep
speeds a running cut, while `/time add` and an unloaded chunk do not move it. A finished job costs the fitted tool a point of wear (`wear` on the job), and the
job's `needs.tier` sets the temper the fitted tool needs. A piece
with no job runs idle, and the block info says where the piece is worked.

A fitted tool wears by one rule, `MachineToolWear.Apply`, against its item durability. What a worn-out tool leaves is its
item attribute `"wear": { "spent": "yourmod:spentcutter", "count": 1 }`, `count` 1 when left out. A tool without `wear`
is read for `machinetool.spent`; a tool with neither, or a `spent` code that does not resolve, leaves nothing. The output
of a finished job keeps the grade of the piece it was cut from.

A part made by hand as well has a second job file with the same output, for the bench machine that does it.
`MachineCut.HandSeconds(energy, handPower)` gives the seconds a man takes over a cut's energy on the same scale, never
under 2 s or over 24 s, with the power from `CuttingMaterialRegistry.HandPower` (the `handPower` of the material file,
61.0 W rotary and 44.7 W reciprocating). `MachiningChecks` in `ExpandedLib.Testing` tests the seats that ride a clip,
that no job is left out as a clash, that every piece fits its step's envelope and that byproducts hold no more metal
than the cut removes.

From C#, `JobRegistry.Contributors` takes jobs computed over whatever else loaded, for instance one per variant of a
plate:

```csharp
JobRegistry.Contributors.Register(_ =>
    JobRegistry.Shared.Contribute([
        new Job("yourmod:drill/meteoric", "yourmod:drill",
            [new JobStack("item", "game:metalplate-meteoriciron")],
            [new JobStack("item", "yourmod:drilledplate-meteoriciron")],
            [], new JobNeeds(Tier: 2), new JobShow(Seat: "table"),
            new JsonObject(new JObject { ["step"] = "drill", ["material"] = "wroughtiron", ["removed"] = 1.5f }),
            []),
    ]));
```

The handbook's text and bills of a cut come from the same jobs. Any file in `config/machinekinds/` or
`config/machiningjobs/`, in every domain, is reported at load and not read: a machine is a `config/jobmachines/` file
and a job a `config/jobs/` file.

[WasherPunch](https://github.com/ringavirda/vsex/tree/main/lib/samples/WasherPunch) is the worked
example: a drilling machine on a mechanical-power shaft, a bit item, an iron plate job from JSON and a
meteoric plate job from C#.

## The C# route

JSON is the primary path, and it needs no reference to this library at all. C# is for a spec you
cannot write down ahead of time: stages derived from a config value the player can change, or jobs
built over whatever another mod turned out to register. Take the dependency and call the same
surface:

```csharp
using ExpandedLib.Catalogues;

// Sequence
ProcessExtensions.Shared.AddStages("bronzebar", [
    new ProcessStage(2.0f, "Bronze200", ["flat"], null),
    new ProcessStage(1.0f, "Bronze100", ["flat"], "yourmod:bronzeplate"),
], shape: "yourmod:item/bronze-bar");
```

`AddStages` returns the clashes it hit, empty when the contribution was taken whole, and throws
`ArgumentException` on a declaration the JSON route would also have refused. The code path builds
the same declaration and runs it through the same parser, so there is one set of rules to learn
rather than two.

This surface is deliberately no wider than the JSON schema. Anything expressible only in C# is a gap
in the schema, and the schema should grow instead -
[open an issue](https://github.com/ringavirda/vsex/issues).

Called directly, this is a one-time effect. `AssetsFinalize` clears every registry before
repopulating it, JSON's entries included, so a call you make from `Start` is wiped by the next world
load. To survive that, register through `Contributors` instead, one section down.

## From C#, and surviving the next load

Every catalogue is contributed to rather than owned, and every registry exposes the same seam: a
static `Contributors` property, of type `ExpandedLib.Catalogues.CatalogueContributors`. Register
your contribution from your mod system's `Start`. The owning loader re-runs every registered
contributor after its own JSON read, on every `AssetsFinalize`, so a C# entry outlives the clear that
would otherwise erase it. The list itself lasts one world: it is emptied when the next world starts
loading, and your `Start` registers again.

A metal, with the item it pours as:

```csharp
MetalRegistry.Contributors.Register(api =>
    MetalRegistry.Register(new MetalDef { Code = "hadfield", MoltenItem = "yourmod:ingot-hadfield" }));
```

A slag that is not the common one sets `separateSlag` (`MetalDef.SeparateSlag`): it lands as a slag heap, never as a
metal puddle, and neither shares a bath with common slag nor pushes it along a canal. `legacyMark`
(`MetalDef.LegacyMark`) names a bool stack attribute by which saved stacks of another code carried the metal: a molten
holder loads such a stack as the metal's own item, without the attribute. A mod's own molten waste is one file,
`assets/yourmod/config/metals/dross.json`, whose item carries a `combustibleProps.meltingPoint`:

```json
{
  "code": "dross",
  "moltenItem": "yourmod:dross",
  "displayLangKey": "yourmod:item-dross",
  "separateSlag": true
}
```

Set metal comes back one bit to a fixed number of units. `MetalRegistry.SetRecoveryCount(moltenItem, count)` replaces
that for one molten item: `count` gives the number of solid drops for the units held, which come out cold, and a
spill's recovery share does not apply. The rule survives a catalogue reload and is dropped when the next world starts
loading, so set it from `Start`:

```csharp
MetalRegistry.SetRecoveryCount("yourmod:dross", units => units / 100);
```

A medium the pipes and canals can carry:

```csharp
ExLiquids.Contributors.Register(api => ExLiquids.Register(new LiquidDef { Code = "Brine" }));
```

A material role - how machines tell fuel, flux, ore, scrap and charge apart without a hand-written
item list. In JSON it is a row of `assets/<your mod id>/config/materialroles.json`:

```json
{
  "materials": [
    { "role": "fuel", "code": "yourmod:coke", "value": 2 },
    { "role": "ironore", "code": "othermod:crushed-ore", "requiresMod": "othermod" },
    { "role": "ironore", "code": "game:crushed-iron", "unlessMods": ["othermod", "thirdmod"] }
  ]
}
```

A row gives a `role` and an exact `code`, a `pathPrefix` matched in any domain, or both. `value` is the role's
number for the item, where the role has one. `requiresMod` holds the row back until that mod is loaded. `unlessMods`
drops the row while any of those mods is loaded, and where the row names a `code`, no `pathPrefix` row of the same role
takes that code either; a row naming the code without `unlessMods` still does. A row registered from C# ignores both mod
fields.

From C#:

```csharp
MaterialRoleRegistry.Contributors.Register(api =>
    MaterialRoleRegistry.Register(new MaterialRoleDef { Role = Roles.Fuel, Code = "yourmod:coke" }));
```

Bulk material, the items an iron chute or a bin carries, is a role of its own (proposed, not built). The ore, flux,
fuel and charge roles count as bulk without a row of their own; any other item joins by a row of its own with the
bulk role.

A stage on an existing stock family's ladder:

```csharp
ProcessRouteRegistry.Contributors.Register(api =>
    ProcessExtensions.Shared.AddStages("bronzebar",
        [new ProcessStage(2.0f, "Bronze200", ["flat"], null)]));
```

A terminal job on an existing machine:

```csharp
JobRegistry.Contributors.Register(api => {
    foreach (JobProblem problem in JobRegistry.Shared.Contribute([
        new Job("yourmod:shear/strip-rivet", "iiex:shear",
            [new JobStack("item", "yourmod:strip")], [new JobStack("item", "yourmod:rivet", 6)], [],
            JobNeeds.None, JobShow.None, null, []),
    ]))
        api.Logger.Error("{0}: {1}: {2}", problem.Job.Id, problem.Field, problem.Text);
});
```

How much room one of your items takes in a store's bay:

```csharp
BayOccupancyRegistry.Contributors.Register(api =>
    BayOccupancyRegistry.Shared.Contribute(
        new BayOccupancySet("storagerack", [new BayOccupancy("yourmod:stock-rod", 1)])));
```

A contributor that throws is logged with its target type and skipped. One bad C# contribution never
costs the others theirs, the same guarantee a bad JSON file gets.

## Adding a catalogue of your own

The two rungs above extend catalogues that already exist. The third is owning one: a machine of your
own that other mods can fill the same way, without you writing the loading, the merging and the
reporting again. Derive `ContributedCatalogueLoader<TSet, TRegistry>` once and you get the whole
contract - one asset path read across every domain, an unknown-key audit, a merge that reports its
clashes, and C# contributors that survive a reload. You supply the parse and the merge; the base
supplies everything around them.

```csharp
public sealed class YourCatalogueLoader : ContributedCatalogueLoader<YourEntry, YourRegistry> {
    protected override string AssetPath => "config/yourcatalogue/";
    protected override string CatalogueName => "yourcatalogue";
    protected override IReadOnlyList<string> UnknownKeys(JsonObject root) => ...;
    protected override bool TryParse(JsonObject root, out YourEntry set, out string? error) => ...;
    protected override IReadOnlyList<string> Contribute(YourRegistry registry, YourEntry set) =>
        registry.Contribute(set);
    protected override int CountEntries(YourEntry set) => set.Count;
    protected override CatalogueContributors Contributors(YourRegistry registry) => registry.Contributors;
    protected override void Clear(YourRegistry registry) => registry.Clear();
}
```

The base parses each file exactly once - the same parse counts entries and merges them, so the
report and the registry never disagree - and carries each accepted entry's own source through to any
clash it causes, rather than a file name recovered after the fact. `ProcessRouteLoader`
and `BayOccupancyLoader` are this base with their own schema, and are worth reading as two worked
examples.

## What the log tells you

Whether your file was taken is settled in the log, and nowhere else: a catalogue that refused a file
carries on loading the rest of the world. At `AssetsFinalize` each catalogue's loader result goes to
`CatalogueLoadReport.Log`, which writes one summary line, then one `Error` line per malformed file
or clash:

```
[exlib] processroutes: 3 file(s), 12 entr(ies), 0 error(s)
```

The numbers are files read, entries accepted and errors, and every error names the asset it came
from. Zero errors is not "probably fine"; it is the count of everything the loader turned away, so
it is the one line worth checking after you add a file.

---

## Schema stability

Every spec carries a `schema` number: the version of the declaration form, not of your content.
exlib reads every form that has shipped, so a file you write today keeps loading after the schema
grows a field.

| You declare | Read as |
|---|---|
| nothing | schema 1 - the form that shipped before the field existed |
| an older schema | itself, through the fallback for that form |
| a newer schema | refused, with an error naming both numbers - the file was written for a newer exlib than the one installed |

The alternative, a schema frozen at release, would break your content on exlib's release schedule
instead of on yours.

---

## What is open today

Only some of the family's processes read a catalogue. The rest are declared in other ways, and a few are
not open to another mod yet.

| Process | How a mod extends it today |
|---|---|
| rolling mill | `config/processroutes/*.json`, or `ProcessExtensions.AddStages` from C# |
| roll sets | a collectible's `rollset` attribute (see A roll set above) |
| shear | a job file in `config/jobs/` naming `iiex:shear`, or `JobRegistry.Contributors` from C# |
| machine tools | `config/jobmachines/*.json`, `config/jobs/**/*.json` and `config/cuttingmaterials/*.json`, or each registry's `Contributors` from C# |
| fastener benches | a job file in `config/jobs/` naming `iiex:nailcutter`, `iiex:riveter` or `iiex:boltcutter`, with the die in `needs.tool`, or `JobRegistry.Contributors` from C#; a die the bench has no drawing of, and a piece it has no drawing of, are drawn from the item's own shape |
| workbench and design table steps | `config/craftsequences/*.json`, merged into `CraftSequenceRegistry` |
| diagrams | the diagram item's `design` attribute: `trade`, `stage`, `kind`, `systems` |
| sand casting | a `casting` job file that names the pattern item in `needs.tool`, at a station declared by a `config/jobmachines` file |
| tool moulds | a mould block's `moldFit` attribute, or its tooltype in `config/moldfits/*.json` or `MoldFitRegistry.Contributors` |
| stock forms | `config/stockforms/*.json`, or `StockFormRegistry.Contributors` from C# |

Sand casting and the drawing table do not read `JobRegistry`, and the drawing table scans the diagram by
its code shape. The machine tools cut from `JobRegistry`, and the handbook's text and bills of a cut come
from it (see Machining above).

These are not open to another mod:

- The mill's wide flat family. The mill's gap control is tied to the roll set family named `flatwide`.
- Fastener bench variants. A bench is chosen by the block's `type` variant.
- The diagram system and kind codes, which are fixed lists.

## When something does not appear

| Symptom | Cause |
|---|---|
| the machine refuses your piece | the route names no stage the fitted tooling's family accepts, or that tooling does not take your stock at all |
| your item shows its raw code | the item has no `item-<code>` lang entry; lang keys are never generated, so ship your own strings |
| your patch added a route but no item | JSON patches land after item generation has run; ship your own catalogue file instead of patching the family's |
| your patched metal has no ingot/plate/rod family | metal item generation runs at `AssetsLoaded` 0.04, before the patcher; ship your own `config/metals/` file instead |
| nothing at all, and the log has an `Error` line under `processroutes` | the file was refused; the message names the file and the field that did it |
| your stage was ignored | another file declared that `(thickness, family)` first and the first declaration stands; the log names the clash |
