using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Where the placed bolt cutter, fillers and all, leaves what it hands out.</summary>
[Collection(IiexWorldCollection.Name)]
public class BoltCutterRestTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;

  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void What_the_bolt_cutter_hands_out_comes_to_rest_on_its_bed(
    string side
  ) {
    BlockPos cell = shared.Cell(6);
    var pos = new BlockPos(cell.X + 3, 0, cell.Z + 3);
    var block = (BlockFastenerBench)
      _world.World.GetBlock(
        new AssetLocation($"iiex:forming-boltcutter-{side}")
      );
    var bench = new BlockEntityFastenerBench();
    block.OnBlockPlaced(_world.World, pos);
    _world.Place(pos, block, bench);
    _world.Initialize(bench);
    ReflectionHelpers.SetProperty(
      bench,
      "_die",
      new ItemStack(
        _world.World.GetItem(new AssetLocation("iiex:rollset-flat"))
      )
    );
    BlockPos face = block.FaceCell(pos);
    float top = _world
      .World.BlockAccessor.GetBlock(face)
      .GetCollisionBoxes(_world.World.BlockAccessor, face)
      .Max(b => b.Y2);
    int before = _world.Spawns.Count;

    bench.OnBlockBroken();

    (_, Vec3d at) = Assert.Single(_world.Spawns.Skip(before));
    Assert.InRange(at.Y - face.Y - top, 0.0, 0.02);
  }
}
