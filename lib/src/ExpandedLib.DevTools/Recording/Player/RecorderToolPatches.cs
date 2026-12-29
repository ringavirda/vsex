using System;
using ExpandedLib.Industry.Machining;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

namespace ExpandedLib.DevTools;

/// <summary>Tells the recorder when the game is about to wear or break a recording player's tool: the game has no
/// event for either.</summary>
internal static class RecorderToolPatches {
  [HarmonyPatch(
    typeof(CollectibleObject),
    nameof(CollectibleObject.DamageItem),
    typeof(IWorldAccessor),
    typeof(Entity),
    typeof(ItemSlot),
    typeof(int),
    typeof(bool)
  )]
  internal static class Wear {
    internal static void Prefix(
      IWorldAccessor world,
      Entity byEntity,
      ItemSlot itemSlot
    ) => Arm(world, byEntity, itemSlot, broken: false);
  }

  [HarmonyPatch(
    typeof(CollectibleObject),
    nameof(CollectibleObject.DestroyItem),
    typeof(IWorldAccessor),
    typeof(Entity),
    typeof(ItemSlot)
  )]
  internal static class Break {
    internal static void Prefix(
      IWorldAccessor world,
      Entity byEntity,
      ItemSlot itemSlot
    ) => Arm(world, byEntity, itemSlot, broken: true);
  }

  // The wear rule of fitted tooling writes the durability itself and calls neither method above.
  [HarmonyPatch(typeof(MachineToolWear), nameof(MachineToolWear.Apply))]
  internal static class Fitted {
    internal static void Prefix(ItemSlot? slot, int points) {
      if (
        slot?.Itemstack is not { } stack
        || points <= 0
        || stack.Collectible.Durability <= 0
        || slot.Inventory?.Api is not { Side: EnumAppSide.Server } api
      )
        return;
      try {
        api.ModLoader.GetModSystem<PlayRecorderModSystem>()
          ?.Worn(
            slot,
            stack.Collectible.GetRemainingDurability(stack) <= points
          );
      } catch (Exception e) {
        api.Logger.Error("Play recording tool use not noted: {0}", e.Message);
      }
    }
  }

  // Nothing thrown here may reach the tool: the game's own damage runs next and alone.
  private static void Arm(
    IWorldAccessor world,
    Entity byEntity,
    ItemSlot itemSlot,
    bool broken
  ) {
    try {
      if (
        world.Api.Side == EnumAppSide.Server
        && byEntity is EntityPlayer
        && world.Api.ModLoader.GetModSystem<PlayRecorderModSystem>()
          is { } recorder
      )
        recorder.Tooled(byEntity, itemSlot, broken);
    } catch (Exception e) {
      world.Api.Logger.Error(
        "Play recording tool use not noted: {0}",
        e.Message
      );
    }
  }
}
