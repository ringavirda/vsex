using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace PipesAndPowerExpanded.ClosedLine;

/// <summary>
/// Takes ppex and smex stacks out of a closed world, server side: out of a player's inventories when
/// they join, out of the block-entity containers of each chunk as it loads, and out of the world as
/// dropped item entities, each as the engine loads or spawns it. The block entities of ppex and smex
/// blocks keep their own inventories. The metal a taken stack carries stays behind as the items it is
/// worth (<see cref="ClosedLineContents"/>).
/// </summary>
/// <remarks>Stacks nested in another stack's attributes, entity inventories and storage that is not
/// a block-entity container or a vanilla tool rack are left as they are.</remarks>
public static class ClosedLineSweep {
  /// <summary>Sweeps each player on join, each chunk once the engine has initialised the block
  /// entities of its newly loaded column, and each item entity on spawn and on load; then sweeps
  /// the chunks and entities <paramref name="api"/>'s world already holds.</summary>
  public static void Register(ICoreServerAPI api) {
    api.Event.PlayerJoin += player => FromPlayer(player, api.World);
    api.Event.ChunkDirty += (_, chunk, reason) => {
      if (reason == EnumChunkDirtyReason.NewlyLoaded)
        FromChunk(chunk);
    };
    api.Event.OnEntitySpawn += entity => FromEntity(entity, api.World);
    api.Event.OnEntityLoaded += entity => FromEntity(entity, api.World);

    foreach (IServerChunk chunk in api.WorldManager.AllLoadedChunks.Values)
      FromChunk(chunk);
    foreach (Entity entity in api.World.LoadedEntities.Values)
      FromEntity(entity, api.World);
  }

  /// <summary>Empties every slot holding a ppex or smex stack in each of
  /// <paramref name="player"/>'s inventories but the creative one. Metal the inventory it was carried
  /// in has no room for is dropped at the player.</summary>
  /// <returns>How many slots were emptied.</returns>
  public static int FromPlayer(IPlayer player, IWorldAccessor world) =>
    player
      .InventoryManager.Inventories.Values.Where(inventory =>
        inventory.ClassName != GlobalConstants.creativeInvClassName
      )
      .Sum(inventory =>
        FromInventory(
          inventory,
          world,
          stack => world.SpawnItemEntity(stack, player.Entity.Pos.XYZ)
        )
      );

  /// <summary>Sweeps each block entity of <paramref name="chunk"/> through
  /// <see cref="FromBlockEntity"/>.</summary>
  /// <returns>How many slots were emptied.</returns>
  public static int FromChunk(IWorldChunk chunk) =>
    chunk.BlockEntities.Values.Sum(FromBlockEntity);

  /// <summary>Empties every slot holding a ppex or smex stack in <paramref name="blockEntity"/>'s
  /// container, or in a vanilla tool rack's rack, and marks it dirty; a ground storage left empty is
  /// removed from its cell, as vanilla removes it. Metal without room in the container is dropped at
  /// the block, as is all metal from a ground storage, whose layout fits the item it was laid down
  /// for. The block entity of a ppex or smex block and one
  /// with no container are left as they are.</summary>
  /// <returns>How many slots were emptied.</returns>
  public static int FromBlockEntity(BlockEntity blockEntity) {
    if (ClosedLineModSystem.IsOldLine(blockEntity.Block?.Code))
      return 0;
    IInventory? inventory = blockEntity switch {
      IBlockEntityContainer container => container.Inventory,
      BlockEntityToolrack rack => rack.inventory,
      _ => null,
    };
    if (inventory == null)
      return 0;
    IWorldAccessor world = blockEntity.Api.World;
    int emptied = FromInventory(
      inventory,
      world,
      stack =>
        world.SpawnItemEntity(
          stack,
          blockEntity.Pos.ToVec3d().Add(0.5, 0.5, 0.5)
        ),
      refill: blockEntity is not BlockEntityGroundStorage
    );
    if (emptied == 0)
      return 0;

    blockEntity.MarkDirty(true);
    if (blockEntity is BlockEntityGroundStorage && inventory.Empty)
      world.BlockAccessor.SetBlock(0, blockEntity.Pos);
    return emptied;
  }

  /// <summary>Kills <paramref name="entity"/> as removed when it is a dropped ppex or smex stack. One
  /// that carries metal lives on as a single stack of that metal instead.</summary>
  /// <remarks>Spawns nothing: the engine drops an entity added to a chunk whose entities it is still
  /// loading.</remarks>
  /// <returns>Whether it was a ppex or smex stack.</returns>
  public static bool FromEntity(Entity entity, IWorldAccessor world) {
    if (
      entity is not EntityItem { Itemstack: { } stack } dropped
      || !ClosedLineModSystem.IsOldLine(stack.Collectible?.Code)
    )
      return false;
    if (ClosedLineContents.Of(world, stack, single: true) is [{ } metal])
      dropped.Itemstack = metal;
    else
      entity.Die(EnumDespawnReason.Removed);
    return true;
  }

  /// <summary>Empties and marks dirty every slot of <paramref name="inventory"/> that holds a ppex
  /// or smex stack, then puts the metal those stacks carried into the emptied slots and the other
  /// empty ones that take it.</summary>
  /// <param name="drop">Takes each stack of metal that found no slot.</param>
  /// <param name="refill">False to give all the metal to <paramref name="drop"/>.</param>
  /// <returns>How many slots were emptied.</returns>
  public static int FromInventory(
    IInventory inventory,
    IWorldAccessor world,
    Action<ItemStack> drop,
    bool refill = true
  ) {
    var emptied = new List<ItemSlot>();
    var metal = new List<ItemStack>();
    foreach (ItemSlot slot in inventory) {
      if (
        slot.Itemstack is not { } stack
        || !ClosedLineModSystem.IsOldLine(stack.Collectible?.Code)
      )
        continue;
      metal.AddRange(ClosedLineContents.Of(world, stack));
      slot.Itemstack = null;
      slot.MarkDirty();
      emptied.Add(slot);
    }
    foreach (ItemStack stack in metal) {
      if (refill)
        foreach (ItemSlot slot in emptied.Concat(inventory))
          PutInto(slot, stack);
      if (stack.StackSize > 0)
        drop(stack);
    }
    return emptied.Count;
  }

  // Moves as much of the stack as an empty slot takes; a slot that is not empty or refuses it is left.
  private static void PutInto(ItemSlot slot, ItemStack stack) {
    if (
      stack.StackSize <= 0
      || !slot.Empty
      || !slot.CanTakeFrom(new DummySlot(stack))
    )
      return;
    ItemStack part = stack.Clone();
    part.StackSize = Math.Min(
      stack.StackSize,
      Math.Min(slot.MaxSlotStackSize, stack.Collectible.MaxStackSize)
    );
    stack.StackSize -= part.StackSize;
    slot.Itemstack = part;
    slot.MarkDirty();
  }
}
