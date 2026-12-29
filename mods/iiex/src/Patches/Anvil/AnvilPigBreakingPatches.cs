using HarmonyLib;
using IronIndustryExpanded.Items.Materials;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Patches.Anvil;

/// <summary>Turns the helve hammer into a pig-breaker: pays the voxels shed each hit out as pig chunks,
/// mass conserved by <see cref="PigBreaking"/>. Fires only on the marked
/// <see cref="ItemPigWorkItem"/>.</summary>
[HarmonyPatch(typeof(BlockEntityAnvil))]
public static class AnvilPigBreakingPatches {
  private static string RemainderKey => PigBreaking.MarkerKey + "rem";

  /// <summary>The anvil as the hit found it: metal voxels and the work item, which the anvil drops when the
  /// hit finishes the recipe.</summary>
  public sealed record HitState(int Voxels, ItemStack WorkItem);

  [HarmonyPrefix]
  [HarmonyPatch("OnHelveHammerHit")]
  public static void Prefix(BlockEntityAnvil __instance, ref HitState? __state) {
    __state = null; // not a pig / client / nothing to do
    if (__instance.Api.Side != EnumAppSide.Server)
      return;
    if (!IsPigWork(__instance.WorkItemStack))
      return;
    __state = new HitState(
      MetalVoxelCount(__instance.Voxels),
      __instance.WorkItemStack!
    );
  }

  [HarmonyPostfix]
  [HarmonyPatch("OnHelveHammerHit")]
  public static void Postfix(BlockEntityAnvil __instance, HitState? __state) {
    if (__state == null)
      return;
    ItemStack workItem = __state.WorkItem;
    bool finished = __instance.WorkItemStack == null;

    int removed = PigBreaking.VoxelsShed(
      __state.Voxels,
      MetalVoxelCount(__instance.Voxels),
      finished
    );
    if (removed <= 0)
      return;

    float remainder = workItem.Attributes.GetFloat(RemainderKey);
    int chunks = PigBreaking.Emit(removed, ref remainder);
    workItem.Attributes.SetFloat(RemainderKey, remainder);

    Spawn(__instance, workItem, "iiex:metalchunk-pigiron", chunks);
  }

  private static bool IsPigWork(ItemStack? workItem) =>
    workItem != null && workItem.Attributes.GetBool(PigBreaking.MarkerKey);

  // Count filled metal voxels (EnumVoxelMaterial.Metal == 1); slag (2) and empty (0) don't count.
  private static int MetalVoxelCount(byte[,,] voxels) {
    int count = 0;
    for (int x = 0; x < 16; x++)
      for (int y = 0; y < 6; y++)
        for (int z = 0; z < 16; z++)
          if (voxels[x, y, z] == 1)
            count++;
    return count;
  }

  private static void Spawn(
    BlockEntityAnvil anvil,
    ItemStack workItem,
    string code,
    int count
  ) {
    if (count <= 0)
      return;
    Item? item = anvil.Api.World.GetItem(new AssetLocation(code));
    if (item == null)
      return;

    var stack = new ItemStack(item, count);
    // Fresh chunks inherit the pig's temperature.
    item.SetTemperature(
      anvil.Api.World,
      stack,
      workItem.Collectible.GetTemperature(anvil.Api.World, workItem)
    );
    anvil.Api.World.SpawnItemEntity(
      stack,
      anvil.Pos.ToVec3d().Add(0.5, 1.0, 0.5)
    );
  }
}
