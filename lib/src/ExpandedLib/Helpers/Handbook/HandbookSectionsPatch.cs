using System;
using System.Collections.Generic;
using ExpandedLib.Catalogues;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace ExpandedLib.Helpers;

/// <summary>Adds the generated process lists to an item's handbook page, joined to vanilla's own Created by and
/// Ingredient for sections, then the generated sections of <see cref="HandbookSections"/>. When one of them
/// throws, the failure is logged and the page stays as the game made it.</summary>
[HarmonyPatch(
  typeof(CollectibleBehaviorHandbookTextAndExtraInfo),
  nameof(CollectibleBehaviorHandbookTextAndExtraInfo.GetHandbookInfo)
)]
internal static class HandbookSectionsPatch {
  public static void Postfix(
    ItemSlot inSlot,
    ICoreClientAPI capi,
    ActionConsumable<string> openDetailPageFor,
    ref RichTextComponentBase[] __result
  ) {
    CollectibleObject? collectible = inSlot.Itemstack?.Collectible;
    if (collectible == null)
      return;

    try {
      __result = WithSections(capi, collectible, openDetailPageFor, __result);
    } catch (Exception e) {
      capi.Logger.Error(
        "The handbook sections of {0} could not be made: {1}",
        collectible.Code,
        e
      );
    }
  }

  private static RichTextComponentBase[] WithSections(
    ICoreClientAPI capi,
    CollectibleObject collectible,
    ActionConsumable<string> openDetailPageFor,
    RichTextComponentBase[] built
  ) {
    var page = new List<RichTextComponentBase>(built);
    foreach (
      HandbookSection list in HandbookSections.ProcessLists(capi, collectible)
    )
      HandbookSectionsRender.Join(capi, list, openDetailPageFor, page);
    HandbookSectionsRender.Add(
      capi,
      HandbookSections.For(capi, collectible),
      openDetailPageFor,
      page
    );
    return page.Count > built.Length ? [.. page] : built;
  }

  internal static string PageCode(ICoreClientAPI capi, ItemStack stack) =>
    HandbookPages.PageCode(capi, stack);
}
