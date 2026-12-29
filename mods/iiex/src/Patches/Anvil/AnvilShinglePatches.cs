using HarmonyLib;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Patches.Anvil;

/// <summary>Keeps the hand hammer off a laid puddled ball or bloom pile on a vanilla anvil: its stroke and its rotation are
/// refused, and nothing is put onto the work. The helve's hits are untouched. Fires only while the anvil holds an
/// <see cref="ItemShingleWorkItem"/>.</summary>
[HarmonyPatch(typeof(BlockEntityAnvil))]
public static class AnvilShinglePatches {
  /// <summary>Whether <paramref name="anvil"/> holds a laid ball's lump or a laid bloom pile.</summary>
  public static bool HoldsLump(BlockEntityAnvil anvil) =>
    anvil.WorkItemStack?.Collectible is ItemShingleWorkItem;

  /// <summary>The hand hammer's stroke, on the client before it is sent and on the server when it arrives.
  /// Returns false to skip vanilla's.</summary>
  [HarmonyPrefix]
  [HarmonyPatch(
    "OnUseOver",
    typeof(IPlayer),
    typeof(Vec3i),
    typeof(BlockSelection)
  )]
  public static bool UseOverPrefix(
    BlockEntityAnvil __instance,
    IPlayer byPlayer
  ) {
    if (!HoldsLump(__instance))
      return true;
    Shingling.RefuseHand(__instance.Api, __instance, byPlayer);
    return false;
  }

  /// <summary>The rotation a hammer in hand asks for; the click counts as used. The error shows on the client
  /// only, where the same interaction also runs on the server.</summary>
  [HarmonyPrefix]
  [HarmonyPatch("RotateWorkItem")]
  public static bool RotatePrefix(
    BlockEntityAnvil __instance,
    ref bool __result
  ) {
    if (!HoldsLump(__instance))
      return true;
    Shingling.RefuseHand(__instance.Api, __instance, null);
    __result = true;
    return false;
  }

  /// <summary>A put of any workable onto the lump, which vanilla's ingots and plates would add their voxels to.
  /// Silent.</summary>
  [HarmonyPrefix]
  [HarmonyPatch("TryPut")]
  public static bool PutPrefix(BlockEntityAnvil __instance, ref bool __result) {
    if (!HoldsLump(__instance))
      return true;
    __result = false;
    return false;
  }
}
