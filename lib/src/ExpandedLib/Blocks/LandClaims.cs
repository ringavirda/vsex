using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Blocks;

/// <summary>The question of land claims for what happens with no player at hand.</summary>
public static class LandClaims {
  /// <summary>Whether one of <paramref name="cells"/> is in a land claim whose owner has none over
  /// <paramref name="from"/>. A claim of the server names no owner and is its own alone.</summary>
  /// <param name="world">The world the cells are in.</param>
  /// <param name="from">The cell the act comes from.</param>
  /// <param name="cells">The cells it would change.</param>
  /// <returns>False for no cells and for cells under no claim.</returns>
  public static bool AnyForeign(
    IWorldAccessor world,
    BlockPos from,
    IEnumerable<BlockPos> cells
  ) {
    LandClaim[] own = At(world, from);
    return cells
      .SelectMany(cell => At(world, cell))
      .Any(claim => !own.Any(o => SameOwner(o, claim)));
  }

  private static LandClaim[] At(IWorldAccessor world, BlockPos pos) =>
    world.Claims?.Get(pos) ?? [];

  private static bool SameOwner(LandClaim a, LandClaim b) =>
    ReferenceEquals(a, b)
    || (
      !string.IsNullOrEmpty(a.OwnedByPlayerUid)
      && a.OwnedByPlayerUid == b.OwnedByPlayerUid
    )
    || (
      a.OwnedByPlayerGroupUid != 0
      && a.OwnedByPlayerGroupUid == b.OwnedByPlayerGroupUid
    );
}
