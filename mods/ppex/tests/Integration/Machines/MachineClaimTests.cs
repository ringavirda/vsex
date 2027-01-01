using System.Collections.Generic;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace PipesAndPowerExpanded.Tests;

/// <summary>The boilers, engines and pumps on land their placer may not build on.</summary>
public class MachineClaimTests {
  private static readonly BlockPos At = new(500, 20, 500);

  // Fails when the machine's filler cells are laid without asking the claims, or the owner goes unnamed.
  [Theory]
  [InlineData("boilercornish")]
  [InlineData("boilerlancashire")]
  [InlineData("enginewatt")]
  [InlineData("enginecornish")]
  [InlineData("manualfluidpump")]
  [InlineData("mpfluidpump")]
  public void A_machine_is_refused_when_a_reserved_cell_is_claimed(
    string machine
  ) {
    Block block = LoadedLine.World.World.GetBlock(
      new AssetLocation($"ppex:{machine}-north")
    )!;
    var world = new TestWorld();
    world.Register(world.Filler);
    world.Register(block);
    var host = (IFillerHost)block;
    List<FillerCell> cells = StructureFillers.FootprintCells(
      host,
      At,
      host.StructureAngle
    );
    Assert.NotEmpty(cells);
    IPlayer player = world.Player().Player;
    var selection = new BlockSelection { Position = At };
    string failure = "";
    Assert.True(
      block.CanPlaceBlock(world.World, player, selection, ref failure),
      failure
    );
    BlockPos claimed = cells[^1].Pos;
    world
      .World.Claims.TestAccess(
        player,
        Arg.Is<BlockPos>(p => claimed.Equals(p)),
        EnumBlockAccessFlags.BuildOrBreak
      )
      .Returns(EnumWorldAccessResponse.LandClaimed);

    Assert.False(
      block.CanPlaceBlock(world.World, player, selection, ref failure)
    );

    Assert.Equal("claimed", failure);
    world
      .World.Claims.Received(1)
      .TryAccess(
        player,
        Arg.Is<BlockPos>(p => claimed.Equals(p)),
        EnumBlockAccessFlags.BuildOrBreak
      );
  }
}
