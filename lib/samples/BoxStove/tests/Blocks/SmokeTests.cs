using System.Linq;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace BoxStove.Tests;

/// <summary>The stove on its pipe run: what the run takes, and what puts the fire out.</summary>
public class SmokeTests : LoadedTest {
  // Fails when a refused stove burns on, or goes out at once.
  [Fact]
  public void A_shut_pipe_puts_the_fire_out_ten_seconds_after_it_is_full() {
    Scene scene = new Scene(World).Piped().Shut().Fuelled(8).Lit();

    int full = 0;
    while (!(scene.Run.State?.Pressure >= 0.99f) && full++ < 120)
      scene.Seconds(1);
    scene.Seconds(8);
    Assert.True(scene.Stove.Lit);

    scene.Seconds(4);
    Assert.False(scene.Stove.Lit);
    Assert.True(scene.Stove.CanLight);
  }

  // Fails when the bare collar shows no smoke, or the stove shows it under a pipe.
  [Fact]
  public void The_bare_collar_alone_shows_its_smoke() {
    Scene scene = new Scene(World).Piped().Shut().Fuelled(8).Lit();
    int before = Wisps();
    scene.Seconds(3);
    Assert.Equal(before, Wisps());

    World.Accessor.SetBlock(0, Scene.Above(2));
    World.Accessor.SetBlock(0, Scene.Above(1));
    scene.Seconds(1);
    before = Wisps();
    scene.Seconds(3);
    Assert.True(Wisps() > before);
  }

  private int Wisps() =>
    World
      .World.ReceivedCalls()
      .Count(c => c.GetMethodInfo().Name == "SpawnParticles");

  // Fails when a stone on the collar is taken for an opening.
  [Fact]
  public void A_blocked_collar_puts_the_fire_out() {
    Scene scene = new Scene(World).Shut(0).Fuelled(8).Lit();

    scene.Seconds(60);

    Assert.False(scene.Stove.Lit);
  }

  // Fails when the smoke enters a run of water.
  [Fact]
  public void Water_in_the_pipe_puts_the_fire_out_after_ten_seconds() {
    Scene scene = new Scene(World).Piped().Shut().Fuelled(8);
    Assert.True(
      scene.Run.ProduceLiquidMeasured(5f, 20f, 1f, World.Accessor) > 0f
    );
    scene.Lit();

    scene.Seconds(9);
    Assert.True(scene.Stove.Lit);

    scene.Seconds(2);
    Assert.False(scene.Stove.Lit);
    Assert.Equal("Water", scene.Run.State!.MediumType);
  }

  // Fails when the seconds choked are carried into the next fire.
  [Fact]
  public void A_flame_gives_ten_seconds_more_and_an_opened_pipe_the_rest() {
    Scene scene = new Scene(World).Piped().Shut().Fuelled(8).Lit();
    scene.Seconds(120);
    Assert.False(scene.Stove.Lit);

    scene.Lit().Seconds(8);
    Assert.True(scene.Stove.Lit);
    scene.Seconds(4);
    Assert.False(scene.Stove.Lit);

    World.Accessor.SetBlock(0, Scene.Above(3));
    scene.Seconds(10);
    scene.Lit().Seconds(60);

    Assert.True(scene.Stove.Lit);
  }

  // Fails when the swap puts a new block in the cell in place of exchanging it.
  [Fact]
  public void Lighting_and_going_out_keep_the_entity_the_fuel_and_the_node() {
    Scene scene = new Scene(World, BlockFacing.EAST).Piped().Fuelled(3);
    BlockEntityBoxStove stove = scene.Stove;
    PipeNetwork run = scene.Run;
    Assert.Equal("boxstove:stove-cold-west", scene.CodeAt(Scene.Pos));

    scene.Lit();
    Assert.Equal("boxstove:stove-lit-west", scene.CodeAt(Scene.Pos));
    Assert.Same(stove, scene.Stove);
    Assert.Same(run, scene.Run);
    Assert.Equal(1.8f, stove.FuelHours, 0.01f);

    scene.Shut().Seconds(120);
    Assert.Equal("boxstove:stove-cold-west", scene.CodeAt(Scene.Pos));
    Assert.Same(stove, scene.Stove);
    Assert.Same(World.NetworkAt(Scene.Above(1)), scene.Run);
    Assert.True(stove.CanLight);
  }

  // The side is the way the player looks. Fails when the door faces away, or the collar is not a connector.
  [Theory]
  [InlineData("north", "south")]
  [InlineData("east", "west")]
  [InlineData("south", "north")]
  [InlineData("west", "east")]
  public void The_door_faces_the_player_and_the_pipe_meets_the_collar(
    string front,
    string side
  ) {
    Scene scene = new Scene(World, BlockFacing.FromCode(front)).Piped(1);

    Assert.Equal($"boxstove:stove-cold-{side}", scene.CodeAt(Scene.Pos));
    Assert.Equal(
      "boxstove:pipe-boxstove_sheet-straight-ud",
      scene.CodeAt(Scene.Above(1))
    );
    Assert.Same(World.NetworkAt(Scene.Above(1)), scene.Run);
  }

  // Fails when the collar is not a connector.
  [Fact]
  public void A_bend_on_the_collar_leads_the_smoke_aside() {
    Scene scene = new Scene(World);
    scene.Place("boxstove:pipe-boxstove_sheet-bend-nw", Scene.Above(1));

    Assert.Contains("-bend-d", scene.CodeAt(Scene.Above(1)));
    Assert.Same(World.NetworkAt(Scene.Above(1)), scene.Run);
  }

  // Fails when the tier is registered with other ratings.
  [Fact]
  public void The_stovepipe_has_the_ratings_of_its_tier() {
    Scene scene = new Scene(World).Piped(1);
    var pipe = Assert.IsType<BlockPipe>(
      World.Accessor.GetBlock(Scene.Above(1))
    );

    Assert.Equal(1.2f, pipe.BurstPressure);
    Assert.Equal(20f, pipe.MaxThroughput);
    Assert.Equal("lapped", pipe.JointFamily);
  }
}
