using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What a finished boiler leaves to the held item, and what it takes with shift held.</summary>
public class BoilerClickTests {
  private static bool Click(
    BoilerRig rig,
    TestPlayer player,
    BlockPos cell,
    string boxId
  ) =>
    rig.Block.Clicks.Run(
      rig.World.World,
      player.Player,
      new BlockSelection { Position = rig.Be.Pos, SelectionBoxId = boxId },
      cell
    );

  // Fails when a click on a hatch or valve box itself is not answered (mutant: Hatches registered as the router's Body).
  [Theory]
  [InlineData("mainhatch")]
  [InlineData("manhatch")]
  [InlineData("safetyvalve")]
  public void An_empty_hand_is_taken_on_a_hatch_or_fitted_valve_box(
    string boxId
  ) {
    var rig = new BoilerRig().SetSafetyValve(fitted: true);
    TestPlayer player = TestPlayer.Create(rig.World);
    BlockPos cell = boxId switch {
      "mainhatch" => rig.Block.MainHatchWorldPos(rig.Be.Pos),
      "manhatch" => rig.Block.ManHatchWorldPos(rig.Be.Pos),
      _ => rig.Block.SafetyValveWorldPos(rig.Be.Pos),
    };

    Assert.True(Click(rig, player, cell, boxId));
  }

  // Fails when fuel aimed at the open door's box is not taken (mutant: Hatches registered as the router's Body).
  [Fact]
  public void An_item_is_taken_on_the_open_main_hatch_box() {
    var rig = new BoilerRig();
    rig.Be.ToggleMainHatch();
    TestPlayer player = TestPlayer.Create(rig.World);
    player.Hold(new ItemStack(rig.World.RegisterItem("game:stick")));
    Assert.True(rig.Be.MainHatchOpen);

    Assert.True(
      Click(rig, player, rig.Block.MainHatchWorldPos(rig.Be.Pos), "mainhatch")
    );
  }

  // Fails when the closed main hatch swallows an item (mutant: the closed hatch's Pass turned into Taken).
  [Fact]
  public void A_closed_main_hatch_leaves_an_item_to_the_item() {
    var rig = new BoilerRig();
    TestPlayer player = TestPlayer.Create(rig.World);
    player.Hold(new ItemStack(rig.World.RegisterItem("game:stick")));
    Assert.False(rig.Be.MainHatchOpen);

    Assert.False(
      Click(rig, player, rig.Block.MainHatchWorldPos(rig.Be.Pos), "mainhatch")
    );
  }

  // Fails when a sneaking player cannot bail through the man hatch (mutant: Hatches registered as the router's Body).
  [Fact]
  public void An_empty_bucket_is_taken_at_the_open_man_hatch_with_shift_held() {
    var rig = new BoilerRig().SetWater(0f);
    rig.Be.ToggleManHatch();
    TestPlayer player = TestPlayer.Create(rig.World);
    var bucket = TestBlocks.Configure(
      new BlockLiquidContainerTopOpened(),
      "game:woodbucket",
      907
    );
    ReflectionHelpers.SetField(bucket, "api", rig.World.Api);
    player.Hold(new ItemStack(bucket));
    player.Entity.Controls.ShiftKey = true;

    Assert.True(
      Click(rig, player, rig.Block.ManHatchWorldPos(rig.Be.Pos), "manhatch")
    );
  }
}
