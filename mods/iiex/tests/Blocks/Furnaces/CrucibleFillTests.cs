using System;
using System.Linq;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.BeddingFloor;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A shaft furnace's crucible (cupola well) is a charge volume: the bed's first fuel fills it at its own round,
/// no burden melts over that fuel, and the pool above it keeps its room and its taps.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class CrucibleFillTests {
  private const string Coke = "game:coke";
  private const string Metal = "iiex:metalchunk-pigiron";
  private const string Burden = "iiex:burden";

  #region Rig

  private static BlockEntityShaftFurnace Stand(string furnace) =>
    furnace == "cupola"
      ? new CupolaRig(charge: -1).Furnace
      : new ColdBlastFurnaceRig(
        charge: -1,
        burden: ColdBlastFurnaceScenes.Standard
      ).Core;

  private static int PerItem(BlockEntityShaftFurnace core) =>
    ChargeColumn.FuelUnitsPerItem(core.ChargeUnitsPerBlock);

  /// <summary>One item of <paramref name="material"/> laid as the hopper lays it: on the column the furnace nominates,
  /// fuel on fuel, at the round the furnace stamps.</summary>
  private static void Drip(BlockEntityShaftFurnace core, string material) {
    ChargeColumn column =
      core.NextChargeColumn(material, null, true, out int room)
      ?? throw new InvalidOperationException("no column takes the item");
    Assert.True(room >= PerItem(core));
    column.Push(
      material,
      PerItem(core),
      20f,
      default,
      core.RoundFor(material, column)
    );
  }

  private static int WellUnitsLaid(BlockEntityShaftFurnace core) =>
    core
      .ShaftColumns.Values.SelectMany(c => c.Segments)
      .Where(s => s.Round == BlockEntityShaftFurnace.CrucibleRound)
      .Sum(s => s.Units);

  private static int WellUnits(BlockEntityShaftFurnace core) =>
    core.ShaftColumns.Keys.Sum(k => core.CrucibleUnits(k.X, k.Z));

  #endregion

  #region The crucible volume

  // Fails when a crucible cell counts for more or less than a block of its column (mutant: `crucible++` as `crucible += 2`), or when
  // the layout stops marking the pool cells chargeable (mutant: the Chargeable role on 'h' out).
  [Theory]
  [InlineData("cold")]
  [InlineData("cupola")]
  public void The_crucible_is_a_block_of_charge_for_each_pool_cell(
    string furnace
  ) {
    BlockEntityShaftFurnace core = Stand(furnace);

    Assert.NotEmpty(core.PoolCells);
    Assert.Equal(
      core.PoolCells.Count * core.ChargeUnitsPerBlock,
      WellUnits(core)
    );
  }

  #endregion

  #region The round

  // Fails when fuel on a short column is not stamped at the crucible round (mutant: RoundFor returns the base round), the
  // column is short at its full volume (mutant: `<` as `<=`), or burden takes it (mutant: the IsFuelCode guard out).
  [Theory]
  [InlineData("cold")]
  [InlineData("cupola")]
  public void Fuel_takes_the_crucible_round_until_the_column_holds_the_crucible(
    string furnace
  ) {
    BlockEntityShaftFurnace core = Stand(furnace);
    var (x, z) = core
      .ShaftColumns.Keys.Where(k => core.CrucibleUnits(k.X, k.Z) > 0)
      .Order()
      .First();
    ChargeColumn column = core.ShaftColumns[(x, z)];
    int well = core.CrucibleUnits(x, z);

    Assert.NotEqual(
      BlockEntityShaftFurnace.CrucibleRound,
      core.RoundFor(Burden, column)
    );
    Assert.Equal(
      BlockEntityShaftFurnace.CrucibleRound,
      core.RoundFor(Coke, column)
    );

    column.Push(Coke, well - 1, 20f, default, core.RoundFor(Coke, column));
    Assert.Equal(
      BlockEntityShaftFurnace.CrucibleRound,
      core.RoundFor(Coke, column)
    );

    column.Push(Coke, 1, 20f, default, core.RoundFor(Coke, column));
    Assert.NotEqual(
      BlockEntityShaftFurnace.CrucibleRound,
      core.RoundFor(Coke, column)
    );
  }

  // Fails when a furnace already blown in still stamps the crucible round (mutant: the BlownIn guard of RoundFor out).
  [Fact]
  public void A_blown_in_furnace_stamps_no_crucible_round() {
    var rig = ColdBlastFurnaceScenes.Complete();
    Assert.True(rig.Core.BlownIn);
    ChargeColumn column = rig.Core.ShaftColumns.Values.First();
    column.Take(column.TotalUnits);

    Assert.NotEqual(
      BlockEntityShaftFurnace.CrucibleRound,
      rig.Core.RoundFor(Coke, column)
    );
  }

  #endregion

  #region The bed

  // Fails when the bed's count leaves the crucible out of the volume to fill (mutant: the Chargeable role on 'h' out of the
  // cold layout), or when the first fuel is not stamped at the crucible round (mutant: RoundFor returns the base round).
  [Fact]
  public void The_cold_bed_fills_every_crucible_before_it_is_called_down() {
    BlockEntityShaftFurnace core = Stand("cold");
    Assert.Equal(9, core.ShaftColumns.Count);

    while (core.BedBoxesLeft > 0)
      for (int i = 0; i < ItemChargingBox.ItemMeasure; i++)
        Drip(core, Coke);

    Assert.True(WellUnits(core) > 0);
    Assert.Equal(WellUnits(core), WellUnitsLaid(core));
    foreach (var (key, column) in core.ShaftColumns)
      Assert.Equal(
        core.CrucibleUnits(key.X, key.Z),
        column
          .Segments.Where(s => s.Round == BlockEntityShaftFurnace.CrucibleRound)
          .Sum(s => s.Units)
      );
  }

  // Fails when the board's call leaves the well out (mutant: BedCallUnits without the CrucibleUnits sum), so the first coke
  // boxes stop short of filling it, or when the first fuel is not stamped at the crucible round.
  [Fact]
  public void The_cupola_board_calls_coke_until_the_well_and_the_bed_over_it_stand() {
    var rig = new CupolaRig(charge: -1);
    BlockEntityCupolaFurnace core = rig.Furnace;

    int boxes = 0;
    while (core.BoxDue([]) == CupolaBox.Coke) {
      boxes++;
      for (int i = 0; i < ItemChargingBox.ItemMeasure; i++)
        Drip(core, Coke);
    }

    Assert.Equal(CupolaBox.Metal, core.BoxDue([]));
    Assert.InRange(
      WellUnitsLaid(core),
      WellUnits(core),
      WellUnits(core) + PerItem(core) - 1
    );
    Assert.True(
      boxes * ItemChargingBox.ItemMeasure * PerItem(core) >= core.BedCallUnits
    );
  }

  #endregion

  #region The melt

  // Fails when the well fuel does not hold the zone (mutant: RoundFor returns the base round) or burns ahead of the
  // hearth's climb (mutant: CrucibleShare returns null); round 1's coke sets the pace once the crucible is spent.
  [Fact]
  public void Nothing_melts_in_the_cold_furnace_while_the_crucible_fuel_stands() {
    var rig = new ColdBlastFurnaceRig(
      charge: -1,
      burden: ColdBlastFurnaceScenes.Standard
    )
      .PressuriseBlast()
      .LayBlowInRounds(2);
    rig.BlowIn();
    BlockEntityShaftFurnace core = rig.Core;
    Assert.True(core.BlownIn);
    Assert.Equal(BlockEntityShaftFurnace.CrucibleRound, core.MeltingZoneRound);
    Assert.Equal(0f, core.ZoneBurdenUnits);

    int seconds = 0;
    int spent = -1;
    float spentAt = 0f;
    while (rig.MoltenIron <= 0f && seconds < 6000) {
      if (
        spent < 0
        && core.MeltingZoneRound != BlockEntityShaftFurnace.CrucibleRound
      )
        (spent, spentAt) = (seconds, rig.Temp);
      rig.RunLive(1);
      seconds++;
    }
    Assert.InRange(spent, 200, 260);
    Assert.InRange(
      spentAt,
      IiexValues.BfIronMeltingPoint,
      IiexValues.BfIronMeltingPoint + 5f
    );
    Assert.True(
      rig.MoltenIron > 0f,
      $"no melt after {seconds} s: {WellUnitsLaid(core)} left, {rig.State}, {rig.Temp} C, blast {core.BlastFlowLps}"
    );
    Assert.InRange(seconds, 505, 540);
  }

  // Fails with fuel burned before the blast (mutant: CrucibleShare's melt return above its flame return), kept under it
  // (mutant: that return dropped) or the flame not taken (mutant: the melt-point arm of the instant branch dropped).
  [Fact]
  public void A_hot_hearth_keeps_the_well_fuel_until_the_blast_and_then_takes_the_flame() {
    var rig = new ColdBlastFurnaceRig(
      charge: -1,
      burden: ColdBlastFurnaceScenes.Standard
    )
      .PressuriseBlast()
      .LayBlowInRounds(2);
    ReflectionHelpers.SetProperty(rig.Core, "_internalTemp", 1500f);
    rig.BlowIn();

    rig.CutBlast().RunLive(5);
    Assert.Equal(
      BlockEntityShaftFurnace.CrucibleRound,
      rig.Core.MeltingZoneRound
    );

    rig.PressuriseBlast().RunLive(2);
    Assert.NotEqual(
      BlockEntityShaftFurnace.CrucibleRound,
      rig.Core.MeltingZoneRound
    );
    Assert.Equal(rig.Heat.TProcess, rig.Temp, 5f);
  }

  // Fails when the well fuel under a flame below the melt point waits for a climb that cannot end (mutant: CrucibleShare
  // returns 0 there, not null).
  [Fact]
  public void A_flame_under_the_melt_point_still_burns_the_well_fuel_out() {
    var rig = new ColdBlastFurnaceRig(
      charge: -1,
      burden: ColdBlastFurnaceScenes.Standard
    )
      .PressuriseBlast(blowerLps: 50f)
      .LayBlowInRounds(2);
    rig.BlowIn();

    float hottest = 0f;
    int seconds = 0;
    while (
      rig.Core.MeltingZoneRound == BlockEntityShaftFurnace.CrucibleRound
      && seconds < 8000
    ) {
      rig.RunLive(1);
      hottest = Math.Max(hottest, rig.Heat.TProcess);
      seconds++;
    }
    Assert.True(
      hottest < IiexValues.BfIronMeltingPoint,
      $"the flame reached {hottest} C"
    );
    Assert.InRange(seconds, 1, 7999);
    Assert.NotEqual(FurnaceState.Idle, rig.State);
  }

  // Fails when the well fuel is not stamped at the crucible round (mutant: the cupola's RoundFor returns the base round, so
  // no well fuel stands), or when the cupola reads the melting zone and holds its metal over the well fuel.
  [Fact]
  public void The_cupola_melts_above_the_well_coke_and_its_pool_rises_as_the_well_burns() {
    var rig = new CupolaRig(
      charge: -1,
      burden: new BurdenMix(60f, 5f, 35f)
    ).FeedBlast();
    BlockEntityCupolaFurnace core = rig.Furnace;
    while (core.BoxDue([]) == CupolaBox.Coke)
      for (int i = 0; i < ItemChargingBox.ItemMeasure; i++)
        Drip(core, Coke);
    ChargeColumn column = core.ShaftColumns.Values.Single();
    column.Push(
      Metal,
      2 * ItemChargingBox.MetalMeasure,
      20f,
      rig.ChargedMix,
      core.RoundFor(Metal, column)
    );
    rig.BlowIn();
    Assert.True(core.BlownIn);
    int laid = WellUnitsLaid(core);
    Assert.True(laid > 0);

    int seconds = rig.RunUntil(r => r.MoltenCastIron > 0f, 6000);
    Assert.True(
      seconds > 0,
      $"the cupola never melted: {WellUnitsLaid(core)} left, {rig.State}, {rig.Temp} C, bed {rig.CokeUnits}"
    );
    int standing = WellUnitsLaid(core);
    Assert.True(
      standing > 0,
      "the first iron should run down through standing well coke"
    );
    float first = rig.MoltenCastIron;

    int later = rig.RunUntil(r => WellUnitsLaid(core) < standing, 6000);
    Assert.True(later > 0, "the well coke should burn");
    Assert.True(rig.MoltenCastIron > first);
  }

  #endregion

  #region The pool

  // Fails when the crucible's chargeable role takes the pool's room or its taps (mutant: the Pool role on 'h' replaced by
  // Chargeable in either layout). A cupola's iron stands to the tuyeres beside its slag.
  [Theory]
  [InlineData("cold", 8 * 640, true)]
  [InlineData("cupola", 8670, false)]
  public void The_pool_keeps_its_room_and_its_taps_on_the_crucible_course(
    string furnace,
    int ironPerCell,
    bool slagTap
  ) {
    BlockEntityShaftFurnace core = Stand(furnace);
    int cells = core.PoolCells.Count;

    Assert.True(cells > 0);
    Assert.Equal(ironPerCell * cells, core.IronCapacityUnits);
    Assert.Equal(14 * cells * 640, core.PoolCapacityUnits);
    int floor = core.PoolCells.Min(c => core.LocalOf(c).Y);
    Assert.Equal(floor, core.LocalOf(core.MetalTapPos).Y);
    Assert.Equal<int?>(
      slagTap ? floor : null,
      core.SlagTapPos is { } slag ? core.LocalOf(slag).Y : null
    );
  }

  #endregion
}
