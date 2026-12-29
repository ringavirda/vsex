using ExpandedLib.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures;

/// <summary>Keeps a held right button from taking back what it just put down: where an empty hand takes the item
/// out again, the click that puts the last of a stack in spends the press.</summary>
internal static class LastItem {
  /// <summary>Spends the player's press on the principal when the active hand holds a single item, which the
  /// click is about to put down. A stack of several is left to repeat. Called at the click's start on both sides
  /// before the stack changes, so the client and the server read the same size.</summary>
  /// <param name="player">The clicking player.</param>
  /// <param name="principal">The principal's position.</param>
  public static void Take(IPlayer player, BlockPos principal) {
    ItemStack? held = player.InventoryManager?.ActiveHotbarSlot?.Itemstack;
    if (held is { StackSize: <= 1 })
      ControlPress.Take(player, principal);
  }
}
