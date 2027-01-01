using System;
using ExpandedLib.Assembling;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace ExpandedLib.Blocks;

/// <summary>The padlock of the game's <c>Lockable</c> behavior, for a block that answers a click itself and so
/// never reaches its behaviors.</summary>
public static class BlockLock {
  /// <summary>Whether the padlock keeps <paramref name="player"/> off the block at
  /// <paramref name="selection"/>; a client that is refused shows the game's <c>ingameerror-locked</c>
  /// line.</summary>
  /// <remarks>Ask on both sides before any other answer to the click. Who passes is
  /// <c>ModSystemBlockReinforcement.IsLockedForInteract</c>'s answer: the owner, the owner's group and those
  /// granted use.</remarks>
  /// <param name="world">The world of the click.</param>
  /// <param name="player">The clicking player.</param>
  /// <param name="selection">The selection on the block, at the principal's cell for a megablock.</param>
  /// <returns>True when the click is refused; false for a block without the behavior.</returns>
  public static bool Refuses(
    IWorldAccessor world,
    IPlayer player,
    BlockSelection selection
  ) {
    Block block = world.BlockAccessor.GetBlock(selection.Position);
    if (
      !Array.Exists(block.BlockBehaviors, b => b is BlockBehaviorLockable)
      || world
        .Api.ModLoader.GetModSystem<ModSystemBlockReinforcement>()
        ?.IsLockedForInteract(selection.Position, player) != true
    )
      return false;

    if (world.Api is ICoreClientAPI client)
      TellLocked(client, block);
    return true;
  }

  // The line the game's own Lockable shows for a click it stops.
  internal static void TellLocked(ICoreClientAPI client, Block block) =>
    client.TriggerIngameError(block, "locked", Lang.Get("ingameerror-locked"));

  /// <summary>Whether <paramref name="player"/> holds the game's plumb and square or a padlock in the active
  /// hand: a finished machine leaves such a click to the item.</summary>
  /// <param name="player">The clicking player.</param>
  /// <returns>False for an empty hand and any other item.</returns>
  public static bool HoldsProtection(IPlayer player) =>
    player.InventoryManager?.ActiveHotbarSlot?.Itemstack?.Collectible
      is ItemPlumbAndSquare
        or ItemPadlock;

  /// <summary>What keeps <paramref name="player"/> from an act that takes work away from the block at
  /// <paramref name="pos"/>, as dismantling it does: the padlock of the game's <c>Lockable</c> behavior, or
  /// another player's reinforcement on a <c>Reinforcable</c> block.</summary>
  /// <remarks>Says nothing to the player. The records are read on the side of
  /// <paramref name="world"/>.</remarks>
  /// <param name="world">The world the block stands in.</param>
  /// <param name="player">The acting player.</param>
  /// <param name="pos">The block's position; a megablock's principal cell.</param>
  /// <returns>Null when nothing bars the act; else a failure code whose line is the lang key
  /// <c>game:placefailure-{code}</c>.</returns>
  public static string? TakingRefusal(
    IWorldAccessor world,
    IPlayer player,
    BlockPos pos
  ) => Bars(world, player, pos, takes: true);

  // The failure code that keeps the player off the block at pos; an act that takes work away is barred by
  // another player's reinforcement too.
  internal static string? Bars(
    IWorldAccessor world,
    IPlayer player,
    BlockPos pos,
    bool takes
  ) {
    Block block = world.BlockAccessor.GetBlock(pos);
    bool lockable = Array.Exists(
      block.BlockBehaviors,
      b => b is BlockBehaviorLockable
    );
    bool reinforcable =
      takes
      && Array.Exists(
        block.BlockBehaviors,
        b => b is BlockBehaviorReinforcable
      );
    if (
      (!lockable && !reinforcable)
      || world.Api.ModLoader.GetModSystem<ModSystemBlockReinforcement>()
        is not { } system
    )
      return null;
    if (lockable && system.IsLockedForInteract(pos, player))
      return HandAssemblyServer.Locked;
    return
      reinforcable
      && system.GetReinforcment(pos) is { Strength: > 0 } held
      && (
        system.GetAccessFlags(held.PlayerUID, held.GroupUid, player)
        & EnumBlockAccessFlags.BuildOrBreak
      ) == 0
      ? HandAssemblyServer.Reinforced
      : null;
  }

  // Removes the record at pos for a player who may; the padlock of a locked one is returned.
  internal static ItemStack? Release(
    IWorldAccessor world,
    IPlayer player,
    BlockPos pos
  ) {
    var system =
      world.Api.ModLoader.GetModSystem<ModSystemBlockReinforcement>();
    string error = "";
    return
      system?.GetReinforcment(pos) is { } held
      && system.TryRemoveReinforcement(pos, player, ref error)
      && held.Locked
      ? new ItemStack(world.GetItem(new AssetLocation(held.LockedByItemCode)))
      : null;
  }
}
