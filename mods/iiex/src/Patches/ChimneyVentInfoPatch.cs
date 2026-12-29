using ExpandedLib.Helpers;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using HarmonyLib;
using IronIndustryExpanded;
using IronIndustryExpanded.BlockNetworkPipe.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Patches;

/// <summary>Harmony postfix on the vanilla chimney block; adds a look-at info line reporting the gas draw.</summary>
[HarmonyPatch(typeof(Block), nameof(Block.GetPlacedBlockInfo))]
public static class ChimneyVentInfoPatch {
  public static void Postfix(
    Block __instance,
    IWorldAccessor world,
    BlockPos pos,
    ref string __result
  ) {
    // Chimney test, sharing the predicate with the vent classification.
    if (!ChimneyVent.IsChimney(__instance))
      return;

    // Draws only atop a passthrough whose top face is a connector.
    BlockPos below = pos.DownCopy();
    Block belowBlock = world.BlockAccessor.GetBlock(below);
    if (belowBlock is not BlockPipePassthrough)
      return;
    if (
      belowBlock is not BlockNetworkNode node
      || !node.HasConnectorAt(BlockFacing.UP)
    )
      return;

    bool hasGas =
      world.BlockAccessor.GetBlockEntity(below) is BlockEntityPipe pipe
      && pipe.Volume > 0f;

    __result +=
      (
        hasGas
          ? Lang.Get(
            "iiex:chimney-info-venting",
            ExMeasure.FlowRate(IiexValues.ChimneyGasDrawRate, "F0")
          )
          : Lang.Get("iiex:chimney-info-idle")
      ) + "\n";
  }
}
