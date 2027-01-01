# Construction (Right-Click Constructable)

Vintage Story can raise a block in stages instead of placing it whole. The player sets down the
first piece, right-clicks it holding the next material, and each accepted material reveals another
part of the block's shape. The game calls this right-click construction, and it is how a player
assembles a machine too large to carry as one item.

A half-built machine is a state your mod must answer for: broken, it should hand back what went into it, less the parts your mod
calls expendable; unfinished,
its machine tick should usually not run.

`Blocks/Construction/` answers it. exlib registers one behaviour under the JSON name
`ExRightClickConstructable` and runs its own construction. It pays
stages from the hotbar and saves them under the same keys as the game's own construction, so a
structure half-built under the game's behaviour loads at its stage with its stored materials. A
stage that has a `name` is saved under it too, as `currentStageName`, and a load takes the stage of
that name before the index, so a stage you add later does not move a build already saved. It
replaces the break handler, scattering the materials of every completed stage whole, except the
codes a mod lists as lost, which come back at a fraction the mod can expose in its config, and it answers a [production tick](Production-Machines) with "not
yet" while the build is unfinished. You list the behaviour on your block with the stages it builds
through, and that one entry carries all three.

## `ExRightClickConstructable`

The behaviour name carries no mod prefix: exlib owns `ExRightClickConstructable`.

```jsonc
"entityBehaviors": [ { "name": "ExRightClickConstructable", "properties": { /* stages */ } } ]
```

A stage names the shape elements it adds or removes and the material stacks it consumes; exlib's
`ExConstructionStage`, `ExConstructionIngredient` and `ExRightClickConstruction` read that table.

Public surface:

```csharp
public bool IsComplete { get; }
public int CurrentCompletedStage { get; }                            // last stage built, 0 before any is paid
public CompositeShape shape { get; protected set; }
public event Action<CompositeShape>? OnShapeChanged;
public bool EntityDrawsShape { get; set; }                           // the entity draws the built elements itself
public ITexPositionSource PaidTextureSource(ITesselatorAPI tesselator, out string paidKey); // the shape's source with paid faces, and its cache-key suffix
public Func<IPlayer, BlockSelection, bool>? OnAttemptConstruct;      // asked before a stage is paid
public bool GatesProduction { get; }
public bool IsReadyToProduce { get; }
public bool StopsProductionWhenNotReady { get; }
public bool HotbarPaysNextStage(IPlayer player);                     // the next stage's materials are in the hotbar, or creative with sprint
public ItemStack[] GetConstructionDrops(float ratio, Random rand);   // dismantling: listed codes at `ratio` (0..1), the rest whole
public ItemStack[] GetWreckDrops(float ratio, Random rand);          // destruction: every stack at `ratio` (0..1)
public WorldInteraction[]? GetConstructionInteractionHelp();         // next-stage build-material hover help
public WorldInteraction[]? GetPlacedBlockInteractionHelp(IWorldAccessor world, BlockSelection selection, IPlayer forPlayer, ref EnumHandling handling);
public WorldInteraction? GetDiagramInteractionHelp(IPlayer player);  // the click that marks or unmarks the refit of the held diagram; null for none
public bool OnBlockInteractStart(IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel, ref EnumHandling handling);
public bool OnBlockInteractStep(float secondsUsed, IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel, ref EnumHandling handling);
public void OnBlockInteractStop(float secondsUsed, IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel, ref EnumHandling handling);
```

`ExRightClickConstruction`, the state behind it, exposes `Stages`, `CurrentCompletedStage`,
`StoredWildCards`, `LateInit`, `OnInteract`, `getShapeElements`, `GetDrops(float, Random?)`,
`GetInteractionHelp`, `AppendStageInfo`, `ToTreeAttributes` and `FromTreeAttributes`.

`GetConstructionDrops(ratio, rand)` returns the materials this block would scatter when taken apart,
summed across every completed stage: a stack whose code is on the lost list (see
[`ExRccSettings`](#exrccsettings)) comes back at `ratio` of its consumed size, every other stack whole.
Call it to salvage a partly built construction yourself, for a demolition tool.
`GetWreckDrops(ratio, rand)` returns the same sum for a block that is destroyed rather than taken
apart, a burst boiler for one: every stack comes back at `ratio` of its consumed size, listed or not.
`GetConstructionInteractionHelp` is the hover text telling the player which stack the next stage
wants. A block carrying the game's `BlockEntityInteract` block behaviour shows it through the
behaviour's `GetPlacedBlockInteractionHelp`. `IsComplete` is what rendering and the
production gate below read; `shape` is the block narrowed to the
elements built so far, and `OnShapeChanged` fires when a stage changes that set.
A stage that requires nothing shows one help line, its action text with no stacks, and advances on the
click.

`AppendStageInfo(IWorldAccessor world, StringBuilder dsc)` appends the construction's progress to `dsc`, the
text a block shows when the player looks at it. The required stages are the payable stages without an
[optional](#an-optional-last-stage) last one. It appends nothing once every required stage is built, or when there
is none. Otherwise it appends how many of the required stages are built (the placed block
is stage 0 and does not count) and, when the next stage wants anything, the stacks it requires with their counts
and a line for the stage's tool and one for its off-hand tool. A stored wildcard is filled, so a structure that took
iron names iron. A stack is named by its own name when exact, a pattern by the stage's `name` lang code or else
the first matching item, and a code that resolves to nothing by the code itself. The tool line names the tool's
kind, the code path of `tool` up to its first `-`, through the lang code `construction-toolkind-<kind>`: in
`exlib` for a `game` tool, in the tool's own domain otherwise, so `iiex:trowel-*` reads
`iiex:construction-toolkind-trowel`. A kind without that lang code is named by the first matching tool, and a
pattern that matches nothing by the pattern. The refusals for a missing stack or tool name them the same way.
`ExRightClickConstructable` calls it from `GetBlockInfo` for every player in every game mode, so a block entity
whose `GetBlockInfo` override calls the base gets the lines.

### An optional last stage

A last stage with `optional` true is a fitting the construction can do without, a vice on a bench. In code the builder is
`ConstructionStage.Optional()`:

```jsonc
{ "optional": true, "requireStacks": [ /* ... */ ], "addElements": [ "Vices" ] }
```

Once the stages before it are built, `AppendStageInfo` appends nothing and `GetConstructionInteractionHelp` is null,
and the info counts only the stages before it. It is paid as any other stage: the click, or the hold of its tool, takes
its materials and adds its elements, and the drops of a broken block include them. A block that offers help for
the fitting adds that line itself. `IsComplete` stays false until the optional stage is paid, so the
[production gate](#construction-gates-production) reads the construction as unfinished; a block that works without the fitting
reads `CurrentCompletedStage`. `optional` on any stage but the last, or on stage 0, is refused when the block loads.

### A stage that gives materials back

A stage's `returnStacks` lists stacks given to the player when the stage is built, after its `requireStacks` are taken: the
centring of a roof, struck, returns its planks. Each entry is a stack like a `requireStacks` entry, `type`, `code` and `quantity`; in code
the builder is `ConstructionStage.Returns(code, quantity)`, which appends an item stack. A `{key}` placeholder in the code is filled from the
stored wildcards, so `game:plank-{wood}` returns the planks of the wood paid earlier; a stack whose key was never stored is not given. A stack
the player's inventory cannot take falls at the block. A creative player holding sprint pays nothing and is given
nothing. The drops of a broken block, `GetConstructionDrops` and `GetWreckDrops` alike, take what each built returning
stage gave off the matching stacks of the materials, whole stacks first, so planks given back are not scattered again.

### A stage paid with a tool

A stage that names a `tool` is paid by one click with the tool in the main hand. The click takes the stage's materials from the hotbar as
for any stage, adds its elements, plays the stage's `sound` and wears the tool as a craft step charges it: one durability point, or the
chance of one in the tool's `stepWear` attribute. Nothing is held or counted over time.

```jsonc
{ "tool": "game:hammer-*", "requireStacks": [ /* ... */ ], "addElements": [ "Frame" ] }
```

`tool` is an item code the main-hand stack must match, wildcards allowed. `offHandTool` is an item code the off-hand stack must match; a
stage whose tool is a chisel and names none wants any hammer there, and any other stage wants nothing in the off hand. The off-hand tool
wears nothing. `sound` is an asset path; without it a stage that takes material plays the place sound of the first material that has one
(its own, else its `CraftPlaceDefault` below), and a stage that takes none plays the tool's default for the craft sequences (the hammer's hit). A stage with no `tool` is paid by a plain
right-click as before. In code the builder is `ConstructionStage.Tool(tool, offHand, sound)`, which refuses a second tool on the stage. An
empty `tool` or `offHandTool` is refused when the block loads, and a pattern that matches no item, or an `offHandTool` with no `tool`, is
logged. The keys `hits` and `steps` of the older swing-counted stage are no longer read and are logged as errors.

The click is checked in order: the main-hand tool, the off-hand tool, then the materials. Without one of them the click is refused and
takes nothing, and on a client the refusal names the tool or the material. The block info lists the tool and the off-hand tool beside the
next stage's stacks, and the interaction help lists both beside its materials. A creative player holding sprint builds
the stage at the click without the tool and the materials, wearing and playing nothing. Pipes keep the offhand assembly
proposed in the multiblock design page.

A material's fallback place sound is a `places` entry of a craft-sequence catalogue (`config/craftsequences/*.json`, beside
`tools`), its `material` an item or block code with wildcards allowed and its `sound` an asset path (a bare path is in the `game`
domain). From code it is `CraftSequenceRegistry.DefinePlace(new CraftPlaceDefault(material, sound))`, which replaces the entry
for the same pattern; `PlaceDefault(code)` answers for a stack's code, the latest declared pattern that matches winning, and
`Clear` removes them all. None is declared by default, so a material with no place sound of its own plays nothing.

```jsonc
{ "schema": 1, "machine": "workbench", "places": [ { "material": "game:rod-iron", "sound": "game:sounds/block/anvil" } ] }
```

Each step is `tool`, `hits`, `animation` and `sound` as above. A `tool` on the stage itself is its first step, and `steps` follow it. The
player holds the first step's tool until its hits are done, and the hold ends there; the stage then asks for the next step's tool, and the
help and the refusal name it. The tool of each step takes its wear at that step's last hit. The materials are taken and the elements added at
the last hit of the last step, and the steps paid so far (`StepsPaid`) are kept with the structure. In code each further `Tool` call of the
builder appends a step: `.Tool("game:hammer-*", 3).Tool("game:wrench-*", 2)`.

Without the tool in the main hand, or without the materials in the hotbar, the click is refused before any swing, and the refusal names the
tool or the material. The interaction help of the stage lists the tools beside its materials. The server counts the hits and pays the
stage; a client plays the swing animation and nothing else. A creative player holding sprint builds the stage at the
click without the tool, as for any stage. Pipes keep the offhand assembly proposed in the multiblock design page.

Every paid stage plays one sound at the structure. A tool stage's own `sound` comes first. Otherwise the first material taken that has a
place sound plays it: its block's, its ground-storable sound, or the `places` entry of the craft sequences its code matches. When no
material taken has one, a tool stage plays the tool's default sound and a stage with no tool plays vanilla's build sound
(`sounds/player/build`). A creative build with sprint held plays nothing.

`OnBlockInteractStart` asks `OnAttemptConstruct` before it pays a stage; a false answer refuses the
click and takes nothing, and null refuses nothing. The default is the one-material rule
described below. Assign your own function from the block entity to add another rule. The payment
itself takes a stored key in one variant only, whatever the function answers. It answers true for every click, refused or paid, so a refused click never goes on to
the held item's own use. A block held against a filler cell reaches the construction when the next
stage takes it, whether or not that stage names a tool.

The items the hover help lists are worked out once per world for each distinct material a stage
asks for, and every structure and every look reuses them: looking from cell to cell of an
unfinished structure works out nothing new, and a structure keeps its help until a stage is paid or
its stored materials change. Paying a stage works out nothing; only the help does, and only when
something asks for it. The arrays the help returns are shared, so a caller reads them and never
changes them.

The behaviour skips the block's own mesh and pools the mesh of the shape with the elements built so
far, so a constructable block shows what is built at each stage with no per-block code. It pools nothing
while `OnShapeChanged` has a subscriber, because an animator then draws the shape, or while
`EntityDrawsShape` is set by an entity that draws the built elements in its own `OnTesselation`; the
block's own mesh is skipped either way. An animator-drawn block runs a companion `BEBehaviorAnimatable`
with an always-on, looping idle animation. `ConstructedAnimator`
wires the two together: it follows `OnShapeChanged`, rebuilds the animator's mesh from the elements
built so far and re-applies your pose. A clip your pose starts again goes on from the frame and weight
it had, and the new animator is posed before it draws, so a rebuild while the block turns shows no
frame at rest. Call its `Initialize`, with a pose
callback when the entity poses its own clips, and its `Dispose` from `OnBlockRemoved` and `OnBlockUnloaded`. Its cache key defaults to
the shape's `AnimatorKeys.Of`. On an entity with the `ClipActions` behaviour (see
[Helpers and Renderers](Helpers-and-Renderers)) `Initialize` claims the build, and the behaviour poses the
clips the block declares, so the entity needs no pose callback. An animator joints only the elements a clip keys; a block that
poses an element no clip moves (`pose.degOffX = deg`) lists it, with its children, in `JointElements`,
or the pose is never drawn.

A stage whose `requireStacks` ingredient uses a wildcard code must set `storeWildCard`: drop
resolution needs the variant the player actually fed it, and without that record breaking the block
throws inside `ExRightClickConstruction.GetDrops`.

`storeWildCard` names the variant group read from the paid stack, and the value is stored under that
same name. When the stored key must differ, `storeAs` names it: vanilla's `burnedbrick` has one
group, `type`, and so has a furnace part, which makes `{type}` the block's own type, so a stage
pays `game:burnedbrick-*` with `storeWildCard: "type"` and `storeAs: "brick"`, and later stages and
drops take `{brick}`. `storeAs` is null by default, and `ConstructionStage.Require` takes it as its
last parameter. Everywhere below, the stored key means `storeAs` when set, else `storeWildCard`.

With no `allowedVariants`, the ingredient takes every variant the wildcard names, and refuses a code that goes on past
the stored one: `game:sand-*` storing `rock` takes `sand-granite` and not the layered `sand-granite-3`.
`ConstructionStage.Skipping(variants)` refuses the named variants in the ingredient last required (`skipVariants`). A
creative player holding sprint stores the first allowed variant, or with no list the variant of the first loaded match.

A key holds one value per construction, and the break refunds every ingredient storing that key at it.
The first stage that stores a key picks its value: a later stage storing the same key takes that variant
alone, its help and its info line name that variant, and the refund is exact. A later stage may also take
the stored value as a `{key}` placeholder, as vanilla's waterwheel does with `plank-{wood}`. Stages that
may differ in material store it under keys of their own with `storeAs`. A construction saved with stages
paid in different variants under one key keeps the last one, and its remaining stages take that one. A `{key}` cannot be read in the stage that stores the key, since a stage is paid
at once; instead `ExRightClickConstructable` refuses a payment that would take the key in two
variants inside that stage, iron plates with steel rods say, and tells the player to build the
stage from one material. A creative player holding sprint pays nothing and is not refused. The
definition builder's `RequireMetalPlate`, `RequireMetalRod` and `RequireMetalNails`
do this for `metal`: the first paid stage asking for metal stores it, iron or steel, and every
later one asks for `{metal}`.

A stage is shared out among the hotbar ingredient by ingredient, not slot by slot: fixed codes first,
then wildcards, then any-ofs, so a narrow ingredient is not starved by a wider one. An ingredient that
stores its choice is paid in one variant, the first in the paying order (the held slot, then the rest as
they lie) that covers its count; an any-of takes one that no other ingredient of the stage accepts
before one that another does. A variant is not chosen again for a later ingredient. "Build this stage
from one material" is said when only two variants together would cover a count; otherwise the refusal
names the missing material.

### A face drawn in the paid material

A texture code the shape draws can follow the variant a stage stored. The behaviour's `paidTextures`
maps the code to a template naming another texture of the same block, with `{key}` filled from the
stored variants. A stored code with a domain, as an any-of stores, fills its path alone, `game:burnedbrick-red`
as `burnedbrick-red`:

```jsonc
{ "name": "ExRightClickConstructable", "properties": {
    "paidTextures": { "common": "common-{brick}" },
    "stages": [ /* a stage stores "brick" with storeWildCard or storeAs */ ] } }
```

The builder form is `.Construction(c => c.Stage(...).PaidTexture("common", "common-{brick}"))`. Each
candidate is listed in the block's `textures` (a vanilla brick is its cream base with the colour
overlay), since the engine bakes every listed texture into the block atlas. A filled name the block
does not list, or a key not stored yet, draws the code's own texture; nothing is logged. A block with no
`paidTextures` draws as before. `OnTesselation` uses the binding itself; an entity that draws the shape
calls `PaidTextureSource` for the texture source and appends `paidKey` to its mesh cache key, so two
parts paid in different variants never share a mesh.

### A stage paid with any one of several codes

A `requireStacks` entry whose `code` starts with `@` is a regular expression over the whole `domain:path` code, the
form vanilla's `WildcardUtil` reads, so one ingredient takes any one code it matches, across item families:

```jsonc
{ "type": "item", "code": "@(game:burnedbrick-fire|game:refractorybrick-fired-tier.*)", "quantity": 4,
  "name": "Fire brick", "storeAs": "brick1" }
```

The expression carries the domain of every alternative, since it is matched against the full code. `name` names the
ingredient in the help and the lists, and the hint cycles through every item the expression matches. The ingredient
must set `storeAs`, which keeps the paid code whole so the break refunds that item (`StageWildcardsCheck` reports an
any-of with none, rule (h)). Once a key is stored, an any-of of a later stage with that key asks the stored code alone,
in the payment, the help and the block info, so a structure can be held to the first stage's choice; the stages
list the same codes in the same order, and `StageWildcardsCheck` reports any other second store, rule (g). A stage
refuses a payment that mixes two codes of one any-of ingredient, as it does for a wildcard, and tells the player to
build it from one material. A creative player holding sprint pays nothing and stores nothing.

A stage with no stored code gives nothing back for the any-of. When a stage that asked one code alone becomes an any-of,
write that code as the ingredient's `formerCode`, in code `ConstructionStage.Formerly(code)` after the `RequireAnyOf`: a
machine paid before the change then gives it back.

`ConstructionStage.RequireAnyOf` writes the entry from a list of codes, `*` standing for any run of characters, and
`ConstructionStage.AnyOfCode` composes the expression alone for a hand-written entry:

```csharp
s.RequireAnyOf(["game:burnedbrick-fire", "game:refractorybrick-fired-tier*"], 4, "Fire brick");
```

Without a `storeAs`, `RequireAnyOf` names the key `anyof{stage}_{n}`, distinct for each ingredient of a stage.

### A stage that opens ports

A stage flagged `opensPorts` is the one whose payment turns a hand-assembled machine's latched ports live. It bills one fastener
set, the def's `perJoint` of its `fastener`, for each fixed shaft end that the machine's ports meet and no joint has keyed, on top of the
stage's own materials, and records each on its shaft end. A creative player is billed nothing and the ends record free. The key shows
in "Next stage needs" and in the interaction help of the stage, and a stage the player cannot pay in full is not built. In code the
builder is `ConstructionStage.OpensPorts()`. Joints keyed any other way are described in [Block Networks](Block-Networks#placing-a-part-by-hand).

## Refits

When players should be able to add something to a machine that already stands finished, such as a hood over a
hearth, give it a refit: a further set of parts with its own stages and bill. A refit is declared beside the `stages`, in the list `refits`, and is paid stage
by stage as a build is:

```csharp
.Construction(c =>
  c.Stage(s => s.AddElements("Bed"))
    .Stage(s => s.AddElements("Frame", "Lid").Require("mymod:beam", 2))
    .Refit("mymod:hood", "smoke", "mymod:diagram-hood", r =>
      r.ComesOff()
        .Stage(s => s.RemoveElements("Lid").AddElements("Hood").Require("mymod:plate", 3).Tool("game:wrench-*"))
        .Stage(s => s.AddElements("Collar").Require("mymod:plate", 1))))
```

| Key of a `refits` entry | Builder | What it is |
|---|---|---|
| `name` | `Refit(name, ...)` | the full name, `domain:name`: the save keeps the refit under it, the player reads the lang entry `domain:refit-name` |
| `slot` | `Refit(..., slot, ...)` | the slot of the machine it takes; a slot holds one refit |
| `diagram` | `Refit(..., diagram, ...)` | the item code of the diagram that marks it; while the running release withholds that item, no bill, material text or handbook page names the refit |
| `need` | `Needs(refit)` | a refit declared before it that has to be complete first |
| `comesOff` | `ComesOff()` | whether it comes off once complete |
| `stages` | `Stage(...)` | its stages, at least one; the first is stage 1, there is no placed stage |

`ExRightClickConstructable` answers for them, each member taking the refit's name:

* `RefitStateOf` is `None`, `Marked`, `Begun` or `Complete`, `None` also until the block entity is initialised, and `RefitStagesBuilt` counts the stages paid.
* `MarkRefit` marks one and answers `ClickAnswer.Taken`, or changes nothing and answers `ClickAnswer.Refused` with the code and arguments of
  its line: the machine is not finished, another refit is marked or begun, the slot is taken, the need is not complete, the machine is
  broken down, a cell the refit adds is not free, or the machine or such a cell lies in a claim the given player may not build in. A click handler
  returns the answer as it is, and the line reaches the player in their own language. `RefitRefusal` gives the refusal without marking,
  `ClickAnswer.Pass` when there is none. `UnmarkRefit` takes the mark off while nothing is paid.
* On an `IClickPipelineHost` a right-click with the `diagram` item marks the refit, a second one takes the mark off while nothing is paid, and
  the diagram is not spent. The padlock is asked before it, the `Before` rules after it. A diagram for another machine is refused with that
  machine's name when nothing else takes the click.
* With the diagram in hand and the finished machine aimed at, the client draws the elements the refit adds, washed pale, and tints the cells it adds:
  red where something stands. The parts are red while the mark would be refused. The block info lists the whole bill until a refit is marked.
* `ExRefit.MachinesFor(api, diagram)` lists the machines a diagram's refits are for, one block a machine whatever its sides. The handbook names a
  machine's refits on its page, except one whose diagram the running release withholds.
* `Refits` lists those declared and `OpenRefit` is the one marked or begun, never more than one.

A marked refit leaves the machine working. A click is the refit's when the hand holds the tool of its next stage, or a material of a
stage that names no tool; any other click stays the machine's. On an `IClickPipelineHost` the controls and rules are asked before such a click
too while the machine holds the work, or while the refit is only marked and the hotbar or the off hand lacks what its first stage takes: the refusal
shows when none of them takes the click. From the first stage paid to the last, `IsReadyToProduce` is false, with
`gatesProduction` false too. If players must stop the machine before they work on a refit, implement `IRefitHost` on its block entity:
`RefitHeldBy(refit, stage)` returns the sentence that refuses the payment or the taking back of a stage, or null, and `RefitNeedsMending`, false by
default, refuses the mark, the payment and the taking back while the machine is broken down.

On an `IClickPipelineHost` a sneaking right-click takes the last paid stage back, one a press. The hand holds the tool the stage was paid with, the off hand
its second tool, or the hand is empty for a stage that names no tool; the tool wears as in the payment.

* A begun refit always comes back. A complete one does only with `ComesOff()`, and not while a complete refit needs it. When its first stage is
  taken back the refit is no longer marked, and its cells and ports are the machine's as before.
* The stage's materials go to the player whole, and what does not fit falls at the machine. A material required with `spent: true` (JSON `"spent": true`), such as
  clay or mortar, is not given. A creative player is given nothing.
* The player must be allowed to build at the machine and at every cell the refit adds. The controls and rules are asked first when the refit is complete or the
  machine holds the work.

`IsComplete`, `StageCount` and `CurrentCompletedStage` mean the base build alone. Elements are added and removed base first, then refit by
refit in the order declared, whatever the order they were built in. So two refits of different slots may not name the same element,
or one inside the other's, unless one needs the other, and a block that breaks this, or any rule of the table, throws when its entity initialises. Give each stage of a refit a
tool or a material, because one with neither throws too. It cannot be `optional`, open ports or give stacks back.

A block with a [layout](Multiblock-Structures) names a refit's stages in the layout file as `domain:refit/stage`, such as `mymod:hood/sheets`, so
each stage of the refit needs a name. Under `stages` they hold its elements, and a box or control starts (`stage`) or ends (`until`) at one.

* A cell whose every box starts at a refit's stage is that refit's own, unless it is marked `emptied`. The first payment fills all of them, or takes nothing and says there is
  no room when something stands in one. A machine without the refit does not hold them, and breaking the machine clears them.
* A cell the machine holds anyway may take boxes of a refit too. The same new cell in refits of two slots fails the check, unless one needs the other.
* A port on a refit's own cell opens when the last stage is paid. `OpensPortAt(x, y, z)` keeps the port of a standing cell shut until then, and
  `ClosesPortAt(x, y, z)` shuts one: the cell's `portFace` and its hosted behaviours, all together. JSON has `opensPortsAt` and `closesPortsAt`, lists of
  `{ "x", "y", "z" }`. A port on the machine's own cell is asked in code through `RefitStateOf`.
* A block has at most 5 refits and a refit at most 15 stages.

The save holds one entry a refit under `refits`: the last stage built, 0 when only marked, and the wildcards its own stages stored. A
`{key}` in a refit's stage reads those and not the base build's, and `paidTextures` reads the base build's first, then each refit's for a key not stored before it. With no refit
marked the key is not written. An entry no declared refit has is kept, written back and logged. The drops of a broken machine give the materials
of each refit's paid stages after those of the base build, by the same salvage rule.

A refit's bill is not part of the machine's: the craft walk gets an edge for it under `domain:refit-name`, with the source `refit` and
the diagram kept, one for all the blocks that declare it alike. Its material lines add the detail `processtext-building-refit`, whose
argument `lang:<key>` a `ProcessDetail` reads as the text of that lang key, here the refit's name.

## Stages that have gone

A save keeps the stage by name, so a stage that only moves in the list needs nothing. A stage that is dropped or
renamed is named in a row, or a part standing on it loads by its number, with a stage unpaid or its marks missing.
Keep an old name only where the stage means the same and a row would set nothing; else give the new stage a new name.

```csharp
.Construction(c => c
  .Stage("base", s => { })
  .Stage("lining", s => s.Require("game:refractorybrick-fired-*", 8, storeWildCard: "lining"))
  .Stage("shutter", s => s.RequireMetalPlate("mymod", 2))
  .Gone("door", "shutter")
  .Gone("hoops", "lining", row => row
    .Key("brick2", "lining")     // a key under wildcards; a null target drops it
    .Paid("iron", "iron")        // a value under wildcards, as a paid stage stores it
    .Mark("courses", 2)          // the block entity's own saved int
    .Flag("hooped")))            // the block entity's own saved bool
```

The builder writes the rows as `stagesGone`, which raw JSON may declare itself:

```jsonc
"stagesGone": {
  "hoops": { "readAs": "lining", "keys": { "brick2": "lining" }, "paid": { "iron": "iron" },
             "marks": { "courses": 2 }, "flags": [ "hooped" ] }
}
```

The behaviour rewrites the tree before it reads it, so before `Initialize` too, and saves the new name. An entity
that reads marks reads them after `base.FromTreeAttributes`.

A save of an older build may hold the stage's number and no name. A list that has lost, moved or gained stages since
gives its old order, so the number is read as the name it had and then as a saved name, rows included:

```csharp
  .Numbered("base", "door", "lining", "hoops", "shutter")
```

In raw JSON this is `"stagesNumbered": [ "base", "door", "lining", "hoops", "shutter" ]`. A number past the end takes
the last name, one below 0 the first. A tree that names its stage is not affected, and without the list a tree with no
name is read by its number. Every stage of such a list needs a name.

## `StructureStanding`

`StructureStanding.Of(entity)` answers how far a block is built, from the `ExRightClickConstructable`
the block carries:

```csharp
StructureStanding standing = StructureStanding.Of(this);
if (standing.IsBuilt) { /* every stage is paid */ }
if (standing.Reached("axle")) { /* the stage named "axle" is paid */ }
```

A block whose definition declares no construction is built. One that declares it is unbuilt while the
entity has no initialised behaviour, so before `Initialize` too, though `Reached` already answers from the saved stage then, so a loaded
neighbour sees a fitted part. `StageIndex` is the last stage paid,
and `State` is `Unbuilt`, `Building`, `Built` or `Incomplete`, the last for a finished
`BlockEntityMultiblockStructure` whose parts are missing. `Reached` with a name no stage has throws in
a test world; in play it logs one warning and answers as `IsBuilt`, so a finished structure
whose stages another mod replaced has reached it. An entity whose block is missing, or a client's entity over air, reads
unbuilt.

## The preview's finished look

The see-through preview of a held block with construction stages draws the elements of every stage
but an optional one. A block whose finished
look is not what its stages add, such as a hearth whose tuyeres are drawn by what was paid, implements `IFinishedLook` and
names the elements itself. They are the block with every required stage built and nothing added since: no lining, no bands.
`ExRightClickConstructable.Staged(block)` gives what the stages add, to build on. A block without stages implements it too
when its shape holds more than it draws standing, such as a shaft whose shape holds every state of its ends.

```csharp
public string[] FinishedElements => ["Stage0/*", "Stage1/*", "TuyereWRiveted/*"];
```

A block whose shape holds elements the standing part does not draw implements `IUndrawnElements`. `Undrawn` names the ones
never drawn, such as half of a keyed shaft lip; the preview and `BEBehaviorMotion` both leave them out. `UndrawnAtRest`
names what only the preview leaves out, such as a cutter fitted later.

A block whose moving parts rest elsewhere than its shape draws them implements `IRestPose`: `RestClips` names the clips the
idle machine holds at their last frame and `RestValue` answers the layout's named values. The preview poses the parts by it.

The preview wears what the held stack is placed in: each of the construction's `placedKeys` is read from the stack
attribute of that name and fills the `paidTextures` templates. A stack naming none is drawn in the block's own textures.

## Construction gates production

exlib's production tick asks every publisher of `IProductionReadiness` on a block entity - the block
entity itself and each of its behaviours - whether work may run (see
[Production Machines](Production-Machines)). `ExRightClickConstructable` is one: `IsReadyToProduce`
is `IsComplete` with no [refit](#refits) half built and `StopsProductionWhenNotReady` is `true`, so a host that carries the behaviour
and a production tick waits for the build with no gate written by hand.

```jsonc
"entityBehaviors": [
  { "name": "ExRightClickConstructable", "properties": { "stages": [ /* ... */ ], "gatesProduction": false } }
]
```

A machine that must keep ticking while unfinished (rendering a break, holding a status message) sets
`gatesProduction: false`, either in raw JSON or through the definition builder:

```csharp
.Construction(c => c.Stage(s => s.AddElements("frame")).GatesProduction(false))
```

With the opt-out, `IsReadyToProduce` is `true` and `StopsProductionWhenNotReady` is `false`, except while a refit is begun and
not complete -
the behaviour publishes nothing that blocks or stops the tick, while `IsComplete` still answers
whatever else reads it directly (rendering, `GetBlockInfo`).

## `ExRccSettings`

What a broken mega-block gives back is a balance question each mod answers for itself. A mod
with a ratio and no list gets every ingredient at the ratio; a registered list, even an empty one,
opts into a split: the codes it lists return at the ratio and every other ingredient whole, so
an empty list loses nothing. `ExRccSettings` is the registry for the
fraction and the list, resolved at break time from the block's `Code.Domain`, so two mods on one
server can hold different values.

```csharp
public static class ExRccSettings
{
    public static void RegisterBrokenDropsRatio(string domain, Func<float> ratio);
    public static float? BrokenDropsRatio(string domain);   // null if the domain didn't register

    public static void RegisterBrokenDropsLost(string domain, IEnumerable<string> codes);
    public static IReadOnlyList<string>? BrokenDropsLost(string domain);   // null if never registered; empty if registered empty
}
```

Register at startup, wiring the getter to your [config](Config-System) so players can tune it live:

```csharp
ExRccSettings.RegisterBrokenDropsRatio("iiex", () => IiexValues.BoilerSalvageRatio);
ExRccSettings.RegisterBrokenDropsLost("iiex", ["game:clay-*", "game:mortar"]);
```

Each entry of the lost list is a full code with a domain, matched as a wildcard (`WildcardUtil.Match`)
against the code of the returned stack. That is the resolved code the player paid, after
`storeWildCard`, never the stage's wildcard. An entry with no domain throws `ArgumentException` at
registration. A listed stack returns `GameMath.RoundRandom(rand, size * ratio)` items, an unlisted
one its full size. A later registration for a domain replaces the earlier list, and one from another
assembly logs a warning naming both.

The declarative form is the block JSON, beside `brokenDropsRatio`, and the definition builder writes it:

```jsonc
"properties": { "brokenDropsRatio": 0.5, "brokenDropsLost": ["game:clay-*"], "stages": [ /* ... */ ] }
```

```csharp
new ConstructionStages().BrokenDropsLost("game:clay-*");
```

The registered list replaces the JSON list; the two are never merged. A block with neither returns every
stack at the ratio, and stage 0 has no stage refund.

That is the whole integration: the behaviour reads the getter and the list on every break, falls back
to the block's own `brokenDropsRatio` and `brokenDropsLost` JSON properties when the domain registered
nothing, and scatters the materials itself from its `OnBlockBroken` - not from `Block.GetDrops`, which returns nothing for a
constructable block. A break in creative mode drops nothing.

A mega-block that should not also drop its own frame item needs `GetDrops` overridden to return
`[]` on the controller block: a JSON `drops: []` is not honoured for variant blocks.

## Related pages

- [Config System](Config-System) - back the salvage ratio with a live-editable value.
- [Recipe Costs](Recipe-Costs) - RCC stage costs are also adjustable per cost profile.
- [Helpers & Renderers](Helpers-and-Renderers) - `ToggleAnimator`, the same animator plumbing for a
  machine that is animated but not built in stages; its `Rebuild` re-runs the pose given to `Initialize`
  and carries the clips the same way.
