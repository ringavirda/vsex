using ExpandedLib.Storage;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Patches.GroundStorage;

/// <summary>Harmony prefix on the vanilla ground storage: a piece over one block is not put into the free slot beside
/// another piece. The click then reaches the held item, which refuses it with its line.</summary>
[HarmonyPatch(
  typeof(BlockEntityGroundStorage),
  nameof(BlockEntityGroundStorage.putOrGetItemSingle)
)]
public static class GroundStorageLongPiecePatch {
  public static bool Prefix(ItemSlot ourSlot, IPlayer player, ref bool __result) {
    if (
      !ourSlot.Empty
      || player.InventoryManager.ActiveHotbarSlot?.Itemstack is not { } held
      || held.Collectible is not IStoredSize size
      || size.PosedLength(held) <= ExStorage.OneBlock
    )
      return true;
    __result = false;
    return false;
  }
}
