using ExpandedLib.Industry.Molten;
using HarmonyLib;
using IronIndustryExpanded.Networks.Molten;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Patches;

/// <summary>Harmony postfix on the vanilla mold rack that spills a molten mold once it is placed on the rack.</summary>
[HarmonyPatch(
  typeof(BlockMoldRack),
  nameof(BlockMoldRack.OnBlockInteractStart)
)]
public static class MoldRackSpillPatch {
  public static void Postfix(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) {
    if (
      world.Side != EnumAppSide.Server
      || world.BlockAccessor.GetBlockEntity(blockSel.Position)
        is not BlockEntityMoldRack rack
      || rack.Inventory is not { } inv
    )
      return;

    var notify = byPlayer as IServerPlayer;
    BlockPos? feet = byPlayer.Entity?.Pos is { } pos
      ? MoltenSpill.FeetCell(world, pos)
      : null;
    bool spilled = false;
    foreach (var slot in inv)
      spilled |= MoltenMoldSpill.SpillIfMolten(
        slot,
        world,
        spilled ? null : notify,
        feet,
        byPlayer.PlayerUID
      );
    if (spilled)
      rack.MarkDirty(true);
  }
}
