using System.Collections.Generic;
using HarmonyLib;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Patches;

/// <summary>Harmony prefix refusing a crucible pour into a clay tool mold above <see cref="IiexValues.ClayMoldHeatCeiling"/>, or of iiex iron at any heat.
/// Judges only the molds of <see cref="JudgedDomains"/>; any other domain's mold is left to vanilla.</summary>
[HarmonyPatch]
public static class ToolMoldHeatGatePatch {
  /// <summary>Block-code domains whose tool molds the gate judges: vanilla's and this mod's.</summary>
  public static readonly HashSet<string> JudgedDomains = ["game", "iiex"];

  [HarmonyPrefix]
  [HarmonyPatch(
    typeof(BlockEntityToolMold),
    nameof(BlockEntityToolMold.CanReceive)
  )]
  public static bool CanReceivePrefix(
    BlockEntityToolMold __instance,
    ItemStack metal,
    ref bool __result
  ) {
    if (!Refuses(__instance, metal))
      return true;

    __result = false;
    return false; // skip the original
  }

  /// <summary>Whether the gate refuses a pour of <paramref name="metal"/>, at the temperature its stack carries, into <paramref name="mold"/>.
  /// False for a mold not in a loaded world, for one outside <see cref="JudgedDomains"/> and for no metal.</summary>
  public static bool Refuses(BlockEntityToolMold? mold, ItemStack? metal) {
    if (mold?.Api?.World is not { } world || metal?.Collectible == null)
      return false;
    return JudgedDomains.Contains(mold.Block?.Code?.Domain ?? "")
      && ClayHeatGate.WouldShatter(
        mold.Block,
        metal.Collectible.GetTemperature(world, metal),
        metal.Collectible.Code?.ToString()
      );
  }
}
