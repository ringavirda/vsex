using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Structures;
using Vintagestory.API.Common;

namespace PipesAndPowerExpanded.Helpers;

/// <summary>The land claims over the filler cells a machine is about to lay.</summary>
public static class CellClaims {
  /// <summary>Whether one of <paramref name="cells"/> is in a land claim that shuts <paramref name="player"/>
  /// out, see <see cref="Protection"/>; the player is then told whose claim it is, in the
  /// game's words.</summary>
  /// <param name="world">The world the cells are in.</param>
  /// <param name="player">The player who lays them; null for the server itself, which no claim binds.</param>
  /// <param name="cells">The cells to lay.</param>
  /// <returns>False when no claim is in the way or there is no player.</returns>
  public static bool Refuse(
    IWorldAccessor world,
    IPlayer? player,
    IEnumerable<FillerCell> cells
  ) =>
    Protection.Refuses(
      world,
      player,
      EnumBlockAccessFlags.BuildOrBreak,
      cells.Select(cell => cell.Pos)
    );
}
