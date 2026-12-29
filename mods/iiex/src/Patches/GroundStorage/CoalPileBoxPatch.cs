using HarmonyLib;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Patches.GroundStorage;

/// <summary>Harmony prefix on the vanilla coal pile that leaves a right-click to the charging box in hand: the engine offers the click to the block before the held item, and the pile would take the coal into the inventory.</summary>
[HarmonyPatch(
  typeof(BlockCoalPile),
  nameof(BlockCoalPile.OnBlockInteractStart)
)]
public static class CoalPileBoxPatch {
  /// <summary>Skips the pile's own take and reports the click unused when a charging box is in the active slot and the player is not sneaking.</summary>
  public static bool Prefix(IPlayer byPlayer, ref bool __result) {
    if (
      !ItemChargingBox.IsBox(
        byPlayer.InventoryManager?.ActiveHotbarSlot?.Itemstack
      )
      || byPlayer.Entity?.Controls.ShiftKey == true
    )
      return true;
    __result = false;
    return false;
  }
}
