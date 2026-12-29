using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Blocks;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Migrations;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.Compat;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A world saved while the riveted pipe and shank ladle were called plated, loaded and migrated on the
/// harness: a placed pipe keeps the cap and fasteners it holds, a placed ladle its metal, a hearth its tuyere
/// payments, and what a broken hearth returns is the riveted tuyere.</summary>
[Collection("RccSettings")]
public class PlatedToRivetedWorldTests {
  private static BlockMigrationModSystem Sys(TestWorld world) {
    var sys = new BlockMigrationModSystem();
    ReflectionHelpers.SetField(sys, "_sapi", world.Api);
    foreach (
      (
        AssetLocation old,
        AssetLocation now
      ) in new PlatedToRivetedItems().GetRemaps(world.Api)
    )
      sys._itemRemap[old] = new BlockMigrationModSystem.ItemRemapEntry(
        world.World.GetItem(now),
        old,
        now
      );
    var blocks = new PlatedToRivetedBlocks();
    foreach (
      (AssetLocation old, AssetLocation now) in blocks.GetRemaps(world.Api)
    )
      sys._remap[old] = new BlockMigrationModSystem.RemapEntry(
        world.World.GetBlock(now),
        old,
        now,
        blocks
      );
    return sys;
  }

  private static Block Old(TestWorld world, string code, int id, string entity) {
    Block block = TestBlocks.Configure(new Block(), code, id);
    block.EntityClass = entity;
    world.Register(block);
    return block;
  }

  // Fails when a saved block code has no remap, so the old pipe is left in the world as it was.
  [Fact]
  public void A_plated_pipe_block_in_a_loaded_chunk_becomes_the_riveted_block() {
    var world = new TestWorld();
    IndustryModule.RegisterNetworkTypes(world.Networks);
    Old(world, "iiex:pipe-riveted-straight-ns", 100, "migratepipe");
    Block old = Old(world, "iiex:pipe-plated-straight-ns", 101, "migratepipe");
    world.RegisterBlockEntityFactory(
      "migratepipe",
      () => new BlockEntityPipe()
    );
    var pos = new BlockPos(2, 3, 4, 0);
    world.Place(pos, old, new BlockEntityPipe());

    int moved = (int)
      ReflectionHelpers.Invoke(
        Sys(world),
        "VisitCell",
        world.Accessor,
        pos,
        old.BlockId
      )!;

    Assert.Equal(1, moved);
    Assert.Equal(
      "iiex:pipe-riveted-straight-ns",
      world.GetBlock(pos).Code.ToString()
    );
  }

  private static (
    TestWorld World,
    BlockPos Pos,
    BlockEntity Pipe
  ) CappedPlatedPipe() {
    var world = new TestWorld();
    IndustryModule.RegisterNetworkTypes(world.Networks);
    world.RegisterItem("iiex:pipecap-riveted");
    world.RegisterItem("iiex:pipecap-plated");
    world.RegisterItem("iiex:bolt");
    Old(world, "iiex:pipe-riveted-straight-ns", 100, "migratepipe");
    Block old = Old(world, "iiex:pipe-plated-straight-ns", 101, "migratepipe");
    world.RegisterBlockEntityFactory(
      "migratepipe",
      () => {
        var be = new BlockEntityPipe();
        be.Behaviors.Add(new BEBehaviorAssembled(be));
        return be;
      }
    );
    var saved = new BlockEntityPipe();
    var record = new BEBehaviorAssembled(saved);
    saved.Behaviors.Add(record);
    record.SetCap(
      BlockFacing.NORTH,
      new ItemStack(
        world.World.GetItem(new AssetLocation("iiex:pipecap-plated")),
        1
      ),
      new ItemStack(world.World.GetItem(new AssetLocation("iiex:bolt")), 2)
    );
    record.SetFastener(
      BlockFacing.SOUTH,
      new ItemStack(world.World.GetItem(new AssetLocation("iiex:bolt")), 3)
    );
    var pos = new BlockPos(2, 3, 4, 0);
    world.Place(pos, old, saved);
    return (world, pos, saved);
  }

  // Fails when the migration does not hand the old block entity's tree to the new one: the cap, the cap's bolts
  // and the joint's bolts are then gone.
  [Fact]
  public void A_capped_plated_pipe_keeps_its_cap_and_fasteners_through_the_swap() {
    var (world, pos, _) = CappedPlatedPipe();
    BlockMigrationModSystem sys = Sys(world);

    sys.ReplaceBlock(
      world.Accessor,
      pos,
      sys._remap[new AssetLocation("iiex:pipe-plated-straight-ns")]
    );
    BEBehaviorAssembled record = world
      .GetBlockEntity(pos)!
      .GetBehavior<BEBehaviorAssembled>()!;

    Assert.Equal(
      "iiex:pipe-riveted-straight-ns",
      world.GetBlock(pos).Code.ToString()
    );
    Assert.Equal(2, record.CapFastenersAt(BlockFacing.NORTH)!.StackSize);
    Assert.Equal(3, record.FastenerAt(BlockFacing.SOUTH)!.StackSize);
    Assert.NotNull(record.CapAt(BlockFacing.NORTH));
  }

  // Fails when the stored cap is not offered the item remaps: the riveted pipe then holds a plated cap, which a
  // take-off returns as a missing item.
  [Fact]
  public void The_cap_a_plated_pipe_holds_is_the_riveted_cap_after_the_chunk_sweep() {
    var (world, pos, _) = CappedPlatedPipe();
    BlockMigrationModSystem sys = Sys(world);
    sys.ReplaceBlock(
      world.Accessor,
      pos,
      sys._remap[new AssetLocation("iiex:pipe-plated-straight-ns")]
    );
    BlockEntity pipe = world.GetBlockEntity(pos)!;

    int changed = sys.RelocateStoredCodes(pipe);

    Assert.Equal(1, changed);
    Assert.Equal(
      "iiex:pipecap-riveted",
      pipe.GetBehavior<BEBehaviorAssembled>()!
        .CapAt(BlockFacing.NORTH)!
        .Collectible.Code.ToString()
    );
  }

  // Fails when a plated ladle's block entity state is not carried to the riveted ladle: its metal is lost.
  [Theory]
  [InlineData("wet", "e")]
  [InlineData("dried", "n")]
  [InlineData("dried", "w")]
  public void A_placed_plated_ladle_keeps_its_metal_and_state(
    string daub,
    string side
  ) {
    var world = new TestWorld();
    world.RegisterItem("game:ingot-iron", 1500f);
    world.RegisterBlockEntityFactory(
      "migrateladle",
      () => new BlockEntityShankLadle()
    );
    Old(
      world,
      $"iiex:molten-shankladle-riveted-{daub}-{side}",
      100,
      "migrateladle"
    );
    Block old = Old(
      world,
      $"iiex:molten-shankladle-plated-{daub}-{side}",
      101,
      "migrateladle"
    );
    var saved = new BlockEntityShankLadle {
      MetalContent = new ItemStack(
        world.World.GetItem(new AssetLocation("game:ingot-iron"))
      ),
      CurrentUnitAmount = 240,
    };
    var pos = new BlockPos(2, 3, 4, 0);
    world.Place(pos, old, saved);
    BlockMigrationModSystem sys = Sys(world);

    sys.ReplaceBlock(world.Accessor, pos, sys._remap[old.Code]);
    var moved = (BlockEntityShankLadle)world.GetBlockEntity(pos)!;

    Assert.Equal(
      $"iiex:molten-shankladle-riveted-{daub}-{side}",
      world.GetBlock(pos).Code.ToString()
    );
    Assert.Equal(240, moved.CurrentUnitAmount);
    Assert.Equal(
      "game:ingot-iron",
      moved.MetalContent!.Collectible.Code.ToString()
    );
  }

  // Fails when the old tuyere code is not remapped as an item: the hearth keeps a payment no item answers to.
  [Fact]
  public void A_hearth_saved_with_a_plated_tuyere_pays_back_the_riveted_one_when_broken() {
    BreakReturnsTests.Register();
    var (world, player, pos) = BreakReturnsTests.StandBlock(
      BlockColdBlastHearth.Definitions("iiex").Single(),
      "iiex:furnace-coldblasthearth-n",
      DefinitionStages.Index(
        BlockColdBlastHearth.Definitions,
        ColdblasthearthLayout.Stages.NorthTuyere
      ) + 1
    );
    world.RegisterItem("iiex:plated-tuyere");
    world.RegisterItem("iiex:riveted-tuyere");
    var furnace = (BlockEntityBlastFurnaceCold)world.GetBlockEntity(pos)!;
    (
      (ExRightClickConstruction)
        ReflectionHelpers.GetField(
          furnace.GetBehavior<ExRightClickConstructable>()!,
          "rcc"
        )!
    ).StoredWildCards[HearthPartStages.TuyereNorthKey] = "iiex:riveted-tuyere";
    var tree = new TreeAttribute();
    furnace.ToTreeAttributes(tree);
    Replace(tree, "iiex:riveted-tuyere", "iiex:plated-tuyere");

    furnace.FromTreeAttributes(tree, world.World);
    Assert.Equal("iiex:plated-tuyere", Stored(furnace));
    BlockMigrationModSystem sys = Sys(world);
    sys.RelocateStoredCodes(furnace);

    Assert.Equal("iiex:riveted-tuyere", Stored(furnace));
    Assert.Equal(HearthPartStages.Riveted, furnace.TuyereNorth);
    world.Accessor.BreakBlock(pos, player.Player);
    Assert.Contains(
      world.Drops,
      s => s.Collectible.Code.ToString() == "iiex:riveted-tuyere"
    );
    Assert.DoesNotContain(
      world.Drops,
      s => s.Collectible.Code.Path.Contains("plated")
    );
  }

  // Fails when the tap reads a ladle code saved before the rename as it was: the parked ladle then resolves to no
  // block, its metal is not handed back and its shank cell stays filled.
  [Theory]
  [InlineData(
    "iiex:molten-shankladle-plated-dried-e",
    "iiex:molten-shankladle-riveted-dried-e"
  )]
  [InlineData(
    "iiex:molten-shankladle-plated-dried-w",
    "iiex:molten-shankladle-riveted-dried-w"
  )]
  [InlineData(
    "iiex:molten-shankladle-cast-dried-n",
    "iiex:molten-shankladle-cast-dried-n"
  )]
  public void A_tap_saved_with_a_parked_ladle_reads_its_code_as_it_is_called_now(
    string saved,
    string expected
  ) {
    var world = new TestWorld();
    world.RegisterItem("game:ingot-iron", 1500f);
    var tap = new BlockEntityMoltenCanalTap {
      Pos = new BlockPos(0, 0, 0),
      Block = TestBlocks.Configure(
        new Block(),
        "smex:moltencanaltap-ns",
        3,
        ("type", "tap"),
        ("orientation", "ns")
      ),
    };
    world.Attach(tap);
    var tree = new TreeAttribute();
    tap.ToTreeAttributes(tree);
    Assert.True(Set(tree, "isLadle", true));
    Assert.True(Set(tree, "ladleCode", saved));
    Assert.True(Set(tree, "ladleCurrentUnits", 120));

    var restored = new BlockEntityMoltenCanalTap {
      Pos = tap.Pos.Copy(),
      Block = tap.Block,
    };
    world.Attach(restored);
    restored.FromTreeAttributes(tree, world.World);

    Assert.True(restored.IsLadle);
    Assert.Equal(expected, restored.LadleCode!.ToString());
    Assert.Equal(120, restored.LadleCurrentUnits);
  }

  private static bool Set(ITreeAttribute tree, string key, object value) {
    bool found = false;
    foreach (string k in tree.Select(p => p.Key).ToArray())
      if (k == key) {
        switch (value) {
          case bool b:
            tree.SetBool(k, b);
            break;
          case int i:
            tree.SetInt(k, i);
            break;
          case string str:
            tree.SetString(k, str);
            break;
        }
        found = true;
      } else if (tree[k] is ITreeAttribute sub)
        found |= Set(sub, key, value);
    return found;
  }

  private static string? Stored(BlockEntityBlastFurnaceCold furnace) =>
    (
      (ExRightClickConstruction)
        ReflectionHelpers.GetField(
          furnace.GetBehavior<ExRightClickConstructable>()!,
          "rcc"
        )!
    ).StoredWildCards.GetValueOrDefault(HearthPartStages.TuyereNorthKey);

  private static void Replace(ITreeAttribute tree, string from, string to) {
    foreach (string k in tree.Select(p => p.Key).ToArray())
      if (tree[k] is StringAttribute s && s.value == from)
        tree.SetString(k, to);
      else if (tree[k] is ITreeAttribute sub)
        Replace(sub, from, to);
  }
}
