using System.Linq;
using System.Reflection;
using System.Text;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using NSubstitute;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// A coke oven gone out keeps its heat and falls toward ambient over game time, its part-baked
/// chambers baking on while it stays over their line, and a relight starts from the heat left.
/// </summary>
[Collection(FurnaceConfigCollection.Name)]
public class FurnaceCoolingTests {
  #region Harness

  private static readonly BlockPos Anchor = new(0, 16, 0);

  private const string Bituminous = "game:ore-bituminouscoal";

  /// <summary>An oven with every chamber cell charged, out at <paramref name="chamberC"/>.</summary>
  private static (BlockEntityCokeOven Oven, StructureRig Rig) OutAt(
    float chamberC,
    int unitsPerCell = 0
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
    CloseCokeOven(rig);
    rig.Complete();
    rig.World.RegisterItem("game:coke");
    LoadColumns(oven, unitsPerCell, Bituminous);
    ReflectionHelpers.SetProperty(oven, "_internalTemp", chamberC);
    return (oven, rig);
  }

  private static float ChamberC(BlockEntityCokeOven oven) =>
    oven.InternalTemperature;

  private static void SetBaked(
    BlockEntityCokeOven oven,
    params float[] hours
  ) => ReflectionHelpers.SetField(oven, "_baked", hours);

  private static int FullColumn =>
    IiexValues.ChargeItemsPerBand * ChargeColumn.BandsPerBlock;

  /// <summary>A charge that leaves the oven short of full, so a flame does not light it.</summary>
  private static int HalfColumn => FullColumn / 2;

  #endregion

  #region Cooling

  /// <summary>An oven out at 1000 C reads 880 C one game hour later and ambient by nine.</summary>
  // Fails when the retort's CoolRatePerHour is removed (the base 480 C an hour reads 520 C).
  [Fact]
  public void An_oven_out_at_1000_C_falls_120_C_a_game_hour_to_ambient() {
    (BlockEntityCokeOven oven, _) = OutAt(1000f);
    Assert.Equal(FurnaceState.Idle, oven.State);

    FurnaceClock.RunHours(oven, 1);
    Assert.Equal(880f, ChamberC(oven), 1);

    FurnaceClock.RunHours(oven, 8);
    Assert.Equal(20f, ChamberC(oven), 1);
    Assert.Equal(FurnaceState.Idle, oven.State);
  }

  /// <summary>An oven put out by drawing a chamber keeps the heat it had when it went out.</summary>
  // Fails when Shutdown writes 20 C again.
  [Fact]
  public void An_oven_put_out_by_drawing_a_chamber_keeps_its_heat() {
    (BlockEntityCokeOven oven, _) = OutAt(0f, FullColumn);
    Assert.True(oven.TryIgnite());
    FurnaceClock.RunHours(oven, FurnaceClock.Second);
    Assert.Equal(FurnaceState.Firing, oven.State);
    ReflectionHelpers.SetProperty(oven, "_internalTemp", 1000f);

    foreach (BlockPos cell in oven.Chambers.Single()) {
      Vec3i local = oven.LocalOf(cell);
      ChargeColumn? column = oven.ChargeColumnAt(local.X, local.Z);
      column?.Take(column.TotalUnits);
    }
    for (
      int i = 0;
      i < FurnaceClock.Seconds(3) && oven.State != FurnaceState.Idle;
      i++
    ) {
      FurnaceClock.RunHours(oven, FurnaceClock.Second);
    }

    Assert.Equal(FurnaceState.Idle, oven.State);
    Assert.True(ChamberC(oven) > 500f, $"{ChamberC(oven)} C after going out");
  }

  /// <summary>An out oven with a wall cell broken still cools.</summary>
  // Fails when the gate drops its warm clause: the tick returns at once on an incomplete idle oven.
  [Fact]
  public void An_out_oven_with_a_wall_broken_still_cools() {
    (BlockEntityCokeOven oven, StructureRig rig) = OutAt(1000f);
    BlockPos brick = rig
      .Cells.First(c =>
        !c.Pos.Equals(oven.Pos)
        && !oven.ChargeableCells.Contains(c.Pos)
        && rig.World.GetBlock(c.Pos).Id != 0
        && rig.World.Accessor.GetBlockEntity(c.Pos) == null
      )
      .Pos;
    rig.World.Accessor.SetBlock(0, brick);
    rig.World.AdvanceBlockEntityTime(3000);
    Assert.False(oven.StructureComplete);

    FurnaceClock.RunHours(oven, 1);

    Assert.Equal(880f, ChamberC(oven), 1);
  }

  /// <summary>A lit chamber hotter than its process temperature falls toward it at its cooling rate and stops there.</summary>
  // Fails when the lit fall runs twice the span (880 C).
  [Theory]
  [InlineData(500f, 940f)]
  [InlineData(990f, 990f)]
  public void A_lit_chamber_falls_toward_a_lower_process_temperature(
    float target,
    float after
  ) {
    (BlockEntityCokeOven oven, _) = OutAt(1000f);

    ReflectionHelpers.Invoke(oven, "ApplyProcessTemperature", target, 0.5f);

    Assert.Equal(after, ChamberC(oven), 1);
  }

  /// <summary>A chamber colder than the air around it reads the ambient after an hour out.</summary>
  // Fails when OutTemperature drops its Math.Max: the cooling law leaves the chamber at -10 C.
  [Fact]
  public void A_chamber_under_ambient_reads_ambient_after_an_hour_out() {
    (BlockEntityCokeOven oven, _) = OutAt(-10f);
    ReflectionHelpers.SetProperty(oven, "_ambientTemp", 5f);

    Assert.Equal(
      5f,
      (float)ReflectionHelpers.Invoke(oven, "OutTemperature", 1f)!
    );
  }

  #endregion

  #region Light

  /// <summary>A full oven at 20 C stays unlit however long it stands.</summary>
  // Fails when the retort's TryIgniteCharge drops its CatchTemp gate: the cold oven lights itself.
  [Fact]
  public void A_cold_full_oven_never_lights_itself() {
    (BlockEntityCokeOven oven, _) = OutAt(20f, FullColumn);

    FurnaceClock.RunHours(oven, 2);

    Assert.Equal(FurnaceState.Idle, oven.State);
    Assert.Equal(20f, ChamberC(oven), 1);
  }

  /// <summary>A flame held to a cold full oven lights it from the ignition heat.</summary>
  // Fails when TryIgnite writes nothing: the oven stays Idle, or the chamber is not raised to IgnitionTemp.
  [Fact]
  public void A_flame_lights_a_cold_full_oven_from_the_ignition_heat() {
    (BlockEntityCokeOven oven, _) = OutAt(20f, FullColumn);
    Assert.True(oven.CanIgnite);

    Assert.True(oven.TryIgnite());

    Assert.Equal(FurnaceState.Firing, oven.State);
    Assert.Equal(900f, ChamberC(oven), 1);
    Assert.False(oven.CanIgnite);
  }

  /// <summary>A flame does not light an oven whose chamber stands short of full.</summary>
  // Fails when CanIgnite drops the full-charge check: a short charge lights.
  [Fact]
  public void A_flame_does_not_light_a_short_charge() {
    (BlockEntityCokeOven oven, _) = OutAt(20f, HalfColumn);

    Assert.False(oven.CanIgnite);
    Assert.False(oven.TryIgnite());
    Assert.Equal(FurnaceState.Idle, oven.State);
  }

  /// <summary>An oven lit again at 1100 C catches from its heat and starts from 1100 C.</summary>
  // Fails when the stored ignition writes IgnitionTemp outright (the case reads 900 C), or the hot catch is removed (it stays Idle).
  [Fact]
  public void A_charge_laid_in_a_hot_oven_catches_and_keeps_the_heat_left() {
    (BlockEntityCokeOven oven, _) = OutAt(1100f, FullColumn);

    FurnaceClock.RunHours(oven, FurnaceClock.Second);

    Assert.Equal(FurnaceState.Firing, oven.State);
    float step = (float)FurnaceClock.Second;
    Assert.InRange(
      ChamberC(oven),
      1100f - IiexValues.RetortCoolRatePerHour * step - 1f,
      1100f + IiexValues.FireboxHeatRatePerHour * step + 1f
    );
  }

  #endregion

  #region Bake

  /// <summary>An out oven's baking chamber gains bake hours while the chamber is at or over 400 C, and holds under it.</summary>
  // Fails when the out bake is gated off (WorksWhileOut false), or runs under the line.
  [Theory]
  [InlineData(1000f, true)]
  [InlineData(300f, false)]
  public void An_out_oven_bakes_on_only_while_over_its_line(
    float chamberC,
    bool gains
  ) {
    using var pinned = FurnaceClock.PinMeltSpeed();
    (BlockEntityCokeOven oven, _) = OutAt(chamberC, HalfColumn);
    SetBaked(oven, 2f);

    FurnaceClock.RunHours(oven, 0.5);

    float gained = oven.BakedHours(0) - 2f;
    if (gains)
      Assert.InRange(gained, 0.4f, 0.51f);
    else
      Assert.Equal(0f, gained);
  }

  /// <summary>A chamber with no bake clock gains none from a spent fire.</summary>
  // Fails when the out bake ignores a zero clock: the chamber starts baking out of a fire.
  [Fact]
  public void An_out_chamber_at_no_clock_never_starts_a_bake() {
    using var pinned = FurnaceClock.PinMeltSpeed();
    (BlockEntityCokeOven oven, _) = OutAt(1000f, HalfColumn);
    SetBaked(oven, 0f);

    FurnaceClock.RunHours(oven, 0.5);

    Assert.Equal(0f, oven.BakedHours(0));
  }

  #endregion

  #region Info

  /// <summary>An out oven with a part-baked chamber prints that chamber's progress in its block info.</summary>
  // Fails when the Idle info drops the chamber lines: the baking chamber is not shown.
  [Fact]
  public void An_out_oven_with_a_part_baked_chamber_shows_it_in_the_block_info() {
    (BlockEntityCokeOven oven, _) = OutAt(1000f, HalfColumn);
    SetBaked(oven, 2f);
    oven.Api.World.ElapsedMilliseconds.Returns(10000L);

    var sb = new StringBuilder();
    oven.GetBlockInfo(null!, sb);

    Assert.Contains("iiex:cokeoven-chamber-", sb.ToString());
  }

  /// <summary>An out oven with no bake clock prints no chamber line.</summary>
  // Fails when the Idle info prints the chamber lines whatever the clocks read.
  [Fact]
  public void An_out_oven_at_no_clock_prints_no_chamber_line() {
    (BlockEntityCokeOven oven, _) = OutAt(1000f, HalfColumn);
    SetBaked(oven, 0f);
    oven.Api.World.ElapsedMilliseconds.Returns(10000L);

    var sb = new StringBuilder();
    oven.GetBlockInfo(null!, sb);

    Assert.DoesNotContain("iiex:cokeoven-chamber-", sb.ToString());
  }

  /// <summary>An out chamber a degree over a cold biome's ambient still names it out and cooling.</summary>
  // Fails when the Idle Internal Temp line is gated on a literal 20 C instead of the ambient.
  [Fact]
  public void An_out_oven_in_a_cold_biome_prints_its_falling_heat() {
    (BlockEntityCokeOven oven, _) = OutAt(10f);
    ReflectionHelpers.SetProperty(oven, "_ambientTemp", 2f);
    oven.Api.World.ElapsedMilliseconds.Returns(10000L);

    var sb = new StringBuilder();
    oven.GetBlockInfo(null!, sb);

    Assert.Contains("iiex:bf-info-cooling", sb.ToString());
    Assert.DoesNotContain("iiex:bf-info-temp", sb.ToString());
  }

  #endregion

  #region Reload

  /// <summary>A furnace that is warm with its walls gone starts its production tick when it loads.</summary>
  // Fails when AutoStartProduction reads StructureComplete alone: a warm broken furnace holds its heat after a reload.
  [Theory]
  [InlineData(1000f, true)]
  [InlineData(20f, false)]
  public void A_warm_broken_oven_starts_ticking_on_load(
    float chamberC,
    bool starts
  ) {
    (BlockEntityCokeOven oven, StructureRig rig) = OutAt(chamberC);
    BlockPos brick = rig
      .Cells.First(c =>
        !c.Pos.Equals(oven.Pos)
        && !oven.ChargeableCells.Contains(c.Pos)
        && rig.World.GetBlock(c.Pos).Id != 0
        && rig.World.Accessor.GetBlockEntity(c.Pos) == null
      )
      .Pos;
    rig.World.Accessor.SetBlock(0, brick);
    rig.World.AdvanceBlockEntityTime(3000);
    Assert.False(oven.StructureComplete);

    bool autoStarts = (bool)
      typeof(BlockEntityFurnaceCore)
        .GetProperty(
          "AutoStartProduction",
          BindingFlags.Instance | BindingFlags.NonPublic
        )!
        .GetValue(oven)!;

    Assert.Equal(starts, autoStarts);
  }

  #endregion
}
