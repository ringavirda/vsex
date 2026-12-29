using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Networks;
using ExpandedLib.Rendering;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>Block light follows hot metal in six steps with a hysteresis, and a replay redraws a pile once at its end;
/// each test logs the relights it counted by caller.</summary>
public class GlowStepTests(ITestOutputHelper output) {
  private const string Pig = "iiex:metalchunk-pigiron";

  private static int Relights(IBlockAccessor accessor, BlockPos pos) =>
    accessor
      .ReceivedCalls()
      .Count(c =>
        c.GetMethodInfo().Name == nameof(IBlockAccessor.ExchangeBlock)
        && c.GetArguments()[1] is BlockPos at
        && at.Equals(pos)
      );

  private static (
    CupolaRig Rig,
    ChargeColumn Column,
    BlockEntityChargePile Pile
  ) OnePile() {
    var rig = new CupolaRig(charge: -1);
    ChargeColumn column = rig.Furnace.ShaftColumns.Values.Single();
    column.Push(Pig, rig.Furnace.ChargeUnitsPerBlock, 300f, default);
    rig.Furnace.SyncChargeBlocks();
    BlockEntityChargePile pile = Enumerable
      .Range(0, rig.Furnace.ChimneyTopY)
      .Select(y => rig.PileAtLocal(0, y, 0))
      .First(p => p != null)!;
    pile.OnColumnChanged();
    rig.World.Accessor.ClearReceivedCalls();
    return (rig, column, pile);
  }

  private static void Heat(
    CupolaRig rig,
    ChargeColumn column,
    BlockEntityChargePile pile,
    float temp
  ) {
    column.Take(column.TotalUnits);
    column.Push(Pig, rig.Furnace.ChargeUnitsPerBlock, temp, default);
    pile.OnColumnChanged();
  }

  [Theory]
  [InlineData(499f, 0)]
  [InlineData(500f, 4)]
  [InlineData(619f, 4)]
  [InlineData(620f, 8)]
  [InlineData(1100f, 24)]
  [InlineData(1700f, 24)]
  public void The_glow_rises_by_a_step_each_120_degrees_from_500(
    float temp,
    int level
  ) {
    Assert.Equal(level, HeatGlow.Light(temp));
  }

  // Fails when a falling glow leaves its step at the step's own start (mutant: HysteresisC 0).
  [Theory]
  [InlineData(8, 601f, 8)]
  [InlineData(8, 599f, 4)]
  [InlineData(24, 1081f, 24)]
  [InlineData(4, 481f, 4)]
  [InlineData(4, 479f, 0)]
  public void A_falling_glow_holds_its_step_20_degrees_under_its_start(
    int lit,
    float temp,
    int level
  ) {
    Assert.Equal(level, HeatGlow.Light(temp, (byte)lit));
  }

  // Fails when the hysteresis is removed (mutant: HysteresisC 0): the pile relights on each tick across 620 C.
  [Fact]
  public void A_peak_oscillating_across_one_boundary_relights_once() {
    var (rig, column, pile) = OnePile();
    Heat(rig, column, pile, 625f);

    for (int tick = 0; tick < 20; tick++)
      Heat(rig, column, pile, tick % 2 == 0 ? 612f : 628f);

    int relights = Relights(rig.World.Accessor, pile.Pos);
    output.WriteLine(
      $"charge pile, 20 ticks across 620 C: {relights} relights"
    );
    Assert.Equal(1, relights);
  }

  // Fails when the glow follows each 30 C (mutant: HeatGlow.Light returns MoltenMetal.GlowLevel(temperature)).
  [Fact]
  public void Heating_from_500_to_1300_relights_at_most_seven_times() {
    var (rig, column, pile) = OnePile();

    for (float temp = 490f; temp <= 1300f; temp += 5f)
      Heat(rig, column, pile, temp);

    int relights = Relights(rig.World.Accessor, pile.Pos);
    output.WriteLine($"charge pile, 490 to 1300 C: {relights} relights");
    Assert.InRange(relights, 1, 7);
  }

  // One real second as the game runs it: the network listener fires every 200 ms and the block-entity listeners run
  // between the fires.
  private static void Second(BlastPlant plant) {
    TestWorld world = plant.Furnace.World;
    HashSet<long> ids = world.TickListenerIds();
    for (int fire = 0; fire < 5; fire++) {
      world.Networks.ListenerTick(
        world.Accessor,
        BlockNetworkModSystem.ListenerIntervalMs / 1000f
      );
      world.AdvanceBlockEntityTime(
        BlockNetworkModSystem.ListenerIntervalMs,
        ids
      );
    }
  }

  private static BlastPlant LitPlant() {
    var plant = new BlastPlant(wheel: true, charge: 640);
    plant.Furnace.PressuriseBlast().CutBlast();
    for (int i = 0; i < 30; i++)
      Second(plant);
    plant.Furnace.BlowIn();
    for (int i = 0; i < 30; i++)
      Second(plant);
    return plant;
  }

  // Fails when the replay redraws at each step (mutant: the Replaying test out of SyncChargeBlocks),
  // or when a lit pile's replay relight is lost. A window the replay places lights as it is placed, so it counts none.
  [Fact]
  public void A_ten_hour_replay_relights_each_pile_once() {
    var plant = LitPlant();
    TestWorld world = plant.Furnace.World;
    var piles = plant
      .Furnace.Core.ChargeableCells.Where(p =>
        world.GetBlockEntity(p) is BlockEntityChargePile
      )
      .ToList();
    world.Accessor.ClearReceivedCalls();

    world.AdvanceHours(10.0);
    Second(plant);

    var windows = plant.Furnace.Core.PoolCells.ToList();
    var windowCounts = windows
      .Select(p => Relights(world.Accessor, p))
      .ToList();
    var counts = piles.Select(p => Relights(world.Accessor, p)).ToList();
    output.WriteLine(
      $"blast furnace piles, 10 h replay: {counts.Count} piles, relights per pile {string.Join(",", counts)}"
    );
    output.WriteLine(
      $"blast furnace pool windows, 10 h replay: {windows.Count} cells, relights per window {string.Join(",", windowCounts)}"
    );
    string seen =
      $"piles {string.Join(",", counts)}; windows {string.Join(",", windowCounts)}";
    Assert.NotEmpty(piles);
    Assert.True(counts.All(n => n <= 1), seen);
    Assert.True(counts.Contains(1), seen);
    Assert.True(windowCounts.All(n => n <= 1), seen);
  }
}
