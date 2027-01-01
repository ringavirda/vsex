# Production Machines

A machine is a block that does something over time: a kiln advancing a smelt, a pump moving water,
a mill rolling a bar. Vintage Story has no idea what a machine is. What it gives you is a block
entity - the object the game attaches to one block position to hold that block's saved state - and
a tick listener you register on it by hand.

That listener is where the mistakes live. It has to be registered on the server only, or every
client simulates the machine too and the two answers drift apart. It has to be unregistered when
the block is broken and when its chunk (the cube of world the game loads and unloads as players
move) goes away, or the listener outlives the machine. Every tick has to ask whether the machine
may run at all - fuel, inputs, a structure still standing - and a machine that may not run usually
still has cooling or settling to do, so simply stopping the tick is the wrong answer. And the game
does not tick a block in an unloaded chunk at all: a player who walks away for a game day and comes
back finds the furnace exactly as it was, unless something replays the time it missed.

exlib puts all of that in one behaviour. `BEBehaviorProductionMachine` owns the tick. It registers
server-side when the block loads, stops itself on removal and unload, routes a tick the machine
cannot use to an idle path rather than dropping it, and joins the fast-forward that replays the
game time its real ticks did not cover. You write the work and the gate; `Machines/` also
carries the two helpers such a machine tends to want, one for reading a
[block network](Block-Networks) through a connector face and one for a threshold that has to hold
before it fires.

How you reach it depends on what the block entity already is: with nothing else to be, derive from
`BlockEntityProductionMachine` and override two members; with the base class already spent, attach
the behaviour and publish the gate through `IProductionReadiness`. Both routes run the same code.
This is **not** multiblock-only - engines, sub-machines, furnaces and converters all build on it.

> **The base class is not the only way in.** C# allows one base class, so it is worth being clear
> about what deserves it. Form, process and membership are three independent axes: the base-class
> slot belongs to **form** (what the block *is*), while the production tick and network membership
> are **behaviours**, small objects attached to a block entity that the game initialises, saves and
> ticks along with it. `BlockEntityProductionMachine` below is the base a machine derives from when
> form has nothing else to claim; a block entity whose form is already spoken for - a container, a
> multiblock part - attaches the production behaviour and keeps its base. Do not spend the slot
> twice.

## `BlockEntityProductionMachine`

A base block entity that owns a server-side production tick. Two of its members are abstract, and
they are the two that describe your machine: what it does each tick, and when it may. Registration,
idle routing and teardown are already written.

```csharp
public abstract class BlockEntityProductionMachine : BlockEntity
{
    protected virtual int ProductionTickMs { get; }          // tick interval, default 1000ms
    protected abstract bool CanRunProduction { get; }        // operational gate
    protected virtual bool AutoStartProduction { get; }      // register tick in Initialize? default true

    protected abstract void OnProductionTick(float dt);      // runs server-side while CanRunProduction
    protected virtual void OnIdleProductionTick(float dt);   // runs instead when not operational (default no-op)

    protected void StartProductionTick();                    // idempotent, server-side
    protected void StopProductionTick();
}
```

Minimal machine:

```csharp
[BlockEntityRegister]
public class BlockEntityKiln : BlockEntityProductionMachine
{
    protected override bool CanRunProduction => HasFuel && HasInput;

    protected override void OnProductionTick(float dt)
    {
        // Advance the smelt. Runs once per ProductionTickMs while CanRunProduction is true.
    }
}
```

When `CanRunProduction` is `false` the tick routes to `OnIdleProductionTick` instead of stopping,
so you can still run cooldown/settling logic. Override `AutoStartProduction` to `false` if the
machine should register its tick only on a state change rather than on load (e.g. a machine that
is dormant until switched on); then call `StartProductionTick()` / `StopProductionTick()` yourself.
The tick is stopped automatically in `OnBlockRemoved` and `OnBlockUnloaded`.

`dt` is the seconds since the last tick, clamped to twice the tick interval, so a server that
stalled hands the machine a long step rather than an unbounded one. The listener is registered
server-side only, so no production code of yours runs on a client.

The tick itself lives in `BEBehaviorProductionMachine`, which this class hosts; a block entity whose
one base slot is already spent hosts the same behaviour instead of deriving from here:

```csharp
public class BlockEntityRollingMill : BlockEntityNetworkNode, IProductionReadiness
{
    // In the constructor, not Initialize: BlockEntity fans both FromTreeAttributes and Initialize
    // out over Behaviors, and a process added later misses whichever has already run.
    public BlockEntityRollingMill() => Behaviors.Add(new HostProcess(this));

    private sealed class HostProcess(BlockEntityRollingMill owner)
        : BEBehaviorProductionMachine(owner)
    {
        protected override int ProductionTickMs => 250;
        protected override void OnProductionTick(float dt) => owner.OnPassTick(dt);
    }

    public bool IsReadyToProduce => IsRolling;          // the gate, published not overridden
    public bool StopsProductionWhenNotReady => false;   // an idle mill keeps its clock
}
```

The gate goes through `IProductionReadiness` rather than an override, because a machine may publish
more than one answer and the process reads every publisher on the block entity - the block entity
itself and any of its behaviours:

| Publisher | Answers | Opt-out |
|---|---|---|
| `BlockEntityProductionMachine` | `CanRunProduction`, the gate you write | override the gate |
| `BlockEntityMultiblockStructure` | `StructureComplete` - a machine missing a cell is not a machine | `StopsProductionOnStructureLost` |
| `ExRightClickConstructable` ([Construction](Construction)) | `IsComplete` - a half-built machine does not run | `gatesProduction: false` |

Every publisher has to answer yes for the tick to reach `OnProductionTick`; one no sends it to the
idle path. The opt-out column is the other half of the interface: whether losing readiness also
unregisters the tick. That answer is reduced the other way round, so a single publisher that wants
to keep its clock keeps it for the whole machine.

Every production machine is a member of a fast-forward group unless it opts out, and the group
replays the game time its real ticks did not cover: the time it spent unloaded, a sleep, a
`/time add`. The machine keeps a cursor, the calendar time it is simulated up to; when the calendar
is at least one machine second ahead of the cursor, the group steps whole machine seconds, each
step running the machine through the same gate as a live tick (`OnProductionTick`, or
`OnIdleProductionTick` while `CanRunProduction` is false) and then the networks the group sits on
at their own intervals. Members step in X, Y, Z order. While a group replays, its members' live
ticks and its networks' live steps stand aside, so no second is simulated twice; a live tick that
finds the calendar exactly one machine second ahead runs, since that second is the one it covers. A call spends at
most `FastForwardBudgetMs` (20) of real time and resumes on the next call; a sub-second remainder
stays gap. A gap longer than `FastForwardExactSeconds` (1440 machine seconds, twelve game hours) is
stepped for that long and the rest is skipped. A change to the group's topology ends its replay at
that step. A replay plays no sounds and spawns no particles.

`FastForwardMode` chooses the membership. The default reads the block's `fastForward` attribute,
`"replay"`, `"off"` or `"loaded"`, and a block entity can override the property. With no attribute a
machine is Replay, or Loaded when its assembly or its block entity's was compiled against an exlib
older than 0.9.0. An `Off` machine is no member:
it keeps no cursor, and its tick measures the span since its previous tick from the calendar, as
described below. `MaxAwayCatchupSteps` and `AwayCatchupStepSeconds` are obsolete and read by
nothing.

A third mode, `Loaded` (`"loaded"`), is for work that goes on only while the chunk is loaded, at the
calendar's speed. The machine is no member of a group and keeps no cursor: its `LastTickHours` is -1
and neither `pm_lastHours`, `ff_portsOff` nor `ff_peersOff` is saved. `TickGameHours` is the call's `dt`
times `SpeedOfTime * CalendarSpeedMul` over 3600, so sleep speeds the work, while the time spent
unloaded and a `/time add` count for nothing. Its `dt` is clamped to twice the tick interval, as every
mode's is.

Every tick also knows how much calendar time it covers. `TickGameHours`, readable inside
`OnProductionTick` and `OnIdleProductionTick`, is `dt` over 120 on a Replay machine, live and in a
replay, so a machine that counts a process on game time (a bake, a soak) adds it up from there and
sleeping or `/time add` moves the process through the replay while the real `dt` keeps pacing what
belongs to the player's hand. On an Off machine it is the game hours since the previous tick: 0 on
its first tick, and 0 when the calendar moved back. That span is at most `MaxGameHoursPerTick` (24
by default); the rest of a longer absence is dropped. `GameStepHours` above zero splits a longer
span into calls of at most that many hours, each gated as a live tick is; only the first call
carries the tick's real `dt`, the others get 0. At the default of 0 the whole span goes to one call.
Both settings are read by Off machines only.

The stamp that makes this work is the calendar time the machine is simulated up to, the cursor. A
Replay machine starts its cursor at the saved stamp when it initialises, so the gap since the save
is replayed; an Off machine's first tick after a load takes the saved stamp, and a start on a
running machine leaves it alone.
`BlockEntityProductionMachine` and `BlockEntityMultiblockMachine` save it for you, as `pm_lastHours`,
beside `ff_portsOff` (the positions the machine couples through) and `ff_peersOff` (the other members of its
group when it was saved). A machine whose group has a member in a chunk that has not loaded is frozen
until that member is back; see [Fast-Forward](Fast-Forward). A host that attaches the
behaviour itself must save the process's `LastTickHours` in its own `ToTreeAttributes` and hand it
back through `RestoreLastTickHours` - a behaviour's tree lands in the block entity's flat tree, so
exactly one of the two may write that key.

## Machine ports

A machine that feeds a pipe should not be part of the run it feeds. A boiler that joined the graph
would hold the run's steam, and be split with it every time a player cut the line. So a fixed
machine is usually **not** a network node - it's a `INetworkConnector` whose outlet/intake
face touches a pipe. The network it interacts with lives in the cell on the **far side** of that
face. `MachinePorts` are extension methods that resolve it:

```csharp
public static class MachinePorts
{
    public static BlockNetworkModSystem? NetworkSystem(this BlockEntity be);
    public static TNet? ConnectedNetwork<TNet>(this BlockEntity be, BlockFacing connectorFace) where TNet : BlockNetwork;
    public static TNet? NetworkAt<TNet>(this BlockEntity be, BlockPos pos) where TNet : BlockNetwork;
    public static T? BlockEntityAt<T>(this BlockEntity be, BlockPos pos) where T : BlockEntity;
}
```

```csharp
protected override void OnProductionTick(float dt)
{
    // The steam network plumbed into the machine's north outlet (null if nothing is connected there).
    var steam = this.ConnectedNetwork<PipeNetwork>(BlockFacing.NORTH);
    if (steam is null) return;
    steam.State /* ... draw steam, push condensate ... */;
}
```

`ConnectedNetwork` performs the reciprocal-connector test: it returns the network only if the
neighbour across `connectorFace` actually exposes a matching connector back. Nothing there gives
null rather than an exception, and that is the ordinary case - the player has not plumbed the
machine yet - so resolve the port on each tick and return early, as the example does. Its sibling
`ConnectedNetworkAt` answers from a cell that is not the machine's own, which is what a multiblock
uses when the port sits on one of its filler cells.

`BlockEntityAt<T>` is the lookup for a machine that reads another block entity directly, a generator
beside an engine say: it returns the block entity at the position, and while a machine's tick runs
it also records the position as one of the machine's couplings, so the two share a fast-forward group
(see [Helpers & Renderers](Helpers-and-Renderers)).

These are extensions on any `BlockEntity`, so reading a port is not something a machine inherits: a
plain block entity calls them exactly as a production machine does.

> Blowing engine, engine, boiler outlet and converter intake are all `INetworkConnector` ports, not
> nodes - they read/write the network in the adjacent cell rather than being part of the graph.

## `GraceTimer`

A machine that reacts the instant a threshold is crossed flickers. Pressure wobbles over the burst
limit for a single tick, the boiler explodes, and the player never had a warning or a chance to
vent. `GraceTimer` is the accumulator that fixes it: hold a condition for N seconds, then fire once.
Over-pressure, choke and burst grace are all this shape.

```csharp
public struct GraceTimer
{
    public float Elapsed { get; }          // seconds the condition has held continuously
    public bool IsCounting { get; }

    public bool Update(bool active, float dt, float threshold);   // true once when Elapsed >= threshold, then resets
    public void Reset();
    public float Remaining(float threshold);
    public void ToTree(ITreeAttribute tree, string key);
    public void FromTree(ITreeAttribute tree, string key);
}
```

```csharp
private GraceTimer _overPressure;

protected override void OnProductionTick(float dt)
{
    if (_overPressure.Update(pressure > BurstLimit, dt, GraceSeconds))
        Explode();   // fires exactly once after pressure stays over the limit for GraceSeconds
}
```

Any tick with `active: false` resets the accumulator, so the condition must hold *continuously*.
Persist it with `ToTree`/`FromTree` so a near-burst boiler doesn't reset its grace across a reload.

## Saved state

Everything a machine knows between ticks - its temperature, how far a smelt has got, what is in it -
has to survive the player logging out, and by hand that means writing each field into the save tree
and reading it back with the key spelled the same both times. `BlockEntityProductionMachine`
carries the same `Persisted`/`DeclareState` convenience as
`ExBlockEntity` (see [Block Entities](Block-Entities)), layered on top of the `pm_lastHours`
cursor stamp it already writes by hand. Three rungs, in the order to reach for them:

1. **Attribute.** Mark the field `[Persist]` and write nothing else - the key defaults to the
   field name with its leading underscore stripped.
   ```csharp
   [Persist] private float _tempC;
   ```
2. **`Persisted`.** Override `DeclareState` for anything the attribute can't express (a computed
   getter/setter pair, a custom key, a value with its own tree shape).
   ```csharp
   protected override void DeclareState(ExBlockState s) =>
       s.Float("temp", () => _tempC, v => _tempC = v);
   ```
3. **Hand-written.** Override `ToTreeAttributes`/`FromTreeAttributes` yourself and call `base` -
   nothing here forces the other two rungs; a machine that already has the pair keeps it.

## Craft stations

A machine that crafts through its window lists what it crafts so a runner can work it without
knowing its type. Implement `ICraftStation` on the block entity and answer `Orders` with one
`CraftOrder` per way the station crafts:

- `Inputs` - the `CraftInput`s to lay, each a slot index, a name and the ingredient the slot takes
  (a code or wildcard, the quantity and whether it is a tool).
- `PressId` and `PressData` - the packet id and payload of the button that crafts; an id above 1001,
  the container protocol's last id.
- `OutputSlots` and `Product` - the slots the product comes out of and the stack one press makes; a product the station hands to the player is not in them, and the setup `craft` step counts what the player gained.

`HandGrid.Orders(world)` answers the player's 3 x 3 grid in the same shape: every loaded grid recipe
at most 3 wide and 3 high, laid at the grid's top left. A recipe wider or taller, such as a 5 x 5 set
member, is left out.

## Craft sequences

A recipe crafted by labour rather than by laying a bill in the hand grid has a craft sequence: an
ordered list of steps, each a tool held for a time. Declare them per machine in
`assets/<domain>/config/craftsequences/<machine>.json`:

```json
{
  "schema": 1,
  "machine": "workbench",
  "sequences": [
    {
      "recipe": "yourmod:shaft hand",
      "steps": [
        { "tool": "game:chisel-*", "offhand": "game:hammer-*", "seconds": 3, "help": "yourmod:craftstep-shaft-hand-1", "uses": ["yourmod:shaft-blank-*"] },
        { "tool": "yourmod:file-*", "seconds": 2, "at": "vice", "help": "yourmod:craftstep-shaft-hand-2", "draws": "yourmod:shaft-rough", "cuts": true }
      ],
      "chips": "yourmod:metalbit-castiron",
      "byproducts": [ { "type": "item", "code": "yourmod:metalbit-castiron", "quantity": 1 } ]
    }
  ]
}
```

- `recipe` - the grid recipe's `GridRecipe.Name`; the sequence is keyed on it. For a recipe with a
  `name` that is the name, domain-prefixed and lower-cased (`yourmod:shaft hand`); for one without,
  it is the recipe file's location with `.json` (`yourmod:recipes/grid/shafts.json`), shared by every
  recipe in an array file, so one key covers them all. A key that matches no loaded recipe turns
  nothing away and is reported by `CraftWalk`.
- `tool` and `offhand` - the item code the active-hand and off-hand stacks must match, wildcards
  allowed. A `tool` of `null` means bare hands; an absent `offhand` is not checked.
- `seconds` - how long the step is held; above 0, default 1.
- `hits` - instead of `seconds`, the finished swings of the held tool the step takes; 1 or more. A
  step names one of the two, never both. A hit counts at the end of a swing of the tool's `stroke`,
  and the hits counted stay when the player lets go.
- `animation` and `sound` - the entity animation started on the holder at each stroke and the sound
  (an asset path such as `sounds/effect/anvilhit`) played at each strike. Absent, the held tool's
  default stands (see Tool defaults below), and a tool with none plays nothing.
- `help` - the lang key of the interaction-help line.
- `at` - `"vice"` for a step worked in the vice, which waits while the vice is open.
- `uses` - item-code patterns, wildcards allowed, of the laid stacks the step works into the piece. A
  station stops drawing them once the step is done.
- `draws` - the collectible the work is drawn as from the end of this step until a later step names
  another. Drawing only: no slot holds it.
- `cuts` - the step removes metal. A station may draw chips.
- `byproducts` - stacks the craft sheds beside its product, per sequence.
- `chips` - per sequence, the item a chip pile is drawn as; absent, the first byproduct's code.

A set may also carry a `tools` array of per-tool defaults, each `tool` (an item code, wildcards
allowed) with an `animation` and/or a `sound`, a `stroke` (seconds from one stroke to the next,
default 1.05, since the game ignores a start while the same clip is still active) and a `strike`
(seconds into a stroke at which the sound plays, default 0.3). A `stroke` of 0 or less, or a `strike`
outside 0 up to the `stroke`, is refused.

A sequence has at least one step; there is no upper limit. A step that names a `uses` that is not a list or
holds a blank entry, a blank `draws`, a sequence that names a blank `chips`, and a step that `cuts`
where the sequence names no `chips` and sheds no byproduct are each refused at load. A station reads the progress of a sequence through `CraftSequence.UsedBefore`,
`CraftSequence.DrawnBefore` and `CraftSequence.CutsBefore`, each of which takes the count of completed steps and clamps it to the
step count, and the chip item through `CraftSequence.ChipsCode`. The files merge by machine into
`CraftSequenceRegistry.Shared`, and the first declaration for a recipe on a machine wins; a later one
is reported in the log. `CraftSequenceLoader` is a `ContributedCatalogueLoader` like the process
catalogues, so `CraftSequenceRegistry.Contributors` adds sequences from code.

A sequenced recipe never matches the hand grid. `CraftSequenceGate` joins the game's
`MatchesGridRecipe` event and a patch of `GridRecipe.Matches` asks it too, and both turn the recipe
away unless the match is marked as made at a machine that declares the sequence (the patch is needed
because the game answers the event with the last handler subscribed, and the survival mod's,
which subscribes in its own `Start` after exlib's (exlib starts at 0.06, before the default 0.1),
answers true for any recipe without a trait). A station that matches a sequenced recipe wraps the match:

```csharp
using (CraftSequenceGate.At("workbench"))
    matched = recipe.Matches(player, world, slots, gridWidth);
```

The mark is per thread and nests. A recipe with no sequence is unaffected. `CraftWalk` crafts a
sequenced recipe at a station by holding its steps, fails when the hand grid takes it, and fails a
step whose tool the walk has not reached, a sequence of the domain whose `recipe` no loaded grid
recipe has, a byproduct, `chips` or `draws` code that no loaded item or block is, and a `uses`
pattern that no ingredient of the recipe matches.

Tool defaults: `CraftSequenceRegistry` starts with `CraftToolDefault.Hammer`, `game:hammer-*` with
vanilla's anvil swing `hammerhit` and `sounds/effect/anvilhit`, so a hammer step swings and sounds
with no declaration. A `tools` entry, or `CraftSequenceRegistry.DefineTool` from code, adds a default
or replaces the one for the same pattern; of the patterns that match a held tool the latest declared
wins, and `Clear` returns to the hammer alone. `ToolDefault(code)` answers for a held item's code. A `places` entry, or
`CraftSequenceRegistry.DefinePlace`, names the sound a construction stage plays for a paid material with no place sound of
its own (`CraftPlaceDefault`, see [Construction](Construction)).

A station works a sequence through a `CraftSequenceRun`, made from the sequence, the `CraftOrder`
whose inputs are the bill, the station's slots and a `Random`. While the player holds, the station
calls `Hold(world, dt, active, offhand, viceOpen, effects)` and acts on the returned `CraftSequenceProgress`:

- A step advances only while the active and off-hand stacks match its `tool` and `offhand` and the
  bill is laid; any other hold does nothing and drops the held time. A step at the vice does not
  advance while `viceOpen` is true.
- A matching hold plays through the `ICraftEffects` it is given (none plays nothing;
  `EntityCraftEffects` plays on an entity): `StartAnimation` at each stroke, from time 0 and every
  `stroke` seconds, `Strike` at each strike, `strike` seconds into each stroke, none past the
  step's `seconds` (or past the swings its `hits` still need), and `StopAnimation` when the step
  finishes, the hands stop matching or the station calls `Release(effects)` as the player lets go. The step's `animation` and `sound` win
  over the held tool's default; the default's `stroke` and `strike` time both.
- A step with `hits` counts one hit at each finished swing, never cuts a swing short, keeps the hits
  counted (`Struck`) when the hold breaks or `Release` is called, and finishes at its count. The
  runners hold such a step for `hits` strokes of the held tool.
- A finished step wears the tools it names by one durability point, with the chance the tool item's
  `stepWear` attribute gives (default 1). A tool worn to nothing leaves its slot.
- A vessel in the bill, under a recipe whose `attributes.liquidContainerProps` names a `requiresContent`
  and `requiresLitres`, pays by its liquid: the bill is laid only while the vessel holds the litres of
  that liquid, and the last step drains the litres and leaves the vessel in its slot.
- The last step consumes the bill (an ingredient marked as a tool stays) and puts the order's
  product and the sequence's byproducts into the order's output slots. When they do not all fit,
  nothing is consumed or worn and the run reports `WaitingForOutput` until a hold finds room. A
  byproduct code that resolves to nothing is logged as an error and not shed.
- The run then starts again at the first step, so a one-step craft repeats while held.

The setup `craft` step at a station performs a sequenced recipe as one held click on the station's
block per step, in the harness and in the live runner. It puts the step's `tool` in the player's
active hand and its `offhand` tool in `TestPlayer.OffhandSlot` (the entity's `LeftHandItemSlot`
and the inventory manager's `OffhandHotbarSlot`), so a station reads the hands from
`player.Entity.RightHandItemSlot` and `LeftHandItemSlot`.

## Jobs

A job is one way a machine turns pieces into a product. Every machine's jobs use one file format: the common fields every
machine shares, and a `work` part only that machine's schema reads. The vice of the iiex workbench is the first machine on
it; its 66 routes are the files under `assets/iiex/config/jobs/workbench-vice/`. The horn of the iiex cast anvil is
`iiex:castanvil-horn`, with two pieces and `blows`: a job of yours for it makes its blank one the horn takes.

A machine is declared once, in a file of its own under `config/jobmachines/`:

```json
{
  "schema": 1,
  "machine": "iiex:workbench-vice",
  "name": "iiex:jobmachine-workbench-vice",
  "action": "iiex:jobmachine-workbench-vice-action",
  "blocks": ["iiex:crafting-workbench-*"],
  "department": "bench",
  "work": "craftsteps",
  "seats": { "vice": {}, "top": {} }
}
```

- `machine` is the key jobs name. It carries the domain of the file, so two mods may each have a `press`.
- `name` and `action` are lang keys of your own mod: what the machine is called in a line about a job, and what is done
  there.
- `line` is the lang key of the sentence such a line reads, formatted with the names of what goes in and what comes out;
  left out, it is the sentence of a crafted part.
- `department` is the group of a bill the work stands in, `bench` when left out.
- `seats` are the places a piece is held in, by name. A seat may set `origin`, `rotation`, `clamp` and `boxes`; a job
  that sets no pose of its own takes the seat's. It may also set `parent`, the element of the machine's shape it rides
  on, `scale` for the seated piece, 1 when left out, `centres`, true for a piece hung between headstock and
  tailstock, and `hides`, elements of the machine's shape not drawn while the seat holds a piece. iiex's lathe,
  shaper and drilling press leave the `hides` elements out; `BlockEntityMachineTool` itself leaves none out, so a
  machine of your own reads them from `SeatNamed` where it draws. A seat another mod adds to your machine by a patch
  needs no code.
- A machine tool that is the mirrored hand of a two-handed block (`ExSideChoice`) declares no seats of its own. Each
  seat, the spindle line and the piece's selection box are taken across the cell's middle on the axis of `face`. The piece
  is turned, not reflected, so it matches the mirrored machine only when it is even about the middle of its cell along
  one axis of its own shape. The seat names that axis in `evenAlong`, `x`, `y` or `z`, `z` when left out, and every piece
  the seat holds must be even along it. A job file and the machine file serve both hands.
- `parts` names the parts a clip of another mod may move, and `data` holds values for the machine's own work schema. The
  `craftsteps` schema reads `pieces` there, the most pieces one job may take, 1 when absent, and `blows`, true for a
  machine worked by blows alone: its jobs count every step in `hits` and have no byproducts. A machine without `seats`
  refuses a job that sets a pose, `turned` or boxes. A work schema may refuse a machine's `data`, and the machine is
  then not declared.

A file under `config/jobs/` holds one job. The folders below it are yours to name:

```json
{
  "schema": 1,
  "id": "iiex:workbench-vice/cast-main-shaft",
  "name": "Cast Main Shaft (at the Vice)",
  "aliases": ["iiex:cast main shaft (at the vice)"],
  "machine": "iiex:workbench-vice",
  "inputs": [{ "type": "item", "code": "iiex:castshaft" }],
  "outputs": [{ "type": "block", "code": "iiex:mpenergy-shaft-main-ns" }],
  "byproducts": [{ "type": "item", "code": "iiex:metalbit-castiron", "quantity": 1 }],
  "show": { "seat": "vice", "pose": { "origin": [2.62, 18.625, 17.625], "rotation": [0, 180, 90], "output": [90, 0, 0] } },
  "work": { "steps": [{ "tool": "iiex:file-*", "hits": 4, "help": "iiex:craftstep-castshaft-1" }] }
}
```

- `id` carries the domain of the file and stays as it is once shipped. A job's saved progress is keyed by it; `aliases`
  keep older keys working, so a route that used to be a grid recipe keeps the progress saved under the recipe's name.
- `inputs` may use a wildcard with `allowedVariants`; `outputs` and `byproducts` name one code each. The type `metal`
  is a molten metal: `code` is the bare metal key and `quantity` counts units.
- `needs` (`tool`, `tier`, `torque`, `temperature`) and `show` (`seat`, `pose`, `turned`, `boxes`, `help`, `carrier`,
  `clip`, `stroke`, `tooling`, `filling`, `outputSeat`, `outputTurn`) are optional. `stroke` is the name of a stroke
  clip. `tooling` is a list such as `[{ "from": 0, "tool": "BoringBar" }]`: the tool shown from that frame of the clip
  on, the entries in frame order and the first at 0. `outputSeat` is the seat of the finished part, `seat` when left
  out, and `outputTurn` is degrees about x, y and z added to that seat's rotation for it. A field the machine's work
  schema does not read is refused; `craftsteps` reads `seat`, `pose`, `turned`, `boxes` and `help`.
- `work` is the machine's own part. The `craftsteps` schema reads `steps`, `chips` and `teeth` exactly as a
  [craft sequence](#craft-sequences) does and files the sequence under the job's id and every alias.
- The first declaration of an id or alias stands; a later one is refused by name, as are a job for an unknown machine, a
  seat the machine does not offer and a `work` part its schema refuses. So is a job whose output or byproduct is no
  block or item of the loaded game.
- A job that names a code the shipped release withholds, a step's `tool` or `offhand` included, is left out without a
  word, as a grid recipe is; a wildcard input loses its withheld `allowedVariants` and the job stays while one is left.

Either file may open with `dependsOn`, written as in a vanilla patch: a file for a mod that is not loaded is skipped
without a warning.

A fault is logged as `file: field: text`, and so is what would otherwise show nothing: an item no loaded collectible is, a
wildcard without `allowedVariants`, a step's tool nothing matches, a piece with neither a pose nor a shape. When the game
is ready one warning counts the problems of each domain; `/exmod verify <domain>` lists them.

`JobLoader` reads both folders at `AssetsFinalize` into `JobRegistry.Shared`, then runs `JobRegistry.Contributors` for jobs
built in code. Every job is in the handbook without more work: `JobTextSource` gives its Created by and Ingredient for
lines, its tooltip line and its part-worked progress, `JobBillSource` puts it in the bills, and the machine's page lists
it under Makes. A schema may keep a job off the tooltips (`HandbookOnly`) and have a bill keep the machine
(`BillsMachine`). A bill keeps the job's `needs.tool`, one way for each item a wildcard matches.

The `strokes` schema (`ExpandedLib.Industry`) is the work of a stroke bench: one item or block in, a quantity of the
input the bench waits for, one kind out, no byproducts and no wildcard input. Its jobs read `needs.tool`, `needs.tier`,
`needs.torque` and `show.help`. `needs.torque` is accepted and gates nothing yet. A job with the tool, input, stage and
family of an earlier one logs an error that names both, by file or, for a job built in code, by id; the first works.
Every key of `work` is optional:

| Key | Meaning |
|---|---|
| `strokes` | strokes on a piece before the job is done, whole, 1 when absent |
| `stage` | gauge in voxels the input must be at, above 0; absent for a whole item |
| `family` | roll set branch the input must be on; only beside `stage` |
| `stocksPerPile` | stock pieces whose strokes make one pile of the output, whole, 1 when absent |
| `cut` | what a stroke does: `kind` (`cut`, `upset` or `thread`), `widthVx`, `depthVx`, `travelVx`, `ratio`, `volumeVx3` |

A staged job is told in the handbook only, and a bill keeps the bench, the first of the machine's `blocks`.

A staged job is preferred to a whole-item one. Two jobs of one machine with the same tool, input, stage and family are
reported with both files, and the first in load order works. A bench picks its job with `StrokeJobs.For`, and
`JobRegistry.ToolOf` gives the jobs a held tool or die serves.

The `casting` schema (`ExpandedLib.Industry`) makes a casting station a machine and a pattern pressed there a job: one
metal in, `code` a registered metal key such as `castiron`, its quantity the units all the pieces hold, a whole number
for each piece; one item or block out, its quantity the number of pieces. Its jobs read `needs.tool` (the pattern's
code), `needs.temperature` (the pour temperature below which a fill is a misrun) and `show.filling` (the filling's
shape). A station's `data` holds `sand` (`base`, `half` and `item`), `surface` and `moulds` (`open`, `closed`; open
alone when absent). The first of a station's `blocks` stands as it and the others are not read. The station's code is
the machine's key with its domain, such as `iiex:smallflask`; a station block that names a bare
word no station declares means iiex's. Every key of `work` is optional:

| Key | Meaning |
|---|---|
| `metals` | codes of the metals that cast the pieces, among them the input metal's molten item; any when absent |
| `mould` | `open`, the default, or `closed` |
| `fill` | order the pieces take metal: `chain`, the default, `pairs` or `rows` |
| `core` | item code of the dry core each piece is cast around |
| `share` | units the pour's head holds beyond the pieces |
| `exposure` | surface over volume of one piece, which sets its cooling rate |
| `right` | what a pour fed from the right changes: `pieces`, `fill`, `share`, `exposure` |

Two jobs of one station with the same pattern are reported with both files, and the first in load order works. These
jobs make no process line and no bill edge: the pattern's own sources word and bill the casting. A station reads a
pattern's jobs with `CastingWork.For(pattern, station)`, and `CastingWork.SpecsOf(pattern)` gives all of them.

The `machining` schema (`ExpandedLib.Industry`) makes a machine tool a machine and a cut a job. A seat is a mount
point of the piece, and `origin` and `rotation` left out of one are zero. A machine's `data` holds:

| Key | Meaning |
|---|---|
| `ratedSpeed` | port speed at which the steps' power is delivered, rad/s, above 0 |
| `steps` | the steps by name, in the order a host picks between them: `motion` (`rotary` or `reciprocating`), `power` in W, `tooling` (tool kind) and an optional `envelope` of `across` and `length` in voxels |
| `standing` | torque the built machine costs its line, N m; 0 when absent |
| `feed` | `held`, the default, or `self` |
| `pieceControl` | control whose selection boxes the mounted piece's box joins |
| `spindle` | line the piece turns about: `axis` (`x`, `y`, `z`), `through` in voxels, `degPerSecond` |
| `stroke` | the stroke that `strokes` counts: `turns` of the drive it takes, above 0, 1 when absent, and `index`, the part of the stroke clip at which it is counted, 0 when absent and under 1 |

Its jobs take one item or block, a quantity of 1, and make one code. They read `needs.tier` (the least temper of the
tool), `show.seat`, `boxes`, `help`, `carrier`, `clip`, `stroke`, `tooling`, `outputSeat` and `outputTurn`. Every key of
`work` but `step` is optional:

| Key | Meaning |
|---|---|
| `step` | the step of the machine that cuts |
| `material` | cutting material; the input's `cuttingMaterial` attribute when absent |
| `removed` | mass cut away, kg; derived from the items' `materialUnits` when absent |
| `length`, `across`, `cuts` | size of the piece along and across the cut axis and the `[from, to, radius]` spans, voxels |
| `strokes`, `teeth` | strokes of the machine the cut takes and teeth it leaves, whole, at least 1 |
| `turnAt` | fraction of the cut at which the piece is turned over, above 0 and under 1 |
| `diagram` | diagram held in the off hand that picks this job among several on one piece |
| `wear` | wear a finished cut costs the tool, 1 when absent |

Two jobs of one machine that pose one item differently, by seat, carrier, boxes or `outputTurn`, are reported with both
files, as are two on one step, piece and diagram, a copy included and a diagram left out matching any; the first in load
order stands and the later is left out of `MachiningWork.JobsOf`, the handbook and the bills, though `JobRegistry`
still holds it. Each other cut makes a process line a piece, naming its step and machine, and a bill edge at each block
of the machine for its output and each byproduct; the handbook page of the machine's block lists them under Makes. A
file's job whose cut cannot be worked out for a piece it takes (an unknown material or diagram, no mass to derive or a
mass of 0 or less, byproducts of two items) is reported at load with its file. A
[machine tool block](Extending-Processes) is one the machine's `blocks` match, and cuts these jobs.

The `padwork` schema is iiex's own: its one machine is the belly helve, `iiex:bellyhelve`. With iiex installed another
mod gives the helve a job with one file under its own `assets/<mod>/config/jobs/`, with `"machine": "iiex:bellyhelve"`
and an `id` in its own domain; `dependsOn` `iiex` skips the file without iiex. One item goes in, quantity 1, and one
kind of item comes out. The pad is 16 x 6 x 16 voxels, and a box is `[x1, y1, z1, x2, y2, z2]`, the second corner
excluded:

| Key of `work` | Meaning |
|---|---|
| `lay` | `"ball"`, a loose puddled ball, or a list of boxes of metal |
| `form` | box on layer 0 the metal is forged into, holding as many voxels as are laid; one output stack, no byproducts |
| `break` | instead of `form`: voxels in one chunk, which the laid voxels are a multiple of. Each chunk pays one output; the last on the pad is paid as the byproduct when the job has one, else as one more output. The output's quantity is the number of outputs so paid |
| `grade` | beside `form`: `one`, the default, for grade 1, `raise` for one above the laid piece's |
| `recipe` | optional, the code of the smithing recipe that does the same work on an anvil |

`needs.temperature` is the least heat the piece is laid and struck at; left out, a forged piece needs half its melting
point and a broken one any heat. No other field of `needs` or `show` is read. Of two jobs that take one item, by code
or by a wildcard, the first in load order works and the later is reported. The pad takes items only, never a block. A
struck piece whose job is gone, or no longer does the same work, is given back: whole, or as its last chunks where a
chunk has already come off. These jobs make no process line and no bill edge, so give the anvil a smithing recipe for them.

A new machine of an existing kind needs only a `jobmachines` file and its jobs. A new kind of work needs an
`IJobWorkSchema`, registered with `JobRegistry.Shared.DefineSchema`. Its `CheckMachine` checks a machine's `data` as
the machine is declared and accepts any unless it is written. Its `ClashReport` gives the field and the words of a
clash its `Clashes` finds, and `PrintsJobs` and `BillsJobs` keep its jobs out of the process text and the bills.
Read a whole number of a `work` block with `JobLoader.WholeNumber`. A `Check` or `CheckMachine` that throws refuses the
job or the machine, naming the file and the exception's message.

## Tool mounts and drive poses

`ToolMount` is a machine's tooling seat: its slot and what fits it. Read the fitted tooling only through it
(`Fitted`, `IsFitted`, `Drawn`, `HiddenUnlessFitted`), in the logic, the block info and the drawing alike, so the drawing
never shows a cutter or die the machine does not work with. A stack that does not fit is still in the slot to take out
(`Holds`).

`DrivePose` turns a drive shaft's angle into a clip frame: `Sense` for the block's rotation and the axis the shaft is drawn
on, `Phase` and `Frame` for a `DriveClip`, `DriveToReach` for the shaft's turn to a strike or close, `Crossed` for a
strike passed between two frames, and `ProgressFrame` for a clip held at a job's progress. It uses no game types, so the
server, the client and an editor give the same answer for the same angle.

## Diagram recipes

A grid recipe can be keyed to a diagram, so that it crafts only at a station whose diagram slot holds
that diagram. The key is two recipe attributes, which a JSON recipe writes itself:

```json
"attributes": { "diagram": "yourmod:diagram-canal", "consumeDiagram": false }
```

`diagram` is the diagram's full code. `consumeDiagram` is true when each craft spends one diagram and
false or absent when the diagram is kept; `RecipeDiagram.Consumes` reads it. In code,
`GridRecipeBuilder.Diagram(code, consume)` writes both attributes and sets `showInCreatedBy` to false,
so the handbook's Created by does not list the recipe as a hand-grid one.

`RecipeDiagram.Of(recipe)` answers the key, and `RecipeDiagram.Ingredient(recipe, world)` answers the
diagram as an ingredient of quantity 1, a tool unless the recipe spends it, for a station to lay in an
order's first `CraftInput`; it is null when the recipe has no key or the code is not a loaded item.
`RecipeDiagram.IsKept(ingredient)` is true for an ingredient a craft leaves with the player, a tool or one handed
back as itself, and reads the same on a client, whose recipes carry `Consume` and not `IsTool`.
`RecipeDiagram.IsDiagram` is true for any item or block whose code path starts `diagram-`, in any
domain.

A load pass, `RecipeDiagram.HideStationRecipes`, clears `showInCreatedBy` on the server for every grid recipe
that has a diagram key, a craft sequence, or a pattern wider or taller than 3, so the handbook's Created by
lists only what the hand grid makes; it returns the count it hid. `RecipeDiagram.Makes(world, diagram)` lists
the recipes keyed to a diagram, and `RecipeDiagram.MadeAt(world, product)` answers a `DiagramUse` (station,
diagram, recipe) for each keyed recipe that makes the product, the station being the first loaded block whose
attributes carry `diagramStation: true`. The handbook lists these recipes with the other routes the process text
generator knows, under the page's Created by and Ingredient for headings.

A block's page also gains sections generated from its loaded definition, after the process lists, in the order Guide,
Operating, Drives or Driven by, Part of, Built in place, Refits. Refits names each refit the block declares,
with its diagram; the diagram's own page has Refit bill, each refit it marks with the machines that take it, a row a stage and the total.
Built in place is read from the stages of the block's
`ExRightClickConstructable` entity behavior: one row per stage after the first, numbered from 1 because the
placing recipe pays stage 0, each material a clickable stack of the stacks that satisfy it with its count and
name, each tool by its kind (`construction-toolkind-*`), a stage that takes nothing reading none; a Total row
sums each material across the stages in first-seen order, one entry per item and shown name. A block with no
stages, or whose stages all take nothing, has no section. Drives and Driven by come from the block's entity
class and entity behaviors: when one implements `IMpEnergyProducer` the block lists, under Drives, every block
that implements `IMpEnergyConsumer` without being a producer; a consumer that is not a producer lists the
producers under Driven by. Only blocks with a handbook page are listed, one entry per page, ordered by block
id; a block that is neither, such as one that only stores energy, has no section. Part of lists the structure
blocks, with a handbook page, whose `attributes.multiblockStructure.blockNumbers` selectors (wildcard or
`@(regex)`) match the block: the structure block's name and the number of offsets that carry the matching
selector's number ("Cupola core (12 cells)"), or "stands in" with no count when a matching selector also
matches `game:air`; the block's own structure is left out, and the list is ordered by block id with one entry
per page. Operating lists the controls of the block's `IHandbookOperatingHelp` (found through
`GetCollectibleInterface`), each a `HandbookControl` of an optional name lang code and its interactions, in
order, every interaction as `[hotkey + ]button: action`, the hotkey taken from the client's hotkey map and else
named by its code. A named control's lines read `name - [hotkey + ]button: action`; a control with no name shows
its lines unprefixed. A line shown twice is kept once, so two controls with the same action keep a line each; the
interactions' item stacks are not shown, and a block with no implementation has no section. The Guide line links
the text page of `ExBlockDef.HandbookPage`, titled as that page is, and appears only when a text page of that
code is loaded from `config/handbook`.

Shift+H on a placed block opens the page of the stack the block picks. A block with
`BlockBehaviorExOrientable` answers `IHandBookPageCodeProvider` itself: when the picked stack has no page of
its own, the page is the one of the handbook stack that differs from it in the fewest variant states, the
lower block id winning a tie. The candidates are the blocks its `attributes.handbook.groupBy` selectors match
(a selector with no domain takes the block's own), or without groupBy the blocks of its class whose code is
the same once every variant value is `*`; no candidate leaves the stack's own page. The links the generated
sections write (Part of, Drives and Driven by) resolve their pages the same way, and a world that is
not the client's gets the stack's own page code.

The station declares the slot with `MachineSlotSpec.Diagram()`, an input that takes only diagrams. A
shift-click from the player's inventory puts a diagram there before any slot that takes anything.

The gate does the matching. A station marks its match with the diagram in the slot:

```csharp
using (CraftSequenceGate.At("workbench", diagramCode))
    matched = recipe.Matches(player, world, slots, gridWidth);
```

`At(machine)` is `At(machine, null)`. A keyed recipe matches only under a mark whose diagram equals
its key, compared by exact characters, so it never matches the hand grid, a station with no mark, an
empty slot or another diagram. A recipe with no key matches under any mark, so a station with a diagram
slot still crafts the recipes that name none. The sequence rule above is unchanged and applies to a keyed
recipe as well.

`GridRecipeCollisionCheck` compares two recipes only when their `attributes.diagram` are the same, so
one bill under two diagrams is not a collision, and when their `liquidContainerProps` name the same
liquid or one of them names none. `CraftWalk` adds a keyed recipe's diagram to what its edge asks for,
so the recipe fires once the diagram is reached, and crafts it at a station. It adds the liquid of a
recipe's `liquidContainerProps` the same way, so the recipe fires once the liquid is reached, and lays
the vessel filled with the litres; a station craft takes the vessel back out of its slot, as it takes a
tool.

## Related pages

- [Block Networks](Block-Networks) - what `ConnectedNetwork<TNet>` returns.
- [Multiblock Structures](Multiblock-Structures) - `BlockEntityMultiblockMachine` is the multiblock
  that hosts the same process.
- [Block Entities](Block-Entities) - `ExBlockEntity`, `ExBlockState`, `[Persist]` and `IPersistable`.
