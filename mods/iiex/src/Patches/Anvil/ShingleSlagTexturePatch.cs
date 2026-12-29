using HarmonyLib;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Patches.Anvil;

/// <summary>Draws the slag voxels of an <see cref="ItemShingleWorkItem"/> in the iron bloom's slag texture. Vanilla's
/// <c>ItemWorkItem.GenMesh</c> gives one only to a code starting <c>ironbloom</c>, so the mesh is made as for that
/// item; its metal texture is the same iron.</summary>
[HarmonyPatch(typeof(ItemWorkItem), nameof(ItemWorkItem.GenMesh))]
public static class ShingleSlagTexturePatch {
  public static void Prefix(ICoreClientAPI capi, ref ItemStack workitemStack) {
    if (workitemStack?.Collectible is ItemShingleWorkItem)
      workitemStack = new ItemStack(
        capi.World.GetItem(new AssetLocation("game:ironbloom"))
      );
  }
}
