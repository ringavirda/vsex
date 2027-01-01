using ExpandedLib.Blocks;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace SteelmakingExpanded.Patches;

/// <summary>
/// Harmony patches on the vanilla smelted crucible that hold it to the padlock of the block it pours
/// into. A sneaking player's use skips the block's own click, and the crucible then finds the
/// <see cref="ILiquidMetalSink"/> itself, so the lock has to be asked here as well.
/// </summary>
[HarmonyPatch(typeof(BlockSmeltedContainer))]
public static class CrucibleLockPatch {
  /// <summary>Takes a refused player's use, so nothing else answers it, and starts no pour.</summary>
  [HarmonyPrefix]
  [HarmonyPatch(nameof(BlockSmeltedContainer.OnHeldInteractStart))]
  public static bool StartPrefix(
    EntityAgent byEntity,
    BlockSelection? blockSel,
    ref EnumHandHandling handHandling
  ) {
    if (!Refuses(byEntity, blockSel))
      return true;
    handHandling = EnumHandHandling.PreventDefault;
    return false;
  }

  /// <summary>Ends a refused player's pour before the step gives any metal.</summary>
  [HarmonyPrefix]
  [HarmonyPatch(nameof(BlockSmeltedContainer.OnHeldInteractStep))]
  public static bool StepPrefix(
    EntityAgent byEntity,
    BlockSelection? blockSel,
    ref bool __result
  ) {
    if (!Refuses(byEntity, blockSel))
      return true;
    __result = false;
    return false;
  }

  private static bool Refuses(EntityAgent byEntity, BlockSelection? blockSel) =>
    blockSel != null
    && byEntity is EntityPlayer { Player: { } player }
    && byEntity.World.BlockAccessor.GetBlockEntity(blockSel.Position)
      is ILiquidMetalSink
    && BlockLock.Refuses(byEntity.World, player, blockSel);
}
