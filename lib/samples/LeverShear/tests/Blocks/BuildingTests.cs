using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using Xunit;

namespace LeverShear.Tests;

/// <summary>The shear built stage by stage, and what a break of it gives back.</summary>
public class BuildingTests : LoadedTest {
  // Fails when two stages of the blocktype trade places or a bill changes its quantity.
  [Fact]
  public void The_stages_are_paid_in_order() {
    var scene = new Scene(World);
    Assert.Equal(0, scene.Construction.CurrentCompletedStage);

    for (int i = 0; i < Scene.Stages.Length; i++) {
      Assert.False(scene.Shear.IsBuilt);
      scene.Pay(Scene.Stages[i]);
      Assert.Equal(i + 1, scene.Construction.CurrentCompletedStage);
      Assert.Null(scene.Player.Hotbar[1].Itemstack);
    }
    Assert.True(scene.Shear.IsBuilt);
  }

  // Fails when a stage's bill is not given back, or the placed block itself is not.
  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  [InlineData(2)]
  [InlineData(3)]
  [InlineData(4)]
  public void A_break_gives_back_the_shear_and_what_was_paid(int stages) {
    var scene = new Scene(World);
    var expected = new Dictionary<string, int> { ["levershear:shear-n"] = 1 };
    foreach (Scene.Stage stage in Scene.Stages.Take(stages)) {
      scene.Pay(stage);
      expected[stage.Code] =
        expected.GetValueOrDefault(stage.Code) + stage.Quantity;
    }

    World.Accessor.BreakBlock(Scene.Pos, scene.Player.Player);

    Assert.Equal(
      expected.Select(p => $"{p.Key} {p.Value}").Order(),
      scene.Dropped()
    );
  }

  // Fails when OnBlockBroken drops no piece.
  [Fact]
  public void A_break_gives_back_the_plate_in_the_jaw() {
    var scene = new Scene(World).Built();
    Assert.True(
      scene.Player.Interact(
        Scene.Pos,
        scene.Stack("game:metalplate-copper", 1)
      )
    );
    Assert.Null(scene.Player.ActiveSlot.Itemstack);

    World.Accessor.BreakBlock(Scene.Pos, scene.Player.Player);

    Assert.Contains("game:metalplate-copper 1", scene.Dropped());
  }
}
