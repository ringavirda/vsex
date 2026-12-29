using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Structures;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Shared;

/// <summary>The land claims over the filler cells a part is about to lay.</summary>
internal static class CellClaims {
  /// <summary>The refusal of a hand fit whose cells are claimed, the hand assembly's own for a claimed aim; resolved
  /// through <c>placefailure-</c>.</summary>
  public const string Code = "exlib-handassembly-claimed";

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

  /// <summary>Whether one of <paramref name="cells"/> is in a land claim whose owner has none over
  /// <paramref name="pos"/>: the question for cells laid with no player at hand.</summary>
  /// <param name="world">The world the cells are in.</param>
  /// <param name="pos">The principal cell of the part that lays them.</param>
  /// <param name="cells">The cells to lay, without those the part already holds.</param>
  public static bool AnyForeign(
    IWorldAccessor world,
    BlockPos pos,
    IEnumerable<FillerCell> cells
  ) {
    LandClaim[] own = At(world, pos);
    return cells
      .SelectMany(cell => At(world, cell.Pos))
      .Any(claim => !own.Any(o => SameOwner(o, claim)));
  }

  private static LandClaim[] At(IWorldAccessor world, BlockPos pos) =>
    world.Claims.Get(pos) ?? [];

  // A claim of the server names no owner and is its own alone.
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
