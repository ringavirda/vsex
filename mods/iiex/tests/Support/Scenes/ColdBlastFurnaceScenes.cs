using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.BlockNetworkPipe.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.BlockStructures.Products.BlockEntities;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Vintagestory.GameContent.Mechanics;

namespace IronIndustryExpanded.Tests;

/// <summary>Named scenes for the cold blast furnace, each raising the real footprint through <see cref="StructureRig"/>.</summary>
internal static class ColdBlastFurnaceScenes {
  /// <summary>A burden rich enough in coke to clear the cold break-even.</summary>
  public static BurdenMix HighCoke => Mix(0.30f);

  /// <summary>The stamp the bedding floor puts on a standard bed's burden: ore 0.95, flux 0.05, fuel 0. Every burden item the scenes charge carries it.</summary>
  public static BurdenMix Bed => new(0.95f, 0.05f, 0f);

  /// <summary>Burden items the working round lays per coke item: the iron one coke item pays (<c>1 / BfFuelPerUnitCoke</c>) over the iron a burden item holds on <see cref="Bed"/>'s stamp, 5.32.</summary>
  public static float WorkingBurdenPerCokeItem =>
    1f
    / (
      IiexValues.BfFuelPerUnitCoke
      * IiexValues.BfIronPerOreUnit
      * IiexValues.BurdenLaidItemsPerItem
      * Bed.Iron
    );

  /// <summary>The layout of the working round: its slice carbon fraction, a coke item counting 1 and a burden item its two units, 0.0859.</summary>
  public static BurdenMix Standard =>
    Mix(
      1f
        / (1f + ColdBlastFurnaceRig.UnitsPerFuelItem * WorkingBurdenPerCokeItem)
    );

  /// <summary>The layout of a round of <paramref name="burdenPerFuelItem"/> burden items a fuel item: the slice carbon fraction <c>1 / (1 + 2 x ratio)</c>.</summary>
  public static BurdenMix Round(float burdenPerFuelItem) =>
    Mix(1f / (1f + ColdBlastFurnaceRig.UnitsPerFuelItem * burdenPerFuelItem));

  /// <summary>Burden items a coke item a round carries past the cold break-even of 6.79, where the shaft chills.</summary>
  public const float PastBreakEven = 8f;

  /// <summary>A layout of a given fuel fraction: the share of the old one-unit fuel item a round holds per burden unit. The stamp the burden carries is always <see cref="Bed"/>.</summary>
  public static BurdenMix Mix(float fuelFrac) =>
    new(1f - 0.05f - fuelFrac, 0.05f, fuelFrac);

  /// <summary>A complete, correctly-tapped furnace charged with a coke-rich burden and blown with ambient air. A <paramref name="charge"/> of -1 leaves it empty and lit by the first charge laid into it.</summary>
  public static ColdBlastFurnaceRig Complete(
    int charge = 2 * 320,
    float fuelFrac = 0.30f
  ) {
    var rig = new ColdBlastFurnaceRig(
      charge: charge,
      burden: Mix(fuelFrac)
    ).PressuriseBlast();
    return charge < 0 ? rig.BlowInWhenCharged() : rig.BlowIn();
  }

  /// <summary>A complete, correctly-tapped furnace charged as <see cref="Complete"/> and never blown in, so it stays Idle with its blast open.</summary>
  public static ColdBlastFurnaceRig CompleteUnlit(int charge = 2 * 320) =>
    new ColdBlastFurnaceRig(
      charge: charge,
      burden: Mix(0.30f)
    ).PressuriseBlast();

  /// <summary>A complete, blown furnace charged to the brim with burden and no coke.</summary>
  public static ColdBlastFurnaceRig NoCokeAtTheRaceway() =>
    new ColdBlastFurnaceRig(charge: -1, burden: HighCoke)
      .PressuriseBlast()
      .ChargeWithoutCoke()
      .BlowIn();

  /// <summary><see cref="Complete"/> charged with the working round, to the brim.</summary>
  public static ColdBlastFurnaceRig StandardBurden(int charge = 0) =>
    new ColdBlastFurnaceRig(charge: charge, burden: Standard)
      .PressuriseBlast()
      .BlowIn();

  /// <summary><see cref="Complete"/> charged to the brim with a round of <see cref="PastBreakEven"/> burden items a coke item: it lights, chills and never melts on cold blast.</summary>
  public static ColdBlastFurnaceRig PastBreakEvenBurden(int charge = 0) =>
    new ColdBlastFurnaceRig(charge: charge, burden: Round(PastBreakEven))
      .PressuriseBlast()
      .BlowIn();

  /// <summary>A complete, blown furnace with its whole charge piled into one column.</summary>
  public static ColdBlastFurnaceRig OneTallColumn(int units = 3 * 320) =>
    new ColdBlastFurnaceRig(charge: -1, burden: HighCoke)
      .PressuriseBlast()
      .PileIntoOneColumn(units)
      .BlowIn();

  /// <summary>A furnace with one lining cell of the shaft taken by rock, so it never completes, blown and lit at as
  /// <see cref="Complete"/> is.</summary>
  public static ColdBlastFurnaceRig Incomplete(int charge = 2 * 320) =>
    new ColdBlastFurnaceRig(
      charge: charge,
      burden: HighCoke,
      breach: (0, 3, -2)
    )
      .PressuriseBlast()
      .BlowIn();
}

/// <summary>While open, the world of each <see cref="ColdBlastFurnaceRig"/> built on this thread keeps only its
/// newest calls; disposing it disposes those worlds.</summary>
internal sealed class RigScope : IDisposable {
  private const int CallsKept = 1_000;

  [ThreadStatic]
  private static RigScope? _open;

  private readonly List<TestWorld> _worlds = [];

  public RigScope() => _open = this;

  public static void Take(TestWorld world) {
    if (_open == null)
      return;
    world.KeepCalls(CallsKept);
    _open._worlds.Add(world);
  }

  public void Dispose() {
    foreach (TestWorld world in _worlds)
      world.Dispose();
    _open = null;
  }
}

/// <summary>Drives the cold blast furnace headlessly, from a charged and lit shaft through melting, tapping and extinguishing.</summary>
internal sealed class ColdBlastFurnaceRig {
  /// <summary>Where the anchor stands, high enough that the shaft has room above it.</summary>
  private static readonly BlockPos Anchor = new(0, 16, 0);

  /// <summary>The temperature the scene's charge is laid at, in C.</summary>
  private const float ChargeTemp = 20f;

  public readonly TestWorld World;

  /// <summary>The furnace core - the anchor of the multiblock and the thing under test.</summary>
  public readonly BlockEntityBlastFurnaceCold Core;

  /// <summary>The standing structure, for tests that address cells by their authored local offsets.</summary>
  public readonly StructureRig Structure;

  /// <summary>The top part's entity, whose door charges the shaft, at the layout's <c>D</c> cell.</summary>
  public readonly BlockEntityTunnelDoor Hopper;

  /// <summary>The hearth part's iron tap hole.</summary>
  public readonly FurnaceTapHole IronTap;

  /// <summary>The hearth part's slag notch hole.</summary>
  public readonly FurnaceTapHole SlagTap;

  /// <summary>The runout the iron tap pours into, under its spout.</summary>
  public readonly BlockEntityMoltenCanalStart IronCanal;
  public readonly BlockEntityMoltenCanalStart SlagCanal;

  private readonly PipeNetwork[] _tuyeres;

  private bool _firstTuyereOnly;
  private readonly BurdenMix _burden;
  private readonly Item _burdenItem;
  private readonly Item _cokeItem;
  private readonly Dictionary<string, Item> _doorFuels = [];

  /// <summary>Item path (iiex domain) the columns hold.</summary>
  private readonly string _chargeCode;

  /// <summary>Which fuel this scene lays its rounds with. See <see cref="WithFuel"/>.</summary>
  private string _fuelCode = CokeCode;
  private float _blastTemp = -1f;
  private float _blastPressure = DefaultMainCeiling;

  /// <summary>Absolute atm a one-pipe tuyere main is filled to: it holds 30 L an atm, so the 403 L a second each main takes of
  /// the default 806 L/s needs 14.</summary>
  private const float DefaultMainCeiling = 14f;

  private float _blowerLps = 806f;
  private int _nextBlockId = 100;
  private long _hudClockMs = 5000;

  /// <param name="charge">Total burden units laid into the shaft. 0 fills it to capacity, negative leaves it empty.</param>
  /// <param name="burden">Composition stamped on the charge.</param>
  /// <param name="chargeCode">Item path (iiex domain) the piles hold.</param>
  /// <param name="breach">Structure-local cell taken by rock before the structure is raised, so it never
  /// completes; null stands a complete furnace.</param>
  /// <param name="side">The side the hearth faces, the whole layout turning with it.</param>
  /// <param name="topQuarter">Quarter turns of the top part against the hearth, 0 to 3, about the throat.</param>
  /// <param name="anchor">Where the hearth stands; null stands it at x 0, y 16, z 0.</param>
  public ColdBlastFurnaceRig(
    int charge = 640,
    BurdenMix? burden = null,
    string chargeCode = "burden",
    (int X, int Y, int Z)? breach = null,
    string side = "north",
    int topQuarter = 0,
    BlockPos? anchor = null
  ) {
    BlockPos at = anchor ?? Anchor;
    _burden = burden ?? ColdBlastFurnaceScenes.HighCoke;
    _chargeCode = chargeCode;
    World = new TestWorld();
    RigScope.Take(World);
    World.World.Side.Returns(EnumAppSide.Server);

    World.RegisterItem("iiex:ingot-pigiron", 1150f);
    World.RegisterItem("game:ingot-pigiron", 1150f);
    World.RegisterItem("iiex:slag", 720f);
    World.RegisterItem("game:ingot-slag", 720f);
    _burdenItem = World.RegisterItem("iiex:" + chargeCode);
    _cokeItem = World.RegisterItem(CokeCode);

    HearthRig.Register(World, "iiex:hearthmetal-pigiron", 70);

    World.RegisterBlockEntityFactory(
      "iiex.BlockEntityChargePile",
      () => new BlockEntityChargePile()
    );
    Block chargePile = TestBlocks.Configure(
      new BlockChargePile(),
      BlockChargePile.PileCode.ToShortString(),
      71,
      ("type", "chargepile")
    );
    chargePile.EntityClass = "iiex.BlockEntityChargePile";
    ReflectionHelpers.SetField(chargePile, "api", World.Api);
    World.Register(chargePile);

    IndustryModule.RegisterNetworkTypes(World.Networks);

    Core = new BlockEntityBlastFurnaceCold {
      Pos = at.Copy(),
      Block = TestBlocks.Configure(
        new BlockColdBlastHearth(),
        $"iiex:furnace-coldblasthearth-{side[0]}",
        1,
        ("side", side)
      ),
    };
    World.Place(at, Core.Block, Core);
    World.Attach(Core);
    FurnaceLayoutRig.BandHearth(Core);

    Structure = StructureRig.Around(
      World,
      Core,
      BlockColdBlastHearth.Definitions("iiex").Single(),
      angle: ExOrientation.AngleFromSide(side)
    );

    _tuyeres =
    [
      BlastPort(Structure.Cell(0, 2, -2), Outward(-2)),
      BlastPort(Structure.Cell(0, 2, 2), Outward(2)),
    ];

    IronTap = Core.IronHole;
    SlagTap = Core.SlagHole;
    IronCanal = CanalUnder(IronTap);
    SlagCanal = CanalUnder(SlagTap);

    // Placed, not initialized: World.Attach only assigns Api, so the hopper's drip listener never registers.
    Hopper = new BlockEntityTunnelDoor();
    string topSide = "nwse".Substring(
      (ExOrientation.AngleFromSide(side) / 90 + topQuarter) % 4,
      1
    );
    Vec3i top = ExOrientation.RotateOffset(-1, 10, 0, topQuarter * 90);
    World.Place(
      Structure.Cell(top.X, top.Y, top.Z),
      TestBlocks.Configure(
        new BlockColdBlastTop(),
        $"iiex:furnace-coldblasttop-{topSide}",
        80,
        ("side", topSide)
      ),
      Hopper
    );
    World.Attach(Hopper);
    Hopper.OnBlockPlaced();
    FurnaceLayoutRig.BandTop(Hopper);

    if (breach is not { } cell)
      Structure.Complete();
    else {
      Structure.Occupy(
        Structure.Cell(cell.X, cell.Y, cell.Z),
        TestBlocks.Configure(new Block(), "game:rock-granite", 81)
      );
      Structure.Raise();
      World.Initialize(Core);
      Structure.AwaitCompletion();
    }

    // Must run after the structure stands: a furnace with no box owns no columns.
    if (charge >= 0)
      Lay(charge > 0 ? charge : ShaftCapacityUnits);
  }

  #region Standing the peripherals up

  // The face letter looking from the hearth's middle towards its local z.
  private string Outward(int z) {
    BlockPos from = Structure.Cell(0, 2, 0);
    BlockPos to = Structure.Cell(0, 2, z);
    if (to.X != from.X)
      return to.X > from.X ? "e" : "w";
    return to.Z > from.Z ? "s" : "n";
  }

  /// <summary>The hearth's blast port on a nozzle cell: a filler of the hearth that is a pipe node on its own
  /// network.</summary>
  /// <param name="face">The port's open face, <c>n</c> for the north nozzle cell, <c>s</c> for the south.</param>
  private PipeNetwork BlastPort(BlockPos pos, string face) {
    World.PlaceFillerNode(pos, "pipe", face, Core.Pos);
    return (PipeNetwork)World.NetworkAt(pos)!;
  }

  /// <summary>The canal start in the cell <paramref name="tap"/> pours into.</summary>
  private BlockEntityMoltenCanalStart CanalUnder(FurnaceTapHole tap) {
    var canal = new BlockEntityMoltenCanalStart();
    World.Place(
      tap.SpoutPos()!,
      TestBlocks.Configure(
        CanalShapes.Shaped(new BlockMoltenCanalStart()),
        "iiex:moltencanalstart-ns",
        _nextBlockId++,
        ("type", "start"),
        ("orientation", "ns")
      ),
      canal
    );
    World.Attach(canal);
    return canal;
  }

  /// <summary>The structure-local <c>y</c> of the highest cell of column (<paramref name="x"/>,
  /// <paramref name="z"/>) that still shows a charge pile; burn-out shortens a column from the top.</summary>
  public int TopPileOfColumn(int x, int z) =>
    Core
      .ChargeableCells.Select(Core.LocalOf)
      .Where(c => c.X == x && c.Z == z && PileAtLocal(c.X, c.Y, c.Z) != null)
      .Max(c => c.Y);

  /// <summary>The structure-local <c>y</c> of the highest pile cell of column (<paramref name="x"/>, <paramref name="z"/>) that still holds fuel band; 0 when none does.</summary>
  public int TopFuelCellOfColumn(int x, int z) =>
    Core
      .ChargeableCells.Select(Core.LocalOf)
      .Where(c =>
        c.X == x
        && c.Z == z
        && PileAtLocal(c.X, c.Y, c.Z) != null
        && FuelUnitsAtLocal(c.X, c.Y, c.Z) > 0
      )
      .Select(c => c.Y)
      .DefaultIfEmpty(0)
      .Max();

  /// <summary>Whether <paramref name="kept"/> is the burn-out share of some chargeable cell of column (<paramref name="x"/>, <paramref name="z"/>); a burden's stamp follows the cell it stood in when the fire died, which the column's shortening can leave below the cell its salvage now sits in.</summary>
  public bool KeptAtSomeCellOf(int x, int z, float kept) =>
    Core
      .ChargeableCells.Select(Core.LocalOf)
      .Where(c => c.X == x && c.Z == z)
      .Any(c => Math.Abs(BurnoutRetainedAt(c.Y) - kept) < 1e-3f);

  /// <summary>The share of its coke a burden keeps at structure-local height <paramref name="y"/> after
  /// burn-out: <c>BfBurnoutFuelRetainedBottom</c> at the shaft box floor rising to
  /// <c>BfBurnoutFuelRetainedTop</c> at its roof.</summary>
  public float BurnoutRetainedAt(int y) {
    var (min, max) = FurnaceLayoutRig.ShaftBoxOf(Core)!.Value;
    float height = Math.Clamp(
      (y - min.Y) / (float)Math.Max(1, max.Y - min.Y),
      0f,
      1f
    );
    return IiexValues.BfBurnoutFuelRetainedBottom
      + (
        IiexValues.BfBurnoutFuelRetainedTop
        - IiexValues.BfBurnoutFuelRetainedBottom
      ) * height;
  }

  /// <summary>Piles <paramref name="units"/> into one column and leaves the other columns empty.</summary>
  public ColdBlastFurnaceRig PileIntoOneColumn(int units) {
    var keys = new List<(int X, int Z)>(Core.ShaftColumns.Keys);
    keys.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Z.CompareTo(b.Z));
    var (x, z) = keys[0];
    Core.ChargeColumnAt(x, z)!
      .Push(
        $"iiex:{_chargeCode}",
        units,
        ChargeTemp,
        ColdBlastFurnaceScenes.Bed,
        Core.RoundFor($"iiex:{_chargeCode}")
      );
    Core.SyncChargeBlocks();
    return this;
  }

  /// <summary>The shaft's column keys in the ascending <c>(x, z)</c> order the furnace walks them in.</summary>
  public List<(int X, int Z)> ColumnKeys {
    get {
      var keys = new List<(int X, int Z)>(Core.ShaftColumns.Keys);
      keys.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Z.CompareTo(b.Z));
      return keys;
    }
  }

  /// <summary>The round the first course laid into an empty shaft belongs to; every column's courses count on from it.</summary>
  private int _courseBase;

  /// <summary>The round the next load of fuel or burden laid into <paramref name="column"/> belongs to: fuel laid on burden opens the next round, anything else stays in the round in hand; the crucible's fuel, below round 0, is no round.</summary>
  private int NextRound(ChargeColumn column, bool fuel) {
    if (column.Segments.Count == 0)
      return _courseBase;
    ChargeSegment last = column.Segments[^1];
    if (last.Round < 0)
      return _courseBase;
    return fuel && !BlockEntityFurnaceCore.IsFuelCode(last.Material)
      ? last.Round + 1
      : last.Round;
  }

  /// <summary>Brings the core's round count up to the newest round any column holds, ending on burden, so the next fuel the door lays opens a round of its own.</summary>
  private void SyncRounds() {
    int newest = 0;
    foreach (ChargeColumn column in Core.ShaftColumns.Values)
      foreach (ChargeSegment segment in column.Segments)
        newest = Math.Max(newest, segment.Round);

    string burden = $"iiex:{_chargeCode}";
    Core.RoundFor(burden);
    while (Core.Shaft().Round < newest) {
      Core.RoundFor(_fuelCode);
      Core.RoundFor(burden);
    }
  }

  /// <summary>Lays <paramref name="rounds"/> rounds of fuel then burden into the single column at <paramref name="x"/>, <paramref name="z"/>, the crucible's fuel first on an empty column before the blow-in. Every column laid this way counts its rounds on from the same first round.</summary>
  /// <param name="burdenTemp">Temperature the burden bands are laid at, in C; <c>-1</c> uses the scene's own charging temperature.</param>
  /// <param name="crucible">Whether an empty column first takes its crucible's fuel; false lays the shaft as if that fuel had burned.</param>
  public ColdBlastFurnaceRig LayCourseInto(
    int x,
    int z,
    int fuelUnits,
    int burdenUnits,
    int rounds = 1,
    float burdenTemp = -1f,
    bool crucible = true
  ) {
    ChargeColumn column =
      Core.ChargeColumnAt(x, z)
      ?? throw new InvalidOperationException($"no column at ({x},{z})");

    if (Core.ShaftChargeUnits == 0)
      _courseBase = Core.Shaft().Round + 1;

    float temp = burdenTemp < 0f ? ChargeTemp : burdenTemp;
    int crucibleUnits = Core.CrucibleUnits(x, z);
    if (
      crucible
      && crucibleUnits > 0
      && column.Segments.Count == 0
      && !Core.BlownIn
    )
      column.Push(
        _fuelCode,
        crucibleUnits,
        ChargeTemp,
        default,
        BlockEntityShaftFurnace.CrucibleRound
      );
    for (int i = 0; i < rounds; i++) {
      if (fuelUnits > 0)
        column.Push(
          _fuelCode,
          fuelUnits,
          ChargeTemp,
          default,
          NextRound(column, true)
        );
      if (burdenUnits > 0)
        column.Push(
          $"iiex:{_chargeCode}",
          burdenUnits,
          temp,
          ColdBlastFurnaceScenes.Bed,
          NextRound(column, false)
        );
    }

    SyncRounds();
    Core.SyncChargeBlocks();
    BlowInIfArmed();
    return this;
  }

  /// <summary>Lays <paramref name="rounds"/> thin rounds, a coke item and a burden item in every column, so the shaft lights and the rounds over it meet a warm hearth.</summary>
  public ColdBlastFurnaceRig LayBlowInRounds(int rounds) {
    foreach (var (x, z) in ColumnKeys)
      LayCourseInto(x, z, UnitsPerFuelItem, UnitsPerFuelItem, rounds);
    return this;
  }

  /// <summary>Tips fuel boxes through the tunnel door while the board calls the bed, each drained into the shaft.</summary>
  /// <param name="fuel">Item code of the fuel tipped; the rig's own when null.</param>
  /// <returns>The boxes tipped.</returns>
  public int LayBedFromDoor(string? fuel = null) {
    Item item = DoorFuel(fuel ?? _fuelCode);
    int boxes = 0;
    while (Core.BedBoxesLeft > 0 && boxes < BlockEntityShaftFurnace.BedBoxesCap) {
      if (!LoadDoor(item, ItemChargingBox.ItemMeasure, null))
        break;
      boxes++;
    }
    return boxes;
  }

  /// <summary>Lays one door round, <paramref name="fuelItems"/> of <paramref name="fuel"/> then <paramref name="burdenItems"/> burden, through the tunnel door at its drip, a load at a time.</summary>
  /// <returns>Whether both loads went in whole; a load the shaft had no room for stays in the door.</returns>
  public bool LayDoorRound(
    int fuelItems,
    int burdenItems,
    string? fuel = null
  ) =>
    LoadDoor(DoorFuel(fuel ?? _fuelCode), fuelItems, null)
    && LoadDoor(_burdenItem, burdenItems, ColdBlastFurnaceScenes.Bed);

  /// <summary>The item the door takes as <paramref name="fuel"/>, registered at its first use.</summary>
  public Item DoorFuel(string fuel) {
    if (fuel == CokeCode)
      return _cokeItem;
    if (!_doorFuels.TryGetValue(fuel, out Item? item))
      _doorFuels[fuel] = item = World.RegisterItem(fuel);
    return item;
  }

  /// <summary>Lays door rounds of <paramref name="cokeItems"/> and <paramref name="burdenItems"/> until the door holds what the shaft cannot take.</summary>
  /// <returns>The rounds laid whole.</returns>
  public int FillFromDoor(int cokeItems, int burdenItems) {
    int laid = 0;
    while (LayDoorRound(cokeItems, burdenItems))
      laid++;
    return laid;
  }

  private bool LoadDoor(Item item, int items, BurdenMix? mix) {
    var stack = new ItemStack(item, items);
    if (mix is { } stamp)
      Burden.Write(stack, stamp);
    Hopper.Toggle();
    try {
      if (!Hopper.TryDeposit(new DummySlot(stack), wholeStack: true))
        return false;

      while (Hopper.TankCount > 0) {
        int before = Core.ShaftChargeUnits;
        ReflectionHelpers.Invoke(Hopper, "OnServerTick", 1f);
        if (Core.ShaftChargeUnits == before)
          return false;
      }
      return true;
    } finally {
      Hopper.Toggle();
    }
  }

  /// <summary>Puts the fire out as a flooded hearth does, leaving the burn-out salvage: a hung shaft burns nothing, so only this ends one.</summary>
  public ColdBlastFurnaceRig PutOut() {
    ReflectionHelpers.Invoke(Core, "Extinguish");
    return RunLive(1);
  }

  /// <summary>Takes every unit of iron and slag out of the pool, as a plant's tap and canal would.</summary>
  /// <returns>Units of iron taken.</returns>
  public int DrainPool() {
    int iron = Core.Pool.LiquidIronUnits;
    Core.Pool.DrainIronFromBottom(iron);
    Core.Pool.DrainSlagAbove(
      0,
      Core.PoolCells.Count,
      Core.Pool.LiquidSlagUnits
    );
    return iron;
  }

  /// <summary>The oldest round any band in the shaft was laid in, <see cref="int.MaxValue"/> when it is empty.</summary>
  public int OldestRound {
    get {
      int oldest = int.MaxValue;
      foreach (ChargeColumn column in Core.ShaftColumns.Values)
        foreach (ChargeSegment segment in column.Segments)
          oldest = Math.Min(oldest, segment.Round);
      return oldest;
    }
  }

  /// <summary>The rounds standing in the shaft, oldest first.</summary>
  public List<int> Rounds =>
    [
      .. Core
        .ShaftColumns.Values.SelectMany(c => c.Segments)
        .Select(s => s.Round)
        .Distinct()
        .Order(),
    ];

  /// <summary>Fuel and burden units laid in <paramref name="round"/>, over every column.</summary>
  public (int Fuel, int Burden) UnitsOfRound(int round) {
    int fuel = 0;
    int burden = 0;
    foreach (ChargeColumn column in Core.ShaftColumns.Values)
      foreach (ChargeSegment segment in column.Segments)
        if (segment.Round == round)
          if (BlockEntityFurnaceCore.IsFuelCode(segment.Material))
            fuel += segment.Units;
          else
            burden += segment.Units;
    return (fuel, burden);
  }

  /// <summary>How many columns hold burden of the melting zone.</summary>
  public int ZoneColumnsHoldingBurden {
    get {
      int zone = Core.MeltingZoneRound;
      return Core.ShaftColumns.Values.Count(c =>
        c.Segments.Any(s =>
          s.Round <= zone && !BlockEntityFurnaceCore.IsFuelCode(s.Material)
        )
      );
    }
  }

  /// <summary>Units standing in one named column.</summary>
  public int ColumnUnitsAt(int x, int z) =>
    Core.ChargeColumnAt(x, z)?.TotalUnits ?? 0;

  /// <summary>Whether the named column has chilled, per production's own read.</summary>
  public bool IsHung(int x, int z) => Core.IsHung(x, z);

  /// <summary>How many columns have chilled - production's own read.</summary>
  public int HungColumns => Core.HungColumnCount;

  /// <summary>The mix the furnace read at its raceway on its last tick.</summary>
  public BurdenMix RacewayMix =>
    (BurdenMix)ReflectionHelpers.GetField(Core, "_chargeMix")!;

  /// <summary>Knocks a wall block out of the furnace, at the first cell the rig filled with a plain stand-in.</summary>
  public ColdBlastFurnaceRig Breach() {
    foreach (var (pos, wanted) in Structure.Cells) {
      if (wanted.Contains('@') || wanted.Contains('*'))
        continue;
      if (World.GetBlock(pos).Id == 0)
        continue;
      World.Place(
        pos,
        new Block { Code = new AssetLocation("game:air"), BlockId = 0 }
      );
      return this;
    }
    throw new InvalidOperationException("no wall cell to breach");
  }

  /// <summary>Total units standing in the shaft's columns, read straight off them.</summary>
  public int ColumnUnits => Core.ShaftChargeUnits;

  /// <summary>Everything the shaft can hold, every column's cell count times the furnace's block quantum.</summary>
  public int ShaftCapacityUnits {
    get {
      int total = 0;
      foreach (var (x, z) in Core.ShaftColumns.Keys)
        total += Core.Shaft().Capacity(x, z);
      return total;
    }
  }

  /// <summary>Lays <paramref name="total"/> items of the scene's burden into the shaft, spread over every column in proportion to its cell count.</summary>
  /// <param name="rounds">Lays real rounds, a coke course then a burden course, unless false.</param>
  /// <param name="layout">The round layout; the scene's own unless given.</param>
  private void Lay(int total, bool rounds = true, BurdenMix? layout = null) {
    if (total <= 0)
      return;

    var keys = new List<(int X, int Z)>(Core.ShaftColumns.Keys);
    keys.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Z.CompareTo(b.Z));
    if (keys.Count == 0)
      return;

    int capacity = ShaftCapacityUnits;
    var want = new int[keys.Count];
    int assigned = 0;
    for (int i = 0; i < keys.Count; i++) {
      want[i] = (int)(
        (long)total
        * Core.Shaft().Capacity(keys[i].X, keys[i].Z)
        / Math.Max(1, capacity)
      );
      assigned += want[i];
    }
    for (int i = 0; assigned < total && i < keys.Count; i++) {
      want[i]++;
      assigned++;
    }

    // Every column's rounds count on from the same round, as the door lays one round across them all.
    int firstRound = rounds
      ? Core.RoundFor(_fuelCode)
      : Core.RoundFor($"iiex:{_chargeCode}");
    int roundsUsed = 1;

    // Clamps each column to its own room and carries overflow forward.
    int carry = 0;
    for (int i = 0; i < keys.Count; i++) {
      var (x, z) = keys[i];
      ChargeColumn column = Core.ChargeColumnAt(x, z)!;
      int room = Core.Shaft().Capacity(x, z) - column.TotalUnits;
      int give = Math.Min(want[i] + carry, room);
      carry = want[i] + carry - give;
      if (give <= 0)
        continue;
      if (rounds)
        roundsUsed = Math.Max(
          roundsUsed,
          LayRounds(column, give, layout ?? _burden, firstRound)
        );
      else
        column.Push(
          $"iiex:{_chargeCode}",
          give,
          ChargeTemp,
          ColdBlastFurnaceScenes.Bed,
          firstRound
        );
    }

    // The core's count follows the rounds the columns were given, ending on burden.
    if (rounds)
      for (int i = 1; i < roundsUsed; i++) {
        Core.RoundFor($"iiex:{_chargeCode}");
        Core.RoundFor(_fuelCode);
      }
    Core.RoundFor($"iiex:{_chargeCode}");

    Core.SyncChargeBlocks();
    BlowInIfArmed();
  }

  /// <summary>Fills every column to the brim with burden alone: no coke bands, a full shaft that cannot burn.</summary>
  public ColdBlastFurnaceRig ChargeWithoutCoke(int units = 0) {
    Lay(units > 0 ? units : ShaftCapacityUnits, rounds: false);
    return this;
  }

  /// <summary>Charge units one fuel item takes in an ore shaft: 1/16 m3 against a burden item's 1/32.</summary>
  public const int UnitsPerFuelItem = 2;

  /// <summary>Fuel items a layout owes the rounds laid so far, carried so a ratio that does not divide a round comes out on average.</summary>
  private float _owedFuelItems;

  /// <summary>Lays <paramref name="units"/> into one column as real rounds, a coke course then a burden course, repeating. A round is one block of units; <paramref name="layout"/>'s fuel fraction is the share of the old one-unit fuel item, so a round's fuel share by volume is 2f/(1+f). Every burden course carries <see cref="ColdBlastFurnaceScenes.Bed"/>'s stamp.</summary>
  /// <returns>How many rounds the column took, counting from <paramref name="firstRound"/>.</returns>
  private int LayRounds(
    ChargeColumn column,
    int units,
    BurdenMix layout,
    int firstRound
  ) {
    int round = firstRound;
    bool endedOnFuel = false;
    int perRound = Math.Max(2, Core.ChargeUnitsPerBlock);
    float fuelFrac = layout.FuelFrac;
    float volumeShare = UnitsPerFuelItem * fuelFrac / (1f + fuelFrac);

    int left = units;
    while (left > 0) {
      _owedFuelItems += perRound * volumeShare / UnitsPerFuelItem;
      int items = Math.Max(1, (int)MathF.Round(_owedFuelItems));
      _owedFuelItems -= items;
      int fuel = Math.Min(items * UnitsPerFuelItem, left);
      column.Push(_fuelCode, fuel, ChargeTemp, default, round);
      left -= fuel;
      if (left <= 0) {
        endedOnFuel = true;
        break;
      }

      int burden = Math.Min(perRound - items * UnitsPerFuelItem, left);
      column.Push(
        $"iiex:{_chargeCode}",
        burden,
        ChargeTemp,
        ColdBlastFurnaceScenes.Bed,
        round
      );
      left -= burden;
      round++;
    }
    return round - firstRound + (endedOnFuel ? 1 : 0);
  }

  /// <summary>Lays <paramref name="units"/> of the working round onto the columns in proportion to their room: <see cref="ColdBlastFurnaceScenes.WorkingBurdenPerCokeItem"/> burden items a coke item. Blowing in lays coke-rich rounds; the working burden follows once the furnace melts.</summary>
  public ColdBlastFurnaceRig ChargeWorkingRounds(int units) {
    Lay(units, layout: ColdBlastFurnaceScenes.Standard);
    return this;
  }

  /// <summary>Switches which fuel the scene's rounds are laid with. Must be called before charging.</summary>
  public ColdBlastFurnaceRig WithFuel(string fuelCode) {
    _fuelCode = fuelCode;
    return this;
  }

  /// <summary>Lays a full shaft of rounds in <paramref name="fuelCode"/>.</summary>
  public ColdBlastFurnaceRig ChargeWithFuel(string fuelCode, int units = 0) {
    WithFuel(fuelCode);
    Lay(units > 0 ? units : ShaftCapacityUnits);
    return this;
  }

  #endregion

  #region Driving it

  /// <summary>Turns the blowers on. The cold furnace's line has no cowper, so the blast gets no preheat.</summary>
  /// <param name="temp">Blast temperature in C.</param>
  /// <param name="pressure">The blowers' ceiling on the line, absolute atm; a main holds 30 L an atm per pipe.</param>
  /// <param name="blowerLps">Free air the blowers deliver in all, L/s, shared over the tuyere mains; the default is the cast cylinder's 806.</param>
  public ColdBlastFurnaceRig PressuriseBlast(
    float temp = 20f,
    float pressure = DefaultMainCeiling,
    float blowerLps = 806f
  ) {
    _blastTemp = temp;
    _blastPressure = pressure;
    _blowerLps = blowerLps;
    return this;
  }

  /// <summary>Delivers the whole blast to the first tuyere's main and none to the others.</summary>
  public ColdBlastFurnaceRig FeedFirstTuyereOnly() {
    _firstTuyereOnly = true;
    return this;
  }

  /// <summary>Joins the second tuyere to the first's main, so both draw on one pool of two pipes.</summary>
  public ColdBlastFurnaceRig JoinTuyereMains() {
    var system = World.Networks;
    var joined = _tuyeres[0];
    var other = _tuyeres[1];
    var posToNetwork =
      (Dictionary<BlockPos, Guid>)
        ReflectionHelpers.GetField(system, "_posToNetwork")!;
    var networks =
      (Dictionary<Guid, BlockNetwork>)
        ReflectionHelpers.GetField(system, "_networks")!;
    foreach (BlockPos pos in other.Nodes.ToList()) {
      posToNetwork[pos] = joined.Id;
      joined.Nodes.Add(pos);
    }
    networks.Remove(other.Id);
    _tuyeres[1] = joined;
    return this;
  }

  /// <summary>The first tuyere main's absolute pressure in atm.</summary>
  public float MainAtm => _tuyeres[0].State?.Pressure ?? 0f;

  /// <summary>The first tuyere's main.</summary>
  public PipeNetwork Main => _tuyeres[0];

  /// <summary>The world's elapsed milliseconds.</summary>
  public long NowMs => World.World.ElapsedMilliseconds;

  /// <summary>Performs the blow-in on the iron tap, through <see cref="BlowInRig"/>.</summary>
  public ColdBlastFurnaceRig BlowIn() {
    BlowInRig.BlowIn(World, Core, IronTap);
    return this;
  }

  /// <summary>Arms the blow-in to be performed once the shaft's charge lets it catch, after any charge laid into it.</summary>
  public ColdBlastFurnaceRig BlowInWhenCharged() {
    _blowInWhenCharged = true;
    return this;
  }

  private bool _blowInWhenCharged;

  private void BlowInIfArmed() {
    if (_blowInWhenCharged && !Core.BlownIn)
      BlowInRig.BlowIn(World, Core, IronTap);
  }

  /// <summary>The flame alone, on the iron tap as it stands, with no plug work either side of it.</summary>
  public ColdBlastFurnaceRig TorchIronTap() {
    BlowInRig.Torch(World, IronTap);
    return this;
  }

  /// <summary>Cuts the blast off (the blower stopped, the main was severed).</summary>
  public ColdBlastFurnaceRig CutBlast() {
    _blastTemp = -1f;
    return this;
  }

  /// <summary>One tick of the blowers: tops the tuyere mains back up to the armed blast.</summary>
  private void FeedTuyeres() {
    if (_blastTemp < 0f)
      return;
    var mains = (_firstTuyereOnly ? _tuyeres.Take(1) : _tuyeres)
      .Distinct()
      .ToArray();
    foreach (var net in mains) {
      net.TryProduceGas(
        _blowerLps / mains.Length,
        _blastTemp,
        "Air",
        World.Accessor,
        maxOutputPressure: _blastPressure
      );
      net.BroadcastUpdate(World.Accessor);
    }
  }

  // The key a blower stand-in records its offers under on the first tuyere's main.
  private static readonly BlockPos StandInBlower = new(0, -64, 0);

  /// <summary>One tick of a blower stand-in at world time <paramref name="atMs"/>: offers <paramref name="lps"/> of the armed
  /// blast over <paramref name="spanSeconds"/> to the first tuyere's main and records the offer in <see cref="BlastMain"/>, as the
  /// twin-tub blower does; at 0 L/s it records a stopped blower.</summary>
  public ColdBlastFurnaceRig StrokeAt(
    long atMs,
    float lps,
    float spanSeconds = 1f
  ) {
    SetClock(atMs);
    PipeNetwork main = _tuyeres[0];
    double before = main.OfferedTotalLitres;
    if (lps > 0f)
      main.TryProduceGas(
        lps * spanSeconds,
        _blastTemp,
        "Air",
        World.Accessor,
        maxOutputPressure: _blastPressure
      );
    BlastMain.RecordOffer(
      main,
      StandInBlower,
      StandInBlower,
      (float)(main.OfferedTotalLitres - before),
      spanSeconds,
      atMs
    );
    return this;
  }

  /// <summary>One second of the furnace's production tick at world time <paramref name="atMs"/>, with no blower fed.</summary>
  public ColdBlastFurnaceRig TickAt(long atMs) {
    SetClock(atMs);
    World.AdvanceBlockEntityTime(1000);
    return this;
  }

  /// <summary>The gauge in kPa a blower on the first tuyere's main would blow against at <paramref name="atMs"/> after a 1 s tick.</summary>
  public float BackPressureAt(long atMs) =>
    BlastMain.BackPressureKPa(
      _tuyeres[0],
      BlastOperatingPoint.GaugeKPa(MainAtm),
      atMs,
      2f
    );

  private void SetClock(long ms) => World.World.ElapsedMilliseconds.Returns(ms);

  /// <summary>Runs <paramref name="seconds"/> of simulated time through the furnace's production tick, topping the blowers each second.</summary>
  public ColdBlastFurnaceRig RunLive(
    int seconds,
    Action<ColdBlastFurnaceRig>? each = null
  ) {
    for (int i = 0; i < seconds; i++) {
      FeedTuyeres();
      World.AdvanceBlockEntityTime(1000);
      each?.Invoke(this);
    }
    return this;
  }

  /// <summary>
  /// Runs until <paramref name="done"/> holds, up to <paramref name="maxSeconds"/>.
  /// </summary>
  /// <returns>Seconds elapsed, or -1 if the condition never held.</returns>
  public int RunUntil(
    System.Func<ColdBlastFurnaceRig, bool> done,
    int maxSeconds,
    Action<ColdBlastFurnaceRig>? each = null
  ) {
    for (int i = 1; i <= maxSeconds; i++) {
      FeedTuyeres();
      World.AdvanceBlockEntityTime(1000);
      each?.Invoke(this);
      if (done(this))
        return i;
    }
    return -1;
  }

  /// <summary>Adds <paramref name="units"/> of the scene's burden straight onto the columns, laid the same way the initial charge is.</summary>
  public ColdBlastFurnaceRig Recharge(int units) {
    Lay(units);
    return this;
  }

  /// <summary>Right-clicks the iron tap's cell with the rabble, the production interaction.</summary>
  /// <returns>Whether the tap opened.</returns>
  public bool OpenIronTap() => Open(IronTap);

  /// <summary>Right-clicks the slag tap with the rabble. See <see cref="OpenIronTap"/>.</summary>
  public bool OpenSlagTap() => Open(SlagTap);

  private bool Open(FurnaceTapHole tap) {
    BlowInRig.Click(World, tap, BlowInRig.Rabble(World));
    return tap.IsPouring;
  }

  #endregion

  #region Reading it

  public FurnaceState State => Core.State;

  public float Temp =>
    (float)ReflectionHelpers.GetProperty(Core, "_internalTemp")!;

  public float MoltenIron => Core.PooledMetalUnits;

  public float MoltenSlag => Core.PooledSlagUnits;

  /// <summary>Burden units the furnace read in its shaft on the last tick.</summary>
  public int ShaftUnits =>
    (int)ReflectionHelpers.GetField(Core, "_cachedMixCount")!;

  /// <summary>The heat balance the last tick computed.</summary>
  public HeatBalance Heat =>
    (HeatBalance)ReflectionHelpers.GetField(Core, "_lastHeatBalance")!;

  /// <summary>Whether the furnace read as air-starved on the last tick (blast under the floor).</summary>
  public bool AirStarved =>
    (bool)ReflectionHelpers.GetField(Core, "_airStarved")!;

  /// <summary>Fuel-band units still standing in the shaft.</summary>
  public int CokeUnits => FuelBandUnits;

  /// <summary>Charge units standing in the shaft that are not fuel.</summary>
  public int BurdenUnits => ColumnUnits - FuelBandUnits;

  /// <summary>Charge units standing in fuel bands of any material, matched through <c>IsFuelCode</c>.</summary>
  public int FuelBandUnits {
    get {
      int units = 0;
      foreach (ChargeColumn column in Core.ShaftColumns.Values)
        foreach (ChargeSegment segment in column.Segments)
          if (BlockEntityFurnaceCore.IsFuelCode(segment.Material))
            units += segment.Units;
      return units;
    }
  }

  /// <summary>Carbon standing in the shaft, in coke units.</summary>
  public float CarbonUnits {
    get {
      float carbon = 0f;
      foreach (ChargeColumn column in Core.ShaftColumns.Values)
        foreach (ChargeSegment segment in column.Segments)
          carbon +=
            segment.Units
            * BlockEntityFurnaceCore.CarbonPerUnit(segment.Material);
      return carbon;
    }
  }

  /// <summary>The fuel the scenes lay their rounds with by default.</summary>
  public const string CokeCode = "game:coke";

  /// <summary>Vanilla charcoal, worth 0.28 of coke per unit.</summary>
  public const string CharcoalCode = "game:charcoal";

  /// <summary>How many tuyeres the furnace found when it scanned its own layout.</summary>
  public int TuyereCount =>
    (
      (System.Collections.Generic.IReadOnlyList<Vintagestory.API.MathTools.BlockPos>)
        ReflectionHelpers.GetField(Core, "_tuyeres")!
    ).Count;

  public int IronCanalUnits => IronCanal.CellAmount;
  public string IronCanalMetal => IronCanal.CellMetalType;
  public int IronCanalCapacity => IronCanal.MaxUnitCapacity;
  public int SlagCanalUnits => SlagCanal.CellAmount;
  public string SlagCanalMetal => SlagCanal.CellMetalType;

  /// <summary>The block standing at a structure-local cell (for the extinguish-residue assertions).</summary>
  public Block BlockAtLocal(int x, int y, int z) =>
    World.GetBlock(Structure.Cell(x, y, z));

  /// <summary>The block entity at a structure-local cell.</summary>
  public BlockEntity? BlockEntityAtLocal(int x, int y, int z) =>
    World.GetBlockEntity(Structure.Cell(x, y, z));

  /// <summary>The charge pile at a structure-local cell, or null.</summary>
  public BlockEntityChargePile? PileAtLocal(int x, int y, int z) =>
    World.GetBlockEntity(Structure.Cell(x, y, z)) as BlockEntityChargePile;

  /// <summary>The burden mix standing in the charge block at a structure-local cell, or <c>default</c> if none.</summary>
  public BurdenMix SalvageAtLocal(int x, int y, int z) {
    BlockPos pos = Structure.Cell(x, y, z);
    if (Core.ChargeColumnAt(pos, out int blockIndex) is not { } column)
      return default;

    int low = blockIndex * Core.ChargeUnitsPerBlock;
    int high = low + Core.ChargeUnitsPerBlock;
    int at = 0;
    foreach (ChargeSegment segment in column.Segments) {
      int end = at + segment.Units;
      if (
        end > low
        && at < high
        && !BlockEntityFurnaceCore.IsFuelCode(segment.Material)
      )
        return segment.Mix;
      at = end;
    }
    return default;
  }

  /// <summary>Units of fuel band standing in the cell at structure-local (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>), 0 off the column.</summary>
  public int FuelUnitsAtLocal(int x, int y, int z) {
    BlockPos pos = Structure.Cell(x, y, z);
    if (Core.ChargeColumnAt(pos, out int blockIndex) is not { } column)
      return 0;

    int low = blockIndex * Core.ChargeUnitsPerBlock;
    int high = low + Core.ChargeUnitsPerBlock;
    int at = 0;
    int units = 0;
    foreach (ChargeSegment segment in column.Segments) {
      int end = at + segment.Units;
      if (BlockEntityFurnaceCore.IsFuelCode(segment.Material))
        units += Math.Max(0, Math.Min(end, high) - Math.Max(at, low));
      at = end;
    }
    return units;
  }

  /// <summary>The mix the scene stamped on the charge.</summary>
  public BurdenMix ChargedMix => _burden;

  /// <summary>The core's own block info, with the world clock pushed past the 1s HUD throttle to force a rebuild.</summary>
  public string CoreInfo() {
    _hudClockMs += 5000;
    World.World.ElapsedMilliseconds.Returns(_hudClockMs);
    var sb = new StringBuilder();
    Core.GetBlockInfo(null!, sb);
    return sb.ToString();
  }

  #endregion
}

/// <summary>A cold blast furnace in its working plant: the top part's door loaded and ticking over the shaft, the
/// north blast port fed through the wall's pass-through by an air run from a twin-tub blower, and the iron canal
/// running on to a tap with a mould. A plant charged with a bed has both blast ports on the main. With a wheel, the blower's port is a filler port on an axle line to a vanilla
/// water wheel standing over running water, so the blower turns as it does in play.</summary>
internal sealed class BlastPlant {
  public readonly ColdBlastFurnaceRig Furnace;
  public readonly BlockEntityTwinTubMPBlower Blower;
  public readonly BlockEntityMoltenCanalTap Tap;

  /// <summary>The vanilla wheel's hub; null for a plant without a wheel.</summary>
  public readonly BlockPos? Hub;

  /// <summary>The blower at the far end of the wheel's shaft, on a main of its own; null for a plant without one.</summary>
  public readonly BlockEntityTwinTubMPBlower? Second;

  private sealed class PortHost : BlockEntity;

  /// <param name="wheel">Whether a water wheel turns the blower; without one its port stands alone.</param>
  /// <param name="charge">Units of coke-rich rounds laid into the shaft; not read with a <paramref name="bedFuel"/>.</param>
  /// <param name="bedFuel">The fuel of a shaft filled through the door as the tally board calls it, the bed and then whole boxes
  /// of 1 fuel to 3 burden on charcoal, 1 to 5 on coke; null lays <paramref name="charge"/>.</param>
  /// <param name="second">Whether the wheel turns a second blower too.</param>
  public BlastPlant(
    bool wheel = false,
    int charge = 640,
    string? bedFuel = null,
    bool second = false
  ) {
    Furnace = new ColdBlastFurnaceRig(charge: bedFuel == null ? charge : -1);
    if (bedFuel != null) {
      const int box = ItemChargingBox.ItemMeasure;
      Furnace.WithFuel(bedFuel).LayBedFromDoor();
      Furnace.FillFromDoor(
        box,
        (bedFuel == ColdBlastFurnaceRig.CharcoalCode ? 3 : 5) * box
      );
    }
    TestWorld world = Furnace.World;
    IndustryModule.RegisterNetworkTypes(world.Networks);

    ReflectionHelpers.SetField(
      Furnace.Hopper,
      "_tank",
      new ItemStack(world.RegisterItem("iiex:burden"), 40)
    );
    world.Initialize(Furnace.Hopper);

    BlockPos floor = Furnace.Core.PoolCells[0];
    var hearth = HearthRig.NewHearth();
    world.Place(
      floor,
      world.World.GetBlock(new AssetLocation("iiex:hearthmetal-pigiron")),
      hearth
    );
    world.Initialize(hearth);

    var pipe = PipeTestWorld.MakePipe(orientation: "ns", id: 130);
    BlockPos wall = Furnace.Structure.Cell(0, 2, -3);
    BlockPipePassthrough passthrough = PipeFittings.Passthrough(133);
    world.Place(
      wall,
      passthrough,
      new BlockEntityPipePassthrough { Pos = wall.Copy(), Block = passthrough }
    );
    world.AddNode(wall, "pipe");
    BlockPos run = Furnace.Structure.Cell(0, 2, -4);
    world.Place(
      run,
      pipe,
      new BlockEntityPipe { Pos = run.Copy(), Block = pipe }
    );
    world.AddNode(run, "pipe");

    var blowerBlock = TestBlocks.Configure(
      new BlockTwinTubMPBlower(),
      "iiex:furnace-twintubblower-s",
      131,
      ("type", "twintubblower"),
      ("orientation", "s")
    );
    blowerBlock.SetNetworkTypeForTest("twintubblower");
    blowerBlock.ApplyOrientationForTest("s");
    Blower = new BlockEntityTwinTubMPBlower();
    BlockPos blastCell = run.NorthCopy();
    BlockPos blowerPos = blastCell.AddCopy(0, -1, -2);
    world.Place(blowerPos, blowerBlock, Blower);
    world.AddNode(blowerPos, "pipe");
    var member = new BlockEntityPipe { Pos = blastCell.Copy(), Block = pipe };
    world.Place(blastCell, pipe, member);
    world.AddNode(blastCell, "pipe");
    world.Place(
      blastCell.NorthCopy(),
      TestBlocks.Configure(new Block(), "game:rock-granite", 134)
    );
    if (wheel)
      Hub = StandWheel(world, blowerPos.UpCopy(), second);
    else {
      var portHost = new PortHost { Pos = blowerPos.UpCopy() };
      portHost.Behaviors.Add(new BEBehaviorMPFillerPort(portHost));
      world.Place(portHost.Pos, new Block(), portHost);
    }
    world.Initialize(Blower);
    RccFake.Complete(Blower);
    if (second)
      Second = StandSecond(world, Hub!.AddCopy(0, -1, -2), pipe);

    BlockPos start = Furnace.IronCanal.Pos;
    var startBlock = (BlockMoltenCanalStart)Furnace.IronCanal.Block;
    startBlock.SetNetworkTypeForTest("start");
    startBlock.ApplyOrientationForTest("e");
    world.AddNode(start, "molten");
    BlockPos tapPos = start.EastCopy();
    var canal = CanalShapes.Shaped(new BlockMoltenCanalTap());
    TestBlocks.Configure(
      canal,
      "iiex:molten-canal-tap-w",
      132,
      ("type", "tap"),
      ("orientation", "w")
    );
    canal.SetNetworkTypeForTest("tap");
    canal.ApplyOrientationForTest("w");
    Tap = new BlockEntityMoltenCanalTap { IsMold = true };
    world.Place(tapPos, canal, Tap);
    world.AddNode(tapPos, "molten");
    world.Initialize(Tap);
    world.Initialize(Furnace.IronCanal);
    if (bedFuel != null)
      Furnace.JoinTuyereMains();
  }

  /// <summary>Places the filler port at <paramref name="port"/> first, then an axle on its north side and a built
  /// three-metre wheel north of the axle over a channel of rapid water.</summary>
  /// <param name="twoEnded">Whether a second filler port and its axle stand past the wheel, two cells north of the hub.</param>
  /// <returns>The wheel's hub.</returns>
  internal static BlockPos StandWheel(
    TestWorld world,
    BlockPos port,
    bool twoEnded = false
  ) {
    world.RegisterVanillaClasses();
    var power = new MechanicalPowerMod();
    world.Mods.Register(power);
    power.Start(world.Api);
    world.LoadVanilla(["water", "rapidwater", "waterwheel", "axle"], []);

    BlockPos axle = port.AddCopy(0, 0, -1);
    BlockPos hub = port.AddCopy(0, 0, -2);
    Block water = world.World.GetBlock(
      new AssetLocation("game", "rapidwater-e-7")
    );
    for (int dx = -2; dx <= 2; dx++)
      world.Place(hub.AddCopy(dx, -1, 0), water);
    world.RegisterBlockEntityBehaviorFactory(
      "exlib.BEBehaviorMPFillerPort",
      be => new BEBehaviorMPFillerPort(be)
    );
    StandPort(world, port, axle, BlockFacing.NORTH);
    if (twoEnded)
      StandPort(
        world,
        hub.AddCopy(0, 0, -2),
        hub.AddCopy(0, 0, -1),
        BlockFacing.SOUTH
      );
    world.Accessor.SetBlock(
      world
        .World.GetBlock(new AssetLocation("game", "waterwheel-3m-north"))
        .BlockId,
      hub
    );
    var construction = world
      .GetBlockEntity(hub)!
      .GetBehavior<BEBehaviorRightClickConstructable>();
    var tree = new TreeAttribute();
    tree.SetInt("currentStage", construction.Stages);
    construction.FromTreeAttributes(tree, world.World);
    if (twoEnded)
      world
        .GetBlockEntity(hub.AddCopy(0, 0, -2))!
        .GetBehavior<BEBehaviorMPFillerPort>()
        .JoinNetwork(
          world.GetBlockEntity(hub)!.GetBehavior<BEBehaviorMPBase>().Network
        );
    return hub;
  }

  private static void StandPort(
    TestWorld world,
    BlockPos port,
    BlockPos axle,
    BlockFacing face
  ) {
    world.PlaceFiller(
      port,
      [
        new FillerBehavior(
          "exlib.BEBehaviorMPFillerPort",
          face,
          new JsonObject(JObject.Parse("{ \"resistance\": 0.001 }"))
        ),
      ],
      port
    );
    world.Accessor.SetBlock(
      world.World.GetBlock(new AssetLocation("game", "woodenaxle-ns")).BlockId,
      axle
    );
  }

  private static BlockEntityTwinTubMPBlower StandSecond(
    TestWorld world,
    BlockPos pos,
    Block pipe
  ) {
    var block = TestBlocks.Configure(
      new BlockTwinTubMPBlower(),
      "iiex:furnace-twintubblower-n",
      135,
      ("type", "twintubblower"),
      ("orientation", "n")
    );
    block.SetNetworkTypeForTest("twintubblower");
    block.ApplyOrientationForTest("n");
    var blower = new BlockEntityTwinTubMPBlower();
    world.Place(pos, block, blower);
    world.AddNode(pos, "pipe");
    BlockPos cell = pos.AddCopy(0, 1, -2);
    world.Place(
      cell,
      pipe,
      new BlockEntityPipe { Pos = cell.Copy(), Block = pipe }
    );
    world.AddNode(cell, "pipe");
    Block stone = TestBlocks.Configure(new Block(), "game:rock-granite", 134);
    world.Place(cell.NorthCopy(), stone);
    world.Place(cell.SouthCopy(), stone);
    world.Initialize(blower);
    RccFake.Complete(blower);
    return blower;
  }

  /// <summary>Fires the block entity ticks and the manager's tick for <paramref name="seconds"/> seconds.</summary>
  public void Run(int seconds) {
    for (int i = 0; i < seconds; i++) {
      Furnace.World.FireBlockEntityTicks();
      Furnace.World.Tick(1);
    }
  }
}
