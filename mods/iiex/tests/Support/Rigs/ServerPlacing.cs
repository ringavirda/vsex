using System.Linq;
using ExpandedLib.Testing;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Tests;

/// <summary>The place branch of the 1.22 server's <c>ServerSystemBlockSimulation.TryModifyBlockInWorld</c>: what it
/// decides on the cell the client sends before and after the block's own <c>TryPlaceBlock</c>. The reach is not
/// repeated.</summary>
internal static class ServerPlacing {
  /// <summary>Handles a placement as the server does, the player's active stack shrunk by one when it is laid.</summary>
  /// <param name="world">The world placed in.</param>
  /// <param name="player">The placing player, in survival.</param>
  /// <param name="sent">The selection the client sends, across the aimed face where the aimed block stays.</param>
  /// <returns>Null when the block is laid, else what refused it.</returns>
  public static string? Refusal(
    TestWorld world,
    TestPlayer player,
    BlockSelection sent
  ) {
    if (
      world.World.Claims.TestAccess(
        player.Player,
        sent.Position,
        EnumBlockAccessFlags.BuildOrBreak
      ) != EnumWorldAccessResponse.Granted
    )
      return "claimed";
    if (player.ActiveSlot.Itemstack is not { Block: { } block } stack)
      return "no block in hand";
    if (
      !world.GetBlock(sent.Position).IsReplacableBy(block)
      && block.Attributes?["ignoreServerReplaceableTest"]?.AsBool() != true
      && block.decorBehaviorFlags == 0
    )
      return "non-replacable old: " + world.GetBlock(sent.Position).Code;
    string failure = "";
    if (
      !block.TryPlaceBlock(world.World, player.Player, stack, sent, ref failure)
    )
      return failure;
    player.ActiveSlot.TakeOut(1);
    return null;
  }
}
