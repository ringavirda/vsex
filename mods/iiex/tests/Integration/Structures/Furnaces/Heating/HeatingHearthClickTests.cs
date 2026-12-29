using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A sneak with a block in hand on the reheat hearth: left to the placement on the principal's own cell,
/// answered by the row on a footprint cell that forwards it.</summary>
public class HeatingHearthClickTests {
  // Fails when the principal's cell takes the sneaked block (mutant: the PlacesBlock test dropped), or a
  // footprint cell passes it on (mutant: the ClickedCell test dropped).
  [Theory]
  [InlineData(0, false)]
  [InlineData(-1, true)]
  public void A_sneaked_block_is_taken_only_off_the_principals_cell(
    int dx,
    bool taken
  ) {
    var world = new TestWorld();
    var hearth = new BlockEntityHeatingHearth();
    var block = TestBlocks.Configure(
      new BlockHeatingHearth(),
      "iiex:furnace-heatinghearth-n",
      905,
      ("side", "north")
    );
    var pos = new BlockPos(0, 16, 0);
    world.Place(pos, block, hearth);
    world.Attach(hearth);
    var player = world.Player();
    player.Hold(
      new ItemStack(TestBlocks.Configure(new Block(), "game:rock-granite", 906))
    );
    player.Entity.Controls.ShiftKey = true;

    Assert.Equal(
      taken,
      block.Clicks.Run(
        world.World,
        player.Player,
        new BlockSelection { Position = pos },
        pos.AddCopy(dx, 0, 0)
      )
    );

    player
      .ServerPlayer!.Received(taken ? 1 : 0)
      .SendIngameError("iiex-hearth-notstock");
  }
}
