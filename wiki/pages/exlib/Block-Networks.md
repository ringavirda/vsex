# Block Networks

A run of pipe is not one block. It is a line of blocks the player laid one at a time, and the gas
inside it has a single pressure along the whole line: break the run in the middle and each half
keeps a share, join two runs and the two shares become one. Vintage Story knows nothing about
that. It gives you a block, and a block entity - the object the game attaches to one block
position to hold that block's saved state and tick it - and no notion that a line of them is a
thing.

So every mod with pipes in it writes the same graph code. Placement has to find which of the six
neighbouring cells really couple, and turn the block to face them. Pulling a block out of the
middle has to notice that one run is now two, and divide the contents between them. Two runs that
meet have to fold their contents together. A valve that shuts has to sever the run while it is
shut and heal it when it opens. The sharpest edge is the chunk, the cube of world the game loads
and unloads as players move: while part of a run sits in an unloaded chunk those blocks cannot be
read at all, and a graph walk that does not expect that concludes the run is severed and divides
contents that were never separated.

exlib keeps the graph for you. One `ModSystem` - a class the game creates once per side at startup
and keeps for the life of the world - owns every network in the game, of every type. Your block
entity joins it on placement and leaves it on removal. The manager decides which cells couple,
re-walks the graph on every change, and hands each connected run one `BlockNetwork` instance to
carry the state you care about: pressure, fluid, temperature. It calls that instance when two runs
merge, once per fragment when a run fractures, and on its own interval (a second by default) so the run can simulate. When a
node sits behind an unloaded chunk the manager suspends the decision and re-decides when the chunk
is back, rather than fracturing a run it cannot see.

Using it means writing four small things: a node block that names its network type, its block
entity, a `BlockNetwork` subclass with merge, split and tick, and one line registering a factory
for the type. If your blocks carry gas, water or molten metal, that work is already done: the
industry layer registers `PipeNetwork` as `"pipe"`, `MoltenNetwork` as `"molten"` and
`MpEnergyNetwork` as `"mpenergy"` when it starts, so a node block on any of the three registers
nothing of its own. Iron Industry Expanded and Steel Industry Expanded run on those three. You
register a type of your own the same way. A consumer that lifts on a cam rather than pulling a steady torque
returns `MpCamLoad.MeanTorque` from `IMpEnergyConsumer.LoadTorque`; `MpCamLoad.StepTorque` serves a caller that holds the shaft's phase and the step's length, and `MpCamLoad.DropsCrossed` counts the blows its own clock passes.
A consumer whose load pulses implements `IMpEnergyMeanLoad.MeanLoadTorque` with `MpCamLoad.MeanTorque`, so the run can find the speed it is settling to. `MpRunReading.SettlingSpeedRadS` gives that speed in rad/s at the node, signed as `SpeedRadS`: the speed where the run's drives, along their torque-speed curves, meet its present resistance with every pulsing load at its cycle mean.
A consumer on an "mpshaft" run reads the run at its own node with `MpRun.ReadRun` on its `BlockEntityNetworkNode` or `BEBehaviorNetworkMember`, or `MpRun.Read(system, key)`: `MpRunReading.SpeedRadS` is the node's speed in rad/s, signed by the sense the run turns, `DrawnSpeedRadS` the rate in rad/s of the angle the node's turning parts are drawn at (`SpeedRadS` against the node's drawn sense, so the negation of it past a junction whose `IMpEnergySense` reverses the sense, 0 at rest), and `AvailableTorqueNm` the torque in N*m the rest of the run can still deliver, the run's drive at rest, which a drive whose torque falls with speed still offers once the run has settled, less every other node's load, standing torque and mesh loss. `DriveNm` is the same drive before any load: on a standing run a value above 0 means the load holds it, and 0 that nothing drives it. A machine whose load lies over several nodes reads that, because `AvailableTorqueNm` at one of them is already less the parts at the others. `Step` counts the run's network steps from 0, again from 0 on a run formed by a merge or a split, so a consumer whose load moves on with each step and is asked for it more than once a step moves it once per count. `SpeedRadS` and `AngleRad` are the solved values; what a client draws is `DrawnSpeedRadS`, `DrawnAngleRad` and `DrawnSense` (+1 or -1, with a value at rest), negated past each junction whose `IMpEnergySense` reverses, and a machine that shows its turning reads those. A link that locks gives the side that joins the angle of the other at once; `TurnedRad` is the radians the node has turned, which a lock does not move, so a machine that measures work by turning takes the difference of two readings of it. A node on no run reads `MpRunReading.None`, speed 0 and no torque, and never throws. A belt or gear that slips because the run asks more of it than its `IMpEnergyLink.CapNm` names that load through `MpRun.DemandNm(system, pos)` at a cell of either port: the torque in N*m at its input's own speed it would have carried locked, held while it slips and 0 once it holds again, while it freewheels, or on a cell with no such link. A flywheel keeps its run through a save: its block entity writes the run into its own tree with `MpRun.SaveRun(system, key, tree, inertia)`, and on a server load its node hands that tree back with `MpRun.TryRestoreRun(system, key, tree)` once it has joined the run; the run starts at the saved speed, and a node already turning keeps its live speed. A run saves no angle: a machine whose look depends on the angle a standing run stopped at saves `MpRunReading.AngleRad` and, after a server load, calls `MpRun.TryRestoreAngle(system, key, angle)` until it returns true. Only a run still at angle 0 and at rest takes the angle; one that turns, has turned or has taken a saved angle keeps its own.
A drive that may share its run with others reads its own part of the load with `MpRun.ReadDrives`, taken by the same callers as `Read` and `ReadRun`. `MpDriveShare.ShareNm` is that part in N*m at the node's own speed, split by what each drive gives at the present speed: all of the load for a lone drive, 0 for a node whose own drive can give none. `LoadNm` is the load on all the drives that push the node's way, the torque of the drives against them included, and `MostNm` the most those drives give together, so the run is overloaded when `LoadNm` passes `MostNm`. `Others` counts the other drives that can give torque and `Against` those that push the other way. The server holds the runs, so a block entity syncs what its block info shows.
Gears of parallel shafts in different cells mesh through `BEBehaviorMpMesh` on each cell: `Connect` fits an `MpMesh`, `Disconnect` takes it off, and `Stripped` reports one worn out. `MpMesh.Strain`, 0 to 1, is shared by both ends. `MpMesh.StartStrain` belongs to one end and is saved with its block: that end's gear has taken `Strain` less `StartStrain`, never below 0, so a mod sets it to what a wheel brought to the mesh.
A machine that is not a node block entity takes `BEBehaviorMpDrive` as its place on the run, added in its constructor as `new BEBehaviorMpDrive(this, driveCell)`, and reads with its `Read()`. Use `Read()` on it, not the `ReadRun` extension, which reads the machine's own cell. While `driveCell` is null or names the machine's own cell, the drive is a node there and draws the ports its block draws. While it names another cell, as a port hosted on a footprint cell, the drive joins no node, answers no network type and no connector on its own cell, and reads the run at the named cell.

A port on a footprint cell that opens only once the machine is ready is `exlib.BEBehaviorMpDrivePort`, declared on the filler cell with its face and `"networkType": "mpshaft"` (a subclass, registered under its own key, adds to it), and the machine's block entity implements `IMpDriveHost`. While `DriveOpen` is false the port draws its connectors and joins no neighbour. The block entity holds an `MpDriveJoin`, built as `new MpDriveJoin(this, portCell)`, and calls its `Sync()` from `Initialize` and `MarkDirty` after the base call; on the server that rebuilds the run from the port's cell when the answer has changed.

> **A block does not have to spend its base class on being a node.** C# gives a class one base
> class, and a block usually has somewhere better to spend it. Form, process and membership are
> three independent axes: the base class belongs to **form** (what the block *is* - a container, a
> multiblock part), while network membership and the production tick are **behaviours**, small
> objects attached to a block entity that the game initialises, saves and ticks along with it.
> `BlockNetworkNode` below is the convenient answer when a block has no other form to be, and it is
> what the shipped pipes use. A block that must also be something else, say a container or a
> filler mega-block, hosts `BEBehaviorNetworkMember` and keeps its base.
> `BlockEntityNetworkNode` is itself only a host for that behaviour, so both routes run the same
> code. `samples/TwinTubBlower` shows both at once: the block itself is a `BlockPipe` (so a
> `BlockNetworkNode`), but the fillers reserved by its footprint are plain `BlockStructureFiller`
> cells, and it is those that host a mechanical-power port and a pipe membership as behaviours
> rather than by inheriting from here. See [Production Machines](Production-Machines) for the same
> split on the process axis.

The model (`BlockNetwork` and every `I*Node`/`I*Connector` interface - no Vintage Story block types
involved) and the engine-facing shell (`BlockNetworkNode`, `BlockEntityNetworkNode`,
`BlockNetworkModSystem`) share one namespace, **`ExpandedLib.Networks`**, so a network of your own
needs one import. **`ExpandedLib.Industry.Pipes`** / **`ExpandedLib.Industry.Molten`** hold
the shipped `PipeNetwork`/`PipeNetworkState` and `MoltenNetwork` themselves, alongside their own node
blocks and block entities.

Network tunables (litres per pipe, leak/evaporation rates, over-pressure grace, molten flow rate
and minimum) are exlib's config, not yours: they live in `IndustryValues`
(`ExpandedLib.Industry`), the `exlib.industry` section of `ModConfig/ex_values.json`, editable in a
running world with `/exmod config exlib.industry ...`, because the network code that reads them
ships here. Numbers that belong to your content - a pipe's burst
pressure, a chimney's draw rate, a molten cooldown - stay in your own mod's config.

## The pieces

| Piece | Type | Role |
| --- | --- | --- |
| `BlockNetworkNode` | abstract `Block` | The block a pipe of yours derives from: it works out its own orientation from the network blocks around it at placement and reports which faces carry a connector. |
| `BlockEntityNetworkNode` | abstract `BlockEntity` | The block entity that goes with it: joins the graph when the block loads, leaves on removal, saves orientation and network state, and hands you each network update. |
| `BlockNetwork` | abstract class | Your simulation, one instance per connected run. It owns a typed `State` object and is told when to merge, split and tick. |
| `BlockNetworkModSystem` | `ModSystem` | The manager, one for the whole game. It keeps the graph, walks it to find fractures, and dispatches the tick. You call it to register your network type, and rarely otherwise. |
| `INetworkNode` / `INetworkConnector` | interfaces | What a block entity implements to be a graph node, and what a block implements to be something a pipe connects to without joining the graph. |

The shape of it: **blocks** expose connector faces, **block entities** are the graph's nodes, and the
**manager** hands each connected component one **`BlockNetwork`**. Of the five, you write two.

## Registering a network type

A network type is just a string, and the manager has to know how to build a network for it. That is
what a factory is: a function the manager calls to make a fresh instance, every time a node is
placed with no run beside it to join.

`IndustryModule` registers `pipe`, `molten` and `mpenergy` with their defaults in its own `Start`,
so a mod placing `BlockNetworkNode`s on any of the three registers nothing itself. A mod that needs
a strategy the default does not carry - a gas-vent, a medium taxonomy - re-registers the type in
its own `Start`, which runs after the host's, with `ReplaceNetworkType`: it keeps the later factory,
logs nothing and returns `true` when it replaced one. `RegisterNetworkType` also keeps the later factory
but logs a Warning naming both mods when another mod held the type:

```csharp
public override void Start(ICoreAPI api)
{
    var networks = api.ModLoader.GetModSystem<BlockNetworkModSystem>();
    // iiex's pipe: the vent strategy draws gas through a chimney-ventable fitting, so the pipe
    // network needs iiex's own factory in place of Industry's default.
    networks.ReplaceNetworkType(
        "pipe",
        () => new PipeNetwork(networks, new ChimneyVent(() => IiexValues.ChimneyGasDrawRate))
    );
}
```

The manager creates one network per connected component and calls into it as the topology
and clock advance. The factory runs once **per** network instance, so anything the network needs
per-run (e.g. the chimney-vent's sound-throttle state) can be created fresh in the factory.

Forget the registration and the failure is quiet in game and loud in the log: the block places
normally and joins no network, and the server log names the block, the type it asked for and the
types that are registered.

`Register(NetworkFamily)` registers a type as a record: `Type`, `Create` (given the manager), `State`
(`Pool`, `Cell` or `Keyed`), `WaitsForChunks`, `StepMs` (1000 by default) and `Legacy`. The manager reads
`StepMs` as the type's interval; `State`, `WaitsForChunks` and `Legacy` describe the type and change
nothing. exlib's five types register this way. `RegisterNetworkType` or `ReplaceNetworkType` on the same
type drops the record, and the interval is again the network's `StepIntervalMs`.

### Concrete-network seams

exlib ships the pipe and molten networks; your mod ships the blocks that run on them. The network
needs answers only your content has - how much metal is in this cell, what pressure this pipe
bursts at - and it cannot name your types to ask for them. It asks through small interfaces
instead. Implement the one you need and the shipped network finds it:

| Seam | Implemented by | Role |
| --- | --- | --- |
| `IMoltenCell` | the canal block entities | The metal in one cell (amount, type, temperature) plus the flags the flow driver reads: `IsFlowSource` marks a cell metal comes out of, `AcceptsSubMinimumFlow` marks a drain fitting (a tap) that takes the whole difference rather than half and ignores a rule's gap floor, so a run empties into it, and `FlowRules`, null by default, returns the cell's `MoltenFlowRules`: rate, gap floor, conveying away from the source, horizontal only. `Fall`, 0 by default, is how many voxels the cell's bed lies below a level cell's: a horizontal connection between two cells of different fall runs one way, the cell of smaller fall handing the other its whole charge, and a vertical one whose upper cell has the larger fall hands the cell below its whole charge, so a slope conveys and a level pair still levels. A connection applies rules only when both cells return them. `Pushed`, false by default, is true while a cell has refused metal because it holds the other material of a slag and metal pair, and the network then hands its whole charge on; `HoldsBack(side, neighbourAmount)`, false by default, is true while a cell emptied by a push toward `side` stays empty on that side, so the network moves no metal across a level connection while either cell holds back toward the other. |
| `IBurstablePipe` | `BlockPipe` | `{ CanBurst, BurstPressure }`. The network walks the whole run for the weakest rating, so one cheap segment sets the pressure the run bursts at. |
| `IPipeVentStrategy` | `ChimneyVent` | Optional. Says which fittings vent gas out of the run and how fast they draw, so a chimney relieves pressure instead of the run leaking. Injected at `ReplaceNetworkType`, as the example above does; it serves every node whose block supplies no strategy of its own, and `PipeNetwork.VentFor` returns the strategy serving a node. |
| `IPipeVentSource` | your vent fittings' block classes | Optional. `CreateVentStrategy` gives the node its own `IPipeVentStrategy`, which classifies and vents that node's open faces in place of the factory's. Each network creates it once and keeps it; `null` falls back to the factory's, and `PipeNetwork.VentFor` returns whichever serves the node. A mod whose vent fittings carry their own strategy needs no `RegisterNetworkType` of its own. |
| `IPipeEndRule` | your pipe node block classes | Optional. `IsEndShut` says whether the neighbour across an open face shuts that end; a shut end neither leaks nor counts in `OpenEnds`. Without it any block but air shuts an end. |
| `IPipeDraught` | a stack's block entity | Optional. `GivesDraught` makes the run have draught for `PipeNetwork.HasDraught`, as a chimney on a vent fitting does; open ends onto air never do. A fire asks it before it burns. |
| `BlockPipe.WriteRunInfo` | `BlockPipe` (override) | Writes the look-at readout of the run in place of the lines of `BlockEntityPipe`. It is given the pipe and the text to append to, and returns true when it wrote; the default returns false. `BlockEntityPipe.FlowRate` (L/s) and `BlockEntityPipe.OpenEnds` hold the figures of the last broadcast, beside `Pressure` and `Volume`. |
| `INetworkNode.OnLeak` | `BlockEntityPipe` (override) | Called on a node at the open end of a pressurised or flooded run. Override it for particles and sound; the default does nothing. |

## Defining a node block

A node block names a network type and little else. Which way the model points, which faces carry a
connector, what the wrench does: `BlockNetworkNode` works all of that out from the block's own
[code-first definition](Code-First-Definitions).

It reads the variant groups to do it. A variant group is the game's way of getting many blocks out
of one definition: a group named `orientation` with the values `ns`, `we` and `ud` yields three
blocks, one per axis, and the game chooses between them by code. `BlockNetworkNode` reads those
same groups for its orientation table, so the `type` x `orientation` map exists in one place, in
code, instead of being written a second time by hand.

```csharp
[BlockRegister]
public partial class MyPipe : BlockNetworkNode, IExBlockDefProvider
{
    public override string NetworkType => "pipe";

    public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
        ExBlockDef.Create(domain, "mypipe")
            .Class<MyPipe>()
            .VariantGroup("type", "straight")
            .VariantGroup("orientation", "ns", "we", "ud"),
    ];
}
```

**Only `NetworkType` is required.** `AllowedOrientations` is `virtual` with a definitions-derived
default (`ExDefinitions.OrientationMap`), so overriding it duplicates the variant groups and is worth
doing only for a block whose orientation is not a `type` x `orientation` pair. Its companion
`GetFallbackOrientation` is `protected virtual` - override it `protected`, not `public`, or the
compiler rejects the widening (CS0507).

`BlockNetworkNode` does the heavy lifting from there, and all of it is player-facing. At placement
(`TryPlaceBlock`) it works out which orientations are valid in that cell and prefers the ones
facing the surface the player clicked, falling back to the direction the player is looking, so
laying a line of pipe never needs turning a piece by hand; when no orientation fits it refuses the
placement with the `exlib-noorientation` failure code. It recalculates on a neighbour change
(`OnNeighbourBlockChange`), and breaks the block when nothing is left to hold it - no connected
network neighbour and no solid face to attach to. It rotates the collision and selection boxes to
match, drops the canonical fallback-orientation item rather than whichever variant was in the
ground, and answers the wrench (`IWrenchOrientable`) so a player can cycle a piece through its
valid orientations in place. A `Lockable` block padlocked against the player does not turn, and the player is shown the
game's `ingameerror-locked`. A block that is also an `IFillerHost` never turns: `CanWrenchRotate` is false for it, so the
wrench help shows no rotate line, and a neighbour change leaves its facing alone, since a turn would leave its fillers behind.

### Orientation convention

`Orientation` is the concatenation of single-character face codes the node connects on -
`"ns"` (north+south), `"we"`, `"ud"` (up+down), `"nswe"` (all four horizontals). The variant
group that drives placement is **`orientation`** (singular); a mis-named variant group silently
breaks placement and wrenching, so keep it exactly that.

### Key `BlockNetworkNode` members to know

You write the first of these; the rest have defaults, and the comments say what you would be
replacing.

```csharp
public abstract string NetworkType { get; }              // the only member you must write

public virtual Dictionary<string, string[]> AllowedOrientations { get; }   // derived from your defs
protected virtual string GetFallbackOrientation(string? type);             // first state, else "ns"

protected virtual string? CellRefusal(IWorldAccessor world, BlockSelection selection);  // a cell no orientation may be placed in

public virtual bool IsNetworkEndPoint { get; }          // fixed endpoint, excluded from neighbour discovery
protected virtual bool IsFullCube { get; }              // full-cell blocks cycle the full topology on wrench
protected virtual bool CanWrenchRotate(IWorldAccessor world, BlockPos pos);

public virtual bool HasConnectorAt(BlockFacing face);   // true if Orientation contains the face code
protected internal virtual bool ShapeConnectorAt(IBlockAccessor world, BlockPos pos, BlockFacing face);  // neighbour's orientation pass reads this
public virtual BlockFacing[]? GetConnectorFaces();      // all connector faces, or null if unorientated
public virtual bool IsValidNonNetworkConnection(Block neighborBlock, BlockFacing face);  // suppress false leaks

protected virtual void GetRotations(string orientation, out float rotX, out float rotY, out float rotZ);
protected virtual void GetTurnedRotations(string orientation, string? turn, out float rotX, out float rotY, out float rotZ);
public virtual void RecalculateAndSyncOrientations(IWorldAccessor world, BlockPos pos);
```

A node whose position-aware `HasConnectorAt` answers from state (a plate or gate closing one joint)
overrides `ShapeConnectorAt` to answer from its shape, so the orientation pass of the node across
that joint keeps its choice when a neighbour changes. It defaults to the position-aware answer with
a fitted cap ignored, so a cap fitted to a face (`BEBehaviorAssembled`) shuts the face for
`HasConnectorAt` with the world and a position, which the pipe runs, the flow cells and the
neighbour test read, and never turns the neighbour's shape.

A `BlockEntityPipe` capped on a face draws the cap overlay on that face at client tesselation: the tier's
`{domain}:shapes/pipe/{tier}/cap.json`, rotated per face about the cell centre and cached per
block by the set of capped faces. With no such asset the piece draws without the cap and logs once.

Override `GetRotations` only for custom orientation alphabets; override `GetTurnedRotations` when the def
declares a `turn` variant group, to add the turn's rotation to the orientation's for the selection, collision and
cell boxes (the default returns `GetRotations`); override
`IsValidNonNetworkConnection` to tell `GetOpenConnectorFaces` that an adjacent non-network block (a
machine housing, say) seals the face rather than leaving it open. Nothing in the suite overrides it:
an open face only becomes a leak when the neighbour is air, so a face against a solid block is
already quiet. Overriding it changes which faces are open for every consumer of that set, not just
the leak count.

## Defining the node block entity

The block entity is what actually joins the graph, and for a plain pipe it is this small:

```csharp
[BlockEntityRegister]
public class BlockEntityPipe : BlockEntityNetworkNode
{
    public override string NetworkType { get; set; } = "pipe";
}
```

`BlockEntityNetworkNode` registers the node in `Initialize`, unregisters in `OnBlockRemoved`,
and persists `networkType` / `orientation` / `possibleOrientations` / network state. You usually
override only the state-serialization hooks and the dynamic-connectivity hook:

```csharp
public override string NetworkType { get; set; }
public virtual bool HasConnectorAt(BlockFacing face);
public virtual void OnNetworkUpdate(object? state);     // network pushes its latest state here (client display)
public virtual bool IsConnectionBroken();               // return true to dynamically sever the graph here
public virtual void OnOpenConnectorsChanged(BlockFacing[] openFaces);  // open faces (leaks) changed

// State persistence hooks - override these to round-trip your typed network state:
protected virtual bool IsNetworkStateMeaningful(object? state);
protected virtual object? DeserializeNetworkState(ITreeAttribute tree);
protected virtual void SerializeNetworkState(ITreeAttribute tree, object? state);
```

`OnNetworkUpdate` arrives on every node of the run each time the network broadcasts, and is where a
client-side display reads the pressure or the contents. The three serialization hooks round-trip
your state object through an `ITreeAttribute`, the game's save container: a nested bag of keyed
values a block entity writes on save and reads back on load. A node keeps the last update it was
sent so a run's state survives a reload even if no node has ticked since;
`IsNetworkStateMeaningful` decides which updates are worth keeping, so an empty pipe does not hold
a stale reading.

> **Dynamic severing.** A node that can cut the network (a closed valve) overrides
> `IsConnectionBroken()` to return `true` while closed. The graph re-walks on every state change,
> so toggling it merges or fractures the network live. Restore the broken/closed flag in
> `FromTreeAttributes` **before** `Initialize` runs so `AddNode` sees the right state. A tree read by a node that
> already stands, as under a WorldEdit paste, joins the node again when it changes the answer.

## Writing a `BlockNetwork`

Your network subclass is where the gameplay lives. The manager only moves positions between graphs;
what a run holds, and what that does to the world, is yours. One instance exists per connected run,
and instances are created, merged, split and dropped as players build. The manager calls these:

```csharp
public abstract string NetworkType { get; }
public HashSet<BlockPos> Nodes { get; }                 // every position in this network
public BlockPos? RootPos { get; set; }                  // for root-anchored networks; else null
public object? State { get; protected set; }            // your typed state object

public virtual void RestoreState(object? state);        // injected on world load - cast to your type
public void BroadcastUpdate(IBlockAccessor world);      // push State to every node's OnNetworkUpdate

public virtual bool CanMerge(BlockNetwork other, IBlockAccessor world);   // veto a merge (default: allow)
public abstract void OnMerge(BlockNetwork other, IBlockAccessor world);   // combine state on merge
public abstract void OnSplitFragment(BlockNetwork original, IBlockAccessor world);  // split state after fracture
public virtual int StepIntervalMs => 1000;                // ms of server time between OnTick calls
public virtual void OnTickPublished(IBlockAccessor world, BlockNetworkModSystem manager);  // after every due network stepped
public virtual void OnTick(in NetworkStep step);        // per-tick sim; by default calls the next one
public abstract void OnTick(IBlockAccessor world, float dt, BlockNetworkModSystem manager);  // the same without game hours
public virtual void InheritStateFrom(BlockNetwork source);   // preserve state across rebuilds
public virtual void OnTopologyChanged();                // Nodes changed - drop caches here

public HashSet<NodeKey> NodeKeys { get; }               // every node by key, kept beside Nodes
public virtual bool SupportsPartialSplit => false;      // opt in to a split by node keys

protected virtual void OnBeforeBroadcast(IBlockAccessor world);  // update derived state before broadcast
protected virtual object? GetStatePayload();            // the object actually sent in a broadcast
```

`OnTick` runs server-side for every live network once `StepIntervalMs` of server time has accrued
(1000 by default; the system's listener fires every 200 ms, `BlockNetworkModSystem.ListenerIntervalMs`),
with `dt` the seconds since the type last stepped, capped at twice the interval so a stalled server cannot
hand you a huge step. `StepIntervalMs` is fixed per network type: every network of a type must return the same
value, and the system reads it once from the type's first live network, ignoring what the others return. A type registered with a `NetworkFamily` takes the family's `StepMs` instead. After every due network has stepped, each of them gets `OnTickPublished`. The listener's entry is
`ListenerTick`; `ServerTick(world, dt)` steps every network once with the `dt` it is given (capped at twice the interval), for callers
that drive the graph themselves.

A `NetworkStep` holds `World`, `Dt`, `Manager` and `GameHours`, the calendar hours since this network's previous
step (0 on its first). Override `OnTick(in NetworkStep)` for a simulation that runs on game time; the hours of a
step are not given again, so a step that returns early drops them. `NetworkRoles.Of<T>(blockEntity)` answers the
block entity itself when it is a `T`, else its first behaviour that is one, and `All<T>` lists both.

`RestoreState` runs on world load: node block entities
come back before any tick, and the first one to load hands its saved state to the network the
manager has just built for that run. A cell whose chunk unloads stays in its network, which goes on without it, so when
the chunk returns the cell takes the network's state and its save is dropped. A cell that was not in the graph and joins a
network that has already ticked restores only when that network holds no state; a pipe run adds the cell's share of the saved
contents instead. A tree read on the server after the join restores into a run that holds nothing. A pipe run
restored into fewer cells than saved it keeps its share by volume from its first tick.

Three of these carry a contract, and it is the same contract every time state is conserved (fluid,
gas, charge): the topology changes constantly, and each change is a chance to create or destroy
what the run holds.

- **`OnMerge`** - fold `other`'s state into this network (sum volumes, average temperature...).
- **`OnSplitFragment`** - when a fracture produces a new fragment, distribute the original's
  state into it (usually proportional to node count). Clamp to physical ceilings: over-pressure
  is legitimate up to a burst limit, so cap at the burst ceiling, not at nominal capacity, or
  every re-walk dumps the run.
- **`OnTopologyChanged`** - invalidate any cached aggregates after the node set changes.

### State kept per node

A network whose state belongs to single nodes derives from `KeyedNetwork<TStore>` instead of
writing the merge and split itself. `TStore` implements `IKeyedStore<TStore>`: `Nodes` (each
`NodeKey` with its index), `Absorb(other)` and `Take(source, keys)`. The network returns its store
from `Store`. Anything else it holds per node goes in a `KeyedTable<T>`, a `NodeKey` to value map,
registered in the constructor:

```csharp
private readonly KeyedTable<float> _wear = new((held, incoming) => Math.Max(held, incoming));

public WireNetwork(BlockNetworkModSystem system) : base(system) => Register(_wear);
```

The base seals `OnMerge`, both `OnSplitFragment` overloads and `SupportsPartialSplit` (true). A
merge takes in the store, then the tables, then calls `OnJoined(other)`; a split takes the
fragment's keys from the store, then the tables, then calls `OnShared(original, keys)`. The two
hooks are for what has no key. The function passed to a table's constructor picks the value when
both sides hold one key; without it the incoming value wins. `RebuildFromRoot` hands the root's old
run to the new one through `InheritStateFrom`, which takes it in as a merge does; an override calls the
base or moves the store and tables itself. `Retain(keys)` drops the entries of
nodes that are gone, which the base does not do by itself.

### Several nodes in one cell

`Nodes` holds cell positions. A member that keeps more than one node in a cell (a piece lying on each
face, a machine with ports) answers `INetworkMember.Slots`, and the manager indexes one `NodeKey`
(position and slot) for each; the default answer is slot 0 alone, so an existing type has one key per
position. `BlockNetwork.NodeKeys` lists the keys of a run and `BlockNetworkModSystem.GetNetworkAt(NodeKey)`
finds the run of one. A face slot is `1` plus the face index (north, east, south, west, up, down) with the
lane in bits 3 and 4; port `i` of a machine is slot `0x80 + i`. A lane is a track, so a bend crosses on
`NodeKey.BendOffsets(lane)` rather than at the lane's straight `NodeKey.LaneOffset`. `INetworkMember.Crossings`
lists where a key joins a neighbour; the default is the centre of every face with a connector.

A type that returns true from `SupportsPartialSplit` receives `OnSplitFragment(original, fragmentKeys)` on a
fracture instead of the proportional overload, and moves exactly the entries of those keys. The
proportional overload stays the one every other type implements.

## Manager API (`BlockNetworkModSystem`)

Most mods touch the manager twice: once to register a network type, and once from a machine that
wants to read the run next to it. The rest is here for the cases that need it.

```csharp
public IServerWorldAccessor? ServerWorld { get; }       // non-null on server during tick
public IEnumerable<BlockNetwork> AllNetworks { get; }   // every live network (server-side)

public bool Register(NetworkFamily family);                                        // factory and step interval in one record
public bool RegisterNetworkType(string networkType, Func<BlockNetwork> factory);   // Warning when another mod held the type
public bool ReplaceNetworkType(string networkType, Func<BlockNetwork> factory);    // deliberate replace, silent
public BlockNetwork? GetNetworkAt(BlockPos pos);
public BlockNetwork? GetConnectedNetworkAcross(IBlockAccessor world, BlockPos connectorPos, BlockFacing connectorFace);
public bool CanPlaceMember(IBlockAccessor world, BlockPos pos, Block block, string networkType, ref string failureCode);

public virtual void AddNode(IBlockAccessor world, BlockPos pos, string networkType, bool broadcast = true);
public virtual void RemoveNode(IBlockAccessor world, BlockPos pos, bool broadcast = true);
public BlockNetwork? RebuildFromRoot(IBlockAccessor world, BlockPos rootPos, string networkType, bool broadcast = true);

public BlockFacing[] GetOpenConnectorFaces(IBlockAccessor world, BlockPos pos, INetworkMember member);
public IEnumerable<BlockPos> GetConnectedNeighbors(IBlockAccessor world, BlockPos pos, string networkType);
public void Relink(IBlockAccessor world, BlockPos pos);

public static BlockFacing? SideToFace(string? side);
public static bool IsCompatibleNetworkBlock(Block neighbour, string id);
public static bool IsCompatibleNetworkBlockAt(IBlockAccessor world, BlockPos pos, Block neighbour, string id);
```

`AddNode` and `RemoveNode` are called for you by the membership behaviour, so both routes into the
graph - deriving from `BlockEntityNetworkNode`, or hosting `BEBehaviorNetworkMember` - are
automatic. **A block entity that does neither** and joins the graph on its own terms must call
`AddNode`/`RemoveNode` itself.

The membership deregisters on removal only. A chunk unload is not a removal: the node stays in the
graph, the block entity re-adopts its position when the chunk loads again, and a run that is
half-unloaded is never fractured for it.

`RebuildFromRoot` is the odd one out. A root-anchored network exists only as far as it reaches from
one block - a machine's own plumbing, say - and rebuilding it walks out from that root, replaces
whatever networks overlapped it, carries the old root network's state into the new one through
`InheritStateFrom` and pools every other one's in through `OnMerge`. A network the walk reaches only in part
hands in the share its `OnSplitFragment` gives the cells reached, and each connected part of its loaded
remainder becomes a network of its own, seeded the same way. A network with no such anchor leaves `RootPos` null and never needs it.

## Refusing a placement

A network type can say no to a member before it exists. Implement `INetworkPlacementCheck` on the
`BlockNetwork` subclass: `AcceptsMember(world, pos, block, out failureCode)` reads the network and the
world and changes neither. `BlockNetworkModSystem.CanPlaceMember` asks each live network of the type
that borders the cell, once each, and hands back the first refusal's code; a type that does not
implement the interface takes any member.

A block opts in with `BlockBehaviorExNetworkPlacement` (registered as ExNetworkPlacement), which calls `CanPlaceMember` from
`CanPlaceBlock` on the server. `networkType` names the type to ask; left out, the block's own
`INetworkMember.NetworkType` is asked, and a block that is no network member is accepted:

```json
"behaviors": [ { "name": "ExNetworkPlacement" } ]
```

A `BlockNetworkNode` asks its own `NetworkType` for the variant it picks whether or not it declares the
behaviour, since it places without `CanPlaceBlock`, and the wrench asks the same before it turns the
node; a refused turn leaves the node as it was. The placement fails and the server sends the placing
player an in-game error with the line `game:placefailure-<code>`, the one message the player sees, so a
network ships a lang line for each code it returns.

The check sees a member only through its block: `INetworkMember.Slots` and `Crossings` on the `Block`
itself. A member declared through `BEBehaviorNetworkMember` on the block entity, such as the rolling mill
and the MP bench ports, and the ports of a `BlockFilledMegastructure` (its filler cells), have no such block
and are never refused.

The "mpshaft" run implements no check and takes every member. A member that closes a ring whose ratio or sign
product is not 1 fits, and when the run rebuilds its joints from the graph the joint the store refuses marks the
ring jammed: the group stands at rest with its angle kept until a piece of the ring is taken out
(`MpShaftStore.Jammed`).

### Friction links

`IMpEnergyLink` is how a belt or a clutch joins two ports of an "mpshaft" run.
`BEBehaviorMpClutch`, `BEBehaviorMpBelt` and `BEBehaviorMpOverrun` fit themselves between ports 0 and 1 of their cell when declared
as behaviours: the clutch reads `size` ("line" or "main"), the belt `fromPulley` and `toPulley` (pulley size, 1 or 2, 1 when absent)
and `crossed`, the overrunning coupling the driving `sense` (1 or -1, in the drawn sense of its driver port itself, so a reversing junction or a crossed link before the coupling turns which sense drives) or `"line"`. A coupling that takes its line (`TakesLine`, or `"sense": "line"`) lets the run pick its driver side and sense while its driven side stands: the side that reaches a producer without crossing another overrunning coupling drives (both reaching one, the side that turns while the other stands), in the way that side turns, and the coupling keeps its claws' way while the driver stands too. Until it has carried its turning line once since both its sides last stood (`Carried`, saved), a coupling with one side reaching a producer takes that side at once, so one placed into a running line takes it on the first step; after that nothing changes while the driven side turns. Nothing is taken while a cell of the run borders an unloaded chunk, and `Take(from, to, sense)` is how the run sets it. A clutch saves whether it is engaged and how far its clamp has come on; a belt saves its
wear and whether it has snapped, through `MpBeltWear`, the belt law a block entity can hold itself; an overrunning coupling saves whether it is thrown, and a line-taking one the driver side and sense it took, and reads `Overrunning` while the driven side runs ahead and it carries nothing, and `AgainstSense` while it overruns because its driver side turns against its sense, where a coupling of the other sense would carry. A link joins only ports that are nodes of one run, so a belt within one cell
has both ports in one cell that touches both shafts. A belt between two shafts that share no face is strung with
`Connect(from, to, fromSize, toSize)` on the belt behaviour at the driving pulley's cell, `to` a key in the other cell:
that cell's own `BEBehaviorMpBelt` holds the back pointer, and each lists the other through `INetworkFarNeighbours`,
which the graph walk reads after the face connectors and joins only when both list each other. The two runs become one
network, held in groups joined by the link, and `Disconnect()` clears both ends and splits them again through
`BlockNetworkModSystem.Relink`. A member placed by a schematic (WorldEdit) has joined its network before its tree names
the far cells, so `BEBehaviorNetworkMember` walks the graph again in `OnPlacementBySchematic`; the end pasted last joins
the two. A belt whose far cell is loaded and holds no belt back is `Slack`, as after a copy of one pulley: it joins
nothing, and the iiex pulley draws no strap; taken off, the end that holds the link hands the belt back and the other only clears its pointer. A copy turned with WorldEdit does not join its belts yet. A far cell in an unloaded chunk suspends the whole joined network, the near run included, while it is unloaded; the belt is kept. A belt about to be
strung is tried with the placement check by a block that lists it through `IMpEnergyLinkSource`.
With `MpShaftFailure` off a worn belt runs on at wear 1.

`BeltPath` is the geometry of an open belt between two pulleys (`BeltPulley`: a cell, an axis and a size, 1 or 2, the
diameter in metres). It gives the belt's two straight runs (`BeltRun`), tangent to both rims in the plane the pulleys
turn in; the strap is 4 voxels wide along the axis. A belt claims every cell a run crosses and every cell inside its
loop, the closed outline of the two rim circles and the two runs, the pulleys' own cells excepted. A run lying on a
cell edge crosses neither cell it borders, so a straight belt between two size 1 pulleys claims its own row between
them and runs directly over a floor or under a ceiling, while a size 2 belt, whose runs pass through the middle of
the rows above and below, claims those rows too. `BeltPath.Check` answers a refusal code that has a
`game:placefailure-` line in English, Russian and Ukrainian, in this order: `exlib-belt-notparallel` (the axes
differ), `exlib-belt-plane` (the cells are apart along the axis), `exlib-belt-reach` (the axes stand further apart
than `MpBeltReachBlocks`, 8 blocks, measured across the axis), `exlib-belt-overlap` (the centres are no further apart
than the radii's sum), `exlib-belt-blocked` (a block in a claimed cell has collision boxes that meet the strap or the
inside of the loop; the pulley cells and the cells they claim are excepted, a block with no collision box never
blocks, and only the cell's own block is read) and `exlib-belt-crossbelt` (another belt claims a cell this belt
claims). `BeltPaths`, started with the server, keeps the cells each strung belt's `IBeltPathOwner` claims, claims
them again as a chunk column loads, and calls the owner's `PathBlocked` when a player places a block that meets the
strap or the loop in one of them.
`BeltProjection` draws, on the client, the belt a click would string between a held end and an aimed pulley, given as
a `BeltAim`: the strap (`BeltStrap`) in the projection's joined colour or its refused one, the held end's cell marked,
and the aim's line on hand assembly's HUD line.
A belt drawn inside a megablock's shape has no cells of its own: `BeltMesh.Build` takes two `BeltAnchor`s (a point on each
pulley's axis in shape voxels, as `TurningPart.Pivot` reads it, and the rim radius in voxels) and lays the strap between
them in the block's own frame; `BeltRenderer` draws it at the block's cell with `BlockRotationDeg` set to the block's
rotation, and `Drive` takes the angle of the pulley's `BEBehaviorTurningParts` node, with `BeltMesh.TravelPerRad` for the
anchors, so the strap's texture runs with the shaft.

### The vanilla take-off

`BEBehaviorMpTakeoff` is a vanilla `BEBehaviorMPBase` generator node that is also a consumer on an "mpshaft" run, the one-way drive from iron
into a vanilla network. A block declares it beside a network member on "mpshaft" with `ratio` (iron turns per vanilla-side turn, 3 when
absent), `ratedNm` (torque at the iron side it carries, 3280 when absent) and `facings` (the faces the vanilla axle meets, in the placed
orientation, one axis; north and south when absent). The vanilla network is held at the iron speed over `ratio` over 5 rad/s a unit; the network's
resistance sum R, in units of 7,000 N*m, is carried by the link's torque, which loads the iron run with that torque x 7,000 / `ratio` N*m (R x 7,000 / `ratio` at
`GearedRatio` 1). The link works in its own node's frame, so it holds the speed behind a large gear, and it gives only what the rest of the network lacks. A vanilla
producer that carries the load alone and runs the network faster overruns the link, which then gives no torque and puts no load on iron; a stopped or suspended iron
run gives the vanilla side nothing. The iron speed and the torque given are saved and synced. `Overrunning`,
`TorqueTakenNm` and `HeldSpeed` read the state.

### Turning parts

An "mpshaft" run keeps one angle beside its speed, so every cell of the run shows the same angle, a run loaded in
parts included. `BEBehaviorTurningParts` turns the parts of a block's shape on it:

```json
"entityBehaviors": [{ "name": "exlib.BEBehaviorTurningParts", "properties": { "parts": [
  { "elements": ["AxleShaft/*"], "slot": 0, "ratio": 1, "sign": 1, "axis": "z", "pivot": [8, 8, 8] }
] } }]
```

`elements` are shape element paths as `ExShapeElements.Matches` reads them; `slot` is the node whose run turns the
part (0); `ratio` is turns of the part per turn of the node (1); `sign` is +1 or -1 against the node (+1); `axis` is
`x`, `y` or `z` in shape space (`z`) and `pivot` a point on it in voxels, 16 to the block ([8, 8, 8]). A part turns by
the run's angle times its node's ratio, its `ratio` and its `sign`. With no `parts` the whole shape turns about z
through the cell centre; `"parts": []` turns nothing and leaves the behavior for `AngleRad`, which a clip passes to
`MPAnim.LockFrameToAngle`. A part drawn turning about its local axis, whose positive end the block's rotation puts on a face, multiplies the run's angle by `MPAnim.FaceSign(face)` (+1 east, south and down, -1 west, north and up) to turn with a vanilla axle there. A block's code can call `UseParts` to replace the declared parts. A part whose paths match
no element is logged once and stays in the chunk mesh. A part set by code may carry a `Frame` (`TurningPart.Frame`, as for `HandFitMesh.Frame`, from `ExCellFrames.Turn`) that stands in place of the block's shape rotation, so a part modelled on one face turns standing on another; parts that differ only in their frame draw together.

The turning parts are moving parts of the client's [motion](Motion) renderer, one draw for every block that shares a
shape, the same part elements and textures. The block's other elements are in its chunk mesh; inventory, hand and
ground views keep the whole shape. Turning parts cast no shadow. A part out of view costs no draw, and one past the
player's `motionpause` distance stands still. The angle is not saved: a run rebuilt after a restart
starts at 0.

The network sends each run's angle and speed to every client (`exlibMpTurn`): all runs every 5th tick, and at
once when a run's speed moves by more than 2 % of its last sent speed (1 rad/s at least) or stops. A run held by an
unloaded chunk is sent stopped at its held angle. A client turns the angle on at the last speed between packets,
snaps to the server's angle past a quarter turn, closes a smaller gap in about 0.5 s, and counts a run that has sent
nothing for 10 s as stopped.

The sense a part is drawn turning follows the joints. A block entity or behaviour that implements `IMpEnergySense` answers
`SenseAt(slot, face)`, +1 or -1, for a shaft joined across a face of one of its nodes: -1 when that shaft is drawn
against the node's own parts. When the layout changes the network walks each run's joints from its anchor and
multiplies the sense at both ends of every crossing joint, links carrying it unchanged, into the node's drawn ratio; a
ring whose gears disagree keeps the sign the first joint in key order reached. It is drawing only: the store's ratios
and speeds are unchanged. A block whose sense changes without a block swap calls `BlockNetworkModSystem.Relink`.

## Placing a part by hand

A block declares itself hand-assembled with `ExBlockDef.HandAssembly(tool, fastener, perJoint, cap, perFit, takeOff)`: `tool` is the item
code held in the off hand (wildcards allowed), `fastener` the item a joint spends, `perJoint` how many. The call
writes `attributes.handAssembly`, puts the `HandAssembly` behaviour (`BlockBehaviorHandAssembly`) first among the
def's behaviours and adds `BEBehaviorAssembled` to the block entity; a def with no `entityClass` gets
`BlockEntityAssembled` to carry it, so call `HandAssembly` after `EntityClass`. `HandAssemblySpec.Of(block)` reads the
declaration back, with the optional `cap` (an item code, wildcards allowed, the optional fourth argument of
`HandAssembly`, null for none) that a crossing is closed with. The optional sixth argument `takeOff` (`attributes.handAssembly.takeOff`,
an item code, wildcards allowed, null by default) is the tool held in the main hand to take a part off, a crowbar for a
keyed part; `HandAssemblySpec.TakeOffTool` is `TakeOff` when set, else `Tool`. A removal that names its own tool
(`HandFitRemoval.Tool`) wins over it. A cap always fits and comes off with `Tool`.

`ExBlockDef.HandLaid(tool)` declares a laid part: it writes `{ tool, laid: true }` with no fastener, the same behaviour and
block entity, and is called after `EntityClass` too. A fix of a laid part spends the part and one use of the tool and no
fastener, whatever joints it makes, and creative asks no tool. The spec reads back with an empty `Fastener`, a `PerJoint` of 0
and `Laid` true. A laid part is never taken off (a take-off packet is refused `exlib-handassembly-notfixed`, the control
offers none), a wrench neither turns it nor takes wear on it (`GetInterface<IWrenchOrientable>` answers null), a change of a
neighbour neither turns it nor breaks it for lack of a support, and its placed help lists neither take-off nor turn. It is
broken by hand like any block and drops itself. A node beside a block that is no network member counts that arm as joined when
its `IsValidNonNetworkConnection(world, pos, neighbour, face)` says so.

`HandAssemblyCandidates.Of(world, player, part, selection)` lists the placements the held part offers at an aim.
`HandAssemblyTarget.Resolve` finds the cell (the aimed block's cell when it is replaceable by the part, else the
neighbour across the aimed face) and the anchor face toward the aimed block; the anchor is joinable when the block
across it offers an open crossing of the same network type and joint family. A `BlockNetworkNode` offers the tokens of
its scheme, and each turn of a `turn` variant group; a block with the `ExOrientable` behaviour offers its facings; any
other block offers itself. A placement is dropped when an arm meets a neighbour with no connector back or one of
another joint family, when the anchor is joinable and the placement has no arm on it, when `Block.CanPlaceBlock`
fails, or when `IHandAssemblyPart.Allows` refuses it. The rest are ordered by: the straight on the anchor's axis (on a
support face, the straight along the player's look, then across, then vertical); more joints; fewer open ends; fewer
arms; the open arm nearest the look; the declared order. The list is then stable-sorted by the sum of `IHandAssemblyPart.CandidateRank` over the part's refiners, lowest first; the default ranks 0, so a part that does not override it changes nothing. A hand-assembled `BlockFilledMegastructure` that is offered no placement shows its refused ones instead, red with their reason and turned by right-click; a variant refused with `exlib-handassembly-notoffered` is not shown. `IHandAssemblyPart.CellMarks` names cells outside the part that another block belongs in, outlined with the projection: amber while open, green once taken. `IHandAssemblyPart.LaidGhost` answers the meshes the projection shows for a block whose look depends on its cell or its neighbours, given the cell it would fill; null, the default, or none shows the block's own shape, only its `FinishedElements` when it is an `IFinishedLook`. Only the candidate block is asked, never a behaviour. When `IHandAssemblyPart.Allows` filters every placement the aim would otherwise offer, the HUD shows the failure code the part gave in place of "No placement fits here.". The pipe junction box (`BlockPipe.Junction`, one token `nsweud` with a connector on all six faces) keeps an arm open where its crossing is refused or its face forbidden instead of dropping the placement; the tee, corner and cross still drop it. The corner (`BlockPipe.Corner`, eight tokens of three perpendicular faces, `ExOrientations.PipeCorner`) is the fourth of the six forms `BlockPipe.SetSegments(domain, tier)` yields, with the straight, bend, tee, cross and box. `HandAssemblyCandidates.JointsMade` counts the arms whose
neighbour has a connector back that accepts the part, whether or not anything passes through it, or draws a port there
that is not live yet, and the arms the part's `IsValidNonNetworkConnection` accepts against a block outside the network;
a block that is not a network node makes one joint.

A block that joins by faces and is no network node, such as a brick flue, implements `IHandAssemblyFaces`. `OpenFaces` are
its arms, `Placements` the variants offered, and `JoinedAt` names the block it joins on a face, whose name the line shows
and whose padlock is asked. It makes one joint per open face that joins.

A fix travels from the client to the server on the `exlib:assembly` channel, which `HandAssemblyModSystem` registers: the
packet carries the aim, the hotbar slot and code of the part and the code of the candidate. The server checks, in order,
that the part is still in the main hand, that the cell is within the player's picking range plus one block and not
claimed, that the tool is in the off hand, that the cell and its six neighbours are loaded, that the cell is free, that
the candidate is among the placements it computes itself, that the network the part would join takes it, and that the
player carries the fasteners (hotbar first, then backpack). Only then it takes the fasteners and the part, places the
variant, writes `BEBehaviorAssembled` and wears the tool by 1, and plays one sound at the cell, `game:sounds/block/anvil` or the tool's own `CraftToolDefault.Sound` when it is not the latch; a cap fit, a take-off and a cap take-off play the same. A refusal plays none and answers with a placement failure code and
takes nothing; a code from `IHandAssemblyPart.Allows` reaches the player as it is, and when it filtered every placement it is the answer to a fix the server does not offer.

A fixed piece (`Fixed`) keeps its token: it skips the re-orientation a neighbour's change would cause, a wrench's plain
click never cycles it, and a plain wrench click on one that is not a weeping joint and carries no cap only shows "Fixed: sneak to take it off" (a weeping joint of a
flow pipe is re-made by that click at the wrench's wear, ahead of any cap). Sneak and right-click with the wrench in the main hand takes
it off: the server checks range, claim, the wrench, sneak and a fixed piece, then gives the player the piece and the
fasteners of every joint it was part of (its own records and its neighbours' toward it, dropped at the feet when the
inventory is full) and clears the neighbours' records toward it; in creative the take-off returns the piece, never a fastener, and keeps the
records: the piece's own records move onto the neighbours across their faces and the neighbours' records stay, so a later
survival fix or take-off against that face spends and returns as usual. `HandAssemblyServer.TakeOffReturns` (internal)
lists what a survival take-off returns, and whether any joint was made free. A block that is not a node returns the one joint it
holds, and a block with no record returns only itself. A cracked piece comes back as its fasteners alone. Breaking a
fixed piece drops the piece and its caps and loses its fasteners.

Every act of hand assembly asks the game's padlock and reinforcement after the claim, at the principal's cell of a
megablock. A player a padlock locks out of a `Lockable` block can neither take it off, fit or take off a cap, key a
joint, fit or take off a part, nor re-make a weeping joint, and can join no new part to it or key a joint toward it; the
line is the game's `ingameerror-locked`. Taking the piece or a cap off is also refused while another player's
reinforcement holds a `Reinforcable` block (strength above 0 and no build-or-break access), with
`exlib-handassembly-reinforced`; so is taking a fitted part off it. A take-off of the whole piece by the owner, the
owner's group or a player granted build-or-break access removes the reinforcement record and returns the padlock; the
reinforcing material is not returned. An unprotected piece beside a protected one comes off as usual. The client drops
the placements that would join a locked neighbour, showing the line when none is left, draws no ghost for a cap on a
locked piece and a red one for a fit, with the line in the HUD, hides the take-off HUD line, and answers a press at a
barred take-off or key with the line, sending nothing.

A plain press is hand assembly's alone only where an offered placement makes a joint. Elsewhere it steps the placement and then runs as for any held block: the aimed block answers it, and the part is not placed (in survival `TryPlaceBlock` shows the tool line only where the off hand does not hold the tool and a placement is offered that no padlock or network refuses; in creative it shows none).

The game's interaction help carries the gestures. The held part lists `blockhelp-handassembly-step` ("Next placement") and
`blockhelp-handassembly-fix` ("Click to fix the part", sneak and right mouse button), the latter with the icons of the
items the def's `tool` pattern matches (`HandAssemblySpec.ToolStacks`, computed once per pattern). A fixed piece looked at
lists `blockhelp-handassembly-takeoff` ("Click to take the part off", sneak and right mouse button, the tool's icons)
and, when `HandAssemblyServer.CappedEnd` finds a cap on the end nearest the hit point and the piece is not a weeping
joint, `blockhelp-handassembly-capoff` ("Take the cap off", the wrench's icons) once, on the right mouse
button, while a wrench is in the main hand; the click reaches `BlockNetworkNode.Rotate`. A fixed piece lists no rotate line. The HUD
lines (`handassembly-hud-*`) name no gesture or button.

Aiming the wrench at a fixed piece shows a line only when a survival take-off keeps the fasteners back because every joint was
made in creative ("Take off X, no fasteners: fixed in creative", from `HandAssemblyServer.TakeOffReturns`); any other take-off, and any
take-off in creative, shows none, and a take-off that succeeds writes nothing to the chat. At debug level the server writes one line per fix, take-off, cap fit, cap take-off,
break of a fixed piece and refusal, as `[exlib] handassembly <event> player= mode= piece= cell=x,y,z joints=
fasteners=` (fasteners as `+n code` given and `-n code` spent or lost, a refusal adding `code=` and moving nothing);
nothing goes to chat or the client.

A def whose `handAssembly` declares `perFit` (the optional fifth argument of `HandAssembly`, 0 by default) and whose block implements `IHandFitTarget` takes an item fitted onto it while it stands: the item in the main hand, the tool in the off hand, sneak and the right mouse button on the piece (in creative any click). The piece shows a pale ghost of the meshes `IHandFitTarget.FitGhost` answers for its cell, by default the whole block the fit would make (red with the code when `FitResult` returns a block and a `failureCode`: a press then shows `game:placefailure-<code>` and nothing is sent or spent), and `HandAssemblyServer.Fit` checks the held item, range, claim, that the item fits (`IHandFitTarget.FitResult`, else `exlib-handassembly-nofit`, "Nothing fits here."), the tool and that the player carries `perFit` of the fastener, then asks `IHandFitTarget.Fit`. Only after the swap are the fasteners spent, recorded in `BEBehaviorAssembled.Joint` of the new block and returned by a take-off, and the tool worn by one use.

A block that implements `IHandFitCellTarget` takes a fit on any cell of a megablock, and its `Fit` may swap the principal's block for another when the new block keeps the def's fastener and carries the `BEBehaviorAssembled` records across. The aim through a filler cell reaches the principal's block with the cell clicked and the hit inside it (`HandFitPoint`). `Plan` answers whether the held item fits there and what the fit costs: `HandFitPlan.Companions` are further items taken from the inventory (a `HandFitCompanion` is a code with wildcards allowed and a count; when the code is the held item's own, the held one is not counted in it) and `HandFitPlan.Fasteners` is the number of the def's fastener the whole fit spends. `HandFitPlan.Tool` is the tool the fit needs in the off hand (wildcards allowed) when it is not the def's `tool`; client, server, the `fit` setup step and the scenario player all ask for it. `FurtherCells` names the cells besides the aimed one and the principal that the fit reaches, such as the cell across a joint (none by default): a padlock on one keeps the ghost red with the locked line, and the server refuses before `Fit`. `Ghost` answers the meshes of the held part and its companions as `HandFitMesh` values, each with its place and an optional `Frame`, or null for the principal block's default mesh. A `Frame` is a column-major rotation in world axes about the cell centre, drawn in place of the block's own rotation, so a part modelled on one face can stand on another: `ExCellFrames.Turn(from, to)` gives the frame that carries a part from face `from` to face `to` (the identity for the same face, a quarter turn about the axis normal to both for adjacent faces, a half turn for opposite ones). When `Plan` returns a plan and a `failureCode`, the ghost stays red with the code, a press shows `game:placefailure-<code>` and nothing is sent or spent. The server asks the tool, the companions and the fasteners before `Fit`; a missing companion is refused with `exlib-handassembly-needcompanion` and nothing is taken. A fitted part is taken off with sneak and the right mouse button on its place with the tool in the main hand: `FittedAt` answers a `HandFitRemoval` with the parts and fasteners that come back and, in `Tool`, the tool the take-off needs when it is not the def's `TakeOffTool`, and `TakeOff` removes the part. The two take-off members are `IHandFitTakeOff`, which `IHandFitCellTarget` extends and which any fit target, an `IHandFitTarget` block included, can implement to let a fitted part come off alone: the server asks `FittedAt` first and the click falls to the whole-piece take-off when it answers null. For a target that is not a cell target the fasteners come back from the piece's `BEBehaviorAssembled.Joint` record, up to `HandFitRemoval.Fasteners`. A block that implements both `IHandFitCellTarget` and `IHandFitTarget` is served as the cell target.

A def whose `handAssembly` names a `cap` takes it on any open crossing, fitted by a click: the cap in the main hand, the
wrench in the off hand, sneak and the right mouse button on the piece (`HandAssemblyControl`). The
crossing is the end of the piece nearest the hit point and no other, and the held help of the cap item (`blockhelp-handassembly-cap`, "Click to
fit the cap") names the gesture. The client sends an `AssemblyCap` packet and `HandAssemblyServer.FitCap` checks, in
order, that the cap is still in the main hand, range, claim, that the piece is fixed and the crossing exists, that the
cap matches the def's `cap`, that the crossing carries no cap yet, that the off hand holds the wrench, that the face is
not joined to a neighbour (`exlib-handassembly-capjoined`), that no block beside it closes the opening
(`NetworkFaces.ClosesOpening`, "Closed by the block beside it", `exlib-handassembly-capclosed`; air, a filler cell and a
block solid on other faces do not close it), that the cell in front of it is air or replaceable by the piece
("No room for the cap", `exlib-handassembly-capnoroom`) and that the player carries `perJoint` of the fastener. The cell in front of a capped end takes no piece, whatever its arms: `HandAssemblyServer.Fix` refuses it with "A cap is in the way" (`exlib-handassembly-capinway`), `HandAssemblyCandidates.Of` offers nothing there and the HUD shows the refusal. A refusal keeps the
cap, the fasteners and the wrench's wear. A fit takes the cap and the fasteners, wears the wrench by 1, records them
with `BEBehaviorAssembled.SetCap` and rebuilds the piece's networks. In creative the fit asks for no tool and spends
nothing. A plain wrench click on a capped crossing, the wrench in the main hand, gives back the cap and the fasteners
(dropped at the feet when the inventory is full), clears the record and rebuilds the networks; in creative it needs no
wrench and returns the cap, never a fastener. Taking the whole piece off also returns its caps and the fasteners they spent. The `cap`
setup step runs the gesture. Records survive save and reload; a schematic or paste clears them and keeps `Fixed`.

A fixed piece whose end meets a port, or a shaft end no one has keyed, takes its key by hand: the fastener in the main hand, the
`tool` in the off hand, sneak and the right mouse button on the end nearest the hit point (`HandAssemblyControl`; the cap wins
where the held item is also the def's `cap`). The client sends an `AssemblyKey` packet and `HandAssemblyServer.Key` checks range,
claim, that the neighbourhood is loaded, that the piece is fixed, holds the fastener in the main hand and has an arm on that
face, that the end carries no key yet (`exlib-handassembly-keyed`, "That joint is already keyed"), that a neighbour mates it with
no cap on it (`exlib-handassembly-nojoint`, "No joint to key there"), that the off hand holds the tool and that the player
carries `perJoint` of the fastener. The fasteners are taken, recorded with `BEBehaviorAssembled.SetFastener` on the piece's end,
and the tool wears by 1. In creative the end records free and nothing is spent or asked. The held fastener's help
(`blockhelp-handassembly-key`, "Click to key the joint") names the gesture.

`BEBehaviorAssembled` holds `Fixed`, the fasteners each arm's joint spent (`FastenerAt`, `SetFastener`) and, for a
block that is not a network node, the one joint (`Joint`). Each joint spends `perJoint` of the fastener, paid by the
piece that makes it. Placing an opted-in block any other way in survival is refused with a message naming the tool; in
creative the first candidate of the aim is placed fixed, with no tool and no fastener, and no fastener is recorded: each
joint it makes is marked free (`FreeAt`, `SetFree`, and `JointFree` for a block that is not a network node), so it owes
nothing and a take-off returns nothing for it. Recording a fastener on a face clears that face's free mark.

## Connectors vs. nodes

A pipe run has to reach machines, and a machine must not become part of the run: a boiler is not a
length of pipe and must not hold the run's steam. Two interfaces keep the roles apart:

```csharp
public interface INetworkNode            // implemented by the block ENTITY (a graph node)
{
    string? Orientation { get; }
    string[] PossibleOrientations { get; }
    string NetworkType { get; }
    bool HasConnectorAt(BlockFacing face);
    void OnOpenConnectorsChanged(BlockFacing[] openFaces);
    void OnLeak(BlockFacing[] leakingFaces, bool isLiquid, float intensity);  // leak feedback; default no-op
    void OnNetworkUpdate(object? state);
}

public interface INetworkConnector       // implemented by the BLOCK (anything a pipe can touch)
{
    string NetworkType { get; }
    bool HasConnectorAt(BlockFacing face);
    string NetworkTypeAt(IBlockAccessor world, BlockPos pos);
    bool HasConnectorAt(IBlockAccessor world, BlockPos pos, BlockFacing face);
}
```

A **node** is a full graph participant. A **connector** is anything a pipe will connect to,
including fixed machine ports that are *not* nodes - a boiler's steam outlet, an engine's intake.
Such ports read/write the network in the cell on the **far side** of their connector face; see
[Production Machines](Production-Machines) for the `MachinePorts` helpers that do exactly that.

Both are `INetworkMember` underneath, which is what the graph walk actually asks. `NetworkMembership`
resolves a cell to its member: a membership behaviour on the block entity answers first, then the
block itself. So a cell joins a network by what it declares, never by what class it is.

## Visualising networks

A graph is invisible in game, which makes "why are these two runs not one network" hard to answer by
looking. `NetworkHighlightModSystem` renders every live network in its own transparent colour,
toggled per player with `.exmod network hi` / `.exmod network unhi` by a player holding
`controlserver`, so a run that did not merge shows up as a second colour. The graph is server-only, so this is a client->server request plus
server-side `HighlightBlocks`, polled every 250 ms for live updates. See [Commands](Commands).

## The physical pipe network

The physical pipe network, type `pipeflow`, is registered beside the simple `pipe` network; a `pipe` cell and a `pipeflow` cell never join. A machine has no public way to declare heat, a source or a link at one of its nodes.

A pipe tier's bore class is a `FlowBore` (real bore, working and burst pressure in atm, span, friction and joint) registered in `FlowBores` by tier and class name.

A block entity built from `BlockEntityPipe` can answer another network type, `BlockEntityPipe.NetworkType` being overridable. Giving it a `BEBehaviorPipeFlowCell` makes its cell part of a `pipeflow` run: the run builds the cell's node from the behaviour's `Bore` (by default the "main" class `FlowBores` holds for the block's pipe tier) on its next tick, lays an edge to each joined neighbour, and opens a face with no neighbour to the atmosphere at the bore's area. A face toward an unloaded chunk stays shut until the chunk loads, and shuts again when it unloads. A cell that leaves the run takes its node and edges with it, and the gas it held is booked as vented, except when its removal splits the run. The cell saves its node under `pf0` and the run restores it from there when the world loads; a `FlowBore` registered with `wallKgPerMetre` and `wallMetres` gives the node a wall.

## Air mains

A blower and the furnaces it feeds meet through `BlastMain`, a ledger kept per `PipeNetwork` of the `pipe` network. It is not saved: a network rebuilt by a pipe change starts with nothing recorded.

| Side | Call | Does |
| --- | --- | --- |
| blower | `BlastMain.Blow(main, producer, inlet, litres, seconds, temperature, ceilingAtm)` | pushes the air into the main, records the offer and returns the litres landed |
| blower | `BlastMain.GaugeKPa(main, maxAgeSeconds)` | the gauge to blow against, at the main's own clock |
| blower | `BlastMain.RecordOffer(net, producer, inlet, litres, spanSeconds, atMs)` | records the litres blown over a span |
| blower | `BlastMain.BackPressureKPa(net, poolGaugeKPa, nowMs, maxAgeSeconds)` | the gauge to blow against |
| consumer | `AirPort.Take(cells, k, dt)` | reads the mains and takes its share |

A machine draws through an `AirPort` (`ExpandedLib.Industry.Heat`), one per block entity, built as `new AirPort(this)`. Each tick on the server, `Take(cells, k, dt)` reads every main under the intake cells and takes the machine's share: `k` is its resistance with every cell fed, a main under `n` of `c` cells is drawn on at `k (c / n)^2`, and `k` of 0 or less withdraws the machine. It returns an `AirTaken`: the litres, the cells fed and the warmest fed air. A machine that reads its cells in between calls `Read(system, cells, k, ambient)` and then `Draw(k, cellCount, dt)`; `Close()` leaves the mains, as when its valve shuts. Nothing is saved.

A blower needs `Blow` and `GaugeKPa` only. `Blow` throws on a ceiling under 1 atm, so a blower whose ceiling comes from config passes 1 at the least; at 1 atm the air fills the pool to the atmosphere and nothing is offered to a furnace. A blower that blows into a footprint cell's own member (`BEBehaviorNetworkMember`) needs nothing more for the air to be seen: while litres are pushed, `Blow` shows a pipe's gas leak and sound on each connector face of that cell that opens on air. A known limit: the weakest blower sets the ceiling of the main, as `PipeNetwork.OfferCeiling` is the lowest ceiling offered in this network second and the one before.

A blower built from `BlockEntityPipe` already prints its main's lines. Any other blower keeps a `PipeReadout`: `Read(main.State)` after the blow on the server, or `Read(null)` where the footprint cell it blows into is the only node of the network, as no pipe is joined, `ToTree` and `FromTree` with its own tree, `AppendTo` in `GetBlockInfo`. Under them, `BlowerReadout.Append` prints one line from the mod's own lang files: `blower-info-idle` with no air moved, `blower-info-blocked` once two network ticks running left the main at the blower's ceiling and passed under a hundredth of that air, else `blower-info-blowing` with the air a second and the percent of full speed.

`BlastOperatingPoint` holds the law: a furnace of resistance `K`, in kPa per (m3/s)^2, reads `p = K Q^2` at `Q` m3/s of free air, and a main adds its own loss along the path the air takes.

## Pouring from a spout

A block that pours declares `moltenSpout` in its attributes: `lip` (three numbers), `landing`, `width`, `depth` and,
under a drawn trough, `hole`, in voxels of the shape's frame before the block's rotation. `MoltenSpout.Of` reads it.
The block entity owns a `MoltenStream`: it calls `Update` each drain tick on the server, `Declare` puts the state on
its tree, and on the client `Build`, `Refresh` and `Dispose` keep the column, the metal on the trough floor and the
sparks. `Foot` lets the column end on a receiver's surface, and `IMoltenStreamSource` is how the entity answers
whether it pours and where its stream lands. `MoltenRenderer` and `MoltenStreamRenderer` are the renderers the
stream mounts.

## Filling a parked vessel

A block or item that implements `IMoltenFillable` can be set under iiex's canal tap with a plain right click and
lifted with sneak; the tap needs solid ground under it. `FillHeld` is all the tap asks of it:

- Keep the contents in the stack's own attributes and rewrite them in place. The tap saves the stack and hands it
  back as it was parked, so anything not on the stack is lost.
- Return the units taken, from 0 to what was offered. The tap drains its cell by that number only. 0 leaves the
  metal in the canal and the tap's block info says it waits, whether the vessel is full, wet or takes another metal.
- Change nothing but the stack: the call is also made on a copy, on the client, for that line.
- `metal` carries the temperature of the tap's cell; how the contents cool afterwards is the vessel's own affair.
- The tap draws the block's or item's own shape in its cell, turned to the side it was parked from. It draws no
  liquid surface, takes no second cell and has no selection box for the vessel.

## Burns on molten holders

A block that holds molten metal burns an entity standing on it. `MoltenHolders.Attach` gives `BlockBehaviorMoltenBurn` at load to every block whose block entity class implements `IMoltenCell` or `IMoltenSurface`, that declares a block entity behaviour that does (a hosted `BEBehaviorMoltenCell`), whose footprint hosts one, or that is a structure filler; a block the scan cannot know declares `{ "name": "MoltenBurn" }`. When an entity touches the block's top face (`BlockFacing.UP`) and `MoltenBurn.HottestTemperature` of its block entity is at or over `MoltenBurnMinTemperature` (200 C), `MoltenBurn.Apply` deals `MoltenBurnDamage` (1) Fire damage, at most once a second per entity by `ElapsedMilliseconds`. Liquid and set metal burn alike. The same temperature makes the block's `GetTraversalCost` 10000 for land creatures and humanoids.

A block entity whose metal is not in its own cells, a parked ladle or mould, implements `IMoltenSurface` and returns the hottest temperature it holds (null when empty); the burn reads that in place of the cells. Both hooks are Harmony patches on `Block.OnEntityCollide` and `Block.GetTraversalCost`, so a block class that overrides either without calling the base escapes them. Code that burns without a collision, such as a puddle's tick, calls `MoltenBurn.Apply(entity, temperatureC, pos)` itself.

## Breaking a holder with metal inside

`MoltenBreakGuard` refuses the ordinary break of a block carrying `BlockBehaviorMoltenBurn` whose content is liquid: metal in its own `IMoltenCell`, in a hosted `BEBehaviorMoltenCell`, or parked content its `IMoltenSurface.SurfaceLiquid` reports (false by default), read across the whole footprint of a structure. The player gets the in-game error `exlib-moltenliquidbreak`. A sneaking break goes through and the holder spills what it holds; Creative mode and set metal are never refused. `IndustryModule.StartServerSide` subscribes it to the server's `BreakBlock` event, and a setup's `break` step takes `"sneak": true`.

## Breaking set metal out with a crowbar

A level cell that sets with metal in it keeps its units and cuts the run. `MoltenBar` lets a held crowbar (`EnumTool.Crowbar`) break that metal out hot, where a chisel waits for the metal to harden: the holder's block calls `MoltenBar.Start` from `OnBlockInteractStart`, and `Step` and `Stop` from the matching overrides while `MoltenBar.IsHeldBy` the player; the hold itself is `CrowbarHold`, shared with every other crowbar verb (the hooped brick's), which also plays the break sound and builds the right-mouse interaction hint (`MoltenBar.Help` for a holder, naming the break-out when `MoltenBar.Acts`). A holder block implements `ICrowbarVerb` with `MoltenBar.Acts`, so a held crowbar aimed at it plays its own use animation as on a vanilla support beam. Start claims the use when the holder's `IChiselableMolten.CanBreakOut` holds, and claims a holder with liquid metal on both sides, sending the in-game error `exlib-moltenbarliquid` from the server; `Step` ends the hold at once when nothing can be broken out. After a one-second hold (0.1 s in Creative mode) `Stop` clears the struck cell and the set cells of the same metal joined directly to it, up to `MoltenBarCells` (3; 1 to 64) in all, so an end cell of a long run clears 2 and a middle cell, a tee or a cross 3; a neighbour's neighbour is never reached. A face counts only where both cells have a connector, and a cell of another metal, a liquid cell or a cell without content is skipped. Each cell is cleared through its holder's `ChiselOut()`, the drop spawns at the cell, and the bar loses one durability a cell outside Creative mode. A holder that is no `IMoltenCell` breaks out alone.

### Slag and a metal

A cell keeps one material, and slag and one metal are the only pair that share a run: whichever comes from upstream pushes the other on, skin included, and two metals still refuse each other. `MoltenMetal.IsSlag` and `MoltenMetal.Displaces(pusher, pushed)` answer it for two molten-item codes, `Displaces` being true when both are set and exactly one is slag. A holder that is not a graph node keeps both in one capacity as a `MoltenBath` value: `Add` takes units of a code up to the room left (slag over a metal, a metal under slag alone, a second metal refused), `Draw` gives the metal only, and `Held` and `Top` are the total and the layer a surface draws. A hosted `BEBehaviorMoltenCell` takes both through `RunIn`, where `PushMetalRaw` still refuses, and reports `SlagAmount`, `SoundAmount`, `HeldAmount` and `SurfaceMetal`. A holder that gives two materials implements `IChiselableMolten.ChiselOutAll`, whose default is the one `ChiselOut` drop.

`MoltenHold` is the state behind such a holder: the two layers, their temperature, the sound units and whether the metal has set. It keeps no position, block entity or world of its own. The owner passes the world, its capacity and its cooling rate (deg C per game hour) with each `Push`, `RunIn`, `Soak` and `UpdateThermal`, marks itself dirty in the `changed` action and by the `MoltenThermalChange` that `UpdateThermal` returns, and saves through a `MoltenHoldKeys` with its own key names. An owner that stores the metal's stack in place of a code and a temperature names it with `MoltenHoldKeys.OfStack`, hands a stack in with `Hold`, reads the cooled heat with `ReadCarrier` before a pour, pours an arriving stack with the `RunIn` overload that keeps its attributes, and calls `StoreMapping` and `LoadMapping` for schematics. `Push` takes one material and `RunIn` both. An empty hold takes the arriving temperature; in one that is not empty the owner's `ArrivalHeat` decides:

| Law | The arriving code is the bottom layer's | It is not |
|---|---|---|
| `Mean` | the mean by units, slag counted | the mean |
| `Incoming` | the arriving temperature | the mean |

`BEBehaviorMoltenCell` owns a hold with `Mean`.

An owner that implements `IMoltenHeld` lists its holds in `MoltenHolds`; `BEBehaviorMoltenCell` does.

A renderer takes the stack it draws from `MoltenHold.StackOf`, which hands the last stack back while the metal is the same.

## Related pages

- [Production Machines](Production-Machines) - fixed machines that tap a network through a port.
- [Multiblock Structures](Multiblock-Structures) - big machines that are also nodes.
- [Testing Harness](Testing-Harness) - `StubNetwork` / `TestNetworkBlock` exercise the graph headlessly.
