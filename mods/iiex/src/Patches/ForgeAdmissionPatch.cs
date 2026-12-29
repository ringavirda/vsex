using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Metals;
using HarmonyLib;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.Items;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Patches;

/// <summary>Harmony prefix on the vanilla forge's <c>OnPlayerInteract</c>: a stock piece the forge's floor cannot hold
/// (<see cref="HandlingLimits.ForgeFits"/>) is refused before vanilla lays it in. Stock reaches the forge through its
/// <c>forgable</c> attribute; vanilla reads no size. An ingot of a family metal with no anvil tier cannot be smithed and
/// is refused too. Equal pieces pile to <see cref="ForgePile.For"/>, a click each, and the shingle work item, which
/// vanilla does not admit, lies in alone.</summary>
[HarmonyPatch]
public static class ForgeAdmissionPatch {
  /// <summary>The in-game error naming a piece too large for the forge.</summary>
  public const string TooLongError = "iiex-forge-toolong";

  /// <summary>The in-game error naming an ingot that cannot be smithed.</summary>
  public const string NotSmithableError = "iiex-forge-notsmithable";

  /// <summary>The error code refusing <paramref name="held"/> when it is stock the forge cannot take or a family ingot
  /// with no anvil tier, or null when it is neither or fits. Stock of a form nothing registers cannot be sized and is refused.</summary>
  public static string? Refusal(ItemStack? held) {
    if (held?.Collectible == null)
      return null;
    if (
      MetalRegistry.TryGet(held, out MetalDef def)
      && def.GenerateItemFamily
      && def.RequiresAnvilTier is null
    )
      return NotSmithableError;
    WorkPiece? piece = ForgePile.PieceOf(held);
    if (piece == null)
      return held.Collectible is ItemStockPiece ? TooLongError : null;
    return HandlingLimits.ForgeFits(piece) ? null : TooLongError;
  }

  /// <summary>Whether the click is the one that lays the held stack on an empty forge: a sneaking player with
  /// the forge holding nothing.</summary>
  public static string? Judge(
    bool sneaking,
    bool forgeHoldsWork,
    ItemStack? held
  ) => sneaking && !forgeHoldsWork ? Refusal(held) : null;

  /// <summary>Lays the held piece in the forge where vanilla would not: the shingle work item into an empty forge,
  /// and an equal piece onto a pile under its <see cref="ForgePile.For"/>. Ingots and plates are left to vanilla.</summary>
  /// <param name="world">The world, for the heat.</param>
  /// <param name="held">The player's active slot; loses one piece when it is laid.</param>
  /// <param name="forge">The forge's work slot.</param>
  /// <returns>Whether a piece was laid.</returns>
  public static bool Lay(IWorldAccessor world, ItemSlot held, ItemSlot forge) {
    if (held.Itemstack is not { } stack)
      return false;
    if (forge.Itemstack == null) {
      if (!ForgePile.IsShingle(stack))
        return false;
      forge.Itemstack = held.TakeOut(1);
      return true;
    }
    return !ForgePile.IsVanillaPiled(stack)
      && ForgePile.TryMerge(world, forge.Itemstack, held);
  }

  // A client's refusal sends no packet, so the server never says the line for that click.
  private static void Say(BlockEntityForge forge, IPlayer? player, string code) {
    (player as IServerPlayer)?.SendIngameError(code);
    (forge.Api as ICoreClientAPI)?.TriggerIngameError(
      forge,
      code,
      Lang.Get("ingameerror-" + code)
    );
  }

  [HarmonyPrefix]
  [HarmonyPatch(
    typeof(BlockEntityForge),
    nameof(BlockEntityForge.OnPlayerInteract)
  )]
  public static bool Prefix(
    BlockEntityForge __instance,
    IPlayer byPlayer,
    ref bool __result,
    ForgeContentsRenderer ___renderer,
    bool ___burning,
    float ___extraOxygenRateRender
  ) {
    bool sneaking = byPlayer?.Entity?.Controls?.ShiftKey == true;
    ItemSlot? slot = byPlayer?.InventoryManager?.ActiveHotbarSlot;
    string? error = Judge(
      sneaking,
      __instance.WorkItemStack != null,
      slot?.Itemstack
    );
    if (error != null) {
      Say(__instance, byPlayer, error);
      __result = false;
      return false;
    }
    if (!sneaking || slot?.Itemstack == null)
      return true;

    if (!Lay(__instance.Api.World, slot, __instance.WorkItemSlot)) {
      if (
        __instance.WorkItemStack is not { } lying
        || ForgePile.WhyNot(__instance.Api.World, lying, slot.Itemstack)
          is not { } why
      )
        return true;
      Say(__instance, byPlayer, why);
      __result = false;
      return false;
    }

    slot.MarkDirty();
    ___renderer?.SetContents(
      __instance.WorkItemStack,
      __instance.FuelLevel,
      ___burning,
      true,
      ___extraOxygenRateRender
    );
    __instance.MarkDirty();
    ExSounds.PlayAt(
      __instance.Api.World,
      __instance.Pos,
      ExSounds.Ingot,
      byPlayer
    );
    __result = true;
    return false;
  }
}
