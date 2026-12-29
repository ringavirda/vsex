using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Heating;
using IronIndustryExpanded.Structures.Furnaces.Kilns;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The bake: a sealed chamber of bituminous coal becomes coke on a timer, never on a temperature.
/// </summary>
[Collection(FurnaceConfigCollection.Name)]
public class CokeOvenCycleTests {
  #region Harness

  private static readonly BlockPos Anchor = new(0, 16, 0);

  private const string Bituminous = "game:ore-bituminouscoal";
  private const string Coke = "game:coke";

  /// <summary>Vanilla's own bituminous conversion, which this oven must beat rather than match.</summary>
  private const float VanillaRate = 0.75f;

  /// <summary>An oven stood facing north with every chamber cell holding
  /// <paramref name="unitsPerCell"/> of <paramref name="fuel"/>; <paramref name="where"/> narrows
  /// the charge to some cells.</summary>
  private static (BlockEntityCokeOven Oven, StructureRig Rig) Charged(
    int unitsPerCell,
    string fuel = Bituminous,
    System.Func<BlockPos, bool>? where = null
  ) {
    var oven = new BlockEntityCokeOven();
    StructureRig rig = Stand(
      oven,
      BlockCokeOvenCore.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-cokeovencore",
      "north",
      complete: false
    );
    // Shut, or nothing bakes: a missing lid reads as open.
    CloseCokeOven(rig);
    rig.Complete();
    rig.World.RegisterItem(Coke);
    LoadColumns(oven, unitsPerCell, fuel, where);
    return (oven, rig);
  }

  /// <summary>Drives the bake for <paramref name="hours"/> game hours, in the interval-sized steps the
  /// core would hand it.</summary>
  private static void Bake(BlockEntityCokeOven oven, float hours) {
    const float Step = 0.5f;
    for (float t = 0; t < hours; t += Step)
      ReflectionHelpers.Invoke(
        oven,
        "SmeltCycle",
        [new object(), System.Math.Min(Step, hours - t)]
      );
  }

  /// <summary>The columns standing under <paramref name="chamber"/>'s cells, read off the public
  /// <c>ChargeColumnAt</c> lookup.</summary>
  private static IReadOnlyList<ChargeColumn> ColumnsOf(
    BlockEntityCokeOven oven,
    IReadOnlyList<BlockPos> chamber
  ) =>
    [
      .. chamber
        .Select(c => oven.LocalOf(c))
        .Select(local => oven.ChargeColumnAt(local.X, local.Z))
        .Where(column => column != null)
        .Select(column => column!),
    ];

  private static float Cycle => IiexValues.CokeOvenBakeHours;

  /// <summary>A column at its real capacity - what a hopper actually fills it to, not a half load.</summary>
  private static int FullColumn =>
    IiexValues.ChargeItemsPerBand * ChargeColumn.BandsPerBlock;

  /// <summary>Runs <paramref name="hours"/> game hours of one-second production ticks through the
  /// real <c>OnProductionTick</c> override.</summary>
  private static void RealTick(BlockEntityCokeOven oven, double hours) =>
    FurnaceClock.RunHours(oven, hours);

  #endregion

  #region The bake

  /// <summary>A full oven left for one cycle comes out coke, at the configured yield truncated
  /// exactly as vanilla truncates its own.</summary>
  [Fact]
  public void A_full_charge_bakes_to_coke_at_the_stated_yield() {
    int capacity = FullColumn;
    (BlockEntityCokeOven oven, _) = Charged(capacity);

    Bake(oven, Cycle);

    int expected = (int)(capacity * IiexValues.CokeOvenYieldFrac);
    foreach (var chamber in oven.Chambers)
      foreach (ChargeColumn column in ColumnsOf(oven, chamber)) {
        Assert.Equal(Coke, column.TopMaterial);
        Assert.Equal(expected, column.TotalUnits);
      }
  }

  /// <summary>The oven never yields below the chamber the player already has.</summary>
  [Fact]
  public void The_yield_never_falls_below_vanillas_own_oven() {
    int capacity = ChargeColumn.BandsPerBlock;

    Assert.True(
      IiexValues.CokeOvenYieldFrac >= VanillaRate,
      "the stated yield must not fall below vanilla's 0.75"
    );
    // And after truncation, the number a player actually receives.
    Assert.True(
      (int)(capacity * IiexValues.CokeOvenYieldFrac)
        >= (int)(capacity * VanillaRate),
      "the truncated yield must not fall below vanilla's"
    );
  }

  /// <summary>Scale is the other half of the case: this oven holds every chamber cell at once,
  /// far more than a vanilla pile.</summary>
  [Fact]
  public void The_oven_holds_far_more_than_a_vanilla_pile() {
    const int VanillaPileUnits = 16;
    (BlockEntityCokeOven oven, _) = Charged(FullColumn);

    int held = oven
      .Chambers.SelectMany(c => ColumnsOf(oven, c))
      .Sum(column => column.TotalUnits);

    Assert.Equal(288, held);
    Assert.True(
      held >= 4 * VanillaPileUnits,
      $"the oven holds {held} units against a vanilla pile's {VanillaPileUnits}"
    );
  }

  /// <summary>An unlit oven short of a full charge names its own fill rule, not the blast furnace's.</summary>
  [Fact]
  public void An_unfilled_oven_reads_its_own_not_lit_line() {
    (BlockEntityCokeOven oven, StructureRig rig) = Charged(
      ChargeColumn.BandsPerBlock
    );
    rig.World.World.ElapsedMilliseconds.Returns(10000L);
    var sb = new System.Text.StringBuilder();

    oven.GetBlockInfo(null!, sb);

    string info = sb.ToString();
    Assert.Contains("iiex:cokeoven-needsfull", info);
    Assert.DoesNotContain("iiex:bf-info-needsmix", info);
  }

  /// <summary>Short of the cycle, nothing has happened.</summary>
  [Fact]
  public void Nothing_converts_before_the_cycle_is_up() {
    (BlockEntityCokeOven oven, _) = Charged(ChargeColumn.BandsPerBlock);

    Bake(oven, Cycle * 0.9f);

    foreach (var chamber in oven.Chambers)
      foreach (ChargeColumn column in ColumnsOf(oven, chamber))
        Assert.Equal(Bituminous, column.TopMaterial);
  }

  /// <summary>The yield applies once per charge, not once per cycle.</summary>
  [Fact]
  public void A_second_cycle_does_not_bake_the_coke_again() {
    int capacity = ChargeColumn.BandsPerBlock;
    (BlockEntityCokeOven oven, _) = Charged(capacity);

    Bake(oven, Cycle);
    int after = ColumnsOf(oven, oven.Chambers[0])[0].TotalUnits;
    Bake(oven, Cycle * 3f);

    Assert.Equal(after, ColumnsOf(oven, oven.Chambers[0])[0].TotalUnits);
    Assert.Equal(Coke, ColumnsOf(oven, oven.Chambers[0])[0].TopMaterial);
  }

  /// <summary>A lit full charge bakes through <c>OnProductionTick</c> itself, not through <c>SmeltCycle</c> alone.</summary>
  [Fact]
  public void A_full_charge_lights_and_bakes_through_the_real_tick() {
    (BlockEntityCokeOven oven, _) = Charged(FullColumn);

    Assert.Equal(FurnaceState.Idle, oven.State);
    Assert.True(oven.TryIgnite());
    RealTick(oven, FurnaceClock.Second);
    Assert.Equal(FurnaceState.Firing, oven.State);

    RealTick(
      oven,
      IiexValues.FireboxMeltStartDelayHours + Cycle + Cycle * 0.1f
    );

    foreach (var chamber in oven.Chambers)
      foreach (ChargeColumn column in ColumnsOf(oven, chamber))
        Assert.Equal(Coke, column.TopMaterial);
  }

  /// <summary>A sleep: one production tick that finds the calendar fifteen game hours on carries the
  /// whole bake.</summary>
  // Fails when the core's GameStepHours returns 0: the soak ends in the first call and the rest of the span is lost.
  [Fact]
  public void A_night_after_lighting_finishes_the_bake() {
    using var pinned = FurnaceClock.PinMeltSpeed();
    (BlockEntityCokeOven oven, _) = Charged(FullColumn);
    Assert.True(oven.TryIgnite());
    RealTick(oven, FurnaceClock.Second);
    Assert.Equal(FurnaceState.Firing, oven.State);
    ReflectionHelpers.SetProperty(oven, "_internalTemp", 900f);

    FurnaceClock.Jump(oven, 15);

    foreach (var chamber in oven.Chambers)
      foreach (ChargeColumn column in ColumnsOf(oven, chamber))
        Assert.Equal(Coke, column.TopMaterial);
  }

  /// <summary>A melting oven bakes on the calendar: 0.9 of the bake in one tick leaves coal, the
  /// next 0.2 makes coke.</summary>
  // Fails when CokeOven.SmeltCycle adds the call's TickGameHours in place of the cycle's dt.
  [Fact]
  public void A_sealed_chamber_cokes_after_twelve_game_hours() {
    using var pinned = FurnaceClock.PinMeltSpeed();
    (BlockEntityCokeOven oven, _) = Charged(FullColumn);
    ReflectionHelpers.SetField(oven, "_state", FurnaceState.Melting);
    ReflectionHelpers.SetProperty(oven, "_internalTemp", 1000f);

    FurnaceClock.Jump(oven, Cycle * 0.9);
    foreach (var chamber in oven.Chambers)
      foreach (ChargeColumn column in ColumnsOf(oven, chamber))
        Assert.Equal(Bituminous, column.TopMaterial);

    FurnaceClock.Jump(oven, Cycle * 0.2);
    foreach (var chamber in oven.Chambers)
      foreach (ChargeColumn column in ColumnsOf(oven, chamber))
        Assert.Equal(Coke, column.TopMaterial);
  }

  /// <summary><c>TryIgniteCharge</c> asks every column of the shaft, both chambers
  /// together.</summary>
  [Fact]
  public void A_single_charged_chamber_does_not_light_the_oven() {
    (BlockEntityCokeOven oven, _) = Charged(
      FullColumn,
      where: cell => cell.X < Anchor.X
    );

    RealTick(oven, IiexValues.FireboxMeltStartDelayHours + Cycle);

    Assert.Equal(FurnaceState.Idle, oven.State);
    foreach (var chamber in oven.Chambers)
      foreach (ChargeColumn column in ColumnsOf(oven, chamber))
        Assert.NotEqual(Coke, column.TopMaterial);
  }

  #endregion

  #region What it will not bake

  /// <summary>Coke does not re-coke.</summary>
  [Fact]
  public void A_chamber_of_coke_is_left_alone() {
    int capacity = ChargeColumn.BandsPerBlock;
    (BlockEntityCokeOven oven, _) = Charged(capacity, Coke);

    Bake(oven, Cycle * 2f);

    foreach (ChargeColumn column in ColumnsOf(oven, oven.Chambers[0])) {
      Assert.Equal(Coke, column.TopMaterial);
      Assert.Equal(capacity, column.TotalUnits);
    }
  }

  /// <summary>Charcoal is fuel and is not coal, so it bakes into nothing.</summary>
  [Fact]
  public void A_chamber_of_charcoal_is_left_alone() {
    int capacity = ChargeColumn.BandsPerBlock;
    (BlockEntityCokeOven oven, _) = Charged(capacity, "game:charcoal");

    Bake(oven, Cycle * 2f);

    foreach (ChargeColumn column in ColumnsOf(oven, oven.Chambers[0])) {
      Assert.Equal("game:charcoal", column.TopMaterial);
      Assert.Equal(capacity, column.TotalUnits);
    }
  }

  /// <summary>The accept list at the door: bituminous only, by ruling.</summary>
  [Theory]
  [InlineData(Bituminous, true)]
  [InlineData("game:ore-lignite", false)]
  [InlineData("game:ore-anthracite", false)]
  [InlineData("game:charcoal", false)]
  [InlineData(Coke, false)]
  public void The_oven_takes_coking_coal_alone(string code, bool accepted) {
    (BlockEntityCokeOven oven, StructureRig rig) = Charged(0);
    var stack = new ItemStack(rig.World.RegisterItem(code), 1);

    Assert.Equal(accepted, oven.IsChargeItem(stack));
  }

  /// <summary>An ordinary firebox is unchanged by the seam the oven needed.</summary>
  [Theory]
  [InlineData(Coke, true)]
  [InlineData("game:charcoal", true)]
  [InlineData("game:ore-anthracite", true)]
  [InlineData("game:ore-lignite", false)]
  public void A_reheat_furnace_still_burns_what_it_always_did(
    string code,
    bool accepted
  ) {
    var furnace = new BlockEntityHeatingFurnace();
    StructureRig rig = Stand(
      furnace,
      BlockHeatingFurnaceCore.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-heatingcore-tier1",
      "north"
    );
    var stack = new ItemStack(rig.World.RegisterItem(code), 1);

    Assert.Equal(accepted, furnace.AcceptsFireboxFuel(stack));
  }

  #endregion

  #region Bands that are not coal

  /// <summary>One column standing in coke stops neither the chamber's bake nor the oven's lighting.</summary>
  // Fails when BlockEntityCokeOven.ReadChargeMix is removed, so the coke counts as rejected and holds Firing.
  [Fact]
  public void A_chamber_holding_coke_leaves_the_other_baking() {
    (BlockEntityCokeOven oven, _) = Charged(0);
    BlockPos cokeCell = oven.Chambers[0][0];
    LoadColumns(oven, FullColumn, Coke, cell => cell.Equals(cokeCell));
    LoadColumns(oven, FullColumn, Bituminous, cell => !cell.Equals(cokeCell));
    Assert.True(oven.TryIgnite());

    RealTick(
      oven,
      IiexValues.FireboxMeltStartDelayHours + Cycle + Cycle * 0.1f
    );

    Vec3i local = oven.LocalOf(cokeCell);
    ChargeColumn standing = oven.ChargeColumnAt(local.X, local.Z)!;
    Assert.Equal(FullColumn, standing.TotalUnits);
    Assert.All(standing.Segments, s => Assert.Equal(Coke, s.Material));
    int expected = (int)(FullColumn * IiexValues.CokeOvenYieldFrac);
    foreach (ChargeColumn column in ColumnsOf(oven, oven.Chambers[0]))
      if (column != standing) {
        Assert.Equal(Coke, column.TopMaterial);
        Assert.Equal(expected, column.TotalUnits);
      }
  }

  /// <summary>Coke drawn short of full and topped with coal lights the oven and bakes the coal.</summary>
  // Fails when BlockEntityCokeOven.ReadChargeMix is removed, so the coke counts as rejected and holds Firing.
  [Fact]
  public void A_coked_oven_topped_with_coal_lights_and_bakes() {
    int cokeUnits = FullColumn / 2;
    (BlockEntityCokeOven oven, _) = Charged(0);
    LoadColumns(oven, cokeUnits, Coke);
    LoadColumns(oven, FullColumn - cokeUnits, Bituminous);

    Assert.Equal(FurnaceState.Idle, oven.State);
    Assert.True(oven.TryIgnite());
    RealTick(oven, FurnaceClock.Second);
    Assert.Equal(FurnaceState.Firing, oven.State);
    RealTick(
      oven,
      IiexValues.FireboxMeltStartDelayHours + Cycle + Cycle * 0.1f
    );

    Assert.Equal(FurnaceState.Melting, oven.State);
    int expected =
      cokeUnits
      + (int)((FullColumn - cokeUnits) * IiexValues.CokeOvenYieldFrac);
    foreach (ChargeColumn column in ColumnsOf(oven, oven.Chambers[0])) {
      Assert.Equal(Coke, column.TopMaterial);
      Assert.Equal(expected, column.TotalUnits);
    }
  }

  /// <summary>A charcoal band laid among coal bakes nothing and blocks nothing: the coal around it cokes.</summary>
  // Fails when BlockEntityCokeOven.ReadChargeMix counts a band that is not coal as rejected.
  [Fact]
  public void A_band_that_is_not_coal_is_left_alone() {
    const string Charcoal = "game:charcoal";
    int third = FullColumn / 3;
    (BlockEntityCokeOven oven, _) = Charged(0);
    BlockPos mixedCell = oven.Chambers[0][0];
    LoadColumns(oven, FullColumn, Bituminous, cell => !cell.Equals(mixedCell));
    Vec3i local = oven.LocalOf(mixedCell);
    ChargeColumn mixed = oven.ChargeColumnAt(local.X, local.Z)!;
    mixed.Push(Bituminous, third, 20f, default);
    mixed.Push(Charcoal, third, 20f, default);
    mixed.Push(Bituminous, FullColumn - 2 * third, 20f, default);
    Assert.True(oven.TryIgnite());

    RealTick(
      oven,
      IiexValues.FireboxMeltStartDelayHours + Cycle + Cycle * 0.1f
    );

    Assert.Equal(
      third,
      mixed.Segments.Where(s => s.Material == Charcoal).Sum(s => s.Units)
    );
    Assert.DoesNotContain(mixed.Segments, s => s.Material == Bituminous);
    Assert.Equal(
      (int)(third * IiexValues.CokeOvenYieldFrac)
        + (int)((FullColumn - 2 * third) * IiexValues.CokeOvenYieldFrac),
      mixed.Segments.Where(s => s.Material == Coke).Sum(s => s.Units)
    );
  }

  #endregion

  #region One chamber, one clock

  /// <summary>The drawing gives one chamber and the oven finds it without being told.</summary>
  // Fails when the layout draws a second chamber.
  [Fact]
  public void The_oven_finds_its_one_chamber() {
    (BlockEntityCokeOven oven, _) = Charged(0);

    Assert.Single(oven.Chambers);
    Assert.Equal(9, oven.Chambers[0].Count);
  }

  /// <summary>A wall cell knocked out mid-bake holds the clock; laid back, the bake finishes from where it stood.</summary>
  // Fails when BlockEntityCokeOven.SmeltCycle does not return while the structure is incomplete.
  [Fact]
  public void A_wall_open_mid_bake_holds_the_clock_until_it_is_laid_back() {
    (BlockEntityCokeOven oven, StructureRig rig) = Charged(FullColumn);
    Assert.True(oven.TryIgnite());
    RealTick(oven, IiexValues.FireboxMeltStartDelayHours + Cycle * 0.5f);
    float held = oven.BakedHours(0);
    Assert.InRange(held, Cycle * 0.4f, Cycle * 0.6f);

    BlockPos wall = rig
      .Cells.First(c =>
        c.Wanted.Contains("brick") && rig.World.GetBlock(c.Pos).Id != 0
      )
      .Pos;
    rig.World.Accessor.SetBlock(0, wall);
    rig.World.AdvanceBlockEntityTime(3000);
    rig.World.AdvanceBlockEntityTime(3000);
    Assert.False(oven.StructureComplete);
    RealTick(oven, Cycle);

    Assert.Equal(held, oven.BakedHours(0), 3);
    Assert.All(
      ColumnsOf(oven, oven.Chambers[0]),
      c => Assert.Equal(Bituminous, c.TopMaterial)
    );

    rig.Raise();
    Assert.True(rig.AwaitCompletion());
    RealTick(oven, Cycle * 0.6f);

    Assert.All(
      ColumnsOf(oven, oven.Chambers[0]),
      c => Assert.Equal(Coke, c.TopMaterial)
    );
  }

  /// <summary>A chamber's clock does not carry across charges.</summary>
  [Fact]
  public void An_emptied_chamber_loses_the_time_it_had_banked() {
    int capacity = ChargeColumn.BandsPerBlock;
    (BlockEntityCokeOven oven, _) = Charged(capacity, Bituminous);
    var chamber = oven.Chambers[0];

    Bake(oven, Cycle * 0.9f);
    Assert.True(oven.BakedHours(0) > 0f);

    foreach (ChargeColumn column in ColumnsOf(oven, chamber))
      column.Take(column.TotalUnits);
    Bake(oven, 1f);

    Assert.Equal(0f, oven.BakedHours(0));
  }

  /// <summary>A gap the oven slept through is baked once, by its own span, and the group replay leaves it alone.</summary>
  // Fails when the core is declared Replay while paced, so the replay and the span both cover the gap.
  [Fact]
  public void A_paced_furnace_counts_a_gap_once() {
    using var pinned = FurnaceClock.PinMeltSpeed();
    (BlockEntityCokeOven oven, StructureRig rig) = Charged(FullColumn);
    ReflectionHelpers.SetField(oven, "_state", FurnaceState.Melting);
    ReflectionHelpers.SetProperty(oven, "_internalTemp", 1000f);
    var machine = oven.GetBehavior<BEBehaviorProductionMachine>()!;
    machine.DriveProductionTick(1f);

    rig.World.AdvanceHours(1);
    rig.World.Tick();
    machine.DriveProductionTick(1f);

    Assert.Equal(1f, oven.BakedHours(0), 2);
    Assert.Empty(rig.World.FastForwardGroupOf(oven.Pos));
    Assert.Equal(0, rig.World.ReplayedSteps(oven.Pos));
  }

  #endregion

  #region Going out

  /// <summary>A sealed chamber does not burn its charge out.</summary>
  [Fact]
  public void Going_out_leaves_the_charge_where_it_was() {
    int capacity = ChargeColumn.BandsPerBlock;
    (BlockEntityCokeOven oven, _) = Charged(capacity);

    ReflectionHelpers.Invoke(oven, "BurnOutCharge", []);

    foreach (ChargeColumn column in ColumnsOf(oven, oven.Chambers[0])) {
      Assert.Equal(Bituminous, column.TopMaterial);
      Assert.Equal(capacity, column.TotalUnits);
    }
  }

  #endregion

  #region Charged through the top hoppers

  /// <summary>A top hopper over each chamber, loaded and ticked, fills every chamber cell of both
  /// chambers.</summary>
  // Fails when a hopper's drip stops laying coal on the columns of its chamber.
  [Fact]
  public void A_hopper_over_each_chamber_fills_every_chamber_cell() {
    var oven = new BlockEntityCokeOven();
    StructureRig rig = Stand(
      oven,
      BlockCokeOvenCore.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-cokeovencore",
      "north",
      complete: false
    );
    CloseCokeOven(rig);
    rig.Complete();

    Item coal = rig.World.RegisterItem(Bituminous);
    var hoppers = new List<BlockEntityHopperTop>();
    foreach (
      var (hopperPos, wanted) in rig.Cells.Where(c =>
        c.Wanted.StartsWith("iiex:hopper-top", System.StringComparison.Ordinal)
      )
    ) {
      var block = TestBlocks.Configure(
        new BlockHopperTop(),
        wanted,
        82,
        ("brick", "fire")
      );
      var hopper = new BlockEntityHopperTop {
        Pos = hopperPos.Copy(),
        Block = block,
      };
      rig.World.Place(hopperPos, block, hopper);
      rig.World.Attach(hopper);
      hopper.TryDeposit(
        new DummySlot(new ItemStack(coal, 12 * ChargeColumn.BandsPerBlock)),
        wholeStack: true
      );
      hoppers.Add(hopper);
    }
    Assert.Single(hoppers);
    for (int i = 0; i < 12; i++) {
      oven.Api.World.Calendar.Add((float)FurnaceClock.Second);
      foreach (BlockEntityHopperTop hopper in hoppers)
        ReflectionHelpers.Invoke(hopper, "OnServerTick", 1f);
    }

    foreach (var chamber in oven.Chambers)
      Assert.All(
        ColumnsOf(oven, chamber),
        column =>
          Assert.True(column.TotalUnits > 0, "every chamber cell takes charge")
      );
  }

  #endregion
}
