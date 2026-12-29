using System.Collections.Generic;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Molten;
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
using Vintagestory.API.Server;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The clay plug: a tap's closed state, and the one thing the blow-in ritual
/// costs.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class FurnaceTapPlugTests {
  #region Harness

  private const string FireClay = "game:clay-fire";

  private static TestWorld NewWorld() {
    var world = new TestWorld();
    // The plug is save data: both verbs are server work.
    world.World.Side.Returns(EnumAppSide.Server);
    world.RegisterItem(FireClay);
    world.RegisterItem("iiex:" + PuddlingToolItemDefinitions.RabbleCode);
    return world;
  }

  private sealed class HoleHost : BlockEntity;

  private static FurnaceTapHole Tap(TestWorld world) {
    var host = new HoleHost {
      Pos = new BlockPos(0, 12, 0),
      Block = TestBlocks.Configure(
        new Block(),
        "iiex:furnace-coldblasthearth-n",
        1,
        ("side", "north")
      ),
    };
    world.Place(host.Pos, host.Block, host);
    world.Attach(host);
    return new FurnaceTapHole(host, () => BlockFacing.NORTH, () => null);
  }

  /// <summary>A player holding <paramref name="held"/>, or nothing; both the hotbar slot and the
  /// right-hand slot are stood up.</summary>
  private static IPlayer Player(ItemStack? held = null) {
    var slot = new DummySlot(held);
    var player = Substitute.For<IPlayer>();
    var entity = Substitute.For<EntityPlayer>();
    entity.RightHandItemSlot.Returns(slot);
    player.Entity.Returns(entity);
    player.InventoryManager.ActiveHotbarSlot.Returns(slot);
    player.WorldData.CurrentGameMode.Returns(EnumGameMode.Survival);
    return player;
  }

  private static ItemStack Rabble(TestWorld world) =>
    new(
      world.World.GetItem(
        new AssetLocation("iiex:" + PuddlingToolItemDefinitions.RabbleCode)
      )!
    );

  private static ItemStack Clay(TestWorld world, int count) =>
    new(world.World.GetItem(new AssetLocation(FireClay))!, count);

  /// <summary>Right-clicks the tap with whatever the player is holding.</summary>
  private static bool Click(
    TestWorld world,
    FurnaceTapHole tap,
    IPlayer player
  ) =>
    FurnaceTapVerbs.Interact(
      world.World,
      player,
      new BlockSelection { Position = tap.Pos.Copy() },
      tap
    );

  private static ItemStack IronStack(TestWorld world) =>
    new(world.World.GetItem(new AssetLocation("game:ingot-iron"))!, 20);

  #endregion

  #region The plug is the closed state

  [Fact]
  public void A_newly_built_tap_is_plugged_and_pours_nothing() {
    // A newly built tap defaults to plugged.
    var world = NewWorld();
    world.RegisterItem("game:ingot-iron", 1500f);
    var tap = Tap(world);

    Assert.True(tap.IsPlugged);
    Assert.False(tap.IsPouring);
    Assert.Equal(0, tap.TryPourMetal(IronStack(world), 1400f));
  }

  // Fails with a hole's plug synced without a redraw.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Breaking_the_plug_out_redraws_the_host(bool partCell) {
    var world = NewWorld();
    FurnaceTapHole tap = Tap(world);
    var host = world.World.BlockAccessor.GetBlockEntity(tap.Pos)!;
    if (partCell)
      tap = new FurnaceTapHole(
        host,
        tap.Pos.EastCopy(),
        new MoltenSpout(new Vec3f(8f, 8f, 0f), 0f, 4f, 4f),
        0f,
        () => BlockFacing.NORTH,
        () => null
      );
    IBlockAccessor blocks = world.World.BlockAccessor;
    blocks.ClearReceivedCalls();

    tap.SetPlugged(false);

    blocks.Received(1).MarkBlockDirty(host.Pos, Arg.Any<IPlayer>());
  }

  [Fact]
  public void Plug_breaks_out_with_the_rabble() {
    // Breaking gives nothing back and the bar is not consumed.
    var world = NewWorld();
    var tap = Tap(world);
    IPlayer player = Player(Rabble(world));

    Assert.True(Click(world, tap, player));

    Assert.False(tap.IsPlugged);
    Assert.Equal(0, IiexValues.TapUnplugClayRefund);
    Assert.Equal(1, player.InventoryManager.ActiveHotbarSlot.StackSize);
  }

  // Fails when a broken-out plug returns no clay, a creative player is paid, or a refund of zero gives a stack.
  [Theory]
  [InlineData(3, EnumGameMode.Survival, 3)]
  [InlineData(3, EnumGameMode.Creative, 0)]
  [InlineData(0, EnumGameMode.Survival, 0)]
  public void A_broken_out_plug_returns_the_set_clay(
    int refund,
    EnumGameMode mode,
    int given
  ) {
    var world = NewWorld();
    var tap = Tap(world);
    IPlayer player = Player(Rabble(world));
    player.WorldData.CurrentGameMode.Returns(mode);
    var taken = new List<int>();
    player
      .InventoryManager.TryGiveItemstack(Arg.Any<ItemStack>(), Arg.Any<bool>())
      .Returns(call => {
        taken.Add(call.Arg<ItemStack>().StackSize);
        call.Arg<ItemStack>().StackSize = 0;
        return true;
      });

    IiexValues.Edit(c => c.TapUnplugClayRefund = refund);
    try {
      Assert.True(Click(world, tap, player));
    } finally {
      IiexValues.Edit(c => c.TapUnplugClayRefund = 0);
    }

    Assert.False(tap.IsPlugged);
    Assert.Equal(given == 0 ? [] : [given], taken);
  }

  // Fails when the puddling hearth's tap returns no clay.
  [Fact]
  public void The_puddling_tap_returns_the_set_clay_too() {
    var (furnace, rig) = FireboxTickTests.LoadedPuddler();
    var world = rig.World;
    world.World.Side.Returns(EnumAppSide.Server);
    world.RegisterItem(FireClay);
    world.RegisterItem("iiex:" + PuddlingToolItemDefinitions.RabbleCode);
    PuddlingTapTests.WorkedOut(furnace.Hearth);
    furnace.SetPlugged(true);
    IPlayer player = Player(Rabble(world));
    var taken = new List<int>();
    player
      .InventoryManager.TryGiveItemstack(Arg.Any<ItemStack>(), Arg.Any<bool>())
      .Returns(call => {
        taken.Add(call.Arg<ItemStack>().StackSize);
        call.Arg<ItemStack>().StackSize = 0;
        return true;
      });

    IiexValues.Edit(c => c.TapUnplugClayRefund = 2);
    try {
      ReflectionHelpers.Invoke(
        TestBlocks.Configure(
          new BlockPuddlingHearth(),
          "iiex:furnace-puddlinghearth-n",
          2,
          ("side", "north")
        ),
        "WorkTap",
        new StructureClick(
          world.World,
          player,
          new BlockSelection { Position = furnace.Pos },
          furnace.Pos,
          null,
          player.InventoryManager.ActiveHotbarSlot.Itemstack,
          Shift: false,
          Ctrl: false
        ),
        furnace
      );
    } finally {
      IiexValues.Edit(c => c.TapUnplugClayRefund = 0);
    }

    Assert.False(furnace.IsPlugged);
    Assert.Equal([2], taken);
  }

  [Fact]
  public void Bare_hand_is_refused_at_the_plug() {
    var world = NewWorld();
    var tap = Tap(world);
    var player = Substitute.For<IPlayer, IServerPlayer>();
    var slot = new DummySlot();
    var entity = Substitute.For<EntityPlayer>();
    entity.RightHandItemSlot.Returns(slot);
    player.Entity.Returns(entity);
    player.InventoryManager.ActiveHotbarSlot.Returns(slot);
    player.WorldData.CurrentGameMode.Returns(EnumGameMode.Survival);

    Assert.True(Click(world, tap, player));

    Assert.True(tap.IsPlugged);
    ((IServerPlayer)player)
      .Received(1)
      .SendIngameError("iiex-tap-plugneedsrabble");
  }

  [Fact]
  public void Other_items_keep_their_use_at_a_plugged_tap() {
    var world = NewWorld();
    world.RegisterItem("game:ingot-iron", 1500f);
    var tap = Tap(world);

    Assert.False(Click(world, tap, Player(IronStack(world))));
    Assert.False(Click(world, tap, Player(Clay(world, 6))));

    Assert.True(tap.IsPlugged);
  }

  [Fact]
  public void Fire_clay_stops_an_open_tap_again_and_is_consumed() {
    var world = NewWorld();
    var tap = Tap(world);
    tap.SetPlugged(false);

    ItemStack clay = Clay(world, IiexValues.TapPlugClayCost + 3);
    IPlayer player = Player(clay);

    Assert.True(Click(world, tap, player));

    Assert.True(tap.IsPlugged);
    Assert.Equal(3, player.InventoryManager.ActiveHotbarSlot.StackSize);
  }

  [Fact]
  public void Too_little_clay_leaves_the_tap_open_and_takes_nothing() {
    // Guards against closing on a payment it could not take.
    var world = NewWorld();
    var tap = Tap(world);
    tap.SetPlugged(false);

    int short_ = IiexValues.TapPlugClayCost - 1;
    Assert.True(
      short_ > 0,
      "the cost must exceed one for this case to mean anything"
    );
    IPlayer player = Player(Clay(world, short_));

    Assert.True(Click(world, tap, player));

    Assert.False(tap.IsPlugged);
    Assert.Equal(short_, player.InventoryManager.ActiveHotbarSlot.StackSize);
  }

  // Fails when the client passes a click the server refuses with a message: it then never reaches the server.
  [Theory]
  [InlineData(true, true)]
  [InlineData(true, false)]
  [InlineData(false, true)]
  [InlineData(false, false)]
  public void A_click_the_plug_refuses_is_the_taps_on_either_side(
    bool client,
    bool plugged
  ) {
    var world = NewWorld();
    world.World.Side.Returns(client ? EnumAppSide.Client : EnumAppSide.Server);
    var tap = Tap(world);
    tap.SetPlugged(plugged);
    ItemStack? held = plugged
      ? null
      : Clay(world, IiexValues.TapPlugClayCost - 1);

    Assert.True(Click(world, tap, Player(held)));
  }

  [Fact]
  public void A_creative_player_plugs_without_paying() {
    var world = NewWorld();
    var tap = Tap(world);
    tap.SetPlugged(false);

    IPlayer player = Player(Clay(world, IiexValues.TapPlugClayCost));
    player.WorldData.CurrentGameMode.Returns(EnumGameMode.Creative);

    Assert.True(Click(world, tap, player));

    Assert.True(tap.IsPlugged);
    Assert.Equal(
      IiexValues.TapPlugClayCost,
      player.InventoryManager.ActiveHotbarSlot.StackSize
    );
  }

  [Fact]
  public void A_held_item_that_is_not_fire_clay_does_not_work_the_plug() {
    // Both directions: only the rabble breaks a plug, only fire clay makes one.
    var world = NewWorld();
    world.RegisterItem("game:ingot-iron", 1500f);
    var tap = Tap(world);
    IPlayer holding = Player(IronStack(world));

    Assert.False(Click(world, tap, holding));
    Assert.True(tap.IsPlugged);

    tap.SetPlugged(false);
    Assert.False(Click(world, tap, holding));
    Assert.False(tap.IsPlugged);
  }

  #endregion

  #region Persistence

  // Fails when the hearth declares neither hole or shares one key between them.
  [Fact]
  public void TapHole_PlugSurvivesReload() {
    var world = NewWorld();
    BlockEntityBlastFurnaceCold src = Hearth(world);
    src.IronHole.SetPlugged(false);

    var tree = new TreeAttribute();
    src.ToTreeAttributes(tree);

    BlockEntityBlastFurnaceCold dst = Hearth(world);
    Assert.True(dst.IronHole.IsPlugged);
    dst.FromTreeAttributes(tree, world.World);

    Assert.False(dst.IronHole.IsPlugged);
    Assert.True(dst.IronHole.IsPouring);
    Assert.True(dst.SlagHole.IsPlugged);
  }

  private static BlockEntityBlastFurnaceCold Hearth(TestWorld world) {
    var furnace = new BlockEntityBlastFurnaceCold {
      Pos = new BlockPos(0, 16, 0),
      Block = TestBlocks.Configure(
        new BlockColdBlastHearth(),
        "iiex:furnace-coldblasthearth-n",
        2,
        ("side", "north")
      ),
    };
    world.Attach(furnace);
    return furnace;
  }

  #endregion

  #region An open tap stays open

  [Fact]
  public void An_open_tap_with_no_canal_below_still_opens_and_pours_nothing() {
    // Opens with no canal below; delivering still requires one.
    var world = NewWorld();
    world.RegisterItem("game:ingot-iron", 1500f);
    var tap = Tap(world);

    Assert.True(Click(world, tap, Player(Rabble(world))));

    Assert.False(tap.IsPlugged);
    Assert.Equal(0, tap.TryPourMetal(IronStack(world), 1400f));
  }

  [Fact]
  public void An_open_tap_that_has_drained_everything_stays_open() {
    // No self-closing path: an opened tap stays open until re-plugged.
    var world = NewWorld();
    world.RegisterItem("game:ingot-iron", 1500f);
    var tap = Tap(world);
    tap.SetPlugged(false);

    for (int i = 0; i < 5; i++)
      Assert.Equal(0, tap.TryPourMetal(IronStack(world), 1400f));

    Assert.False(tap.IsPlugged);
  }

  #endregion
}
