using System;
using System.Collections.Generic;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using SteelmakingExpanded.BlockNetworkMolten.BlockEntities;
using SteelmakingExpanded.BlockNetworkMolten.Blocks;
using SteelmakingExpanded.BlockStructures.BlastFurnace.BlockEntities;
using SteelmakingExpanded.BlockStructures.BlastFurnace.Blocks;
using SteelmakingExpanded.Patches;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>
/// A padlock on the blocks that hold or carry molten metal and on the reinforced hopper: what a
/// stranger, the owner and a member of the owner's group get done there with a click, and with a
/// crucible held over it by a sneaking player, whose use goes past the block.
/// </summary>
public sealed class MoltenPadlockTests : IDisposable {
  private const string Owner = "founder";
  private const string Stranger = "stranger";
  private const string Member = "member";
  private const int Group = 7;
  private const int Units = 100;
  private const float Hot = 1700f;

  private static readonly BlockPos At = new(3, 4, 5);

  private readonly HarmonyFixture _patches = new(
    "legacytest.moltenpadlock",
    typeof(ToolMoldPatches).Assembly
  );
  private readonly TestWorld _world = new();

  public MoltenPadlockTests() {
    TestLang.Init();
    MoltenClock.RegisterMetals(_world);
    _world.RegisterNetwork("molten", s => new MoltenNetwork(s));
    _world.StartModSystem<ModSystemBlockReinforcement>();
  }

  public void Dispose() => _patches.Dispose();

  #region A crucible held by a sneaking player

  // Red without the crucible patch on the step: vanilla finds the sink past the block.
  [Theory]
  [InlineData("barrel", Stranger, false)]
  [InlineData("barrel", Owner, true)]
  [InlineData("barrel", Member, true)]
  [InlineData("start", Stranger, false)]
  [InlineData("start", Owner, true)]
  [InlineData("start", Member, true)]
  [InlineData("mold", Stranger, false)]
  [InlineData("mold", Owner, true)]
  [InlineData("mold", Member, true)]
  public void A_locked_sink_takes_a_crucible_from_those_who_hold_the_lock(
    string sink,
    string who,
    bool pours
  ) {
    BlockEntity be = Stand(sink);
    Padlock();
    TestPlayer player = Player(who);

    EnumHandHandling handling = player.UseHeld(
      At,
      Crucible(Hot),
      null,
      null,
      sneak: true,
      ctrl: false,
      seconds: 1.5f
    );

    Assert.Equal(EnumHandHandling.PreventDefault, handling);
    Assert.Equal(pours, Held(be) > 0);
    Assert.Equal(Units - Held(be), Left(player));
  }

  // Red with the step left to vanilla: a lock put on during the pour does not end it.
  [Theory]
  [InlineData("barrel")]
  [InlineData("start")]
  [InlineData("mold")]
  public void A_step_alone_pours_nothing_into_a_strangers_locked_sink(
    string sink
  ) {
    BlockEntity be = Stand(sink);
    TestPlayer player = Player(Stranger);
    player.Hold(Crucible(Hot));
    Assert.True(Step(player));
    int before = Held(be);
    Assert.True(before > 0);

    Padlock();

    Assert.False(Step(player));
    Assert.Equal(before, Held(be));
  }

  // Red with the start left to vanilla, which passes a set crucible's use on to the item.
  [Theory]
  [InlineData("barrel")]
  [InlineData("start")]
  [InlineData("mold")]
  public void A_set_crucible_is_not_used_on_a_strangers_locked_sink(string sink) {
    Stand(sink);
    Padlock();

    Assert.Equal(
      EnumHandHandling.PreventDefault,
      Start(Player(Stranger), 100f)
    );
    Assert.Equal(EnumHandHandling.NotHandled, Start(Player(Owner), 100f));
  }

  // Red with the patch refusing every sink, or every block that can be locked.
  [Theory]
  [InlineData("barrel")]
  [InlineData("start")]
  [InlineData("mold")]
  public void An_unlocked_sink_takes_a_crucible_from_anyone(string sink) {
    BlockEntity be = Stand(sink);
    TestPlayer player = Player(Stranger);

    player.UseHeld(At, Crucible(Hot), null, null, true, false, 1.5f);

    Assert.True(Held(be) > 0);
    Assert.Equal(Units - Held(be), Left(player));
  }

  #endregion

  #region A click on the block

  // Red without the padlock asked in the barrel's click: sneaking takes barrel and metal away.
  [Theory]
  [InlineData(Stranger, true)]
  [InlineData(Owner, false)]
  [InlineData(Member, false)]
  public void A_strangers_click_does_not_carry_a_locked_barrel_off(
    string who,
    bool stays
  ) {
    Stand("barrel");
    Padlock();
    TestPlayer player = Player(who);

    Assert.True(player.Interact(At, sneak: true));

    Assert.Equal(stays, _world.GetBlockEntity(At) != null);
    Assert.Equal(stays, player.ActiveSlot.Empty);
  }

  // Red without the padlock asked in the block's click.
  [Theory]
  [InlineData("tap", Stranger, false)]
  [InlineData("tap", Owner, true)]
  [InlineData("pedestal", Stranger, false)]
  [InlineData("pedestal", Owner, true)]
  public void A_strangers_click_does_not_turn_a_locked_tap(
    string kind,
    string who,
    bool turns
  ) {
    BlockEntity be = Stand(kind);
    Padlock();
    bool before = Pouring(be);

    Assert.True(Player(who).Interact(At, ctrl: true));

    Assert.Equal(turns, Pouring(be) != before);
  }

  // Red without the padlock asked in the canal's click, and in the canal start's own.
  [Theory]
  [InlineData("straight")]
  [InlineData("start")]
  public void A_strangers_click_on_a_locked_canal_goes_no_further(string kind) {
    Stand(kind);
    Padlock();

    Assert.True(Player(Stranger).Interact(At));
    Assert.False(Player(Owner).Interact(At));
  }

  // Red without the padlock asked in the hopper's click: the bell below drops its burden.
  [Theory]
  [InlineData(Stranger, false)]
  [InlineData(Owner, true)]
  public void A_strangers_click_does_not_work_a_locked_hoppers_bell(
    string who,
    bool turns
  ) {
    BlockEntityHopperBell bell = Hopper(out _);
    Padlock();
    bool before = bell.IsDropping;

    Assert.True(Player(who).Interact(At, ctrl: true));

    Assert.Equal(turns, bell.IsDropping != before);
  }

  // Red without the padlock asked of the hopper's window packets.
  [Theory]
  [InlineData(Stranger, 0)]
  [InlineData(Owner, 1)]
  public void A_strangers_window_packet_does_not_open_a_locked_hopper(
    string who,
    int opened
  ) {
    Hopper(out BlockEntityHopperReinforced hopper);
    Padlock();
    IPlayer player = Player(who).Player;

    hopper.OnReceivedClientPacket(player, 1000, []);

    player.InventoryManager.Received(opened).OpenInventory(hopper.Inventory);
  }

  // Red with the close packet refused with the others.
  [Fact]
  public void A_window_open_when_the_padlock_goes_on_still_closes() {
    Hopper(out BlockEntityHopperReinforced hopper);
    Padlock();
    IPlayer player = Player(Stranger).Player;

    hopper.OnReceivedClientPacket(player, 1001, []);

    player.InventoryManager.Received(1).CloseInventory(hopper.Inventory);
  }

  #endregion

  #region Helpers

  private BlockEntity Stand(string kind) {
    if (kind == "mold") {
      Block mold = Lockable(MoltenClock.DoubleIngotMold());
      return MoltenClock.MoldOnTheGround(_world, At, mold);
    }
    if (kind == "barrel") {
      Block barrel = Lockable(
        TestBlocks.Configure(new BlockMoltenBarrel(), "smex:moltenbarrel", 50)
      );
      barrel.Attributes = new JsonObject(
        JObject.Parse(
          """{ "maxUnits": 800, "drop": { "type": "item", "code": "game:ingot-{metal}" } }"""
        )
      );
      var barrelBe = new BlockEntityMoltenBarrel();
      _world.Place(At, barrel, barrelBe);
      _world.Initialize(barrelBe);
      return barrelBe;
    }
    var (block, be) = MoltenClock.Cell(kind, 60);
    _world.Place(At, Lockable(block), be);
    _world.Initialize(be);
    return be;
  }

  private BlockEntityHopperBell Hopper(out BlockEntityHopperReinforced hopper) {
    var bell = new BlockEntityHopperBell();
    _world.Place(
      At.DownCopy(),
      TestBlocks.Configure(new Block(), "smex:hopperbell", 71),
      bell
    );
    _world.Attach(bell);
    hopper = new BlockEntityHopperReinforced();
    _world.Place(
      At,
      Lockable(
        TestBlocks.Configure(
          new BlockHopperReinforced(),
          "smex:hopperreinforced",
          70
        )
      ),
      hopper
    );
    _world.Initialize(hopper);
    return bell;
  }

  private static Block Lockable(Block block) {
    block.BlockBehaviors = [new BlockBehaviorLockable(block)];
    return block;
  }

  private void Padlock() {
    byte[] data = SerializerUtil.Serialize(
      new Dictionary<int, BlockReinforcement> {
        [(At.Y % 32 << 16) | (At.Z % 32 << 8) | (At.X % 32)] = new() {
          PlayerUID = _world.Player(Owner).Player.PlayerUID,
          GroupUid = Group,
          Strength = 1,
          Locked = true,
        },
      }
    );
    _world
      .Accessor.GetChunkAtBlockPos(At)
      .GetModdata("reinforcements")
      .Returns(data);
  }

  private TestPlayer Player(string name) {
    TestPlayer player = _world.Player(name);
    player.GameMode = EnumGameMode.Survival;
    player
      .Player.GetGroup(Arg.Any<int>())
      .Returns(c =>
        name == Member && c.Arg<int>() == Group
          ? new PlayerGroupMembership { GroupUid = Group }
          : null!
      );
    Item tongs = _world.RegisterItem("game:tongs");
    tongs.StorageFlags = EnumItemStorageFlags.Offhand;
    tongs.Attributes = new JsonObject(
      JObject.Parse("""{ "heatResistant": true }""")
    );
    player.HoldOffHand(new ItemStack(tongs));
    return player;
  }

  private ItemStack Crucible(float temp) {
    Block block = TestBlocks.Configure(
      new BlockSmeltedContainer(),
      "game:crucible-blue-smelted",
      161
    );
    var stack = new ItemStack(block);
    ((BlockSmeltedContainer)block).SetContents(
      stack,
      MoltenMetal.CreateStack(_world.World, MoltenClock.Iron, temp)!,
      Units
    );
    block.SetTemperature(_world.World, stack, temp);
    return stack;
  }

  private EnumHandHandling Start(TestPlayer player, float temp) {
    player.Hold(Crucible(temp));
    var handling = EnumHandHandling.NotHandled;
    player.ActiveSlot.Itemstack.Collectible.OnHeldInteractStart(
      player.ActiveSlot,
      player.Entity,
      Aim(),
      null,
      true,
      ref handling
    );
    return handling;
  }

  private static bool Step(TestPlayer player) =>
    player.ActiveSlot.Itemstack.Collectible.OnHeldInteractStep(
      1f,
      player.ActiveSlot,
      player.Entity,
      Aim(),
      null
    );

  private static BlockSelection Aim() =>
    new() {
      Position = At.Copy(),
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 1, 0.5),
    };

  private static bool Pouring(BlockEntity be) =>
    be is BlockEntityMoltenCanalTap tap
      ? tap.IsPouring
      : ((BlockEntityMoltenCanalMoldPedestal)be).IsPouring;

  private static int Left(TestPlayer player) =>
    player.ActiveSlot.Itemstack.Attributes.GetInt("units");

  private static int Held(BlockEntity be) =>
    be switch {
      BlockEntityMoltenBarrel barrel => barrel.CurrentUnitAmount,
      BlockEntityToolMold mold => mold.FillLevel,
      _ => (int)((BlockEntityMoltenCanal)be).CellAmount,
    };

  #endregion
}
