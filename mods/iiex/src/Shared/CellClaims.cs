using System.Collections.Generic;
using ExpandedLib.Structures;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Shared;

/// <summary>The land claims over the filler cells a part is about to lay.</summary>
internal static class CellClaims {
  /// <summary>Whether one of <paramref name="cells"/> is in a land claim that shuts <paramref name="player"/>
  /// out, see <see cref="StructureFillers.ClaimedCells"/>; the player is then told whose claim it is, in the
  /// game's words.</summary>
  /// <param name="world">The world the cells are in.</param>
  /// <param name="player">The player who lays them; null for the server itself, which no claim binds.</param>
  /// <param name="cells">The cells to lay, without those the part already holds.</param>
  public static bool Refuse(
    IWorldAccessor world,
    IPlayer? player,
    IEnumerable<FillerCell> cells
  ) {
    if (
      StructureFillers.ClaimedCells(world, cells, player)
      is not [var claimed, ..]
    )
      return false;
    world.Claims.TryAccess(player, claimed, EnumBlockAccessFlags.BuildOrBreak);
    return true;
  }
}
