using ExpandedLib.Testing;
using Vintagestory.API.MathTools;
using Xunit;

namespace LeverShear.Tests;

/// <summary>The shear placed from each of the four sides.</summary>
public class SidesTests : LoadedTest {
  // Fails when a placement turns the jaw away from the player, or the port leaves the shaft stub.
  [Theory]
  [InlineData("north", "n", "west")]
  [InlineData("east", "e", "north")]
  [InlineData("south", "s", "east")]
  [InlineData("west", "w", "south")]
  public void The_jaw_faces_the_player_and_the_port_is_at_the_stub(
    string player,
    string side,
    string stub
  ) {
    var scene = new Scene(World, BlockFacing.FromCode(player));

    Assert.Equal(side, scene.Shear.Block.Variant["side"]);
    Assert.Equal(stub, scene.PortFace.Code);
    Assert.Equal(stub, scene.Port.PortFacing.Code);
  }

  // Fails when the port does not join the axle's network again as it loads, or the shear reads its port
  // in another cell on some side.
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void The_shear_cuts_on_after_a_reload_under_a_turning_wheel(
    string player
  ) {
    Scene scene = new Scene(World, BlockFacing.FromCode(player))
      .Built()
      .Turning();
    Assert.True(scene.Port.IsTurning);

    World.Reload(Scene.Pos);
    World.Reload(scene.Tail);
    scene.Run(1);

    Assert.True(scene.Port.IsTurning);
    Assert.True(
      scene.Player.Interact(
        Scene.Pos,
        scene.Stack("game:metalplate-copper", 1)
      )
    );
    scene.Hold(20, () => scene.Shear.Cuts == 1);
    Assert.Equal(1, scene.Shear.Cuts);
  }
}
