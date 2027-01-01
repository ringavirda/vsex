using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Structures;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.Shared;

/// <summary>The land claims over the filler cells a part is about to lay, and the right to take a block away.</summary>
internal static class CellClaims {
  /// <summary>The refusal of a hand fit whose cells are claimed, the hand assembly's own for a claimed aim; resolved
  /// through <c>placefailure-</c>.</summary>
  public const string Code = "exlib-handassembly-claimed";

  /// <summary>Whether one of <paramref name="cells"/> is in a land claim that shuts <paramref name="player"/>
  /// out, see <see cref="Protection"/>; the player is then told whose claim it is, in the
  /// game's words.</summary>
  /// <param name="world">The world the cells are in.</param>
  /// <param name="player">The player who lays them; null for the server itself, which no claim binds.</param>
  /// <param name="cells">The cells to lay, without those the part already holds.</param>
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

  /// <summary>Whether <paramref name="player"/> may take the block at <paramref name="pos"/> or a fitted part of it
  /// away: no land claim, padlock or reinforcement of another is against it, see <see cref="Protection"/>. The player is told
  /// the first refusal.</summary>
  /// <param name="world">The world the block stands in; ask on the server.</param>
  /// <param name="player">The acting player.</param>
  /// <param name="pos">The block's position; a megablock's principal cell.</param>
  public static bool MayTake(
    IWorldAccessor world,
    IPlayer player,
    BlockPos pos
  ) =>
    !Protection.Refuses(world, player, EnumBlockAccessFlags.BuildOrBreak, pos);

  /// <summary>Whether a padlock or another player's reinforcement keeps <paramref name="player"/> from taking anything
  /// from the block at <paramref name="pos"/>, see <see cref="BlockLock.TakingRefusal"/>; the player is then told
  /// which.</summary>
  /// <param name="world">The world the block stands in; ask on the server.</param>
  /// <param name="player">The acting player.</param>
  /// <param name="pos">The block's position; a megablock's principal cell.</param>
  public static bool Barred(IWorldAccessor world, IPlayer player, BlockPos pos) {
    if (BlockLock.TakingRefusal(world, player, pos) is not { } refusal)
      return false;
    if (player is IServerPlayer server)
      server.SendIngameError(
        refusal,
        Lang.GetL(server.LanguageCode, "game:placefailure-" + refusal)
      );
    return true;
  }
}
