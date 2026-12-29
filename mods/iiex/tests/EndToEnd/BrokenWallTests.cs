using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests.Setups;

/// <summary>A brick a player breaks out of a standing furnace.</summary>
[Collection(SetupsCollection.Name)]
public class BrokenWallTests : IDisposable {
  public void Dispose() => ItemViewsCollection.Reseed();

  private const int Reach = 14;

  // Every laid brick round the hearth, whether or not its layout names the cell.
  private static List<BlockPos> Wall(SetupScene scene, BlockPos hearth) =>
    [
      .. from x in Enumerable.Range(-Reach, 2 * Reach + 1)
      from y in Enumerable.Range(0, 2 * Reach)
      from z in Enumerable.Range(-Reach, 2 * Reach + 1)
      let at = hearth.AddCopy(x, y, z)
      where
        scene.World.GetBlock(at).Code.Path is { } path
        && (path.Contains("bricks-") || path.Contains("brick-"))
        && scene.World.GetBlockEntity(at) == null
      select at,
    ];

  // A setup's world holds the game's blocks its steps name alone; a broken brick drops the bare one.
  private static void RegisterDrops(TestWorld world, List<BlockPos> wall) {
    int id = 900000;
    foreach (
      string brick in wall.Select(at => world.GetBlock(at))
        .Select(b =>
          b switch {
            BlockHoopedBrick hooped => hooped.Brick,
            BlockBandedBrick banded => banded.Brick,
            _ => null,
          }
        )
        .OfType<string>()
        .Distinct()
    ) {
      string code = BandedBrick.PlacedCode(brick);
      if (world.World.GetBlock(new AssetLocation(code)) == null)
        world.Register(TestBlocks.Configure(new Block(), code, id++));
    }
  }

  // Fails when a furnace goes on whole with a brick of its wall broken out (mutant: MonitorTick keeps Complete once
  // set), or is not whole again with the brick relaid.
  [Theory]
  [InlineData("blast")]
  [InlineData("cupola")]
  [InlineData("puddling")]
  public void A_furnace_notices_each_brick_broken_out_of_its_wall(
    string furnace
  ) {
    using SetupScene scene = furnace switch {
      "blast" => CompleteIronsTests.Blast(),
      "cupola" => CompleteIronsTests.Cupola(),
      _ => CompleteIronsTests.Build(CompleteIronsTests.PuddlingSteps("")),
    };
    var hearth = CompleteIronsTests.Entity<BlockEntityMultiblockStructure>(
      scene,
      "hearth"
    );
    IPlayer player = scene.World.Player().Player;
    List<BlockPos> wall = Wall(scene, hearth.Pos);
    Assert.NotEmpty(wall);
    RegisterDrops(scene.World, wall);
    Assert.True(hearth.StructureComplete);

    var wrong = new List<string>();
    foreach (BlockPos at in wall) {
      List<(BlockPos At, Block Block)> stood =
      [
        .. wall.Select(b => (b, scene.World.GetBlock(b))),
      ];
      scene.World.Accessor.BreakBlock(at, player);
      Assert.Equal(0, scene.World.GetBlock(at).Id);
      scene.World.AdvanceBlockEntityTime(hearth.CompletionTickMs);
      // The puddling furnace's last ring course, short of a brick, is a course of the flue alone.
      bool ends =
        furnace == "puddling" && at.Y == scene.PositionOf("top").Y - 1;
      if (hearth.StructureComplete != ends)
        wrong.Add($"{at.SubCopy(hearth.Pos)}");

      foreach ((BlockPos cell, Block block) in stood)
        if (scene.World.GetBlock(cell) != block)
          scene.World.Accessor.SetBlock(block.Id, cell);
      scene.World.AdvanceBlockEntityTime(hearth.CompletionTickMs);
      Assert.True(hearth.StructureComplete, $"not whole with {at} relaid");
    }
    Assert.Empty(wrong);
  }
}
