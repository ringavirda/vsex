using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Blocks;

/// <summary>Whether the break a block was struck with took it, for an
/// <see cref="Block.OnBlockBroken"/> override that drops or removes something of its own. A block behaviour, a
/// reinforcement or another mod's, may refuse any break.</summary>
public static class BlockBreak {
  /// <summary>Whether the break was refused, asked after <c>base.OnBlockBroken</c>: what the block holds is spawned
  /// or cleared only when this is false. What the block's entity or its fillers know is read before the base call,
  /// since both are gone after it.</summary>
  /// <param name="block">The block struck.</param>
  /// <param name="world">The world the break is in; read only.</param>
  /// <param name="pos">The cell struck.</param>
  /// <returns>True while <paramref name="pos"/> still holds <paramref name="block"/>.</returns>
  public static bool Stands(Block block, IWorldAccessor world, BlockPos pos) =>
    world.BlockAccessor.GetBlock(pos).Id == block.Id;

  /// <summary>Whether a blast was refused, asked after <c>base.OnBlockExploded</c>. A blast only stages the removal
  /// of what it takes, so the block and its entity can still be read here, and <see cref="Stands"/> would answer
  /// true for both.</summary>
  /// <param name="block">The block blown up.</param>
  /// <param name="world">The world the blast is in; read only.</param>
  /// <param name="pos">The cell of the block.</param>
  /// <returns>True where <paramref name="pos"/> will still hold <paramref name="block"/> once the blast is
  /// over.</returns>
  public static bool StandsBlast(
    Block block,
    IWorldAccessor world,
    BlockPos pos
  ) => world.BulkBlockAccessor.GetStagedBlockId(pos) == block.Id;

  /// <summary>Asks the block's behaviours about a break that never calls <c>base.OnBlockBroken</c>, in the order and
  /// with the ending <see cref="Block.OnBlockBroken"/> gives them.</summary>
  /// <remarks>Each behaviour runs its own break: a reinforcement loses strength, and says so to the player. It is
  /// called once for a strike, and never before a base call, which asks them again.</remarks>
  /// <param name="block">The block struck.</param>
  /// <param name="world">The world the break is in.</param>
  /// <param name="pos">The cell struck.</param>
  /// <param name="byPlayer">Who struck it; null for a break without a player.</param>
  /// <param name="dropQuantityMultiplier">The share of the drops the break asks for, 1 for all of them.</param>
  /// <returns>True where a behaviour answers <see cref="EnumHandling.PreventDefault"/> or
  /// <see cref="EnumHandling.PreventSubsequent"/>; the second also ends the asking.</returns>
  public static bool Refused(
    Block block,
    IWorldAccessor world,
    BlockPos pos,
    IPlayer? byPlayer,
    float dropQuantityMultiplier
  ) {
    bool refused = false;
    foreach (BlockBehavior behavior in block.BlockBehaviors) {
      EnumHandling handling = EnumHandling.PassThrough;
      behavior.OnBlockBroken(
        world,
        pos,
        byPlayer,
        dropQuantityMultiplier,
        ref handling
      );
      if (handling == EnumHandling.PreventSubsequent)
        return true;
      refused |= handling == EnumHandling.PreventDefault;
    }
    return refused;
  }
}
