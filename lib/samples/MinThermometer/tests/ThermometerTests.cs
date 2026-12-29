using System.Text;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace MinThermometer.Tests;

/// <summary>A thermometer of the shipped block on a loaded game, under a climate the test sets.</summary>
public class ThermometerTests {
  private static readonly BlockPos Pos = new(0, 4, 0);

  private static TestWorld Hung(float celsius) {
    var world = new TestWorld();
    world.LoadAsGame([RepoPaths.Mod("minthermometer")]);
    Weather(world, celsius);
    Block block = world.World.GetBlock(
      new AssetLocation("minthermometer:thermometer-north")
    )!;
    var entity = new BlockEntityMinThermometer { Pos = Pos, Block = block };
    world.Place(Pos, block, entity);
    world.Initialize(entity);
    return world;
  }

  private static void Weather(TestWorld world, float celsius) =>
    world
      .Accessor.GetClimateAt(Pos)
      .Returns(new ClimateCondition { Temperature = celsius });

  private static void AnHourOf(TestWorld world, float celsius) {
    Weather(world, celsius);
    world.AdvanceHours(1);
    world.FireBlockEntityTicks();
  }

  // Lang is taken here: a game load puts the key-echoing stub back.
  private static string Info(TestWorld world) {
    using var english = RealLang.Use("en");
    var text = new StringBuilder();
    world.GetBlockEntity(Pos)!.GetBlockInfo(world.Player().Player, text);
    return text.ToString().ReplaceLineEndings("\n");
  }

  [Fact]
  // Fails when a warmer read replaces the lowest, or a colder one does not.
  public void The_lowest_falls_and_never_rises() {
    using TestWorld world = Hung(4);
    AnHourOf(world, -2);
    AnHourOf(world, 10);
    world.AdvanceHours(5.5);

    Assert.Equal(
      "Now 10 °C\nLowest 2 °C below zero, 6 hours ago\n",
      Info(world)
    );
  }

  [Fact]
  // Fails when a tick reads again within the hour already read.
  public void It_reads_once_a_game_hour() {
    using TestWorld world = Hung(4);
    world.FireBlockEntityTicks();
    Weather(world, -2);
    world.FireBlockEntityTicks();

    Assert.Contains("Lowest 4 °C, 0 hours ago", Info(world));
  }

  [Fact]
  // Fails when a right-click through the block's behaviors leaves the lowest.
  public void A_right_click_sets_the_lowest_to_now() {
    using TestWorld world = Hung(-2);
    AnHourOf(world, 10);

    Assert.True(world.Player().Interact(Pos));

    Assert.Contains("Lowest 10 °C, 0 hours ago", Info(world));
  }

  [Fact]
  // Fails when the lowest or its hour is not saved.
  public void A_reload_keeps_the_lowest_and_its_hour() {
    using TestWorld world = Hung(4);
    AnHourOf(world, -2);
    Weather(world, 10);
    world.AdvanceHours(3);
    world.Reload(Pos);

    Assert.Contains("Lowest 2 °C below zero, 3 hours ago", Info(world));
  }

  [Fact]
  // Fails when a client reads the climate or sets the lowest on its own.
  public void A_client_leaves_the_lowest_to_the_server() {
    using TestWorld world = Hung(-2);
    world.Api.Side.Returns(EnumAppSide.Client);
    world.World.Side.Returns(EnumAppSide.Client);
    Weather(world, -5);
    world.AdvanceHours(1);
    world.Reload(Pos);
    world.FireBlockEntityTicks();
    world.Player().Interact(Pos);

    Assert.Contains("Lowest 2 °C below zero, 1 hour ago", Info(world));
  }
}
