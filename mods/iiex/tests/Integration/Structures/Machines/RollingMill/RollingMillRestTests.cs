using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Where the placed mill, fillers and all, leaves a rolled piece.</summary>
[Collection(IiexWorldCollection.Name)]
public class RollingMillRestTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  // The item entity's hitbox, 0.5 wide and 0.25 high.
  private const double Half = 0.25;

  private readonly TestWorld _world = shared.World;

  [Theory]
  [InlineData("n", 2f, false)]
  [InlineData("n", -2f, false)]
  [InlineData("e", 2f, false)]
  [InlineData("e", -2f, false)]
  [InlineData("s", 2f, false)]
  [InlineData("s", -2f, false)]
  [InlineData("w", 2f, false)]
  [InlineData("w", -2f, false)]
  [InlineData("n", 2f, true)]
  [InlineData("n", -2f, true)]
  [InlineData("e", 2f, true)]
  [InlineData("e", -2f, true)]
  [InlineData("s", 2f, true)]
  [InlineData("s", -2f, true)]
  [InlineData("w", 2f, true)]
  [InlineData("w", -2f, true)]
  public void A_rolled_piece_comes_to_rest_on_the_output_table(
    string side,
    float speed,
    bool longBar
  ) {
    BlockPos cell = shared.Cell(6);
    var pos = new BlockPos(cell.X + 3, 0, cell.Z + 3);
    var block = (BlockRollingMill)
      _world.World.GetBlock(
        new AssetLocation($"iiex:forming-rollingmill-{side}")
      );
    var mill = new BlockEntityRollingMill();
    block.OnBlockPlaced(_world.World, pos);
    _world.Place(pos, block, mill);
    _world.Initialize(mill);
    RccFake.Complete(mill);
    Assert.True(
      mill.TryFitRollSet(
        new ItemStack(
          _world.World.GetItem(new AssetLocation("iiex:rollset-grooved"))
        ),
        out _
      )
    );
    MpRunSeed.Turn(_world, pos, speed);

    ItemStack piece = new(
      _world.World.GetItem(
        new AssetLocation(
          longBar ? "iiex:stock-smallsquare" : "iiex:stock-bloom"
        )
      )
    );
    piece.Collectible.SetTemperature(_world.World, piece, 1100f);
    ItemStack? rolled = null;
    for (int pass = 0; pass < (longBar ? 12 : 1); pass++) {
      int before = _world.Spawns.Count;
      if (!mill.TryFeed(rolled ?? piece, 0).Accepted)
        break;
      for (int i = 0; i < 4000 && mill.IsRolling; i++)
        mill.AdvancePass(0.25f, Math.Abs(speed));
      Assert.Equal(before + 1, _world.Spawns.Count);
      rolled = _world.Spawns[^1].Stack;
    }
    Assert.NotNull(rolled);
    float length = WorkPiece.FromStack(rolled)!.Length;
    Assert.True(longBar ? length > 32f : length < 18f, $"length {length}");

    Vec3d at = _world.Spawns[^1].At;
    BlockPos output = mill.OutputDeck;
    var boxes = Boxes(pos).ToList();
    // The output deck's row lies one cell from the principal along the pass.
    bool OnDeck((BlockPos Cell, Cuboidd Box) b) =>
      b.Cell.Y == pos.Y
      && (output.X != pos.X ? b.Cell.X == output.X : b.Cell.Z == output.Z);

    Assert.Contains(
      boxes,
      b =>
        OnDeck(b)
        && at.X > b.Box.X1
        && at.X < b.Box.X2
        && at.Z > b.Box.Z1
        && at.Z < b.Box.Z2
        && at.Y >= b.Box.Y2
        && at.Y - b.Box.Y2 <= 0.02
    );
    Assert.DoesNotContain(
      boxes,
      b =>
        at.X - Half < b.Box.X2
        && at.X + Half > b.Box.X1
        && at.Z - Half < b.Box.Z2
        && at.Z + Half > b.Box.Z1
        && at.Y < b.Box.Y2
        && at.Y + Half > b.Box.Y1
    );
  }

  // Every collision box of the mill's cells, in world coordinates.
  private IEnumerable<(BlockPos Cell, Cuboidd Box)> Boxes(BlockPos pos) {
    for (int x = -3; x <= 3; x++)
      for (int y = 0; y <= 1; y++)
        for (int z = -3; z <= 3; z++) {
          BlockPos at = pos.AddCopy(x, y, z);
          Block there = _world.World.BlockAccessor.GetBlock(at);
          foreach (
            Cuboidf b in there.GetCollisionBoxes(_world.World.BlockAccessor, at)
              ?? []
          )
            yield return (
              at,
              new Cuboidd(
                at.X + b.X1,
                at.Y + b.Y1,
                at.Z + b.Z1,
                at.X + b.X2,
                at.Y + b.Y2,
                at.Z + b.Z2
              )
            );
        }
  }
}
