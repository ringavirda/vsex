using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using NSubstitute;
using Vintagestory.API.Common;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>Measures what a heating furnace's fuel bed spends and how long it stays lit, held at heat, swung across the melt line and held under it.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class FireboxMeltClockTests(ITestOutputHelper output) {
  private const double Step = 0.05;

  private static int BedUnits(BlockEntityHeatingFurnace hearth) =>
    hearth
      .FireboxCells.Select(cell =>
        hearth
          .Api.World.BlockAccessor.GetBlockEntity(cell)
          ?.GetBehavior<BEBehaviorFuelBed>()
          ?.Units
        ?? 0
      )
      .Sum();

  private sealed record Reading(
    double Hours,
    double HoursLit,
    int UnitsSpent,
    FurnaceState State,
    int Reverts,
    float ChamberC
  );

  /// <summary>Steps the furnace in <see cref="Step"/>-hour spans to each horizon; <paramref name="swingEvery"/> hours (0 for never) a cold draught drops the furnace to ambient.</summary>
  private static List<Reading> Run(
    BlockEntityHeatingFurnace hearth,
    double[] horizons,
    double swingEvery
  ) {
    int full = BedUnits(hearth);
    var readings = new List<Reading>();
    double now = 0,
      lit = 0,
      nextSwing = swingEvery;
    int reverts = 0;
    FurnaceState last = hearth.State;
    foreach (double horizon in horizons) {
      while (now < horizon - 1e-9) {
        if (
          swingEvery > 0
          && now >= nextSwing
          && hearth.State == FurnaceState.Melting
        ) {
          ReflectionHelpers.SetProperty(hearth, "_internalTemp", 20f);
          nextSwing += swingEvery;
        }
        FurnaceClock.Jump(hearth, Step);
        now += Step;
        if (hearth.State != FurnaceState.Idle)
          lit += Step;
        if (last == FurnaceState.Melting && hearth.State == FurnaceState.Firing)
          reverts++;
        last = hearth.State;
      }
      readings.Add(
        new Reading(
          horizon,
          lit,
          full - BedUnits(hearth),
          hearth.State,
          reverts,
          hearth.InternalTemperature
        )
      );
    }
    return readings;
  }

  private void Print(string title, List<Reading> rows) {
    var sb = new StringBuilder(title).AppendLine();
    sb.AppendLine(
      "hours | hours lit | units spent | state | melting->firing drops | chamber C"
    );
    foreach (Reading r in rows)
      sb.AppendLine(
        $"{r.Hours} | {r.HoursLit:0.00} | {r.UnitsSpent} | {r.State} | {r.Reverts} | {r.ChamberC:0}"
      );
    output.WriteLine(sb.ToString());
  }

  private static BlockEntityHeatingFurnace Lit() {
    BlockEntityHeatingFurnace hearth = FireboxTickTests.LoadedHearth(
      FuelBedText.DefaultCellCapacity
    );
    FurnaceClock.Jump(hearth, Step);
    Assert.NotEqual(FurnaceState.Idle, hearth.State);
    return hearth;
  }

  private static IEnumerable<BEBehaviorFuelBed> Beds(
    BlockEntityHeatingFurnace hearth
  ) =>
    hearth.FireboxCells.Select(cell =>
      hearth
        .Api.World.BlockAccessor.GetBlockEntity(cell)!
        .GetBehavior<BEBehaviorFuelBed>()
    );

  private static void Burn(BlockEntityHeatingFurnace hearth, double hours) {
    for (int i = 0; i < (int)Math.Round(hours / Step); i++)
      FurnaceClock.Jump(hearth, Step);
  }

  private static void Charge(
    BlockEntityHeatingFurnace hearth,
    BEBehaviorFuelBed bed,
    int units
  ) =>
    bed.TryAdd(
      new ItemStack(
        hearth.Api.World.GetItem(new AssetLocation("game:coke")),
        units
      ),
      units
    );

  /// <summary>A furnace held at heat burns its whole bed down at the stack's draw and goes out at the hours the beds' kilograms over that draw give.</summary>
  // Fails when the burn is guarded to Firing, or when SpendFuel's firebox body is emptied.
  [Fact]
  public void A_furnace_held_at_heat_burns_out_on_the_draw() {
    BlockEntityHeatingFurnace hearth = Lit();
    int bed = BedUnits(hearth);
    double spent = FireboxTickTests.BurnOutHours(hearth, out _);

    List<Reading> rows = Run(hearth, [spent - 6, spent + 6, spent * 2], 0);
    Print("held at heat", rows);

    Assert.NotEqual(FurnaceState.Idle, rows[0].State);
    Assert.All(rows.Skip(1), r => Assert.Equal(FurnaceState.Idle, r.State));
    Assert.All(rows.Skip(1), r => Assert.Equal(bed, r.UnitsSpent));
    Assert.Equal(spent, rows[1].HoursLit, 3.0);
    Assert.Equal(rows[1].HoursLit, rows[^1].HoursLit, 6);
  }

  /// <summary>A furnace swung to ambient every 3 hours burns its whole bed on the draw it has at each heat, out within a tenth of the held burn.</summary>
  // Fails when the burn is guarded to Melting, or when SpendFuel's firebox body is emptied.
  [Fact]
  public void A_furnace_swung_across_the_melt_line_burns_out_near_the_held_clock() {
    BlockEntityHeatingFurnace hearth = Lit();
    int bed = BedUnits(hearth);
    double spent = FireboxTickTests.BurnOutHours(hearth, out _);

    List<Reading> rows = Run(hearth, [spent + 6, spent * 3], 3);
    Print("swung across the melt line every 3 h", rows);

    Assert.All(rows, r => Assert.Equal(FurnaceState.Idle, r.State));
    Assert.All(rows, r => Assert.Equal(bed, r.UnitsSpent));
    Assert.InRange(rows[0].HoursLit, spent * 0.9, spent * 1.1);
    Assert.True(rows[0].Reverts > 0, "the swings never read Firing");
  }

  /// <summary>A furnace held below its line stays Firing and burns out on the same draw as one at heat.</summary>
  // Fails when the burn is guarded to Melting, or when SpendFuel's firebox body is emptied.
  [Fact]
  public void A_furnace_held_below_its_line_burns_out_on_the_draw() {
    float line = IiexValues.RollingTempC;
    IiexValues.Edit(c => c.RollingTempC = 5000f);
    try {
      BlockEntityHeatingFurnace hearth = Lit();
      int bed = BedUnits(hearth);
      double spent = FireboxTickTests.BurnOutHours(hearth, out _);

      List<Reading> rows = Run(hearth, [spent + 6, spent * 2], 0);
      Print("held below its line", rows);

      Assert.All(rows, r => Assert.Equal(FurnaceState.Idle, r.State));
      Assert.All(rows, r => Assert.Equal(bed, r.UnitsSpent));
      Assert.Equal(spent, rows[0].HoursLit, 3.0);
    } finally {
      IiexValues.Edit(c => c.RollingTempC = line);
    }
  }

  /// <summary>Half way through the burn each bed holds about six of its 12 units and three or four of its six courses.</summary>
  // Fails when SpendFuel's firebox body is emptied or burns one bed only.
  [Fact]
  public void At_half_the_burn_each_bed_holds_about_six_units() {
    BlockEntityHeatingFurnace hearth = Lit();

    Burn(hearth, FireboxTickTests.BurnOutHours(hearth, out _) / 2);

    Assert.All(
      Beds(hearth),
      bed => {
        Assert.InRange(bed.Units, 5, 7);
        Assert.InRange(bed.LayerCount, 3, 4);
      }
    );
  }

  /// <summary>Six units put into each bed half way through the burn fill it again and keep the furnace lit for a whole burn more.</summary>
  // Fails when DeriveState reads the half-bed or the lit flag clears while the beds hold fuel.
  [Fact]
  public void Charging_half_way_keeps_it_lit_for_another_burn() {
    BlockEntityHeatingFurnace hearth = Lit();
    double spent = FireboxTickTests.BurnOutHours(hearth, out _);
    Burn(hearth, spent / 2);
    foreach (BEBehaviorFuelBed bed in Beds(hearth))
      Charge(hearth, bed, bed.Free);

    Burn(hearth, spent - 4);
    Assert.NotEqual(FurnaceState.Idle, hearth.State);

    Burn(hearth, 8);
    Assert.Equal(FurnaceState.Idle, hearth.State);
  }

  /// <summary>Raked to one course a bed at 1 hour it burns on; raked empty it is Idle the next tick.</summary>
  // Fails when a disruption floor puts a thinned bed out, or when DeriveState ignores the beds' sum.
  [Fact]
  public void A_raked_furnace_burns_on_until_the_beds_are_empty() {
    BlockEntityHeatingFurnace hearth = Lit();
    Burn(hearth, 1);
    foreach (BEBehaviorFuelBed bed in Beds(hearth))
      bed.Consume(bed.Units - bed.UnitsPerLayer);

    Burn(hearth, 0.5);
    Assert.NotEqual(FurnaceState.Idle, hearth.State);

    foreach (BEBehaviorFuelBed bed in Beds(hearth))
      bed.Consume(bed.Units);
    FurnaceClock.Jump(hearth, Step);
    Assert.Equal(FurnaceState.Idle, hearth.State);
  }

  /// <summary>After burning out and going cold, a refilled bed stays Idle until a flame is held to it, at any fill.</summary>
  // Fails when ExtinguishResidue leaves the lit flag set.
  [Fact]
  public void A_burnt_out_cold_furnace_lights_again_only_from_a_flame() {
    BlockEntityHeatingFurnace hearth = Lit();
    BurnOut(hearth);
    ReflectionHelpers.SetProperty(hearth, "_internalTemp", 20f);

    foreach (BEBehaviorFuelBed bed in Beds(hearth))
      Charge(hearth, bed, bed.Free);
    FurnaceClock.Jump(hearth, Step);
    Assert.Equal(FurnaceState.Idle, hearth.State);

    Assert.True(hearth.TryIgnite());
    FurnaceClock.Jump(hearth, Step);
    Assert.NotEqual(FurnaceState.Idle, hearth.State);
  }

  private static float ChamberC(BlockEntityHeatingFurnace hearth) =>
    hearth.InternalTemperature;

  private static void BurnOut(BlockEntityHeatingFurnace hearth) {
    FireboxTickTests.SpendBeds(hearth);
    FurnaceClock.Jump(hearth, Step);
    Assert.Equal(FurnaceState.Idle, hearth.State);
  }

  /// <summary>A chamber burnt out at about 900 C falls by the firebox cooling rate a game hour and is ambient within two.</summary>
  // Fails when Shutdown writes 20 C again, or the cooling pass is gated off.
  [Fact]
  public void A_spent_chamber_cools_at_the_firebox_rate() {
    BlockEntityHeatingFurnace hearth = Lit();
    Burn(hearth, 1);
    ReflectionHelpers.SetProperty(hearth, "_internalTemp", 900f);
    FireboxTickTests.SpendBeds(hearth);
    while (hearth.State != FurnaceState.Idle)
      FurnaceClock.Jump(hearth, Step);
    float spent = ChamberC(hearth);
    Assert.InRange(spent, 800f, 1400f);

    Burn(hearth, 0.5);
    Assert.Equal(
      spent - IiexValues.FireboxCoolRatePerHour * 0.5f,
      ChamberC(hearth),
      0
    );

    Burn(hearth, 2);
    Assert.Equal(20f, ChamberC(hearth), 1);
  }

  /// <summary>A bed charged while the chamber still holds 1000 C catches at 1000 C; one charged at the catch heat starts from the ignition heat.</summary>
  // Fails when the catch writes IgnitionTemp outright (the 1000 C case), or keeps the heat left under it (the catch-heat case).
  [Theory]
  [InlineData(false, 1000f)]
  [InlineData(true, 900f)]
  public void A_relight_starts_from_the_hotter_of_the_heat_left_and_the_ignition_heat(
    bool atCatchHeat,
    float expected
  ) {
    float left = atCatchHeat ? FireboxTickTests.CatchHeat : 1000f;
    float rise = IiexValues.FireboxHeatRatePerHour * (float)Step;

    BlockEntityHeatingFurnace hearth = Lit();
    BurnOut(hearth);
    ReflectionHelpers.SetProperty(hearth, "_internalTemp", left);
    foreach (BEBehaviorFuelBed bed in Beds(hearth))
      Charge(hearth, bed, bed.Free);
    FurnaceClock.Jump(hearth, Step);
    Assert.NotEqual(FurnaceState.Idle, hearth.State);
    Assert.InRange(ChamberC(hearth), expected - 1f, expected + rise);
  }

  /// <summary>A burnt-out hearth still over ambient names it out and cooling in the block info.</summary>
  // Fails when the Idle block info drops the out-and-cooling line or prints the lit furnace's temperature line.
  [Fact]
  public void A_burnt_out_hearth_reads_its_falling_heat_in_the_block_info() {
    BlockEntityHeatingFurnace hearth = Lit();
    BurnOut(hearth);
    Assert.True(ChamberC(hearth) > 20f);
    hearth.Api.World.ElapsedMilliseconds.Returns(10000L);

    var sb = new StringBuilder();
    hearth.GetBlockInfo(null!, sb);

    Assert.Contains("iiex:bf-info-cooling", sb.ToString());
    Assert.DoesNotContain("iiex:bf-info-temp", sb.ToString());
  }
}
