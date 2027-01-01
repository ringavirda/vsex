using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using NSubstitute;
using PipesAndPowerExpanded.ClosedLine;
using SteelmakingExpanded.BlockNetworkMolten.Blocks;
using SteelmakingExpanded.BlockStructures.BlastFurnace.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>
/// The closed line's sweep in <see cref="ClosedLineWorld.Closed"/>, driven through the engine events
/// it listens to: ppex and smex stacks leave a joining player's inventories, the containers of a
/// loading chunk and dropped items, and a smex block entity keeps its own inventory.
/// </summary>
[Collection(ClosedLineWorld.Collection)]
public class ClosedLineSweepTests {
  private static ClosedLineWorld Closed => ClosedLineWorld.Closed;

  // Fails when the join sweep empties nothing, empties a vanilla stack or the creative inventory
  // too, or does not mark an emptied slot dirty.
  [Fact]
  public void A_player_keeps_only_the_ingot_after_the_join_sweep() {
    TestPlayer joiner = Closed.World.Player("sweeper");
    IServerPlayer player = Assert.IsAssignableFrom<IServerPlayer>(
      joiner.ServerPlayer
    );
    var inventories = new Dictionary<string, IInventory> {
      ["hotbar"] = joiner.Hotbar,
    };
    foreach (
      string name in new[]
      {
        GlobalConstants.backpackInvClassName,
        GlobalConstants.craftingInvClassName,
        GlobalConstants.mousecursorInvClassName,
        GlobalConstants.characterInvClassName,
        GlobalConstants.creativeInvClassName,
      }
    )
      inventories[name] = TestInventory.Of(Closed.World, 4, $"{name}-sweeper");
    joiner.Hotbar[0].Itemstack = new ItemStack(Closed.Pipe);
    joiner.Hotbar[1].Itemstack = new ItemStack(Closed.Ingot);
    inventories[GlobalConstants.backpackInvClassName][0].Itemstack =
      new ItemStack(Closed.Mold);
    inventories[GlobalConstants.backpackInvClassName][1].Itemstack =
      new ItemStack(Closed.Ingot);
    inventories[GlobalConstants.craftingInvClassName][0].Itemstack =
      new ItemStack(Closed.Pipe);
    inventories[GlobalConstants.mousecursorInvClassName][0].Itemstack =
      new ItemStack(Closed.Mold);
    inventories[GlobalConstants.characterInvClassName][0].Itemstack =
      new ItemStack(Closed.Pipe);
    inventories[GlobalConstants.creativeInvClassName][0].Itemstack =
      new ItemStack(Closed.Pipe);
    player.InventoryManager.Inventories.Returns(inventories);
    var modified = new List<int>();
    (
      (InventoryBase)inventories[GlobalConstants.backpackInvClassName]
    ).SlotModified += modified.Add;

    Closed.World.Api.Event.PlayerJoin += Raise.Event<PlayerDelegate>(player);

    var kept = new List<string>();
    foreach ((string name, IInventory inventory) in inventories)
      if (name != GlobalConstants.creativeInvClassName)
        kept.AddRange(ClosedLineWorld.Codes(inventory));
    Assert.Equal(["game:ingot-iron", "game:ingot-iron"], kept);
    Assert.Equal(
      ["ppex:pipe-straight-ns-iron"],
      ClosedLineWorld.Codes(inventories[GlobalConstants.creativeInvClassName])
    );
    Assert.Equal([0], modified);
  }

  // Fails when the chunk sweep empties nothing, sweeps a chunk that did not newly load, skips the
  // tool rack, leaves an emptied ground storage in its cell, or marks dirty a container it emptied
  // nothing from, or not one it did.
  [Fact]
  public void A_vanilla_chest_keeps_only_the_ingot_after_its_chunk_loads() {
    var world = new TestWorld();
    var chest = new BlockEntityGenericTypedContainer();
    world.Place(new BlockPos(0, 1, 0), StandIn("game:chest-east", 1), chest);
    world.Initialize(chest);
    chest.Inventory[0].Itemstack = new ItemStack(Closed.Pipe);
    chest.Inventory[1].Itemstack = new ItemStack(Closed.Mold);
    chest.Inventory[2].Itemstack = new ItemStack(Closed.Ingot);
    var rack = new BlockEntityToolrack {
      Api = world.Api,
      inventory = TestInventory.Of(world, 4, "toolrack-1"),
    };
    world.Place(new BlockPos(1, 1, 0), StandIn("game:toolrack-east", 2), rack);
    rack.inventory[0].Itemstack = new ItemStack(Closed.Mold);
    rack.inventory[1].Itemstack = new ItemStack(Closed.Ingot);
    var ground = new BlockEntityGroundStorage { Api = world.Api };
    var groundPos = new BlockPos(2, 1, 0);
    world.Place(groundPos, StandIn("game:groundstorage", 3), ground);
    ground.Inventory[0].Itemstack = new ItemStack(Closed.Pipe);
    var mold = new BlockEntityToolMold { Api = world.Api };
    world.Place(
      new BlockPos(3, 1, 0),
      StandIn("game:toolmold-burned-anvil", 4),
      mold
    );
    var moldRack = new BlockEntityMoldRack { Api = world.Api };
    world.Place(
      new BlockPos(4, 1, 0),
      StandIn("game:moldrack-normal", 5),
      moldRack
    );
    moldRack.Inventory[0].Itemstack = new ItemStack(Closed.Ingot);
    var blockEntities = new Dictionary<BlockPos, BlockEntity> {
      [chest.Pos] = chest,
      [rack.Pos] = rack,
      [groundPos] = ground,
      [mold.Pos] = mold,
      [moldRack.Pos] = moldRack,
    };
    IWorldChunk chunk = Substitute.For<IWorldChunk>();
    chunk.BlockEntities.Returns(blockEntities);

    Load(chunk, EnumChunkDirtyReason.MarkedDirty);
    Assert.Equal(3, ClosedLineWorld.Codes(chest.Inventory).Count);
    Load(chunk, EnumChunkDirtyReason.NewlyLoaded);

    Assert.Equal(["game:ingot-iron"], ClosedLineWorld.Codes(chest.Inventory));
    Assert.Equal(["game:ingot-iron"], ClosedLineWorld.Codes(rack.inventory));
    Assert.Same(world.Air, world.GetBlock(groundPos));
    Assert.Null(world.GetBlockEntity(groundPos));
    world.Accessor.Received().MarkBlockEntityDirty(chest.Pos);
    world.Accessor.DidNotReceive().MarkBlockEntityDirty(moldRack.Pos);
    Assert.Equal(
      ["game:ingot-iron"],
      ClosedLineWorld.Codes(moldRack.Inventory)
    );
  }

  // Fails when the sweep does not skip the block entities of ppex and smex blocks: the hopper
  // loses its pipe and mold.
  [Fact]
  public void A_smex_hopper_keeps_its_own_inventory() {
    var hopper = new BlockEntityHopperReinforced {
      Block = Closed.World.World.GetBlock(
        new AssetLocation("smex:hopperreinforced")
      ),
      Pos = new BlockPos(0, 1, 0),
    };
    Assert.NotNull(hopper.Block);
    hopper.Inventory[0].Itemstack = new ItemStack(Closed.Pipe);
    hopper.Inventory[1].Itemstack = new ItemStack(Closed.Mold);
    hopper.Inventory[2].Itemstack = new ItemStack(Closed.Ingot);
    IWorldChunk chunk = Substitute.For<IWorldChunk>();
    chunk.BlockEntities.Returns(
      new Dictionary<BlockPos, BlockEntity> { [hopper.Pos] = hopper }
    );

    Load(chunk, EnumChunkDirtyReason.NewlyLoaded);

    Assert.Equal(
      [
        "ppex:pipe-straight-ns-iron",
        Closed.Mold.Code.ToString(),
        "game:ingot-iron",
      ],
      ClosedLineWorld.Codes(hopper.Inventory)
    );
  }

  // Fails when the spawn or the load sweep kills nothing, or kills every dropped item.
  [Fact]
  public void A_dropped_ppex_pipe_is_removed_on_spawn_and_a_smex_mold_on_load() {
    var pipe = new EntityItem { Itemstack = new ItemStack(Closed.Pipe) };
    var ingot = new EntityItem { Itemstack = new ItemStack(Closed.Ingot) };
    var mold = new EntityItem { Itemstack = new ItemStack(Closed.Mold) };

    Closed.World.Api.Event.OnEntitySpawn += Raise.Event<EntityDelegate>(pipe);
    Closed.World.Api.Event.OnEntitySpawn += Raise.Event<EntityDelegate>(ingot);
    Closed.World.Api.Event.OnEntityLoaded += Raise.Event<EntityDelegate>(mold);

    Assert.False(pipe.Alive);
    Assert.Equal(EnumDespawnReason.Removed, pipe.DespawnReason?.Reason);
    Assert.False(mold.Alive);
    Assert.Equal(EnumDespawnReason.Removed, mold.DespawnReason?.Reason);
    Assert.True(ingot.Alive);
  }

  // Fails when the start does not sweep what the world already holds.
  [Fact]
  public void The_chunks_and_items_loaded_before_the_start_are_swept() {
    Assert.Equal(
      ["game:ingot-iron"],
      ClosedLineWorld.Codes(Closed.StartRack.Inventory)
    );
    Assert.False(Closed.StartDrop.Alive);
  }

  // Fails when the join sweep gives no metal, gives one form for the other, ignores the stack size,
  // reads only one of the two unit keys, or loses what the inventory has no room for.
  [Fact]
  public void A_joining_player_keeps_the_metal_of_molds_and_barrels() {
    TestPlayer joiner = Closed.World.Player("metalkeeper");
    IServerPlayer player = Assert.IsAssignableFrom<IServerPlayer>(
      joiner.ServerPlayer
    );
    var bag = TestInventory.Of(Closed.World, 3, "backpack-metalkeeper");
    var cursor = TestInventory.Of(Closed.World, 1, "mouse-metalkeeper");
    bag[0].Itemstack = Filled(Closed.Mold, MoltenContents.MoldUnitsKey, 200);
    bag[1].Itemstack = Filled(Barrel, MoltenContents.BarrelUnitsKey, 137);
    cursor[0].Itemstack = Filled(Closed.Mold, MoltenContents.MoldUnitsKey, 60);
    cursor[0].Itemstack.StackSize = 2;
    player.InventoryManager.Inventories.Returns(
      new Dictionary<string, IInventory> {
        [GlobalConstants.backpackInvClassName] = bag,
        [GlobalConstants.mousecursorInvClassName] = cursor,
      }
    );
    List<string> dropped = Dropped(Closed.World);

    Closed.World.Api.Event.PlayerJoin += Raise.Event<PlayerDelegate>(player);

    Assert.Equal(
      ["2 game:ingot-iron", "1 game:ingot-iron", "7 game:metalbit-iron"],
      Counts(bag)
    );
    Assert.Equal(["1 game:ingot-iron"], Counts(cursor));
    Assert.Equal(["4 game:metalbit-iron"], dropped);
  }

  // Fails when the metal goes into a slot that refuses it, or a slot gets more than it holds.
  [Fact]
  public void Metal_fills_only_slots_that_take_it_and_the_rest_is_dropped() {
    var inventory = TestInventory.Of(Closed.World, 3, "narrow-1");
    foreach (ItemSlot slot in inventory)
      slot.MaxSlotStackSize = 1;
    inventory[1].StorageType = EnumItemStorageFlags.Backpack;
    inventory[0].Itemstack = Filled(
      Closed.Mold,
      MoltenContents.MoldUnitsKey,
      300
    );
    var dropped = new List<string>();

    int emptied = ClosedLineSweep.FromInventory(
      inventory,
      Closed.World.World,
      stack => dropped.Add(Count(stack))
    );

    Assert.Equal(1, emptied);
    Assert.Equal(["1 game:ingot-iron", "1 game:ingot-iron"], Counts(inventory));
    Assert.True(inventory[1].Empty);
    Assert.Equal(["1 game:ingot-iron"], dropped);
  }

  // Fails when the chunk sweep gives no metal, or puts it back into a ground storage.
  [Fact]
  public void A_chest_and_a_ground_storage_keep_the_metal_of_a_mold() {
    TestWorld world = Closed.World;
    var chest = new BlockEntityGenericTypedContainer();
    world.Place(
      new BlockPos(0, 150, 0),
      StandIn("game:chest-east", 64001),
      chest
    );
    world.Initialize(chest);
    chest.Inventory[0].Itemstack = Filled(
      Closed.Mold,
      MoltenContents.MoldUnitsKey,
      200
    );
    var ground = new BlockEntityGroundStorage { Api = world.Api };
    var groundPos = new BlockPos(2, 150, 0);
    world.Place(groundPos, StandIn("game:groundstorage", 64002), ground);
    ground.Inventory[0].Itemstack = Filled(
      Closed.Mold,
      MoltenContents.MoldUnitsKey,
      100
    );
    IWorldChunk chunk = Substitute.For<IWorldChunk>();
    chunk.BlockEntities.Returns(
      new Dictionary<BlockPos, BlockEntity> {
        [chest.Pos] = chest,
        [groundPos] = ground,
      }
    );
    List<string> dropped = Dropped(world);

    Load(chunk, EnumChunkDirtyReason.NewlyLoaded);

    Assert.Equal(["2 game:ingot-iron"], Counts(chest.Inventory));
    Assert.Equal(["1 game:ingot-iron"], dropped);
    Assert.Same(world.Air, world.GetBlock(groundPos));
  }

  // Fails when a dropped mold with metal is killed, or keeps only its ingots or only its rest.
  [Theory]
  [InlineData(200, "2 game:ingot-iron")]
  [InlineData(137, "27 game:metalbit-iron")]
  public void A_dropped_mold_turns_into_its_metal(int units, string left) {
    var spawned = new EntityItem {
      Itemstack = Filled(Closed.Mold, MoltenContents.MoldUnitsKey, units),
    };
    var loaded = new EntityItem {
      Itemstack = Filled(Closed.Mold, MoltenContents.MoldUnitsKey, units),
    };

    Closed.World.Api.Event.OnEntitySpawn += Raise.Event<EntityDelegate>(
      spawned
    );
    Closed.World.Api.Event.OnEntityLoaded += Raise.Event<EntityDelegate>(
      loaded
    );

    Assert.True(spawned.Alive);
    Assert.True(loaded.Alive);
    Assert.Equal(left, Count(spawned.Itemstack));
    Assert.Equal(left, Count(loaded.Itemstack));
  }

  // Fails when a drop that carries metal is left out whole, or metal that is smex's own is kept.
  [Fact]
  public void A_broken_block_drops_the_metal_of_the_mold_it_held() {
    ItemStack slag = Filled(Closed.Mold, MoltenContents.MoldUnitsKey, 100);
    MoltenContents.Write(
      slag,
      MoltenContents.MoldUnitsKey,
      new ItemStack(Closed.World.World.GetItem(new AssetLocation("smex:slag"))),
      100
    );

    ItemStack[] drops = ClosedLinePatches.WithoutOldLine(
      Closed.World.World,
      [
        new ItemStack(Closed.Pipe),
        Filled(Closed.Mold, MoltenContents.MoldUnitsKey, 105),
        slag,
        new ItemStack(Closed.Ingot),
      ]
    );

    Assert.Equal(
      ["1 game:ingot-iron", "1 game:metalbit-iron", "1 game:ingot-iron"],
      drops.Select(Count)
    );
  }

  private static Block Barrel =>
    Closed.OldLine.OfType<Block>().First(b => b is BlockMoltenBarrel);

  private static ItemStack Filled(Block holder, string unitsKey, int units) {
    if (
      Closed.World.World.GetItem(new AssetLocation("game:metalbit-iron"))
      == null
    )
      Closed.World.RegisterItem("game:metalbit-iron");
    var stack = new ItemStack(holder);
    MoltenContents.Write(stack, unitsKey, new ItemStack(Closed.Ingot), units);
    return stack;
  }

  private static List<string> Dropped(TestWorld world) {
    var dropped = new List<string>();
    world
      .World.When(w =>
        w.SpawnItemEntity(
          Arg.Any<ItemStack>(),
          Arg.Any<Vec3d>(),
          Arg.Any<Vec3d>()
        )
      )
      .Do(ci => dropped.Add(Count(ci.ArgAt<ItemStack>(0))));
    return dropped;
  }

  private static List<string> Counts(IInventory inventory) =>
    [
      .. inventory
        .Where(slot => slot.Itemstack != null)
        .Select(slot => Count(slot.Itemstack)),
    ];

  private static string Count(ItemStack stack) =>
    $"{stack.StackSize} {stack.Collectible.Code}";

  private static void Load(IWorldChunk chunk, EnumChunkDirtyReason reason) =>
    Closed.World.Api.Event.ChunkDirty += Raise.Event<ChunkDirtyDelegate>(
      new Vec3i(0, 0, 0),
      chunk,
      reason
    );

  private static Block StandIn(string code, int id) =>
    TestBlocks.Configure(new Block(), code, id);
}
