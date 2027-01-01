using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using NSubstitute;
using SteelmakingExpanded.BlockStructures.BlastFurnace.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>The twin-tub blower's reserved cells when it is blown up, and on land its placer may not
/// build on.</summary>
public class BlowerFootprintTests {
  [Fact]
  public void A_blown_up_blower_leaves_no_hidden_cell_standing() {
    var (world, blower, portCell) = BlowerPortReissueTests.Load();
    var block = (BlockMpBlower)blower.Block;
    BlockPos at = blower.Pos.Copy();
    List<FillerCell> cells = Cells(block, at);
    Assert.Equal(5, cells.Count);
    Block filler = world.GetBlock(portCell);
    foreach (FillerCell cell in cells)
      world.Place(
        cell.Pos,
        filler,
        new BlockEntityStructureFiller { Principal = at.Copy() }
      );

    block.OnBlockExploded(
      world.World,
      at,
      at.AddCopy(4, 0, 4),
      EnumBlastType.RockBlast,
      null
    );
    world.World.BulkBlockAccessor.Commit();

    Assert.Equal(0, world.GetBlock(at).Id);
    Assert.All(cells, c => Assert.Equal(0, world.GetBlock(c.Pos).Id));
  }

  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  [InlineData(2)]
  [InlineData(3)]
  [InlineData(4)]
  public void The_blower_is_refused_when_a_reserved_cell_is_claimed(int cell) {
    var (world, blower, _) = BlowerPortReissueTests.Load();
    var block = (BlockMpBlower)blower.Block;
    BlockPos at = blower.Pos.AddCopy(0, 20, 0);
    List<FillerCell> cells = Cells(block, at);
    Assert.Equal(5, cells.Count);
    IPlayer player = world.Player().Player;
    var selection = new BlockSelection { Position = at };
    string failure = "";
    Assert.True(
      block.CanPlaceBlock(world.World, player, selection, ref failure)
    );
    BlockPos claimed = cells[cell].Pos;
    world
      .World.Claims.TestAccess(
        Arg.Any<IPlayer>(),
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

  [Fact]
  public void The_recipe_costs_list_the_blower_and_its_stages() {
    var entries = SmexRecipeConfig.DefaultCatalogue().Values;

    Assert.Equal(
      ["grid", "rcc"],
      entries
        .Where(e => e.Match == "smex:mpblower-*")
        .Select(e => e.Type)
        .Order()
    );
  }

  private static List<FillerCell> Cells(BlockMpBlower block, BlockPos at) =>
    StructureFillers.FootprintCells(block, at, block.StructureAngle);
}
