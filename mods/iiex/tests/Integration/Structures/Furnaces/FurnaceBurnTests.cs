using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A survival player on a pile holding charge at 400 C or more, or over a lit shaft's open top, burns as on
/// vanilla's coal pile.</summary>
public class FurnaceBurnTests {
  private const string Coke = "game:coke";

  private static (CupolaRig Rig, BlockPos Cell, TestPlayer Player) Stand(
    float temp,
    EnumGameMode mode = EnumGameMode.Survival
  ) {
    var rig = new CupolaRig(charge: -1);
    rig.Furnace.ShaftColumns.Values.Single()
      .Push(Coke, rig.Furnace.ChargeUnitsPerBlock, temp, default);
    rig.Furnace.SyncChargeBlocks();
    BlockEntityChargePile pile = Enumerable
      .Range(0, rig.Furnace.ChimneyTopY)
      .Select(y => rig.PileAtLocal(0, y, 0))
      .First(p => p != null)!;
    TestPlayer player = rig.World.Player("stander");
    player.GameMode = mode;
    player.Entity.Alive.Returns(true);
    player.Entity.Pos.SetPos(
      pile.Pos.X + 0.5,
      pile.Pos.Y + 0.5,
      pile.Pos.Z + 0.5
    );
    rig.World.Api.World.AllOnlinePlayers.Returns([player.ServerPlayer!]);
    return (rig, pile.Pos, player);
  }

  private sealed class Bare : BlockEntity;

  private static void Tick(CupolaRig rig) =>
    rig.World.Tick(1, rig.World.TickListenerIds());

  private static int Burns(TestPlayer player) =>
    player
      .Entity.ReceivedCalls()
      .Count(c =>
        c.GetMethodInfo().Name == nameof(player.Entity.ReceiveDamage)
      );

  // Fails when the line is dropped or moved (mutant: CokeOvenLightC compared as > 400 or as 410).
  [Theory]
  [InlineData(400f, 1)]
  [InlineData(390f, 0)]
  public void A_pile_burns_a_player_standing_on_it_from_400_C(
    float temp,
    int burns
  ) {
    var (rig, _, player) = Stand(temp);

    Tick(rig);

    Assert.Equal(burns, Burns(player));
  }

  // Fails when the creative guard is removed from BurnStandingPlayers.
  [Fact]
  public void A_creative_player_standing_on_a_hot_pile_is_not_burned() {
    var (rig, _, player) = Stand(900f, EnumGameMode.Creative);

    Tick(rig);

    Assert.Equal(0, Burns(player));
  }

  // Fails when the burn reads the column alone (mutant: the BlockEntityChargePile test out of StandsOnHotPile): the cell
  // of a hot column with no pile standing in it burns nobody.
  [Fact]
  public void A_player_in_a_hot_columns_cell_with_no_pile_standing_is_not_burned() {
    var (rig, cell, player) = Stand(900f);
    rig.World.Place(cell, new Block { BlockId = 0 }, new Bare());

    Tick(rig);

    Assert.Equal(0, Burns(player));
  }

  // Fails when the second between burns is dropped (mutant: the interval test out of FurnaceBurn.Apply).
  [Fact]
  public void A_player_is_burned_once_a_second_not_each_tick() {
    var (rig, _, player) = Stand(900f);

    Tick(rig);
    Tick(rig);

    Assert.Equal(1, Burns(player));
  }

  private static BlastPlant LitPlant() {
    var plant = new BlastPlant(wheel: true, charge: 640);
    plant.Furnace.PressuriseBlast().CutBlast();
    Live(plant, 30);
    plant.Furnace.BlowIn();
    Live(plant, 30);
    return plant;
  }

  // The world's clock moves with the listeners, as on the server: the furnace reads the blower's offers over it.
  private static void Live(BlastPlant plant, int seconds) {
    TestWorld world = plant.Furnace.World;
    var ids = world.TickListenerIds();
    for (int fire = 0; fire < 5 * seconds; fire++) {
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

  private static int BurnsAt(BlastPlant plant, int x, int y, int z) {
    TestWorld world = plant.Furnace.World;
    TestPlayer player = world.Player("topper");
    player.Entity.Alive.Returns(true);
    BlockPos cell = plant.Furnace.Structure.Cell(x, y, z);
    player.Entity.Pos.SetPos(cell.X + 0.5, cell.Y + 0.1, cell.Z + 0.5);
    world.Api.World.AllOnlinePlayers.Returns([player.ServerPlayer!]);
    world.Tick(1, world.TickListenerIds());
    return Burns(player);
  }

  // Fails when the chimney top burns nobody (mutant: IsFlameCell false) or burns beside the opening (mutant: the
  // column test dropped).
  [Fact]
  public void A_player_over_the_top_of_a_lit_furnace_is_burned_and_one_beside_it_is_not() {
    BlastPlant plant = LitPlant();
    int top = plant.Furnace.Core.ChimneyTopY;

    Assert.NotEqual(FurnaceState.Idle, plant.Furnace.State);
    Assert.Equal(1, BurnsAt(plant, 0, top, 0));
    Assert.Equal(0, BurnsAt(plant, 2, top, 0));
  }

  // Fails when the flame cell ignores the furnace state (mutant: the State test dropped).
  [Fact]
  public void A_player_over_the_top_of_a_furnace_that_is_not_lit_is_not_burned() {
    var plant = new BlastPlant(wheel: true, charge: 640);

    Assert.Equal(FurnaceState.Idle, plant.Furnace.State);
    Assert.Equal(0, BurnsAt(plant, 0, plant.Furnace.Core.ChimneyTopY, 0));
  }
}
