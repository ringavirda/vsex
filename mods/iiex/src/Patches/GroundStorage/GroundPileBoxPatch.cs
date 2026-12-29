using HarmonyLib;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Patches.GroundStorage;

/// <summary>Harmony prefix on vanilla ground storage that leaves a right-click on a pile of pigs to the charging box in hand: the engine offers the click to the block before the held item, and the pile would hand a pig to the player.</summary>
[HarmonyPatch(
  typeof(BlockGroundStorage),
  nameof(BlockGroundStorage.OnBlockInteractStart)
)]
public static class GroundPileBoxPatch {
  /// <summary>Skips the pile's own take and reports the click unused when the block holds pigs, a charging box is in the active slot and the player is not sneaking.</summary>
  public static bool Prefix(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel,
    ref bool __result
  ) {
    if (
      !ItemChargingBox.IsBox(
        byPlayer.InventoryManager?.ActiveHotbarSlot?.Itemstack
      )
      || byPlayer.Entity?.Controls.ShiftKey == true
      || !ItemChargingBox.IsPigPile(
        world.BlockAccessor.GetBlockEntity(blockSel.Position)
      )
    )
      return true;
    __result = false;
    return false;
  }
}
