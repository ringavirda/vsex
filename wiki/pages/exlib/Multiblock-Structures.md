# Multiblock Structures

A multiblock is a machine bigger than one block. Two quite different things go by that name, and
exlib carries both.

The first is a single block with an oversized model: a blower, a boiler, a press whose shape sticks
out into the cells around it. The game gives such a block collision and a selection box in its own
cell only, so the player walks straight through the half of the machine that is only a model, and
can build in the space it appears to occupy. exlib fills the rest of the shape with an invisible
**filler** block that has real collision, and reroutes everything a player can do to a filler cell
back to the block that owns it. A filler cell can also carry a behaviour of its own, so the corner
of a machine can be where its power port or its pipe connector lives.

The second is a machine the player builds out of ordinary blocks, to a design you publish: a blast
furnace of firebricks around a core, or the `SmokeStack` sample's 72-cell chimney. There you need to
know whether the player got it right, to keep the machine from running while it is wrong, and to
show what is missing rather than leave the player counting bricks. exlib gives you a base block
entity - a block entity being the object the game attaches to a placed block to hold its state and
run code - that re-checks the pattern on a timer, calls you on each transition between complete and
incomplete, and draws a hologram of the missing blocks when the player right-clicks with sneak and sprint held.

Take either without the other, or both at once. Both start from a shape, drawn once as ASCII art in
C# or in JSON, and neither asks you to think about rotation: you author facing north and exlib
rotates the layout to the angle the block was placed at.

## One grid, three uses

You draw a shape as rows of characters, one character per world cell, and say in a legend what each
character means. Both builders on this page - `MultiblockLayoutBuilder.Layer`/`Slice`/`Face` for the
pattern a player must build, and `FillerLayoutBuilder.Layer`/`Slice`/`Face` for a mega-block's
footprint - draw over one core, `ExpandedLib.Structures.CellGrid`, so what you learn here serves
both.

The three verbs are three ways to cut the same box; pick whichever makes your shape easiest to read.
`Layer` is a floor plan, rows +Z and columns +X, one grid per Y level, and it suits anything wide and
low. `Slice` is a front elevation at a fixed X (rows -Y from the top, columns +Z) and `Face` the
same at a fixed Z, looking along -Z (rows -Y from the top, columns +X); both suit anything tall,
where a floor plan would mean a dozen near-identical grids. One layout may mix them: draw the floor
with `Layer` and add a chimney with `Slice` in the same builder.

```csharp
.Slice(0, """
           M##
           0##
           """)
```

draws a two-cell-tall, three-wide elevation at X=0: the top row's leftmost cell is `M`, the bottom
row's leftmost is the principal (`0`), the cell the block itself stands in and the origin every
other cell is measured from. `SymbolLegend<T>` is the matching legend core: it maps a grid's symbols
to whatever a builder resolves them into. It takes one policy for a symbol mapped twice - `Throw`
for a code-first layout, where a duplicate is a mistake, `Replace` for a filler footprint, where a
later declaration is meant to win - and it reports a symbol declared but never drawn, which is how a
typo in a grid surfaces at build time rather than in game.

## The filler system

A "mega-block" is one block whose model spans more than its own cell. The filler system gives it
collision everywhere it looks solid, by placing invisible `exlib:structurefiller` blocks in the
other footprint cells. They render nothing, they are solid, they are hidden from the handbook, and
every player-facing operation on one is forwarded to the block that owns the footprint.

### Declaring the footprint

The footprint is a list of cell offsets, and the block that owns it is the **principal**, or
controller. exlib reads that list through `IFillerHost`, which you rarely implement yourself:
`BlockFilledMegastructure` already does, by reading the block's `Attributes["fillerOffsets"]`, so a
block deriving from it only has to supply that attribute. Supply it in JSON, or code-first from an
`ExBlockDef` builder with `FillerOffsets(IEnumerable<FillerCellSpec>)`, as `BlockBoilerCornish`
does:

```csharp
.FillerOffsets(
  StructureFootprint.Layout(f =>
    f.Origin(-1, -5)
      .Slab('_', BlockFacing.DOWN)
      .Slab('M', BlockFacing.DOWN)
      .Solid('I')
      .Port('S', BlockFacing.UP, "pipe")
      .Port('E', BlockFacing.EAST, "pipe")
      .Layer(0, """
      # # E
      # # #
      ...
      """)
  )
)
```

A class that implements `IFillerHost` directly supplies `FillerOffsets`. `StructureAngle`, the turn in
degrees (0, 90, 180 or 270) that takes the north-frame layout to the variant's placement, defaults to the
block's `side` variant, or its `orientation` variant without one, plus its `structureTurn` attribute,
folded below 360. `structureTurn` (degrees in quarter turns, default 0) is for a block whose footprint is
authored turned from that variant. A host whose turn comes from elsewhere overrides `StructureAngle`.

`allowAttach` (default `false`) decides whether other blocks may attach to that filler cell. Leave
it off for the body of a machine, so a player cannot hang a ladder off thin air; turn it on where
the shape is a platform or a wall you want treated as real.

A code-first definition with a layout file (below) drops every `allowAttach` of its `fillerOffsets` rows, those
from the `Attach`, `'+'` and `Host` glyphs included. List the faces that take a block in the layout instead.

`attachFaces` narrows that to chosen faces: a string of the letters `n e s w u d`, each at most once,
written in the north frame and turned with the block. `"eu"` lets blocks attach on the east and top
faces only, `""` on no face, and an absent key leaves `allowAttach` to decide all six. When both keys
are present `attachFaces` wins and `allowAttach` is ignored. A letter outside `neswud`, a repeated
letter, or `allowAttach: true` in the C# `FillerCellSpec` together with `AttachFaces` throws
`ArgumentException` from `StructureFootprint.Validate`. In the layout builder, `AttachOn(symbol, faces)`
registers a glyph that attaches on those faces only (no faces means none), and
`StructureFootprint.WithAttachFaces(cells, attaches)` fills the letters from a predicate called once per
cell and face in `BlockFacing.ALLFACES` order, clearing `AllowAttach`. A placed filler answers
`BlockEntityStructureFiller.AttachesAt(face)`; fillers saved before the key existed keep `allowAttach`.
An opted-in cell takes an attachment only on a face its collision boxes cover whole (to 1/64 block); a
ring, rim or open-frame cell with partial boxes refuses it. `FillerFaces.Solid(accessor, pos, face)` gives
the same answer to code that asks whether a face is solid, and a block that is not a filler answers its own
SideSolid.

`StructureFootprint.MirrorX(cells)` gives the other hand of a footprint: each cell's x changes sign, and the east
and west of `attachFaces` and of a port's face swap. It throws `ArgumentException` for a cell with a collision or
selection box, a control, a door or a reach, and for one hosting a behaviour on an east or west face.
`MultiblockLayoutBuilder.MirrorX()` does the same for a multiblock layout: it reflects the drawn cells across the
anchor, swaps east and west in `Connector` faces and in the direction segments of `Legend` codes, and turns a
`FreeTurn` part about the reflected cell. `LegendAnyFacing` codes and the grids stay as drawn, and a second call
restores the drawn structure.

`FillerFaces.Passes(accessor, pos, face)` asks whether something passes through a face: a network connector of
the block, of a membership on its block entity or of a filler's port, or a mechanical power connector of the
block or of a behaviour its filler hosts. A support does not stand against such a face.

### Placing and removing fillers

Something still has to put the fillers in the world when the machine is placed and take them out
when it is broken. `StructureFillers` is that helper. It resolves the declared offsets against a
position and a placement angle - you author them in the block's north orientation and it rotates
them for you - and then places, checks or clears the cells.

```csharp
public static class StructureFillers
{
    public static AssetLocation FillerCode { get; set; }   // default "exlib:structurefiller"

    public static List<FillerOffset> ReadOffsets(JsonObject? offsetsNode);
    public static List<FillerCell> FootprintCells(IFillerHost principal, BlockPos principalPos, int angle);
    public static bool CanPlace(IWorldAccessor world, IEnumerable<FillerCell> cells);
    public static bool CanPlace(IWorldAccessor world, IEnumerable<FillerCell> cells, IPlayer? player);
    public static List<BlockPos> ClaimedCells(IWorldAccessor world, IEnumerable<FillerCell> cells, IPlayer? player);
    public static BlockPos? EntityInTheWay(IWorldAccessor world, Block principal, BlockPos principalPos, IEnumerable<FillerCell> cells, bool built = false);
    public static void PlaceFillers(IWorldAccessor world, BlockPos principalPos, IEnumerable<FillerCell> cells);
    public static void RemoveFillers(IWorldAccessor world, BlockPos principalPos, IEnumerable<FillerCell> cells);
}

public readonly struct FillerOffset { public Vec3i Offset { get; } public bool AllowAttach { get; } public string? AttachFaces { get; init; } }
public readonly struct FillerCell   { public BlockPos Pos { get; } public bool AllowAttach { get; } public string? AttachFaces { get; init; } }
```

The flow in the controller block is two calls at placement and one at breaking. Check the footprint
is clear before you place anything, so a half-placed machine cannot exist, and clear the fillers on
break, so the player is not left with invisible solid cells in the air:

```csharp
// In TryPlaceBlock: bail if the footprint is in another player's land claim or isn't clear, or a player or animal stands in it.
var cells = StructureFillers.FootprintCells(this, blockSel.Position, placeAngle);
if (StructureFillers.ClaimedCells(world, cells, byPlayer) is [var claimed, ..]) {
    world.Claims.TryAccess(byPlayer, claimed, EnumBlockAccessFlags.BuildOrBreak); // names the owner to the player
    failureCode = "claimed";
    return false;
}
if (!StructureFillers.CanPlace(world, cells)) { failureCode = "notenoughspace"; return false; }
if (StructureFillers.EntityInTheWay(world, this, blockSel.Position, cells) != null) { failureCode = "entityintersecting"; return false; }
// ...place the controller block, then:
StructureFillers.PlaceFillers(world, blockSel.Position, cells);

// In OnBlockRemoved, which only a block that is really gone reaches: clear the fillers linked to this controller.
StructureFillers.RemoveFillers(world, pos, cells);
```

`ExFilledMegastructure` refuses both itself. A block of another class asks both, and so does a click
that claims further cells on a standing machine.

`PlaceFillers` and `RemoveFillers` are server-side. `RemoveFillers` only clears cells actually
linked to the given principal, so two mega-blocks standing shoulder to shoulder do not tear holes in
each other when one is broken.

> **Per-cell collision gotcha.** The filler block must declare `sidesolid: true` (and a real
> collision box) for the engine to treat each cell as solid. Without it the mega-block has only
> single-cell collision regardless of fillers.

### Cells taken after placing

A part that grows once it stands asks `FootprintClaims`, on the server. `Claim` lays a filler in every cell
asked for, or in none: a cell that is not loaded, holds a block the filler cannot replace or has an entity in
it is returned and nothing is laid. A cell the part already holds refuses nothing. `Free` gives cells back.
`Claim` reads no land claim: where a player makes the part grow, ask `StructureFillers.ClaimedCells` first with the
cells it does not hold yet.

A cell beyond the declared footprint is listed by `IClaimedCells.ClaimedCells` on the block entity, from the
entity's saved state. `BlockFilledMegastructure` then clears it with the part and the load pass leaves it.
Its boxes are the ones its `FillerCell.CollisionBoxes` gives: null is the full cube, an empty array no box at all.
Claim first and set that state after; to give back, `Free` first. A block that overrides `ReservedCells` adds
the claimed cells itself.

### A standing footprint at load

A filler cell saves its port face, behaviours, boxes and attach flags, so a machine placed before
its block's footprint changed still carries the old ones. On the server, exlib compares them with
the declaration as the principal's chunk column or a cell's loads. A cell that differs is laid to
the declaration; a hosted behaviour whose code stays keeps its saved tree. A cell that matches is
not touched. A filler the principal no longer reserves is cleared, and so is one whose principal's
cell is loaded and holds air, as when the machine was broken while the cell's column was not. A
principal that is an unknown block keeps its fillers. A declared cell that is gone, even if free, or
holds anything but this principal's filler is left as it is and logged once per server run. A cell
in a column that is not loaded is done when it loads. Cells a block reserves beyond its
`FillerOffsets` are laid by its own code and are not compared.

### Per-cell interactions (optional)

By default a click anywhere on the footprint is a click on the controller, and a wrench on any
cell turns the controller as if its own cell was hit, which is what you want most of the time; a firestarter or torch on any cell lights the controller the same way, when the controller is ignitable, and a vanilla bellows set against any cell blows on the controller, which can take the blast only at the cell and face it chooses. When the cells should mean different things - a hatch at the front, a hopper on
top - the controller implements `IFillerInteractionTarget`. The filler then forwards the click along
with the position of the cell that was clicked, and you decide from there:

```csharp
public interface IFillerInteractionTarget
{
    bool OnFillerInteractStart(IWorldAccessor world, IPlayer byPlayer, BlockSelection principalSel, BlockPos clickedCell)
        => this is IClickPipelineHost host && host.Clicks.Run(world, byPlayer, principalSel, clickedCell);
    bool OnFillerInteractStep(float secondsUsed, IWorldAccessor world, IPlayer byPlayer, BlockSelection principalSel, BlockPos clickedCell);
    void OnFillerInteractStop(float secondsUsed, IWorldAccessor world, IPlayer byPlayer, BlockSelection principalSel, BlockPos clickedCell);
    WorldInteraction[] GetFillerInteractionHelp(IWorldAccessor world, BlockSelection principalSel, IPlayer forPlayer, BlockPos clickedCell);
    bool TakesHeldBlock(IWorldAccessor world, IPlayer byPlayer, BlockPos clickedCell) => false;
    bool UsesPlainClick(IWorldAccessor world, IPlayer byPlayer, BlockSelection principalSel, BlockPos clickedCell) => false;
}
```

A controller that implements `IClickPipelineHost` takes the start of the click through its pipeline instead and
leaves `OnFillerInteractStart` to the interface's default, which runs that pipeline (see
[Answering a click in one order](#answering-a-click-in-one-order)).

`TakesHeldBlock` returning true also stops hand assembly from claiming an unsneaked click on that cell, so a part held in hand can pay a construction stage; a sneak click still places it. The client asks it too, so answer from state the client has.

An unsneaked click with a hand-assembled part held that makes no joint at the aim reaches the principal as any held item's does, and a filler cell forwards it. `UsesPlainClick` returning true also shows no placement there and leaves the shown one unstepped. It is asked on the client only.

### Neighbour changes (optional)

A controller that must react when the ground around its footprint changes, such as a bed that breaks when the pit it stands in is dug out, implements `IFillerNeighbourTarget`. When a block next to a filler cell changes, the filler calls it on the server with the controller's position, the filler's position and the changed block's position. A controller without it is not called, and the client never calls it:

```csharp
public interface IFillerNeighbourTarget
{
    void OnFillerNeighbourChanged(IWorldAccessor world, BlockPos principalPos, BlockPos fillerPos, BlockPos neighbourPos);
}
```

`BlockStructureFiller` and `BlockEntityStructureFiller`, the invisible block and its block entity,
reroute break, pick, drops, sounds, HUD info and interaction help to the controller with no code
from you. The block entity stores the `Principal` position link, which is how a filler knows whose
cell it is, plus optional network-port config (`PortFace`, `PortNetworkType`). That last pair is
what lets a filler cell expose a [network](Block-Networks) connector on the controller's behalf, so
a pipe or a power shaft joins the machine at the cell where its model actually has a socket, not at
the controller's own cell.

Breaking any filler runs the controller's `OnBlockBroken`, then clears the struck cell if the
controller's block is gone. A controller that keeps itself through its own break, such as a shovel
dig that leaves the structure standing, keeps every filler, the struck one included. A cell the break
handed to a filler of another controller is left alone.

### A break may be refused

A reinforcement, or any behaviour another mod puts on your block, can stop a break, and `Block.OnBlockBroken` then
returns with the block still in place. An `OnBlockBroken` of yours that drops or clears what the block holds reads it
before the base call and acts after it, only where the block is gone:

```csharp
ItemStack[] held = Held(world, pos);
base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier);
if (BlockBreak.Stands(this, world, pos))
  return;
foreach (ItemStack stack in held)
  world.SpawnItemEntity(stack, pos.ToVec3d().Add(0.5, 0.5, 0.5));
```

An `OnBlockExploded` asks `BlockBreak.StandsBlast` after its base call instead. A blast only stages the removal, so what
the block holds can still be read then.

A break that never calls the base, such as a dig that takes one layer, asks `BlockBreak.Refused` once before it takes
anything. A block entity's `OnBlockBroken` runs only for a break nothing refused. `BlockLaws`' `refused break` law
strikes every block of a mod so.

### One reinforcement for the whole structure

A structure of fillers needs reinforcing only once. Whichever cell a player uses the plumb and square or a padlock on,
the game's reinforcement is kept at the controller's cell, so it protects every cell of the structure, and a hit on any
of them wears down the same strength. You write nothing for it: exlib turns each read and write of the reinforcement at
a filler to its controller. A padlock needs the game's `Lockable` behaviour on the controller's block.

An explosion takes strength from the structure once, however many of its cells it reaches. In a world where players
reinforced the cells one by one before, the strengths are added up at the controller, unless they belong to different
owners. Then they stay where they are and the strongest one counts.

### Controls and selection boxes

A cell can take its own boxes, apart from the collision that holds the block up. A `fillerOffsets` row
(and the principal's own cell, `attributes.principalCell`) reads these keys, all in cell units 0..1 in
the north frame:

- `collisionBoxes`: absent is the full cube, `[]` is no collision.
- `selectionBoxes`: absent selects one box over the collision boxes and shut door leaves (none when there
  are neither), `[]` leaves the cell unselectable.
- `controls`: `[{ id, box }]`. A box equal within 1e-4 to a `selectionBoxes` entry names that entry; any
  other is appended after the entries.
- `doors`: `[{ control, shut, open, opening, openCollides }]`.
- `reach`: `[{ x, y, z, ...box keys }]`, boxes the cell serves over a free cell; see below.

A box object in `collisionBoxes`, `selectionBoxes`, `particleCollisionBoxes` or `controls` may carry `stage`
(the first construction stage it stands at, default 0) and `until` (the first stage it is gone at, default
never), so a part is built in the stage that pays for it. A single `collisionBox` takes `stage` and `until`
beside its corners. `CellBoxes.At(stage)` is the cell as it stands at a stage, `CellBoxes.From(stage)` stages
every box of a hand-written cell from one stage, and `StageSpan` is the pair. `ControlBoxes` reads the built
stage from the principal's `ExRightClickConstructable`, and a stage whose new collision boxes hold an
interactable entity is refused as vanilla refuses a block placed over one.

Code-first, `FillerCellSpec` carries the same keys as `CollisionBoxes`, `SelectionBoxes`, `Controls`
(`ControlBox`) and `Doors` (`DoorLeaf`), and `WithBoxes` sets all four by offset on the result of
`StructureFootprint.Layout`, throwing on an offset no cell has. `CellBoxes` is the same data for one cell:
`CellBoxes.Read(row)`, `WriteTo(row)`, and `Turned(angle)` (or `Turned(func)` for a 3D rotation) keeping
the ids and leaves. `ExBlockDef.PrincipalCell(CellBoxes)` writes the principal's cell.

The block-level table `attributes.controls`, written by `ExBlockDef.Controls(params BlockControl[])`,
names each control once: its `Id`, `Kind`, `AlsoIds` and the construction `Stage` that builds its part
(0 when it stands from the start). `BlockControls.Of(block)` reads it. A row of kind `part` is a fixed
piece: its box is outlined on its own and a hit on it is a body hit.

A filler finds its row on the principal block's `fillerOffsets` at the north offset of its own position
(the offset turned back by the host's `StructureAngle`) and answers with it in every placed facing; the
boxes saved on the cell are read only when the principal is gone or its definition has no row there.
Collision is the shut door leaves (open ones only with `openCollides`), then the body. Selection is the
door leaves, then the control boxes, then the body boxes, so on a tie the earlier-listed box wins.

Each control and door has a state: `Shown` (the default, a door shut), `Open` or `Hidden`. The principal's
block entity and each of its behaviours may implement `IControlStates` and answer `StateOf(controlId)`, null
for an id they do not own; `ControlBoxes.StateOf` combines the answers as Hidden if any says Hidden, else
Open if any says Open. A Hidden control drops its box and its leaves; a cell left with no selection by that
selects as its collision body, except on a block whose table names a part, where the cell stays
unselectable. `ExRightClickConstructable` answers Hidden for a control in the block's
`controls` table whose `Stage` is above the completed stage. Nothing per state is saved on a filler.

A body whose shape follows its contents, such as a bed that rises and falls, answers its collision from its
block entity: the entity implements `ICellCollision` and `CollisionAt(northOffset, angle)` returns the cell's
boxes in the placed frame, or null to keep the row's boxes. A filler asks it when its `fillerOffsets` row
carries box keys, and the principal's own cell asks it when the block has a `principalCell` and is a
mega-block, an `IFillerHost` node or a `ControlBoxes.Collision` caller; a node that is no `IFillerHost`
never asks. Selection stays row-driven. The state must be in the entity's tree and the server must call
`MarkDirty(true)` on every change, so the client's copy answers the same, as vanilla's coal pile does.

A cell with boxes of its own and no row, such as one an `IClaimedCells` part takes as it grows, selects as the
one box over them. Where that box would cover a gap, the entity implements `ICellSelection` and
`SelectionAt(cell)` returns the cell's selection boxes in the placed frame, or null to keep the one box.

The principal's own cell answers from `attributes.principalCell` the same way. `BlockFilledMegastructure`
and `BlockNetworkNode` read it themselves: a mega-block turns the cell by its `StructureAngle`, a node that
is an `IFillerHost` does the same, and any other node turns it by its orientation's 3D rotation with the ids
kept. A principal of any other base adds two overrides, `GetCollisionBoxes` returning
`ControlBoxes.Collision(this, accessor, pos) ?? base.GetCollisionBoxes(accessor, pos)` and `GetSelectionBoxes`
the same with `ControlBoxes.Selection`; both turn the cell by the block's `StructureAngle`, or by
its `side` or `orientation` variant when it is not an `IFillerHost`, and return null without a
`principalCell`.

The id rides the selection box as the game's `CuboidfWithId`.

### Boxes over a free cell

A cell may carry pieces that stand in a cell the structure does not fill, such as a shaft that leaves the
machine's edge. Each `reach` entry names the cell by its offset `x`, `y`, `z` from the carrying cell, in the
north frame, at any distance and never (0, 0, 0), and takes the box keys above (`collisionBoxes`,
`selectionBoxes`, `controls`, `doors`, with `stage` and `until`) in the reached cell's own units 0..1.
Boxes are meant to lie inside that cell. An entry without `collisionBoxes` has no collision; a nested
`reach` is ignored. The carrying row keeps its own boxes, and a row with only `reach` still has the full cube
as its collision. `Turned(angle)` turns each offset with the structure. Code-first, `FillerCellSpec.Reaches`
holds `CellReach` entries (an offset and a `CellBoxes`), which `WithBoxes` sets with the other members.

The reached cell is selected and collided with where the pieces stand, though no block of the structure is
there. A look through it hits the nearest of its own block's box and the reaching boxes, its own box winning a
tie. The selection then reports the carrying cell as its position, with `HitPosition` in that cell's units
(outside 0..1 on the reach axes) and the box's control id, so a click goes to the principal through the
router like a click on a filler. An entity that moves over the reached cell collides with the pieces. The
carrying cell's own look skips them. `ControlBoxes.Compose` returns them as `ReachBox` entries (the box moved
into the reached cell, the offset in `Reach`, the control id kept), and `FillerFaces` ignores a box lying
outside its cell when it decides whether a face is solid.

`FreeCellReach` is the index from a reached cell to the cells reaching into it: a structure is indexed when
its principal's block entity initialises or one of its fillers loads or is placed, and `OwnersOf(cell)` reads
it. A principal without a block entity that loads after its fillers is not indexed until one of them loads
again.

### Layout files

A block can take its boxes from a layout file instead of `fillerOffsets` rows. `attributes.layout` is
`"<domain>:<group>/<name>"` and names `assets/<domain>/layouts/<group>/<name>.json`. The files
are read once per world on both sides, after the JSON patches. Code-first the reference is
`ExBlockDef.Layout(reference)`, or `LayoutByType(typeWildcard, reference)` per variant.

The layout holds every cell the block occupies, its boxes and controls and the elements each construction
stage draws, and it may list the faces of a cell that take a block. Beside it the definition keeps what a cell
does: `fillerOffsets` rows of `x`, `y`, `z` and `allowAttach`, `attachFaces`, `behaviors`, `portFace` or
`portNetwork`, for the cells that have one. It
names every construction stage (`ConstructionStages.Stage(name, configure)`), since the layout refers to a
stage by name. A box key in a row, a row of a cell the layout lacks, `principalCell`, `controls`, a
stage's `addElements` or `removeElements`, or a stage with no name fails the layout.

`BlockLayouts` answers for a block either way, from its layout or, without one, from its attributes:
`Of`, `FillerOffsets`, `PrincipalCell`, `Controls`, and `FillStages` for the elements of its stages. An
`IFillerHost` of any other base than `BlockFilledMegastructure` returns `BlockLayouts.FillerOffsets(this)`
from its `FillerOffsets`. A layout that fails its check is logged once with the file and the JSON path of the
field, and the block stands on its vanilla box. The elements are checked against the block's shape, and the
first stage's against the `selectiveElements` of the definition when it has any.

A layout that no `attributes.layout` names is no footprint: `BlockLayouts.ReadFile(reference)` returns it for
code that places its cells itself, and throws `LayoutException` for a file that is missing or fails its
check.

A cell's `attachFaces` in the layout is the same string as a row's, and says which faces of the cell take a
block on a plain right click, `""` for none. On a filler cell it stands in place of the row's keys, and a row
with `attachFaces` or `allowAttach: true` for that cell fails the layout, as does a letter outside `neswud`, a
repeated one or a value that is no string. For example, `{ "at": [1, 0, 0], "attachFaces": "eu" }` takes a
block on its east and top faces. On the cell `[0, 0, 0]` it covers the principal of a
`BlockFilledMegastructure`: without the key the principal takes blocks as any block does, and with it a block
that needs a support stands on a listed face the cell's collision boxes cover whole. A plain click with a block
on a face left out places nothing. A sneaking click places it, and a click that the machine or a fire answers,
or that turns the held block, does that. `BlockLayouts.PrincipalAttachFaces(block)`
reads the principal's letters, in the north frame.

The file is schema 1, `"schema": 1` at its root (`build/schemas/layout.1.json` in the package):

- `cells`: every cell the block occupies, a cell with no box key a full cube:
  `[{ at, collision, selection, particle, controls, doors, reach, attachFaces, pinned, emptied }]`. `collision`,
  `selection` and `particle` are lists of boxes, each `{ box: [x1, y1, z1, x2, y2, z2], stage, until, pinned }`,
  its `box` in sixteenths of the cell, north frame. `stage` and `until` are stage names of the definition: the
  first stage the box stands at and the first it is gone at. A `pinned` box, door or cell was set by hand, not
  derived. An entry of `controls` is a control's `id` and its `box`. `reach` entries are offsets (`at`) into
  cells the layout does not occupy, with their own boxes. `emptied` marks a cell that has no collision and no
  selection; boxes may stand beside it when each starts at a refit's stage, and the machine then holds the cell from its first stage
  while the refit only gives it boxes.
- `doors`: the door leaves of a cell. `control` is the door's control id, `shut` and `open` are the leaves in
  either state and `opening` the opening the door clears, each a list of bare six-number boxes. `openCollides`
  keeps collision on the open leaves, and `within` names the control of the door this one is set in.
- `controls` at the root: `[{ id, kind, alsoIds, stage, elements }]` declares every control id a cell or door
  names, with the keys of an `attributes.controls` row and `elements`: the `id`, its `kind`, and in `alsoIds`
  the ids a click on it may also act as, in the order tried. `stage` is a stage name. `elements`
  holds the paths of the shape's elements the control's box is measured from, a path after `-` left out of
  those before it; the game reads them only to check them.
- `stages`: `[{ name, elements, removes }]`, one entry per stage of the definition under its `name`: the paths
  of the shape's elements it draws (`Root/Base`), and in `removes` those it draws no more. A stage named on one side only
  fails the check, as does an element the shape lacks, of a stage or of a control.
- `moving`: the parts that move, an object by name, so a patch can add one. See [Moving parts](#moving-parts).

The box editor of the shape tool (`python3 tools/shapes/boxedit` in the repository, `exlib-shapes serve` with a built
page) draws the machine at a stage and edits the boxes of this file. For a machine with
[refits](Construction) press a refit's stage in its row under the stage slider: the boxes added then start at that
stage. A box of the base that the refit replaces is chosen and its `Gone from` set to the refit's stage, which
writes `until`.

`LayoutAsset.ToCellBoxes` gives the cells as `CellBoxes.Read` gives them from `fillerOffsets` rows, and
`ToControls` the control table. `LayoutNamesGenerator` emits `<Name>Layout.Controls.<Id>` and
`<Name>Layout.Stages.<Name>` constants for each layout among the mod's `AdditionalFiles`.

### Routing a click by control

A click on a control box reaches the controller with the box's id: the filler keeps the id when it moves the
selection to the controller's cell, in start, step, stop and the interaction help. `ControlRouter` turns that
id into a handler. The controller builds one router and gives it to its `ClickPipeline` (see
[Answering a click in one order](#answering-a-click-in-one-order)); a block with no pipeline calls `Route` from
`OnFillerInteractStart`, or from `OnBlockInteractStart` for a hit on its own cell:

```csharp
static readonly ControlRouter Router = new ControlRouter()
    .Verb("anvil", held => held == null, c => PlaceStock(c))
    .Verb("botdie", held => IsDie(held), c => FitDie(c))
    .Body(c => ShowState(c));

public bool OnFillerInteractStart(IWorldAccessor world, IPlayer byPlayer, BlockSelection sel, BlockPos cell)
    => Router.Route(world, byPlayer, sel, cell);
```

A hit tries the hit id, then its `alsoIds` from the `controls` table, each against its handlers in
registration order whose held-item predicate accepts the stack (null takes any); the first runs and its
answer ends the routing. A handler takes a `StructureClick` (the world, the player, the selection at the
controller, the clicked cell, the id, the held stack and the sneak and sprint keys) and answers a `ClickAnswer`:
`Taken` and `Refused` end the click and latch a control's hold, `Refused` sends its line from the server, and
`Pass` asks no later handler. When no handler takes the held item `Route` returns false, so the machine-wide
verbs and construction run as for any hit. In the example the anvil lists `botdie` in its `alsoIds`: an empty
hand on the anvil places stock, a die fits the die, and a wrench takes neither.

A body hit, a hit on a control whose state is Hidden, a hit on a part, and a hit on a box with no handler for any
of its ids, goes to the `Body` handler, which holds
the machine-wide verbs only, as block info. A control's handler never runs on a body hit, and with no `Body`
the click returns false, so a cell with `allowAttach` still places the held block. `ControlHit.Of` gives the hit
from a selection and `ControlHit.LookedAt` from the player's look, for block info and help: looking at an
instrument shows that instrument's reading, and looking at the body the machine's general lines. `LookedAt` is
empty for a cell off the structure.

### Moving parts

A layout's `moving` section gives the parts of the shape that move, each with the source of its pose and the boxes it
carries. The block follows the parts' boxes wherever the pose puts them: selection and collision, clipped to each cell
and turned with the block.

```json
"moving": {
  "turret": { "element": "TurretGroup/Turret", "source": "clip", "control": "turret",
              "boxes": { "selection": [[4, 2, 4, 12, 10, 12]], "collision": [[4, 2, 4, 12, 10, 12]] },
              "sweeps": true },
  "needle": { "element": "Gauge/Needle", "source": "value", "value": "pressure",
              "from": [0, 0], "to": [8, 270], "axis": "z" },
  "shaft":  { "element": "Drive/Shaft", "source": "spin", "value": "drive", "axis": "x", "ratio": 1 },
  "work":   { "parent": "Bed", "source": "attachment", "value": "piece" }
}
```

| Key | Meaning |
| --- | --- |
| `source` | `clip`, `value`, `spin` or `attachment`. |
| `element` | Path of the shape's element from its root. |
| `parent` | An attachment only: the element it rides on, in place of `element`. |
| `control` | A control of the file; the part's selection boxes carry its id, and it is left out while the control is Hidden or not yet built. |
| `boxes` | `selection` and `collision`, lists of six numbers in voxels of the north frame from the principal cell's min corner, at rest. |
| `sweeps` | A click is admitted anywhere in the box swept since the last tick. |
| `stage` | The construction stage the part first stands at; without it, the first. |
| `value` | Every source but `clip`: the name the block supplies. |
| `from`, `to` | `value` only: a value and the degrees or voxels the element stands at there. Past either end it stays at that end. |
| `axis` | `value` and `spin`: `x`, `y` or `z`, at the element's rotation origin. |
| `move` | `value` only: `turn` (the default) about the axis, or `slide` along it. |
| `ratio` | `spin` only: turns of the part per turn of the angle, 1 when absent. |

The principal's block entity or one of its behaviours implements `IMotionSource`: `Motion` for the clips that play,
`MotionValue(name)` for the numbers (a spin's angle in degrees), and `PreviousMotion` and `PreviousMotionValue` for one
server tick before. The block implements `IMotionValues` and lists the names; the load check fails a part whose value the
block does not list, and a listed value no part names. It also fails an element the shape lacks. The pose is that of
[Motion](Motion), and a part's box is the box around its posed corners. A box shows in a cell of the footprint the layout
gives boxes; a cell with no box key stays a full cube.

### Answering a click in one order

`ClickPipeline` answers the start of every right-click on a machine, on its own cell and on its footprint. The
block implements `IClickPipelineHost` and builds one pipeline in its constructor:

```csharp
public ClickPipeline Clicks { get; }

public BlockMyPress() {
    Clicks = new ClickPipeline()
        .Before("crowbar", c => IsCrowbar(c.Held) ? Pry(c) : ClickAnswer.Pass)
        .Controls(Router)
        .Rule("hopper", c => c.Held == null ? ClickAnswer.Pass : Fill(c));
}
```

A filler hands a host the click itself, and a `BlockFilledMegastructure` does so for its own cell; a block of
another class calls `Clicks.Run` from its `OnBlockInteractStart`. On the own cell of a `BlockFilledMegastructure`,
as on a filler cell, a sprint click with an art-pigment item held that nothing took is swallowed, so no decor is drawn.
A host may still implement `IFillerInteractionTarget`: the filler asks it for the step, the stop, the help and the
held-block answers, and runs the pipeline for the start, so the host leaves `OnFillerInteractStart` to the interface's
default.

`Run(world, player, principalSelection, clickedCell)` asks these in turn, and the first answer other than `Pass`
ends the click. A machine whose block carries `Lockable` and is padlocked against the player passes
the click after step 1 and asks nothing else (`BlockLock.Refuses`).

A finished machine passes a click made with the plumb and square or a padlock in hand after step 1, so the item answers
it. An unfinished one asks its steps as for any other item. A block that answers a click itself asks
`BlockLock.HoldsProtection(player)` and returns false.

A block that does an act of its own asks `Protection` whether the player may, over land claims, padlocks and
reinforcement together. The act is `Use` for a click that works the block and `BuildOrBreak` for laying cells or taking
work away; reinforcement without a padlock stops only the second.

```csharp
if (Protection.Refuses(world, player, EnumBlockAccessFlags.BuildOrBreak, pos))
  return true;
```

Ask `Use` on both sides: only the client shows the line. Ask `BuildOrBreak` on the side that does the act. `Refusal`
answers the same without telling the player.

A pipeline given `LeavesToPlacement(predicate)` passes, between the padlock and step 2, every click the predicate
answers true for: one the held item answers itself, as a crucible that pours, or a held block the engine places
against the machine, which an unfinished construction would otherwise take.

1. The build projection, when sneak and sprint are both held.
2. The `Before` rules, in the order they were added.
3. The construction, until every stage the machine needs is built: all but the optional ones and those past
   `WorksFrom`. It asks the block's behaviors.
4. The `ControlRouter`: the control hit, or the body. Sneak with a block in hand skips it, unless the pipeline
   was given `TakesBlocks()`. On a footprint cell a placeable block in hand reaches the pipeline only when the
   next stage takes it, the host's `IFillerInteractionTarget.TakesHeldBlock` answers true, or it is a liquid
   container or an igniter.
5. The `Rule` rules, in the order they were added.
6. The block's behaviors, for a click on the machine's own cell that has not asked them yet.

A handler gets a `StructureClick`: the world, the player, the selection at the controller, the cell clicked (the
controller's own for a direct click), the control id (null in a rule), the held stack, and whether sneak and sprint
are held (`Shift`, `Ctrl`). It answers `ClickAnswer.Pass`, `ClickAnswer.Taken` or `ClickAnswer.Refused(code, args)`. A
refusal swallows the click on both sides, and the server sends the player the line `ingameerror-{code}` filled with the
arguments. Give the same answer on both sides: the server never sees a click the client passed on.

A pipeline given `IgnoresLock()` does not ask the block's `Lockable` behavior about a click, so a padlock bars
none of the machine's work. Taking a part of the machine away is still the owner's, so the step that does it asks
`Protection` for `BuildOrBreak`.

A finished host leaves a click nothing takes to the held item, on every cell. An optional stage is paid by a verb
that calls `Clicks.Construct(click)`, which passes once every stage is built.

`WorksFrom(stage)` makes every stage after the named one optional: the machine counts as finished once that stage is
paid, and a verb pays each later stage through `Clicks.Construct(click)`. The block info and help still ask for them.

### Controls that move

A control that a part of `moving` names follows that part's pose. `ControlBoxes` appends the part's selection boxes
at the principal's `IMotionSource` pose to every cell they overlap, clipped to the cell and turned by the structure
angle, unless the control is Hidden.

A principal's block entity or one of its behaviours may implement `IControlBoxSource` and answer
`ControlBoxesOf(controlId)` with extra boxes for a control, in voxels of the north frame from the principal cell's min
corner, such as the box of a part a machine holds. `ControlBoxes` adds them to the control's selection, clipped per
cell and turned by the structure angle, unless the control is Hidden; collision is not touched.

A click on a moving control is accepted only when its hit point lies inside the box at the server's pose, or for a
part that sweeps the hull of its boxes since one server tick back, grown by `ControlHold.ClickToleranceVoxels`
(1.5 voxels) on each face; `ControlRouter.Route` refuses it otherwise, and latches the hold of a taken click on the
control's id in `Controls.HandUsingBlockSel`. While the hold runs `ControlHold.Keeps` says whether a step stays on
the control: the server when the step's box id is the latch, the client when the aim's id is the latch, when the
control moves and the aim is on any cell of the same machine, or when the pick ray passes a box of the control grown
by `ControlHold.AimGraceVoxels` (1 voxel). When the aim only crosses into another cell of the machine the game cancels with `MovedAway`; `BlockStructureFiller.OnBlockInteractCancel` asks
`ControlHold.Relatch`, which refuses that cancel and moves the latch to the new cell, and passes every other cancel
to the principal as for any filler.

### Outlining a control

The selection outline draws the control the player looks at whole. A hit on a box with an id outlines every
box with that id in the controller's cell and in each filler cell still linked to it, unless the id is a
control of kind `part`; a hit with no id, or on a part,
outlines the one box hit; boxes of other cells are drawn at their offset from the hit cell.
The boxes of a hit id that meet face to face across cells, equal on the other two axes, are drawn as one box. An open door outlines its open leaf. `ControlOutline.Boxes`
gives those boxes for a hit position, id and, for a body hit, box index, and `ControlOutline.Render` draws them in vanilla's width and
the block's own selection colour, the same for a control and the body.

`BlockStructureFiller` always answers the game's `ICustomSelectionBoxRender`; `BlockFilledMegastructure` and
`BlockNetworkNode` answer it only when the block has a `controls` table. Without a table the hit cell's own
selection boxes are drawn as vanilla draws them, so an unplanned structure of full-cube cells is not outlined
as a lattice.

### A megablock of another base

`BlockBehaviorMegablock`, registered `ExMegablock`, gives a block that implements `IFillerHost` on any base what a
megablock needs. A placement is refused with `claimed` where a footprint cell is in a land claim that does not let the player build (the right to use alone is not enough), with `notenoughspace` where a footprint cell is taken and with
`entityintersecting` where a player or creature stands in one; placing fills the cells and removing the block clears
them. It fills them inside `Block.OnBlockPlaced`, before the rest of the block's own override. The block keeps
`FillerOffsets` and `StructureAngle`. One that turns itself on placing implements `IMegablockPlacement`, whose
`PlacedBlock` the preview reads; without it the behaviour answers by [the default rule](#which-way-it-is-placed). A
block that implements `IMegablockPlacement` may also name a `SiteRefusal`, a failure code a placement
asks of the variant it puts down, not of the held block. A `BlockFilledMegastructure`, a `BlockNetworkNode`, and a
block `ExOrientable` places in player mode, ask it before the replaceable and land claim checks, room and creatures;
any other block under this behaviour asks it only once the principal cell's own checks have passed. The preview does
not ask it, so a refused site still previews green. `ExOrientable` places a megablock
behind the hand-assembly gate, lifted by `PlacingLift`, and answers what `DoPlaceBlock` returns.
`MegablockFootprint.Of(block)` gives the block or behaviour that answers for a footprint, so code asks it in place of
testing `is IMegablockFootprint`. `BlockFilledMegastructure` does all of this itself: it places the variant its
`PlacedBlock` names and asks `SiteRefusal` of a subclass that implements `IMegablockPlacement`.

### Which way it is placed

A megablock of two or more cells with two or more horizontal `side` or `orientation` states is placed with its front
toward the player; a two-way block (`ns`, `we`) lies across the look. The block declares the front, a side of its
north-facing shape, and whether the player works at it:

```json
"attributes": { "placed": { "front": "east", "worked": true } }
```

- `front`: `north`, `east`, `south` or `west`. Left out, it is the face a network node's token names, or the face
  opposite any other block's, so the placed state is the one the look alone gives.
- `worked`: a mirrored hand keeps this side toward the player where the block has a state that does; false when left
  out.
- `turned`: false for a block whose state comes from what is clicked. It is not turned: a plain click places it and
  its help names no turn. True when left out.

A block that fits its site only some ways overrides `StandAllowed(world, stand, placing)` of `IMegablockFootprint`;
the rule then picks among the states it takes, or among all of them when it takes none. For a
[two-handed block](#a-two-handed-block) it asks the drawn hand's states first, then the mirrored hand's. A `BlockNetworkNode` takes
the states its neighbours leave open. A block with `placed.turned` false, one of one cell, a hand-assembled one or
one with fewer than two horizontal states gets the `ExOrientable` player-mode variant, else itself, and its `front`
does nothing. `PlacedBlock` left unimplemented in
`IMegablockPlacement` answers by the same rule.

A part that fits its site every way, but whose principal is off its middle, overrides
`PlacingCell(world, stand, placing)` of `IMegablockFootprint` instead: it answers the cell the principal of `stand`
goes in when aimed at `placing`, the aimed one by default. A furnace's top answers the door cell of the stand over
the shaft from any of the nine cells it fills. The preview, the placement, its room check and the scenario hand stand
the block in that cell, and `IMegablockFootprint.Landed` names it once the block is there.

### Turning a held machine

With a block that stands in two or more ways in hand (the blocks the rule above turns, see
[Which way it is placed](#which-way-it-is-placed)), the right button turns it and does not place it:

| click | does |
|-|-|
| right click | one turn clockwise, seen from above, over the states `StandAllowed` takes |
| sprint and right click | the other hand of a [two-handed block](#a-two-handed-block), facing the same way where `worked` is set, over the states `StandAllowed` takes; nothing where it takes states of the held hand alone |
| sneak and right click | places the stand shown |

The keys are `EntityControls.CtrlKey` (sprint) and `ShiftKey` (sneak); with both held the click places, except on an
unfinished multiblock, its block or a filler cell, where it places nothing and shows the outline. A turn or a
mirror fixes the stand: the look no longer changes it, it stays after a placement, and it is dropped when the block
leaves the active slot. A held button turns once; with sneak it places again at each repeat. A chosen stand the site
forbids is shown red with the `exlib-noorientation` line and stays until the next click.

The click is passed on, and turns nothing, where no block is in reach, where the held block claims the aim
(`ClaimsAim`) and where the aimed block takes the held block itself (`TakesHeldBlock` or a construction stage). Any
other aimed block, a chest or a lever among them, turns the machine. The help lines of the held item name the turn,
the mirror where the block has two hands, and the placement unless another behaviour of the block gives vanilla's.

A sneak click sends the server the stand shown on the `exlib:stands` channel ahead of the placement. The server takes it
for the sender's next placement, where the cell and the held block are those it was sent with and the code is one of
the block's stands.

### A two-handed block

A machine with a part on one side only, such as a gear at one end of its axle, has two hands: two blocks, mirror
images of each other, each with its own shape and layout. They are two states of one variant group, or two block types
with the same variant groups. Both declare `ExOrientable` in the player mode and `ExSideChoice` with the same properties.

```json
"behaviors": [
  { "name": "ExOrientable" },
  { "name": "ExSideChoice", "properties": { "key": "type", "drawn": "press", "mirror": "pressmirror", "face": "north" } }
]
```

- `key`: the variant group that tells the hands apart. The orientation group stays the last one. Leave it out when the
  hands are two block types.
- `drawn`: the state of the hand that is held, dropped, picked and placed. Give only this one a recipe and a creative
  tab.
- `mirror`: the state of the other hand.
- `face`: the horizontal face of the drawn hand, facing north, on which the part stands; `north` when left out.

A placement puts down the drawn hand wherever the player aims, unless the player has given the held
block its other hand (see [Turning a held machine](#turning-a-held-machine)) or `StandAllowed` takes no state of the
drawn hand but one of the mirrored hand. A block whose mirrored state is missing logs an error
once at its first placement.

Without a `key`, `drawn` and `mirror` name the first part of each block type's code. Use this for a block that is
already released without a group for its hands, because its codes then stay as they are and only the mirrored block type
is new:

```json
{ "name": "ExSideChoice", "properties": { "drawn": "press", "mirror": "pressmirror", "face": "north" } }
```

`press-red-n` and `pressmirror-red-n` are then the two hands of one stand. `BlockBehaviorExSideChoice.IsMirrored` says
in both forms whether a block is the mirrored hand. `MirrorLaw` checks that the mirrored shape and layout are the drawn
ones reflected (see [Testing API Reference](Testing-API-Reference)).

A network node turns itself by its neighbours. Its `PlacedBlock` answers `BlockNetworkNode.PlacedVariant` for the
orientation it picks; the node's own placement puts down the same block.

### The order of a placement

`BlockFilledMegastructure` places in one order, and so does `ExOrientable` in the player mode where the block is a
megablock:

1. the hand-assembly gate, `HandAssemblyGate`;
2. the lift, `PlacingLift`;
3. the placement a creative player makes of a part that is assembled by hand, which ends the order;
4. for `BlockFilledMegastructure`, the block's other behaviors, which may decide the placement;
5. the variant: the stand the player's client asked for this cell and held block; with no ask, on the client, the
   stand the player has turned the block to; else `PlacedBlock`;
6. that variant's `SiteRefusal`;
7. its `CanPlaceBlock`: for a `BlockFilledMegastructure` the replaceable and land claim checks and the block's
   behaviors, then `claimed`, `notenoughspace` and `entityintersecting`;
8. its `DoPlaceBlock`, whose answer is the answer of the placement.

A `BlockNetworkNode` keeps its own order, since its orientation follows the neighbouring network: `CellRefusal`, the
hand-assembly gate and the creative placement above, the turned variant's `SiteRefusal`, `notreplaceable`,
`exlib-noorientation`, the server's asking of the bordering networks, then that variant's `CanPlaceBlock` and
`DoPlaceBlock`. A megablock node gets its room, player and creature check from `BlockBehaviorMegablock`.

A megablock node takes the variant as the others do, whatever face is aimed at. On a megablock of two or more cells
that is turned, sneak and sprint together at an unfinished multiblock place nothing, and the click goes to the
multiblock's outline.

A block over either base states its own rule in `SiteRefusal` or `CellRefusal` and needs no `TryPlaceBlock`
override for it.

### The held block's footprint preview

A player holding the item of a megablock, a block `MegablockFootprint.Of` answers for (every
`BlockFilledMegastructure`, a `BlockNetworkNode` that implements `IMegablockFootprint`, and a block under
`BlockBehaviorMegablock`), sees, client side, the cells the placement would
reserve at the aimed cell and turn: the principal cell and every reserved cell, tinted green where the cell is
clear and red where it refuses, in the colours of `ExCoursePreview` (`94,215,94` and `215,94,94`, alpha `0x60`).
A cell refuses as the room check decides: it holds a block the filler cannot replace, or it is in a land claim that refuses the player; when a block overrides
`HasRoom` and refuses with no cell to blame, the whole footprint is red. The variant shown is the one the player has
[turned the block to](#turning-a-held-machine), else the one of
`IMegablockFootprint.PlacedBlock(world, player, selection)`: a block declaring `ExOrientable` in the player mode is
turned by the player's look. A block that turns itself overrides `PlacedBlock`; a `BlockFilledMegastructure` needs
only that, as its `TryPlaceBlock` places the variant shown, and a block that places itself also needs its own
`TryPlaceBlock` to put down the same one. An `ExOrientable` in the network
mode is turned there by the block's own `TryPlaceBlock`, not by the behaviour. The placement cell is the aimed cell
when its block is replaceable, else the cell across the aimed face.

The behaviour is `CollectibleBehaviorMegablockPreview`, registered as ExMegablockPreview.
`BlockFilledMegastructure` and a `BlockNetworkNode` that implements `IMegablockFootprint` attach it to themselves when
they load on the client, as `BlockBehaviorMegablock` does for a block without the interface, so a megablock's JSON
lists nothing for the preview, and a server never reaches it. A network-node
block that reserves filler cells without the interface or the behaviour shows the vanilla one-cell outline. The interface asks for
`PlacedBlock`, `ReservedCellsAt`, `HasRoomAt` and `PreviewsPlacedShape`. A block whose held click pours into a sink
answers `PoursOn`, and a filler cell then passes that click to the held item.
`CollectibleBehaviorMegablockPreview.Footprint(world, held, player,
selection)` is the pure part: it returns the clear cells and the refusing cells and draws nothing, so a test can
call it against a fixture world.

### A missing part in the build projection

The sneak and sprint projection of an incomplete anchor draws a layout cell that is a missing megablock part, absent or
standing with its construction unfinished, as the part's whole footprint in one tint, with the principal cell at a
stronger alpha (`0xC0`). An absent part is tinted as an empty slot is, in the part block's own colour; an
unfinished one is amber (`240,180,60`). An absent part's footprint turns by the layout's angle, a standing unfinished one by its own block's, and every other cell is
drawn as before.

The same gesture on an unfinished staged part that no incomplete anchor owns (a single-cell staged block, or a
megablock part no resolved anchor lists; the part itself or one of its filler cells) outlines that part's
footprint in the unfinished tint with the principal cell at the stronger alpha; a second gesture on the same
part clears it, and so does finishing or removing the part. A part with only an
[optional stage](Construction) left counts as finished: the gesture passes it by. In creative mode sneak and sprint on
such a part outlines it rather than building it instantly; sprint alone still builds.

## Completion monitoring: `BlockEntityMultiblockStructure`

The second half of the page starts here, independent of everything above. When the machine is
something the player assembles out of ordinary blocks - a blast furnace, a cupola, a smoke
stack - subclass `BlockEntityMultiblockStructure`. It gives you the **form** alone: a monitor tick
that re-checks the pattern every few seconds and notices when it becomes complete or is breached,
and the answer published as readiness through `IProductionReadiness`, which anything that should run
only on a finished machine can ask. The three abstract members are what only you can answer: which
way the structure faces, and what to tell the player in each state.

The check itself is the `BEBehaviorMultiblockLayout` behaviour (`ExMultiblockLayout`), which the class adds
in its constructor. A block whose entity is this class does not declare it.

```csharp
public abstract class BlockEntityMultiblockStructure : BlockEntity, IProductionReadiness
{
    public bool StructureComplete { get; protected set; }
    protected virtual int CompletionTickMs { get; }          // monitor interval, default 3000ms
    protected virtual bool CanRunProduction { get; }         // production runs only while complete
    protected virtual bool StopsProductionOnStructureLost { get; }  // false keeps a breached machine ticking

    public virtual void Interact(IPlayer byPlayer);          // toggle the build-outline projection
    public void CheckStructure();                            // check now, not at the next monitor tick

    // You implement these:
    protected abstract void UpdateStructureRotation();
    protected abstract string GetIncompleteMessage(int missingCount);
    protected abstract string GetCompleteMessage();

    // Optional hooks:
    protected virtual void OnStructureLost();                // complete -> incomplete
    protected virtual void OnStructureCompleted();           // incomplete -> complete
    protected virtual void OnReadWhileStanding();            // a tree was read after Initialize
    protected virtual BlockPos GetGlobalPos(int localX, int localY, int localZ);

    protected void SetStructureAngle(int angle, int initAngleOffset = 0);   // canonical UpdateStructureRotation body
    protected bool AnyCellUnloaded();                        // a layout cell lies in an unloaded chunk
}
```

### A layout on any block entity

A block whose entity has another base class takes the check by declaring the behaviour:

```csharp
ExBlockDef
  .Create("mymod", "shed")
  .VariantGroup("side", "n", "e", "s", "w")
  .EntityClass<BlockEntityShed>()
  .EntityBehavior("ExMultiblockLayout")
  .Behavior("MultiblockStructure")
  .MultiblockLayout(s => ...);
```

The `MultiblockStructure` block behaviour gives the sneak and sprint gesture, its help line, the outline and the
report; without it the check runs and the player is shown none of them.

The `ExMultiblockLayout` behaviour turns the layout to the block's `side` variant, else `orientation`, ticks the check
every 3 s, and reports with `{domain}:multiblock-{code}-incomplete` and `-complete`, else exlib's lines.
It publishes `IProductionReadiness`, ready while the layout is complete, so a hosted production process
starts and stops with it. The answer is saved under `structureComplete`. The entity gets no completed or
lost callbacks and no `StructureComplete` property; ask `ProductionReadiness.IsReady`.
`MultiblockAnchorLink<T>` resolves only a `BlockEntityMultiblockStructure`. After a scan that found none it
does not scan again for a second; `Rescan()` lifts that wait, for a part told that its anchor has just loaded.

The block law `multiblock layout` names a block that carries a layout on an entity without the check.

### From JSON only

A machine that is just a designed shape - no production tick, no per-cell behaviour - needs no C# at
all. The classes above are registered under names the game's own `blocktypes/` JSON can ask for.
Three rungs, shortest first:

1. **Zero-config**: `"class": "ExFilledMegastructure"` plus `"entityClass": "ExMultiblock"` and the
   `MultiblockStructure` behaviour give per-cell collision, the completion monitor and the
   incomplete/complete messages out of the box.
2. **Declarative**: an `attributes.multiblockLayout` ASCII grid, the JSON twin of
   `MultiblockLayoutBuilder`, states the shape in one place. `fillerOffsets` is derived from it, as
   every drawn cell but the principal's own, unless you declare your own. A structure the player
   builds out of real blocks rather than fillers must declare `"fillerOffsets": []`. Without that, a
   derived footprint reserves every drawn cell with an invisible filler and the player can place
   nothing where the design says to.

```json
{
  "class": "ExFilledMegastructure",
  "entityClass": "ExMultiblock",
  "behaviors": [{ "name": "MultiblockStructure" }],
  "attributes": {
    "multiblockLayout": {
      "origin": [1, 0],
      "legend": { "C": "mymod:kiln-core", "B": "mymod:kiln-brick" },
      "layers": [["BBB", "BCB", "BBB"], ["B.B", "...", "B.B"]],
      "core": "C"
    }
  }
}
```

Orientation follows the block's own `side` or `orientation` variant, the interchangeable segment of
a block code that says which way a placed block faces. The messages are your domain's own
`multiblock-<blockpath>-incomplete` and `-complete` lang keys when you declare them, else exlib's
own. A malformed `multiblockLayout` logs one Error naming the block and the problem, and the
structure simply never completes; it does not throw at chunk load, so one bad grid cannot take a
world down.

3. **The explicit API**: for anything the grid cannot say - roles, connectors, oriented parts, a
   production tick - drop to the code-first `ExBlockDef` builder above, or subclass
   `BlockEntityMultiblockStructure` yourself.

## Multiblocks that also produce: `BlockEntityMultiblockMachine`

Running a production tick is a separate choice from being a multiblock, and it is the reason there
are two base classes rather than one. A stone archway is a multiblock that produces nothing. A
furnace is both. Subclass `BlockEntityMultiblockMachine` when you want both: it hosts the same
[`BEBehaviorProductionMachine`](Production-Machines) every other machine in the framework runs,
registers the tick on load only when the structure is already complete, and lets the monitor tick
start and stop it as the structure is finished or breached. So a machine cannot run on a design the
player has half dismantled, and you never write that check. A structure that only has to be built
subclasses the form above and carries no tick at all.

```csharp
public abstract class BlockEntityMultiblockMachine : BlockEntityMultiblockStructure
{
    protected virtual int ProductionTickMs { get; }          // tick interval, default 1000ms
    protected virtual bool AutoStartProduction { get; }      // register on load if already complete
    protected virtual FastForwardMode FastForwardMode { get; } // Replay, Off or Loaded, from the block's fastForward attribute
    protected virtual double GameStepHours { get; }          // 0 hands a tick's whole span to one call
    protected virtual double MaxGameHoursPerTick { get; }    // most game hours one tick hands on, default 24
    protected virtual bool StandsStill { get; }              // true: no tick, as in an unloaded chunk; default false
    protected double TickGameHours { get; }                  // game hours the running tick covers

    protected abstract void OnProductionTick(float dt);
    protected virtual void OnIdleProductionTick(float dt);
}
```

`ProductionTickMs` is how often your work runs; raise it for anything that need not look smooth.
`AutoStartProduction` decides whether a machine found complete when its chunk loads starts working
at once, which suits a furnace but not a machine that stays dormant until a player switches it on.
`FastForwardMode` decides whether the machine is a member of a fast-forward group that replays the
time that passed while nobody was there, in whole machine seconds and within a twelve-hour cap, so a
player returning after a week gets twelve hours of output rather than a week of it; `Off` leaves the
machine out, and so does `Loaded`, which counts only the seconds its ticks cover. `MaxAwayCatchupSteps` and `AwayCatchupStepSeconds` are obsolete and read by nothing.
`TickGameHours` is the calendar time the running tick covers, in game hours, for a
process that should move through a sleep; `GameStepHours` and `MaxGameHoursPerTick` split and cap
it as described under [Production Machines](Production-Machines). `StandsStill` is for a machine whose
parts reach into a chunk that may be unloaded while its own is loaded: while it is true no tick runs,
the time stamp stays and the fast-forward group is frozen, and the machine catches up as after a load
once it is false again. `AnyCellUnloaded()` answers it for the cells of the layout:
`protected override bool StandsStill => AnyCellUnloaded();`. A minimal subclass:

```csharp
[BlockEntityRegister]
public class BlockEntityBlastFurnace : BlockEntityMultiblockMachine
{
    protected override void UpdateStructureRotation()
        => SetStructureAngle(ExOrientation.AngleFromSide(Block.Variant["side"]));

    protected override string GetIncompleteMessage(int missingCount)
        => Lang.Get("iiex:bf-error-incomplete", missingCount);

    protected override string GetCompleteMessage()
        => Lang.Get("iiex:bf-error-complete");

    protected override void OnProductionTick(float dt) { /* smelt while complete */ }
}
```

### How completion is wired

The pattern itself - which cell must hold which block - is not exlib's format. It is a vanilla
**`multiblockStructure`** JSON definition, the game's own, referenced by your block; the layout
builders on this page write one for you. Your job is to tell exlib which way it faces, and that is
all `UpdateStructureRotation` is for. `SetStructureAngle` is its canonical body: it loads that JSON,
calls the engine's `InitForUse` at the angle you give, and clears any stale projection so a rotated
machine does not keep showing the old one. From there the monitor tick re-checks completeness every
`CompletionTickMs` and calls `OnStructureCompleted` or `OnStructureLost` only on a transition, never
on every tick, so those two are safe places to play a sound or send a message. `CheckStructure()` runs the same
check at once on the server, for a machine that knows one of its cells has just changed.

A WorldEdit paste calls `Initialize` before it reads the saved tree. The first check after such a read calls
`OnReadWhileStanding`, then starts the production tick of each process that would have started on load. It
does not call `OnStructureCompleted`. Override `OnReadWhileStanding` to read again whatever `Initialize`
read from saved state.

> **`GetGlobalPos` / `_currentAngle` invariant.** The base `GetGlobalPos(angle)` is equivalent to
> `InitForUse(angle)`, so the angle you pass to `SetStructureAngle` must match the structure's
> `_currentAngle`. A mismatch shows up as the build outline appearing rotated 180 deg.

## The build-outline behaviour

A cell whose block stands but whose `ExRightClickConstructable` still has stages to build, the anchor's own cell
included, counts as missing and is reported once with `MissingCell.Unfinished` set. The chat report lists it
as `<block>: stage <built> of <StageCount>` after the missing blocks. The count handed to `GetIncompleteMessage`
is the missing blocks, misfaced cells, turned cells and unfinished parts the report lists, and every cell with a
`MissingCell.Reason`, one that shares its line with another or is a filler included; other filler cells are not counted.

`UnfinishedReason(pos)` names why a cell is unfinished when its stages do not: the wanted block stands and still wants
something, or the block there is not yet one the layout takes, such as a brick waiting for its lining. It is asked for
both, so answer null for a block that is simply wrong. Such a cell is outlined as unfinished, not as wrong, and the
report writes each distinct reason once.

An empty cell is outlined in the colour of the first block its wanted code matches. To show another, the structure's
block names it in the `multiblockOutlineAs` attribute, an object from the wanted code, as turned with the structure, to
a block code.

Where a wanted code takes several blocks, such as a brick in any colour, `multiblockOutlineVariant` picks the one an
empty cell is tinted as: `{ "key": "brick", "bare": "fire" }`. `key` names a value the structure's construction stores,
else a variant of its block; `bare` stands for it while neither is set. The last dash word of that value is looked for
among the dash words of the blocks the code takes; with no match the first of them is shown.

A part the layout does not draw, such as one whose height the player picks, is answered by two overrides.
`MissingBeyondLayout()` yields a `MissingCell` for each unsatisfied cell, at a world position with its wanted code
already turned; these cells count against completion and are outlined and listed with the layout's own.
`OwnsBeyondLayout(pos)` claims a cell the layout does not cover, so that `OwnsCell` and `FindAnchorOwning` find this
structure from that part. A cell's `MissingCell.Reason`, when set, is the report's whole line for it in place of the
block's name and count; cells sharing a reason print it once.

A cell that holds the wanted block at another side than the layout wants is listed as turned, not missing: the
report names the block, the cell and the side it must face (`MissingCell.TurnedTo`). A part may instead be
declared free-turning with `MultiblockLayoutBuilder.FreeTurn(symbol, about)`: the part drawn with `symbol` is
accepted at any of four turns about the cell drawn with `about`, with its block facing to match, and the cells it
could stand on are not checked once it is found.

The report names a cell by a block, never by its legend's code. A wildcard or regex code takes the name of the
first registered block it matches, air passed over; a regex code's alternatives are tried in the order it writes
them. A code no registered block matches is named by the lang key `structure-legend-<code path>` in the anchor
block's domain, each run of the path outside a-z and 0-9 written as one `-` and none at either end, and without
that key as the game's `unknown`.

A player who has mis-built a structure needs to see where, and the answer is a hologram of the
missing blocks, toggled on a right click with sneak and sprint held. That toggle lives in
`BlockBehaviorMultiblockStructure`, a `BlockBehavior` rather than a base class - a component listed
in the block's definition, so it works whatever your block already derives from. List it **before**
any other consumer of right-click, or that consumer swallows the click first:

```jsonc
"behaviors": [ { "name": "MultiblockStructure" } ]
```

It calls back into the block entity's `Interact`, which re-checks completeness and then either shows
the outline of the missing parts or, if the structure has since been finished, clears it. On a complete structure
the gesture shows the text of `GetCompleteMessage`, when the hand is empty and no door, hopper or other action of the
block takes the click. The same line comes once by itself to a player within 32 blocks when the structure becomes
complete, not when its chunk loads, and not when it is complete again within 10 seconds of its loss. The
highlighting is a reimplementation rather than a call into vanilla's, and the reason is a crash:
vanilla's `HighlightIncompleteParts` throws `IndexOutOfRange` when a wanted `blockNumbers` code
resolves to no block at all, taking the client down. The base class falls back to a neutral tint.

> **`blockNumbers` validity.** Every offset in your `multiblockStructure` definition needs a
> `blockNumbers` entry that resolves to at least one real block, or the build outline (and vanilla
> highlighting) misbehaves.

## Orientation-checked parts

Many vanilla blocks carry their facing in their code: a slab is `brickslabs-fire-south-free`, and
the `south` is which way it points. That makes a trap easy to fall into. Vanilla rotates a
structure's **offsets** through `InitForUse(angle)` but never its **codes**, so a layout asking for
`brickslabs-fire-south-free` demands a *south*-facing slab at every structure angle - wrong three of
the four ways the player can place the machine. The usual escape is `-*`, "any rotation", and it is
worse than it looks: a structure built with it reports itself complete while its walls still have
visible gaps, because a slab facing outward satisfies the check as happily as one facing in.

exlib closes that off. A legend code containing a whole horizontal side segment (`north`, `south`,
`east`, `west`, or the letters `n`, `s`, `e`, `w`) is **orientation-checked**: the facing it demands
rotates with the structure. You keep authoring in the north-default frame, and all four placements
work.

```csharp
.Legend('i', "game:brickslabs-fire-south-free")  // south at angle 0, east at 90, ...
.Legend('-', "game:brickslabs-fire-up-free")     // vertical - a Y rotation cannot move it
.Legend('#', "game:claybricks-good-fire")        // no facing - untouched
.LegendAnyFacing('x', "mod:thing-north")         // opt out: accept the literal code at any angle
```

How it works, and why it costs almost nothing:

- `MultiblockLayoutBuilder` records **which dash-segment** of each oriented code is the facing word, into
  a sibling attribute `attributes.multiblockFacings`. It is a *sibling* rather than a member of
  `multiblockStructure`, because that object is deserialised by vanilla's own `MultiblockStructure` and
  must stay exactly its schema.
- `MultiblockFacings.Rotate` swaps that segment for the structure-rotated one
  (`ExOrientation.RotateSideWord`, the string counterpart of `RotateFacing` and sharing its convention:
  a part authored `north` reads as the side whose `AngleFromSide` equals the structure's angle).
- `BlockEntityMultiblockStructure.IncompleteBlockCount` replaces vanilla's `InCompleteBlockCount` and
  routes every wanted code through that rotation. The build outline tints exactly the cells that count
  names, a connector cell turned out of its mark included, so the tint and the count can never
  disagree - and an oriented slot now resolves to a **real, correctly-facing block**, so the outline
  colours from the right variant and the missing-blocks report names it.

Three things to know:

- **Only whole segments count.** `westward` or a `-we-` axis token is not mistaken for a facing, and the
  *last* matching segment wins, because block codes put the orientation at the end.
- **Codes are keyed in full domained form.** `AssetLocation.ToShortString()` elides `game:`, so a table
  keyed the way an author typed it would never match a vanilla block at runtime.
- **Trapdoors cannot be checked this way.** `game:trapdoor` keeps its facing and open/closed state in its
  *block entity*, not its code, so no code match can see it. Slabs, stairs, doors and `cokeovendoor` all
  carry theirs in the code and work fine.

A layout that declares no oriented part emits no attribute at all, and none of this machinery runs
for it.

## Cell roles

A structure's code often needs to find a particular cell of the pattern: where the tuyeres go, where
to spawn smoke, which cell takes fuel. Hard-coded coordinates break the moment the machine is
rotated or the layout is edited. A `CellRole` is the alternative: an open string key naming what a
cell is for, attached to a glyph in the layout and read back as world positions, already rotated.
exlib declares one role of its own, `CellRoles.NoSnow`, below; mint the ones your machine needs with
`CellRole.Of`, mark a glyph with `MultiblockLayoutBuilder.Role`, and read them through
`BlockEntityMultiblockStructure.CellsWithRole`:

```csharp
public static readonly CellRole Tuyere = CellRole.Of("tuyere");
// ...
.Role('t', Tuyere)
// ...
IReadOnlyList<BlockPos> tuyereCells = CellsWithRole(Tuyere);
```

Pass `single: true` to `CellRole.Of` when a layout may give the role at most one cell, such as a
single fuel hatch. The arity is then enforced at build time, and your code may call
`CellsWithRole(role).Single()` without guarding against a second one.

A key that another mod already declared is taken over with a Warning naming both;
the declaring assembly may declare it again silently.

### Keeping snow out of an open cell

A cell the layout wants empty and open to the sky, such as a chimney's inner column, fills with a
snow layer in winter and the structure stops reading complete. Give the block under that column its
own glyph and mark it with `CellRoles.NoSnow`:

```csharp
.Legend('#', VanillaCodes.Refractory)
.Legend('f', VanillaCodes.Refractory)
.Role('f', CellRoles.NoSnow)
```

A cell the layout does not draw, such as the air over a ledge of a wall, is named by overriding
`NoSnowBeyondLayout()`, which returns world positions already turned; they are marked and dropped with the
layout's own.

Mark the block snow would lie on, not the air above it. While the structure stands, its server-side
block entity lists those cells in `NoSnowCells`, and weather snow neither settles on them nor turns
them into a snow-covered variant. The list follows a wrench turn, stays while the core's chunk is
unloaded, is saved with the world and read back before any chunk loads, and is emptied when the core
is broken. A saved list whose core is gone when its chunk loads, removed outside play, is emptied
then. `NoSnowCells.Mark` and `NoSnowCells.Unmark` do the same for a cell no layout owns, keyed by the
owner's position: a later mark at that position replaces the earlier one. A snow layer already lying there stays until someone clears it, and a block class that
overrides `AllowSnowCoverage` or `GetSnowCoveredVariant` without calling the base ignores the mark.

## Related pages

- [Production Machines](Production-Machines) - the tick lifecycle `BlockEntityMultiblockMachine` builds on, and how to host it when your base class is already spent.
- [Block Networks](Block-Networks) - how a structure joins a pipe or power graph. One that is also a network node must call `AddNode`/`RemoveNode` itself.
- [Code-First Definitions](Code-First-Definitions) - the `ExBlockDef` builder that carries `MultiblockLayout` and `FillerOffsets`.
- [Helpers & Renderers](Helpers-and-Renderers) - `ExOrientation` for the rotation math, `SurfaceRenderer` for fluid surfaces.
