using Vintagestory.API.Common;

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
}
