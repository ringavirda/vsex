using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>Whether a break took its block, and the asking of its behaviours by a break that never reaches
/// the game's own.</summary>
public class BlockBreakTests {
  private static readonly BlockPos At = new(4, 4, 4);

  // Fails when Stands answers for any block in the cell instead of the one struck.
  [Fact]
  public void A_block_stands_until_its_cell_holds_another() {
    var (world, block) = NewWorld();
    Block other = TestBlocks.Configure(new Block(), "test:other", 71);
    world.Register(other);

    Assert.True(BlockBreak.Stands(block, world.World, At));
    world.Place(At, other);
    Assert.False(BlockBreak.Stands(block, world.World, At));
    world.Accessor.SetBlock(0, At);
    Assert.False(BlockBreak.Stands(block, world.World, At));
  }

  // Fails when StandsBlast reads the cell as it is instead of what the blast staged for it, or when a refused
  // blast answers as one that took the block.
  [Theory]
  [InlineData(EnumHandling.PassThrough, false)]
  [InlineData(EnumHandling.PreventDefault, true)]
  public void A_blast_is_judged_before_it_is_over(
    EnumHandling answer,
    bool stands
  ) {
    var (world, block) = NewWorld(answer);
    block.OnBlockExploded(
      world.World,
      At,
      At.AddCopy(2, 0, 0),
      EnumBlastType.RockBlast,
      null
    );

    Assert.True(BlockBreak.Stands(block, world.World, At));
    Assert.Equal(stands, BlockBreak.StandsBlast(block, world.World, At));

    world.World.BulkBlockAccessor.Commit();
    Assert.Equal(stands, BlockBreak.Stands(block, world.World, At));
    Assert.Equal(stands, BlockBreak.StandsBlast(block, world.World, At));
  }

  // Fails when Refused reads one of the two answers only, goes on past PreventSubsequent, stops at
  // PreventDefault, or lets a later behaviour's answer undo an earlier refusal.
  [Theory]
  [InlineData(false, 2, EnumHandling.PassThrough, EnumHandling.PassThrough)]
  [InlineData(false, 2, EnumHandling.Handled, EnumHandling.PassThrough)]
  [InlineData(true, 2, EnumHandling.PreventDefault, EnumHandling.PassThrough)]
  [InlineData(
    true,
    1,
    EnumHandling.PreventSubsequent,
    EnumHandling.PassThrough
  )]
  [InlineData(
    true,
    2,
    EnumHandling.PassThrough,
    EnumHandling.PreventSubsequent
  )]
  public void The_behaviours_are_asked_as_the_games_break_asks_them(
    bool refused,
    int asked,
    EnumHandling first,
    EnumHandling second
  ) {
    var (world, block) = NewWorld(first, second);

    Assert.Equal(
      refused,
      BlockBreak.Refused(block, world.World, At, null, 0.5f)
    );

    Answering[] behaviours = [.. block.BlockBehaviors.Cast<Answering>()];
    Assert.Equal(asked, behaviours.Sum(b => b.Asked.Count));
    Assert.All(
      behaviours.SelectMany(b => b.Asked),
      a => Assert.Equal((At, (IPlayer?)null, 0.5f), a)
    );
    Assert.True(BlockBreak.Stands(block, world.World, At));
  }

  // Fails when the game's own break stops where Refused does not, or the other way round.
  [Theory]
  [InlineData(EnumHandling.PassThrough)]
  [InlineData(EnumHandling.Handled)]
  [InlineData(EnumHandling.PreventDefault)]
  [InlineData(EnumHandling.PreventSubsequent)]
  public void The_answer_is_that_of_the_games_own_break(EnumHandling answer) {
    var (world, block) = NewWorld(answer);
    bool refused = BlockBreak.Refused(block, world.World, At, null, 1f);

    block.OnBlockBroken(world.World, At, null, 1f);

    Assert.Equal(refused, BlockBreak.Stands(block, world.World, At));
  }

  private static (TestWorld World, Block Block) NewWorld(
    params EnumHandling[] answers
  ) {
    var world = new TestWorld();
    Block block = TestBlocks.Configure(new Block(), "test:struck", 70);
    world.Register(block);
    block.BlockBehaviors = [.. answers.Select(a => new Answering(block, a))];
    block.CollectibleBehaviors = [.. block.BlockBehaviors];
    world.Place(At, block);
    return (world, block);
  }

  private sealed class Answering(Block block, EnumHandling answer)
    : BlockBehavior(block) {
    public List<(BlockPos At, IPlayer? By, float Share)> Asked { get; } = [];

    public override void OnBlockBroken(
      IWorldAccessor world,
      BlockPos pos,
      IPlayer byPlayer,
      float dropQuantityMultiplier,
      ref EnumHandling handling
    ) {
      Asked.Add((pos.Copy(), byPlayer, dropQuantityMultiplier));
      handling = answer;
    }

    public override void OnBlockExploded(
      IWorldAccessor world,
      BlockPos pos,
      BlockPos explosionCenter,
      EnumBlastType blastType,
      ref EnumHandling handling
    ) => handling = answer;
  }
}
