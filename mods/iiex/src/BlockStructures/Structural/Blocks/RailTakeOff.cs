using System.Collections.Generic;
using ExpandedLib;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;

namespace IronIndustryExpanded.BlockStructures.Structural.Blocks;

/// <summary>
/// Taking a part off a railed stair or a railing block: a wrench in the main hand and sneak held,
/// one part a press. Carries the held test, the wrench's wear, the sound and the part's return that
/// the railed blocks share.
/// </summary>
internal static class RailTakeOff {
  private const string FallbackSound = "game:sounds/block/anvil";

  /// <summary>Whether <paramref name="byPlayer"/> holds the wrench in the main hand with sneak pressed.</summary>
  internal static bool Armed(IPlayer byPlayer) =>
    byPlayer.Entity?.Controls.ShiftKey == true
    && byPlayer.InventoryManager.ActiveHotbarSlot.Itemstack?.Collectible.Code
      is { } code
    && WildcardUtil.Match(StageTools.Wrench, code.ToString());

  /// <summary>The interaction help line of a block that carries a railing: take-off with the wrench and shift.</summary>
  internal static WorldInteraction Help(IWorldAccessor world) =>
    new() {
      ActionLangCode = ExlibLang.BlockhelpHandassemblyTakeoff,
      MouseButton = EnumMouseButton.Right,
      HotKeyCode = "shift",
      Itemstacks = ExItems.WrenchStacks(world),
    };

  /// <summary>Wears the wrench, plays the sound and hands the player what was taken off; a creative player gets nothing back and wears nothing.</summary>
  internal static void Finish(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockPos pos,
    IEnumerable<ItemStack> returned
  ) {
    ItemSlot slot = byPlayer.InventoryManager.ActiveHotbarSlot;
    string sound =
      CraftSequenceRegistry
        .Shared.ToolDefault(slot.Itemstack.Collectible.Code.ToString())
        ?.Sound
        is { } own
      && own != "sounds/effect/latch"
      && own != "game:sounds/effect/latch"
        ? own
        : FallbackSound;
    ExSounds.PlayAt(world, pos, new AssetLocation(sound), range: 16f);

    if (byPlayer.WorldData.CurrentGameMode == EnumGameMode.Creative)
      return;
    slot.Itemstack.Collectible.DamageItem(world, byPlayer.Entity, slot);
    foreach (ItemStack stack in returned)
      world.GiveOrDrop(byPlayer, stack, pos.ToVec3d().Add(0.5, 0.5, 0.5), true);
  }
}
