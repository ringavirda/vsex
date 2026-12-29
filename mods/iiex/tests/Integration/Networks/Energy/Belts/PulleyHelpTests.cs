using System.Linq;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.Items;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the belt lines of a fitted pulley's placed-block help.</summary>
public class PulleyHelpTests {
  private static PulleyTests.Rig Fitted(int size) {
    var rig = new PulleyTests.Rig();
    rig.World.RegisterItem("iiex:" + BeltItemDefinitions.Code);
    rig.Click(rig.Stack(size));
    return rig;
  }

  private static WorldInteraction[] Help(PulleyTests.Rig rig, BlockPos aim) =>
    rig
      .World.GetBlock(aim)
      .GetPlacedBlockInteractionHelp(
        rig.World.World,
        new BlockSelection { Position = aim },
        rig.Player.Player
      );

  private static WorldInteraction? Line(WorldInteraction[] help, string code) =>
    help.SingleOrDefault(i => i.ActionLangCode == code);

  // Fails when the stringing line is shown on a belted pulley, is missing on an unbelted one, or names no belt stack.
  [Fact]
  public void An_unbelted_pulley_offers_to_string_a_belt() {
    var rig = Fitted(1);

    WorldInteraction line = Assert.IsType<WorldInteraction>(
      Line(Help(rig, rig.Pos), "iiex:blockhelp-pulley-belt")
    );
    Assert.Equal(EnumMouseButton.Right, line.MouseButton);
    Assert.Equal(
      "iiex:" + BeltItemDefinitions.Code,
      Assert.Single(line.Itemstacks!).Collectible.Code.ToString()
    );

    rig.Strung();

    Assert.Null(Line(Help(rig, rig.Pos), "iiex:blockhelp-pulley-belt"));
  }

  // Fails when the crossed line is shown on a belted pulley, is missing on an unbelted one, or lacks shift or the belt stack.
  [Fact]
  public void An_unbelted_pulley_offers_to_string_a_belt_crossed() {
    var rig = Fitted(1);

    WorldInteraction line = Assert.IsType<WorldInteraction>(
      Line(Help(rig, rig.Pos), "iiex:blockhelp-pulley-beltcrossed")
    );
    Assert.Equal(EnumMouseButton.Right, line.MouseButton);
    Assert.Equal("shift", line.HotKeyCode);
    Assert.Equal(
      "iiex:" + BeltItemDefinitions.Code,
      Assert.Single(line.Itemstacks!).Collectible.Code.ToString()
    );

    rig.Strung();

    Assert.Null(Line(Help(rig, rig.Pos), "iiex:blockhelp-pulley-beltcrossed"));
    Assert.NotNull(Line(Help(rig, rig.Pos), "iiex:blockhelp-pulley-beltoff"));
  }

  // Fails when the take-off line is shown on an unbelted pulley, is missing on a belted one, or lacks shift or the free hand.
  [Fact]
  public void A_belted_pulley_offers_to_take_the_belt_off() {
    var rig = Fitted(1);

    Assert.Null(Line(Help(rig, rig.Pos), "iiex:blockhelp-pulley-beltoff"));

    rig.Strung();

    WorldInteraction line = Assert.IsType<WorldInteraction>(
      Line(Help(rig, rig.Pos), "iiex:blockhelp-pulley-beltoff")
    );
    Assert.Equal(EnumMouseButton.Right, line.MouseButton);
    Assert.Equal("shift", line.HotKeyCode);
    Assert.True(line.RequireFreeHand);
    Assert.Null(line.Itemstacks);
  }

  // Fails when a ring cell of a size 2 pulley no longer forwards the pulley's help.
  [Fact]
  public void A_ring_cell_of_a_size_2_pulley_shows_the_belt_lines() {
    var rig = Fitted(2);
    BlockPos ring = BEBehaviorPulley.RingCells(rig.Pos, "ns").First();

    Assert.NotNull(Line(Help(rig, ring), "iiex:blockhelp-pulley-belt"));

    rig.Strung();

    Assert.NotNull(Line(Help(rig, ring), "iiex:blockhelp-pulley-beltoff"));
    Assert.Null(Line(Help(rig, ring), "iiex:blockhelp-pulley-belt"));
  }
}
