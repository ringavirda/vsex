using ExpandedLib.Blocks;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace ExpandedLib.Industry.Molten;

/// <summary>Holds <see cref="BlockSmeltedContainer"/> to the padlock of the sink it pours into, at the sink's own cell
/// and through a structure filler: the crucible finds the sink itself, past the block's own click.</summary>
[HarmonyPatch(typeof(BlockSmeltedContainer))]
internal static class CrucibleLockPatch {
  private const string PouringKey = "nowPouringEntityId";

  // Takes the refused use, so nothing else answers it.
  [HarmonyPrefix]
  [HarmonyPatch(nameof(BlockSmeltedContainer.OnHeldInteractStart))]
  private static bool StartPrefix(
    EntityAgent byEntity,
    BlockSelection? blockSel,
    bool firstEvent,
    ref EnumHandHandling handHandling
  ) {
    if (LockedSink(byEntity, blockSel) is not { } sink)
      return true;
    // Without the sneak key the client has clicked the aimed block first, and a locked one has told the player.
    if (
      firstEvent
      && (byEntity.Controls.ShiftKey || !sink.Equals(blockSel!.Position))
    )
      Tell(byEntity.World, sink);
    handHandling = EnumHandHandling.PreventDefault;
    return false;
  }

  [HarmonyPrefix]
  [HarmonyPatch(nameof(BlockSmeltedContainer.OnHeldInteractStep))]
  private static bool StepPrefix(
    ItemSlot slot,
    EntityAgent byEntity,
    BlockSelection? blockSel,
    ref bool __result
  ) {
    if (LockedSink(byEntity, blockSel) is not { } sink)
      return true;
    // A pour that was running when it met the padlock; one refused at its start never sets the key.
    if (slot.Itemstack?.Attributes.HasAttribute(PouringKey) == true)
      Tell(byEntity.World, sink);
    __result = false;
    return false;
  }

  // The cell of the sink under the aim when its padlock keeps the player off, else null.
  private static BlockPos? LockedSink(
    EntityAgent byEntity,
    BlockSelection? blockSel
  ) =>
    blockSel != null
    && byEntity is EntityPlayer { Player: { } player }
    && CrucibleFillerPourPatch.SinkAt(
      byEntity.World.BlockAccessor,
      blockSel.Position,
      out BlockPos at
    ) != null
    && BlockLock.Bars(byEntity.World, player, at, takes: false) != null
      ? at
      : null;

  private static void Tell(IWorldAccessor world, BlockPos sink) =>
    (world.Api as ICoreClientAPI)?.TriggerIngameError(
      world.BlockAccessor.GetBlock(sink),
      "locked",
      Lang.Get("ingameerror-locked")
    );
}
