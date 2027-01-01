# Extending

What a mod adds with its own C#. Most content needs none: a job, a layout, a surface or a definition is a
file, see [Extending Processes](Extending-Processes), [Multiblock Structures](Multiblock-Structures),
[Definition Files](Definition-Files) and [Handbook Pages](Handbook-Pages). This page lists the seams that take
code, each with a part of a mod that uses it. A mod registers what it has to register in its `ModSystem`'s
`Start` or, on an `ExModSystem`, in `OnStart`.

## A pipe tier

`BlockPipe` holds the ratings of each value of its `tier` variant: `RegisterBurst`, `RegisterThroughput` and
`RegisterJoint`. A pipe block of your own that limits a run implements `IThroughputLimitedPipe`. The sample
`RivetedPipes`:

```csharp
BlockPipe.RegisterBurst(
  RivetedPipeDefinitions.Tier,
  () => RivetedPipesValues.RivetedPipeBurstPressure
);
BlockPipe.RegisterThroughput(
  RivetedPipeDefinitions.Tier,
  () => RivetedPipesValues.RivetedPipeThroughput
);
BlockPipe.RegisterJoint(
  RivetedPipeDefinitions.Tier,
  BlockPipe.FlangedJoint
```

## A machine station

`BlockEntityMachineStation` is a block entity with slots and a dialog; the machine declares what each slot
takes. The sample `WasherPunch`:

```csharp
protected override MachineSlotSpec[] SlotSpecs =>
  [MachineSlotSpec.AnyInput(), MachineSlotSpec.Output()];

public override string InventoryClassName => "washerpunch";
```

See [Production Machines](Production-Machines).

## A network

`BlockNetworkModSystem` registers network types, and `ReplaceNetworkType` swaps the network a shipped type
makes, see [Block Networks](Block-Networks). iiex swaps the "pipe" network for one that vents into a chimney:

```csharp
netManager.ReplaceNetworkType(
  "pipe",
  () =>
    new PipeNetwork(
      netManager,
      new ChimneyVent(() => IiexValues.ChimneyGasDrawRate)
    )
);
```

## A source of air

`BlastMain.Blow` puts air into a pipe network and records it as the producer's offer, which the furnaces on
that main read. The sample `TwinTubBlower`:

```csharp
return BlastMain.Blow(
  net,
  Pos,
  Pos,
  TwinTubBlowerValues.TwinTubBlowerOutputPerSecond * fraction * dt,
  dt,
  AmbientTemperature,
  GameMath.Max(1f, TwinTubBlowerValues.TwinTubBlowerMaxPressure)
);
```

The sample `BaggeBlower` blows into the main on a filler cell, `air`, which holds a `BEBehaviorNetworkMember`
of the "pipe" network; its litres follow the shaft's speed.
What a player does with it is on [the machine's page](/current/bbm/machines/blower/).

## Shafts, gears and drives

The parts of an "mpshaft" or "mpenergy" run are interfaces, see [Block Networks](Block-Networks). Where the
object that implements one must stand differs.

On an "mpshaft" run these must be on the block entity itself, never on a behaviour of it:

- `IMpEnergySegment`, `IMpEnergyStorage`, `IMpEnergyRim` and `IMpEnergyMeshes`. A structure's filler cell is
  answered by the principal's block entity, except that the rating and stiffness of a joint are read from the
  cell's own block entity. `IMpEnergyMeshes` counts only on an entity that is also an `IMpEnergySegment`.

A segment written as a behaviour is not read. iiex's main shaft:

```csharp
public class BlockEntityCastIronShaft
  : BlockEntityNetworkNode,
    IMpEnergyStorage,
    IMpEnergySegment {
```

On an "mpshaft" run `IMpEnergyConsumer`, `IMpEnergyProducer`, `IMpEnergyReadingLoad`, `IMpEnergyLink`,
`IMpEnergyLinkHolder` and `IMpEnergySense` may be on the block entity or on one of its behaviours
(`NetworkRoles`). `IMpEnergyMeanLoad` is read from the object that answers as `IMpEnergyConsumer`.

On an "mpenergy" run `IMpEnergyStorage`, `IMpEnergyProducer`, `IMpEnergyConsumer` and `IMpEnergyDirection`
must be on the block entity itself.

A port on a footprint cell is `BEBehaviorMpDrivePort`, or a subclass of it. The principal's block entity says
through `IMpDriveHost` whether the port couples, and calls `MpDriveJoin.Sync` to rebuild the run from the
port's cell when the answer changes. The sample `BaggeBlower` declares the port beside its layout:

```json
"fillerOffsets": [
  {
    "x": 5, "y": 0, "z": 1,
    "behaviors": [
      { "code": "exlib.BEBehaviorMpDrivePort", "face": "east", "properties": { "networkType": "mpshaft" } }
    ],
    "allowAttach": true
  }
]
```

```csharp
bool IMpDriveHost.DriveOpen =>
  StructureStanding.Of(this).Reached("driveshaft");
```

```csharp
public BlockEntityBaggeBlower() {
  _drive = new BEBehaviorMpDrive(this, () => Cell(ShaftCell));
  Behaviors.Add(_drive);
  // Turns no parts of its own: it takes the run's angle for this cell.
  _turning = new BEBehaviorTurningParts(this);
  _turning.UseParts([]);
  Behaviors.Add(_turning);
  _main = new PipeReadout(this);
  _join = new MpDriveJoin(this, () => Cell(ShaftCell));
}
```

```csharp
public override void Initialize(ICoreAPI api) {
  base.Initialize(api);
  _join.Sync();
  if (api.Side == EnumAppSide.Client)
    RegisterGameTickListener(OnClientTick, 50);
  GetBehavior<BEBehaviorMotion>()!.Drive(new MotionSetup { State = Drawn });
}

public override void MarkDirty(
  bool redrawOnClient = false,
  IPlayer? skipPlayer = null
) {
  base.MarkDirty(redrawOnClient, skipPlayer);
  _join.Sync();
}
```

Its block entity holds a `BEBehaviorMpDrive` on that cell for the speed, and is the run's `IMpEnergyConsumer`. Its
`BEBehaviorTurningParts` names no parts and reads the angle of the run at that cell, which the [Motion](Motion)
behaviour draws the machine's clip at.

## Molten metal

A canal block entity implements `IMoltenCell`. An item or block that implements `IMoltenFillable` is filled in
the hand or under a tap. iiex's shank ladle takes nothing while it is wet:

```csharp
public int FillHeld(
  IWorldAccessor world,
  ItemStack vessel,
  ItemStack metal,
  int units
) {
  if (IsWet(this))
    return 0;
```

## The bill

An `IBillSource` adds the ways your machines make things to the bill and the ledger. iiex's screw plate, which
is kept when it threads a blank:

```csharp
internal sealed class ScrewPlateBillSource : IBillSource {
  public IEnumerable<BillEdge> Edges(IWorldAccessor world) =>
    ItemScrewPlate.Threadings.Select(t => new BillEdge(
      $"iiex:{t.Value.Product}",
      1,
      BillDepartment.Bench,
      [
        new BillInput($"iiex:{t.Key}", 1),
        new BillInput(
          $"iiex:{FastenerItemDefinitions.ScrewPlateCode}-*",
          1,
          BillUse.Kept
        ),
      ],
      [],
      "hand",
      "screw plate"
    ));
```

It is registered under a key of the mod's own. The registry is emptied when a world starts loading, so
register in `Start`:

```csharp
ExpandedLib.Bills.BillSources.Register(
  "iiex:screwplate",
  new Items.Fasteners.ScrewPlateBillSource()
);
```

## Process text

An `IProcessTextSource` adds the lines an item's tooltip and handbook page say about what it is made from and
what it makes. iiex registers its sources and progress readers with the shared `ProcessText`, among them:

```csharp
text.Register(new RouteTextSource());
text.Register(new PileTextSource());
text.Register(new CastingTextSource());
text.Register(new GridBuildTextSource());
text.Register(new PlacedPartTextSource());
text.Gate("iiex:squarebar", "iiex:squarebarhalf", ItemSquareBar.FeedsPile);
text.RegisterReader(new ShearProgressReader(world));
```

## A kind of work

An `IJobWorkSchema` checks the `work` block of the jobs of the machines that name it and runs them, see
[Production Machines](Production-Machines). exlib's industry module registers four of its own this way:

```csharp
JobRegistry.Shared.DefineSchema(new StrokesWork());
JobRegistry.Shared.DefineSchema(new CastingWork());
JobRegistry.Shared.DefineSchema(new MachiningWork());
JobRegistry.Shared.DefineSchema(new RollingWork());
```

## Operating help in the handbook

A block, or one of its behaviours, that implements `IHandbookOperatingHelp` gives its handbook page an
Operating section, one `HandbookControl` for each control of the machine. iiex's shaper:

```csharp
public HandbookControl[] GetHandbookOperatingHelp(ICoreClientAPI capi) =>
  [
    new("iiex:handbook-control-shaper-window", Lines(WindowHelp)),
    new("iiex:handbook-control-shaper-toolhead", Lines(CutterHelp)),
    new("iiex:handbook-control-shaper-cover", Lines(CoverHelp)),
  ];
```

## Sounds, notices and block info

`ExSounds` and the block info lines are in [Helpers & Renderers](Helpers-and-Renderers). The sample
`TwinTubBlower` sounds its bellows no more often than an interval:

```csharp
ExSounds.PlayThrottled(
  Api,
  Pos,
  ExSounds.Bellows,
  ref _lastBellowsSoundMs,
  BellowsSoundIntervalMs,
  0.5f,
  16f
);
```

`ExNotice` shows one line to a player, such as why a click was refused: `Show` on the client, `Send` from the
server. exlib's multiblock check shows that a structure is complete:

```csharp
ExNotice.Show(
  capi,
  "complete",
  Owner?.GetCompleteMessage() ?? CompleteMessage(Blockentity.Block)
);
```
