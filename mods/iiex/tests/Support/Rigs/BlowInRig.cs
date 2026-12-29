using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.Items;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Tests;

/// <summary>Lights a furnace for scenes that need one already burning, through the hearth's tap-cell interaction.</summary>
public static class BlowInRig {
  private const string LitTorchCode = "game:torch-basic-lit-up";

  /// <summary>The game's lit torch, a <see cref="BlockTorch"/> wearing vanilla's <c>CanIgnite</c> behaviour, registered in <paramref name="world"/>.</summary>
  public static ItemStack LitTorch(TestWorld world) {
    Block torch = TestBlocks.Configure(
      new BlockTorch(),
      LitTorchCode,
      940,
      ("state", "lit")
    );
    var canIgnite = new BlockBehaviorCanIgnite(torch);
    torch.BlockBehaviors = [canIgnite];
    torch.CollectibleBehaviors = [canIgnite];
    world.Register(torch);
    torch.OnLoaded(world.Api);
    return new ItemStack(torch);
  }

  /// <summary>The game's firestarter, registered in <paramref name="world"/> and loaded, for a hold through
  /// the client's click order.</summary>
  public static ItemStack Firestarter(TestWorld world) {
    var firestarter = new ItemFirestarter {
      Code = new AssetLocation("game:firestarter"),
      ItemId = 7001,
      Durability = 10,
      Attributes = JsonObject.FromJson("{\"igniteAnimation\":\"startfire\"}"),
    };
    world.Register(firestarter);
    firestarter.OnLoadedNative(world.Api);
    firestarter.OnLoaded(world.Api);
    return new ItemStack(firestarter);
  }

  /// <summary>The rabbling bar, registered in <paramref name="world"/> on first use: the one tool that breaks a tap's plug.</summary>
  public static ItemStack Rabble(TestWorld world) {
    var code = new AssetLocation(
      "iiex",
      PuddlingToolItemDefinitions.RabbleCode
    );
    return new ItemStack(
      world.World.GetItem(code) ?? world.RegisterItem(code.ToString())
    );
  }

  /// <summary>Lights <paramref name="furnace"/> through <paramref name="tap"/>'s cell, leaving the tap as it was
  /// found; with no tap, through the furnace's own cell with no click. A shaft furnace is lit as with its blower
  /// running unless <paramref name="blowerOn"/> is false.</summary>
  public static void BlowIn(
    TestWorld world,
    BlockEntityFurnaceCore furnace,
    FurnaceTapHole? tap = null,
    bool blowerOn = true
  ) {
    if (blowerOn && furnace is BlockEntityShaftFurnace)
      ReflectionHelpers.SetField(furnace, "_blastPassing", true);

    if (tap == null) {
      furnace.TryLightFromTap(furnace.Pos);
      return;
    }

    bool wasPlugged = tap.IsPlugged;
    if (wasPlugged)
      Click(world, tap, Rabble(world));

    Torch(world, tap);

    if (wasPlugged)
      tap.SetPlugged(true);
  }

  /// <summary>The flame alone: a lit torch held on <paramref name="tap"/>'s cell with Shift down until the game ends
  /// the hold at vanilla's 3.2 s, whatever state the tap is in.</summary>
  public static void Torch(TestWorld world, FurnaceTapHole tap) {
    StandFiller(world, tap);
    TestPlayer player = world.Player();
    player.Player.CurrentBlockSelection.Returns(
      new BlockSelection { Position = tap.Pos.Copy(), Face = BlockFacing.NORTH }
    );
    player.UseHeld(
      tap.Pos.Copy(),
      LitTorch(world),
      null,
      BlockFacing.NORTH,
      sneak: true,
      ctrl: false,
      3.2f
    );
  }

  /// <summary>Stands the structure filler the game holds at <paramref name="tap"/>'s cell, once, with vanilla's fire
  /// block registered for a hold that no hearth answers.</summary>
  public static void StandFiller(TestWorld world, FurnaceTapHole tap) {
    if (world.Accessor.GetBlockEntity(tap.Pos) is BlockEntityStructureFiller)
      return;
    world.Register(TestBlocks.Configure(new Block(), "game:fire", 999));
    var filler = TestBlocks.Configure(
      new BlockStructureFiller(),
      "exlib:structurefiller",
      998
    );
    world.Register(filler);
    var entity = new BlockEntityStructureFiller {
      Pos = tap.Pos.Copy(),
      Block = filler,
      Principal = tap.Furnace!.Pos.Copy(),
    };
    world.Place(entity.Pos, filler, entity);
    world.Attach(entity);
  }

  /// <summary>One right-click on <paramref name="tap"/>'s cell of its hearth with <paramref name="held"/>.</summary>
  /// <returns>Whether the hearth handled the click.</returns>
  public static bool Click(
    TestWorld world,
    FurnaceTapHole tap,
    ItemStack? held
  ) =>
    ((IFillerInteractionTarget)tap.Block).OnFillerInteractStart(
      world.World,
      Holding(held),
      new BlockSelection { Position = tap.Furnace!.Pos.Copy() },
      tap.Pos.Copy()
    );

  /// <summary>A player holding <paramref name="held"/> in both slots the tap reads, or an empty hand if null.</summary>
  public static IPlayer Holding(ItemStack? held) {
    var slot = new DummySlot(held);
    var player = Substitute.For<IPlayer>();
    var entity = Substitute.For<EntityPlayer>();
    entity.RightHandItemSlot.Returns(slot);
    player.Entity.Returns(entity);
    player.InventoryManager.ActiveHotbarSlot.Returns(slot);
    player.WorldData.CurrentGameMode.Returns(EnumGameMode.Survival);
    return player;
  }
}
