using System.Linq;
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

  // Fails when the blocktype turns the port's face or the drawn boxes one without the other.
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void The_drawn_jaw_and_shaft_stub_stand_where_the_player_and_port_are(
    string player
  ) {
    BlockFacing front = BlockFacing.FromCode(player);
    Scene scene = new Scene(World, front).Built();

    // The jaw stops one voxel short of the front, the stand closes the back.
    Assert.Equal(1 / 16f, Gap(Scene.Pos, front, 10 / 16f), 3);
    Assert.Equal(0, Gap(Scene.Pos, front.Opposite, 10 / 16f), 3);
    // The stub reaches its face, the bearing stops two voxels short of the other.
    Assert.Equal(0, Gap(scene.Tail, scene.Port.PortFacing, 5 / 16f), 3);
    Assert.Equal(
      2 / 16f,
      Gap(scene.Tail, scene.Port.PortFacing.Opposite, 5 / 16f),
      3
    );
  }

  // Blocks between a face of the cell and the nearest selection box that starts at or above a height.
  private float Gap(BlockPos cell, BlockFacing face, float above) =>
    World
      .GetBlock(cell)
      .GetSelectionBoxes(World.Accessor, cell)
      .Where(box => box.Y1 >= above - 0.001f)
      .Min(box =>
        face.Code switch {
          "north" => box.Z1,
          "south" => 1 - box.Z2,
          "west" => box.X1,
          _ => 1 - box.X2,
        }
      );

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
      scene.Player.Interact(Scene.Pos, scene.Stack("game:metalplate-copper", 1))
    );
    scene.Hold(20, () => scene.Shear.Cuts == 1);
    Assert.Equal(1, scene.Shear.Cuts);
  }
}
