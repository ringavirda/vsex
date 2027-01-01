using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Structures;

/// <summary>Finds what answers for a megablock's footprint.</summary>
public static class MegablockFootprint {
  /// <summary><paramref name="block"/> itself when it implements <see cref="IMegablockFootprint"/>, else its
  /// <see cref="BlockBehaviorMegablock"/>.</summary>
  /// <param name="block">The block asked; null reads as a block that is no megablock.</param>
  /// <returns>Null for a block with neither.</returns>
  public static IMegablockFootprint? Of(Block? block) =>
    block as IMegablockFootprint
    ?? block?.GetBehavior<BlockBehaviorMegablock>();

  /// <summary>On a server, sends the clients what stands in the principal cell and every footprint cell of
  /// <paramref name="block"/> at <paramref name="pos"/>, for a placement one of them has shown and the server
  /// refuses. Does nothing on a client.</summary>
  /// <param name="world">The world the placement was refused in.</param>
  /// <param name="block">The variant refused; the principal cell alone is sent for a block <see cref="Of"/> does not
  /// answer.</param>
  /// <param name="pos">The principal cell it would have taken, in world coordinates.</param>
  public static void GiveBack(IWorldAccessor world, Block block, BlockPos pos) {
    if (world.Side != EnumAppSide.Server)
      return;
    world.BlockAccessor.MarkBlockDirty(pos);
    foreach (FillerCell cell in Of(block)?.ReservedCellsAt(world, pos) ?? [])
      world.BlockAccessor.MarkBlockDirty(cell.Pos);
  }
}
