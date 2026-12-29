using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Engine;
using IronIndustryExpanded.BlockStructures.Engine.BlockEntities;
using IronIndustryExpanded.BlockStructures.Engine.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A right-click on an engine, on its own cell and on a footprint cell: a whole engine leaves it to the held
/// item, a broken one takes every click but a held block's.</summary>
[Collection(IiexWorldCollection.Name)]
public class EngineClickTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;

  private BlockEntityEngineWatt Place(BlockPos pos) {
    var block = (BlockEngineWatt)
      _world.World.GetBlock(new AssetLocation("iiex:enginewatt-n"));
    TestPlayer player = _world.Player("builder");
    player.Entity.LocalEyePos.Returns(new Vec3d());
    string failure = "";
    Assert.True(
      block.TryPlaceBlock(
        _world.World,
        player.Player,
        new ItemStack(block),
        new BlockSelection {
          Position = pos.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 1, 0.5),
        },
        ref failure
      ),
      failure
    );
    return Assert.IsType<BlockEntityEngineWatt>(_world.GetBlockEntity(pos));
  }

  private static void Break(BlockEntityEngineWatt engine) =>
    typeof(BlockEntityEngine)
      .GetProperty(nameof(BlockEntityEngine.IsBroken))!
      .SetValue(engine, true);

  private ItemStack Granite() =>
    new(_world.World.GetBlock(new AssetLocation("game:rock-granite")));

  // Fails when the engine is no pipeline host, so its finished construction swallows the click.
  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  public void A_whole_engine_leaves_a_click_to_the_held_item(int up) {
    BlockPos pos = shared.Cell(8);
    Place(pos);

    Assert.False(_world.Player("idle").Interact(pos.UpCopy(up)));
  }

  // Fails when the broken guard is dropped, so the click passes.
  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  public void A_broken_engine_takes_the_click(int up) {
    BlockPos pos = shared.Cell(8);
    BlockEntityEngineWatt engine = Place(pos);
    Break(engine);
    TestPlayer player = _world.Player("idle");

    Assert.True(player.Interact(pos.UpCopy(up)));

    player
      .ServerPlayer!.Received(1)
      .SendIngameError("iiex-engine-repair-wrench");
    Assert.True(engine.IsBroken);
  }

  // Fails when the held-block guard is dropped, so the block meant for a port is swallowed.
  [Fact]
  public void A_broken_engine_lets_a_held_block_be_placed() {
    BlockPos pos = shared.Cell(8);
    BlockEntityEngineWatt engine = Place(pos);
    Break(engine);

    Assert.False(_world.Player("idle").Interact(pos, Granite()));
  }
}
