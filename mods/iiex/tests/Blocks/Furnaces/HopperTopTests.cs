using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.BlockStructures.OreProcessing;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>The top hopper on the coke oven's crowns and the calcining kiln's throat: one cell, one tank, dripping into the chamber under
/// its throat and filled through its top face or an open charge lid.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class HopperTopTests {
  #region Harness

  private static readonly BlockPos Anchor = new(0, 16, 0);

  private const string Bituminous = "game:ore-bituminouscoal";

  /// <summary>A shut coke oven with a real top hopper under the lid, and the real charge
  /// lid.</summary>
  private static (
    BlockEntityCokeOven Oven,
    StructureRig Rig,
    BlockEntityHopperTop[] Hoppers,
    BlockEntityChargeDoor[] Lids
  ) Standing(BlockEntityCokeOven? built = null) {
    BlockEntityCokeOven oven = built ?? new BlockEntityCokeOven();
    StructureRig rig = Stand(
      oven,
      BlockCokeOvenCore.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-cokeovencore",
      "north",
      complete: false
    );
    List<BlockEntityChargeDoor> closures = CloseCokeOven(rig);
    rig.Complete();
    rig.World.World.Side.Returns(EnumAppSide.Server);
    rig.World.RegisterItem("game:coke");
    rig.World.RegisterItem(Bituminous);
    rig.World.RegisterItem("iiex:burden");

    BlockEntityHopperTop[] hoppers =
    [
      .. rig
        .Cells.Where(c =>
          c.Wanted.StartsWith(
            "iiex:hopper-top",
            System.StringComparison.Ordinal
          )
        )
        .OrderBy(c => oven.LocalOf(c.Pos).X)
        .Select(c =>
        {
          Block block = TestBlocks.Configure(
            new BlockHopperTop(),
            c.Wanted,
            82,
            ("brick", "fire")
          );
          var hopper = new BlockEntityHopperTop
          {
            Pos = c.Pos.Copy(),
            Block = block,
          };
          rig.World.Place(c.Pos, block, hopper);
          rig.World.Attach(hopper);
          return hopper;
        }),
    ];

    BlockEntityChargeDoor[] lids =
    [
      .. closures
        .Where(c => c.Pos.Y == hoppers[0].Pos.Y + 1)
        .OrderBy(c => oven.LocalOf(c.Pos).X),
    ];
    foreach (BlockEntityChargeDoor lid in lids) {
      Block block = TestBlocks.Configure(
        new BlockChargeDoor(),
        "iiex:furnace-chargelid-n",
        83,
        ("type", "chargelid"),
        ("side", "north")
      );
      lid.Block = block;
      rig.World.Place(lid.Pos, block, lid);
    }
    return (oven, rig, hoppers, lids);
  }

  private const string KilnChargeCode = "iiex:kilncharge";

  /// <summary>A complete kiln with a real top hopper on its throat.</summary>
  private static (
    BlockEntityCalciningKiln Kiln,
    StructureRig Rig,
    BlockEntityHopperTop Hopper
  ) StandingKiln(BlockPos? anchor = null) {
    var kiln = new BlockEntityCalciningKiln();
    StructureRig rig = Stand(
      kiln,
      BlockKilnCore
        .Definitions("iiex")
        .Single(d =>
          (string)d.ToJson()["variantgroups"]![1]!["states"]![0]! == "fire"
        ),
      anchor ?? Anchor,
      "iiex:furnace-kilncore-fire",
      "north"
    );
    rig.World.World.Side.Returns(EnumAppSide.Server);
    rig.World.RegisterItem(KilnChargeCode);
    rig.World.RegisterItem(Bituminous);
    rig.World.RegisterItem("game:crushed-iron");

    var cell = rig.Cells.Single(c =>
      c.Wanted.StartsWith("iiex:hopper-top", System.StringComparison.Ordinal)
    );
    Block block = TestBlocks.Configure(
      new BlockHopperTop(),
      cell.Wanted,
      82,
      ("brick", "fire")
    );
    var hopper = new BlockEntityHopperTop {
      Pos = cell.Pos.Copy(),
      Block = block,
    };
    rig.World.Place(cell.Pos, block, hopper);
    rig.World.Attach(hopper);
    return (kiln, rig, hopper);
  }

  private static ItemStack ChargeOf(
    StructureRig rig,
    int units,
    float fuelPerOreUnit = 0.06f
  ) {
    var stack = new ItemStack(
      rig.World.World.GetItem(new AssetLocation(KilnChargeCode)),
      units
    );
    KilnCharge.Write(stack, fuelPerOreUnit, "game:crushed-iron");
    return stack;
  }

  private static Item Coal(StructureRig rig) =>
    rig.World.World.GetItem(new AssetLocation(Bituminous))!;

  /// <summary>One second of the drip: the calendar moves on a second's game hours, then the listener runs.</summary>
  private static void Tick(BlockEntityHopperTop hopper) {
    hopper.Api.World.Calendar.Add((float)FurnaceClock.Second);
    ReflectionHelpers.Invoke(hopper, "OnServerTick", 1f);
  }

  private static IReadOnlyList<ChargeColumn> ColumnsOf(
    BlockEntityCokeOven oven,
    IReadOnlyList<BlockPos> chamber
  ) =>
    [
      .. chamber
        .Select(c => oven.LocalOf(c))
        .Select(local => oven.ChargeColumnAt(local.X, local.Z))
        .Where(column => column != null)
        .Select(column => column!),
    ];

  private static (IServerPlayer Player, List<string> Errors) PlayerHolding(
    StructureRig rig,
    string? code,
    int units = 1,
    bool ctrl = false
  ) {
    var errors = new List<string>();
    var player = Substitute.For<IServerPlayer>();
    var entity = Substitute.For<EntityPlayer>();
    entity.Controls.CtrlKey = ctrl;
    player.Entity.Returns(entity);
    var slot =
      code == null
        ? new DummySlot()
        : new DummySlot(
          new ItemStack(rig.World.World.GetItem(new AssetLocation(code)), units)
        );
    var inv = Substitute.For<IPlayerInventoryManager>();
    inv.ActiveHotbarSlot.Returns(slot);
    inv.TryGiveItemstack(Arg.Any<ItemStack>())
      .Returns(call => {
        call.Arg<ItemStack>().StackSize = 0;
        return true;
      });
    player.InventoryManager.Returns(inv);
    player
      .When(p =>
        p.SendIngameError(
          Arg.Any<string>(),
          Arg.Any<string>(),
          Arg.Any<object[]>()
        )
      )
      .Do(ci => errors.Add(ci.ArgAt<string>(0)));
    return (player, errors);
  }

  private static bool Click(
    BlockEntityHopperTop hopper,
    IPlayer player,
    BlockFacing face
  ) =>
    hopper.Block.OnBlockInteractStart(
      hopper.Api.World,
      player,
      new BlockSelection { Position = hopper.Pos.Copy(), Face = face }
    );

  #endregion

  #region Where it stands

  // Fails when the oven's layout moves the crown hopper or its lid off (0, 3 or 4, 0).
  [Fact]
  public void The_crown_carries_a_hopper_with_a_lid_above_it() {
    var (oven, _, hoppers, lids) = Standing();

    Assert.Equal(
      [new Vec3i(0, 3, 0)],
      hoppers.Select(h => oven.LocalOf(h.Pos))
    );
    Assert.Equal([new Vec3i(0, 4, 0)], lids.Select(l => oven.LocalOf(l.Pos)));
  }

  // Fails when the hopper is offset from the chamber's centre cell.
  [Fact]
  public void The_hopper_stands_over_the_chambers_centre() {
    var (oven, _, hoppers, _) = Standing();
    IReadOnlyList<BlockPos> chamber = oven.Chambers.Single();

    Assert.Equal(
      (
        chamber.Sum(c => c.X) / chamber.Count,
        chamber.Sum(c => c.Z) / chamber.Count
      ),
      (hoppers[0].Pos.X, hoppers[0].Pos.Z)
    );
  }

  // Fails when the hopper names its charge verbs on a side face (mutant: the UP test out of
  // GetPlacedBlockInteractionHelp) or drops them from the top (mutant: the UP test inverted).
  [Fact]
  public void The_charge_help_is_the_top_face_only() {
    var (_, _, hoppers, _) = Standing();
    BlockEntityHopperTop hopper = hoppers[0];

    WorldInteraction[] Help(BlockFacing face) =>
      hopper.Block.GetPlacedBlockInteractionHelp(
        hopper.Api.World,
        new BlockSelection { Position = hopper.Pos.Copy(), Face = face },
        null!
      );

    Assert.NotEmpty(Help(BlockFacing.UP));
    Assert.Empty(Help(BlockFacing.NORTH));
    Assert.Empty(Help(BlockFacing.DOWN));
  }

  #endregion

  #region The chamber filter

  // Fails when the top hopper drips by real seconds: an hour of calendar then lays one second's units.
  [Fact]
  public void A_game_hour_empties_the_hopper_in_one_tick() {
    var (oven, rig, hoppers, _) = Standing();
    hoppers[0]
      .TryDeposit(
        new DummySlot(
          new ItemStack(Coal(rig), 12 * ChargeColumn.BandsPerBlock)
        ),
        wholeStack: true
      );
    Assert.True(
      hoppers[0].TankCount > IiexValues.ChargeDropPerSecond,
      "the tank must hold more than one second's drip"
    );

    oven.Api.World.Calendar.Add(1f);
    ReflectionHelpers.Invoke(hoppers[0], "OnServerTick", 1f);

    Assert.Equal(0, hoppers[0].TankCount);
  }

  /// <summary>An oven that counts the syncs it is asked for that would redraw it on the client.</summary>
  private sealed class CountedOven : BlockEntityCokeOven {
    public int Syncs;
    public int Redraws;

    public override void MarkDirty(
      bool redrawOnClient = false,
      IPlayer? skipPlayer = null
    ) {
      Syncs++;
      if (redrawOnClient)
        Redraws++;
      base.MarkDirty(redrawOnClient, skipPlayer);
    }
  }

  // Fails when the drip marks the furnace core dirty with a redraw (mutant: core.MarkDirty(true) in
  // BlockEntityChargeHopper.OnServerTick).
  [Fact]
  public void A_drip_syncs_the_core_without_redrawing_it() {
    var oven = new CountedOven();
    var (_, rig, hoppers, _) = Standing(oven);
    hoppers[0]
      .TryDeposit(
        new DummySlot(new ItemStack(Coal(rig), ItemChargingBox.ItemMeasure)),
        wholeStack: true
      );
    oven.Syncs = 0;
    oven.Redraws = 0;

    for (int i = 0; i < 3; i++)
      Tick(hoppers[0]);

    Assert.True(oven.Syncs > 0, "the drip synced nothing");
    Assert.Equal(0, oven.Redraws);
  }

  // Fails when the top hopper's coal, the coke oven's burden, drips as fuel (mutant: DripCostOf takes every stack for
  // fuel): a box then drips in 5 s, not 1.5 s.
  [Fact]
  public void The_top_hopper_drips_a_coal_box_in_1_5_s() {
    var (_, rig, hoppers, _) = Standing();
    hoppers[0]
      .TryDeposit(
        new DummySlot(new ItemStack(Coal(rig), ItemChargingBox.ItemMeasure)),
        wholeStack: true
      );

    int ticks = 0;
    for (; ticks < 12 && hoppers[0].TankCount > 0; ticks++)
      Tick(hoppers[0]);

    Assert.Equal(2, ticks);
  }

  // Fails when the drip stops reaching the chamber under the throat.
  [Fact]
  public void A_hopper_fills_its_chamber() {
    var (oven, rig, hoppers, _) = Standing();
    hoppers[0]
      .TryDeposit(
        new DummySlot(
          new ItemStack(Coal(rig), 12 * ChargeColumn.BandsPerBlock)
        ),
        wholeStack: true
      );

    for (int i = 0; i < 12; i++)
      Tick(hoppers[0]);

    Assert.All(
      ColumnsOf(oven, oven.Chambers[0]),
      column => Assert.True(column.TotalUnits > 0)
    );
  }

  // Fails when the lookup stops at the cell directly under the hopper instead of going down through the
  // crown's air to the chamber.
  [Fact]
  public void A_hopper_finds_its_chamber_down_through_the_crown_air() {
    var (oven, _, hoppers, _) = Standing();

    IReadOnlySet<(int X, int Z)> columns = hoppers[0].ChamberColumns(oven);

    Assert.Equal(
      oven.Chambers[0]
        .Select(c => oven.LocalOf(c))
        .Select(local => (local.X, local.Z))
        .ToHashSet(),
      columns
    );
    Assert.Equal(9, columns.Count);
  }

  // Fails when a hopper with no chamber below it in its column reports one.
  [Fact]
  public void A_hopper_over_the_wall_finds_no_chamber() {
    var (oven, rig, _, _) = Standing();
    var wallHopper = new BlockEntityHopperTop { Pos = rig.Cell(2, 3, 0) };

    Assert.Empty(wallHopper.ChamberColumns(oven));
  }

  // Fails when ChargeGroupOf joins cells that are not face-connected through chargeable cells.
  [Fact]
  public void A_chamber_group_is_the_face_connected_chargeable_cells() {
    var (oven, _, _, _) = Standing();
    BlockPos chamberCell = oven.Chambers[0][0];

    IReadOnlyList<BlockPos> group = oven.ChargeGroupOf(chamberCell);

    Assert.Equal(
      oven.Chambers[0].OrderBy(c => c.X).ThenBy(c => c.Y).ThenBy(c => c.Z),
      group.OrderBy(c => c.X).ThenBy(c => c.Y).ThenBy(c => c.Z)
    );
    Assert.Empty(oven.ChargeGroupOf(chamberCell.UpCopy().UpCopy().UpCopy()));
  }

  // Fails when the walk down stops reaching the shaft beside the pillar head: the kiln's hopper then
  // has no chamber, or only the groups of the cells beside it that touch the head.
  [Fact]
  public void Kiln_hopper_feeds_the_shaft_beside() {
    var (kiln, _, hopper) = StandingKiln();

    IReadOnlySet<(int X, int Z)> columns = hopper.ChamberColumns(kiln);

    Assert.Equal(8, columns.Count);
    Assert.Equal(kiln.ShaftColumns.Keys.ToHashSet(), columns);
  }

  // Fails when the kiln's hopper accepts raw ore, or stops accepting the kiln charge (IsChargeItem read by ore role).
  [Fact]
  public void Kiln_hopper_refuses_raw_ore() {
    var (_, rig, hopper) = StandingKiln();
    var (player, errors) = PlayerHolding(rig, "game:crushed-iron", 10);

    Click(hopper, player, BlockFacing.UP);

    Assert.Equal(["iiex-hoppertop-kiln-refuses"], errors);
    Assert.Equal(0, hopper.TankCount);
    Assert.True(hopper.IsChargeItem(ChargeOf(rig, 1)));
  }

  // Fails when RefusalOf has no kiln arm: the kiln's refusal then reads as the blast furnace's.
  [Fact]
  public void Refusal_names_the_kiln() {
    Assert.Equal(
      "iiex-hoppertop-kiln-refuses",
      BlockEntityChargeHopper.RefusalOf(
        new BlockEntityCalciningKiln(),
        "hoppertop"
      )
    );
  }

  // Fails when the kiln's drip takes the first column in key order rather than the lowest.
  [Fact]
  public void Drips_into_the_lowest_column() {
    var (kiln, rig, hopper) = StandingKiln();
    (int X, int Z) first = kiln.ShaftColumns.Keys.Min();
    kiln.ShaftColumns[first]
      .Push(KilnChargeCode, 8, 20f, new BurdenMix(1f, 0f, 0.06f));
    int before = kiln.ShaftColumns.Values.Sum(c => c.TotalUnits);
    hopper.TryDeposit(new DummySlot(ChargeOf(rig, 4)), wholeStack: true);

    Tick(hopper);

    Assert.Equal(8, kiln.ShaftColumns[first].TotalUnits);
    Assert.Equal(before + 4, kiln.ShaftColumns.Values.Sum(c => c.TotalUnits));
  }

  // Fails when the drip does not ask whether its furnace is half loaded.
  [Fact]
  public void Drips_nothing_into_a_half_loaded_kiln() {
    var (kiln, rig, hopper) = StandingKiln(new BlockPos(30, 16, 16));
    var far = new BlockPos(33, 16, 16);
    hopper.TryDeposit(new DummySlot(ChargeOf(rig, 4)), wholeStack: true);

    rig.World.UnloadChunkAt(far);
    Assert.True(kiln.IsPartlyUnloaded);
    Tick(hopper);
    Assert.Equal(4, hopper.TankCount);

    rig.World.LoadChunkAt(far);
    Tick(hopper);
    Assert.Equal(0, hopper.TankCount);
  }

  // Fails when the drip lays the kiln charge without the ore its stamp names: a lean band then has no ore to return.
  [Fact]
  public void Drip_lays_the_stamped_ore_with_the_band() {
    var (kiln, rig, hopper) = StandingKiln();
    ItemStack stack = ChargeOf(rig, 4);
    KilnCharge.Write(stack, 0.06f, "iiex:crushed-ironstone");
    hopper.TryDeposit(new DummySlot(stack), wholeStack: true);

    Tick(hopper);

    var laid = kiln.ShaftColumns.Values.Where(c => c.TotalUnits > 0).ToList();
    Assert.NotEmpty(laid);
    Assert.All(
      laid,
      c => Assert.Equal("iiex:crushed-ironstone", c.Segments[0].Ore)
    );
  }

  // Fails when the tank merges on the grade alone: two ores laid at the same ratio then share one stamp.
  [Fact]
  public void Tank_keeps_kiln_charge_of_different_ores_apart() {
    var (_, rig, hopper) = StandingKiln();
    hopper.TryDeposit(new DummySlot(ChargeOf(rig, 4)), wholeStack: true);
    ItemStack other = ChargeOf(rig, 4);
    KilnCharge.Write(other, 0.06f, "iiex:crushed-ironstone");

    Assert.False(hopper.Accepts(other));
    Assert.False(hopper.TryDeposit(new DummySlot(other), wholeStack: true));
    Assert.True(hopper.Accepts(ChargeOf(rig, 4)));
  }

  // Fails when the readout drops the mix line, or grades it from anything but the stamped fuel heat.
  [Theory]
  [InlineData(0.01f, "iiex:beddingfloor-kiln-lean")]
  [InlineData(0.06f, "iiex:beddingfloor-kiln-right")]
  [InlineData(0.1f, "iiex:beddingfloor-kiln-rich")]
  public void Readout_names_the_mix(float fuel, string grade) {
    var (_, rig, hopper) = StandingKiln();
    hopper.TryDeposit(new DummySlot(ChargeOf(rig, 4, fuel)), wholeStack: true);

    TestLang.Service.ClearReceivedCalls();
    hopper.GetBlockInfo(null!, new StringBuilder());

    TestLang
      .Service.Received()
      .Get(
        "iiex:hoppertop-kiln-mix",
        Arg.Is<object[]>(a => a.Length == 1 && (string)a[0] == grade)
      );
  }

  // Fails when the walk down is dropped for the beside rule: the oven's hopper, over crown air with no chargeable
  // cell beside, then finds no chamber.
  [Fact]
  public void Coke_oven_hopper_unchanged() {
    var (oven, _, hoppers, _) = Standing();

    foreach (BlockEntityHopperTop hopper in hoppers) {
      BlockPos below = hopper.Pos.DownCopy();
      IReadOnlyList<BlockPos> chamber = oven.Chambers.Single(c =>
        c.Any(cell => cell.X == below.X && cell.Z == below.Z)
      );
      Assert.Equal(
        chamber
          .Select(c => oven.LocalOf(c))
          .Select(l => (l.X, l.Z))
          .ToHashSet(),
        hopper.ChamberColumns(oven)
      );
    }
  }

  #endregion

  #region Tank

  // Fails when the tank stops holding HopperTopCapacity units.
  [Fact]
  public void The_tank_fills_to_its_capacity_and_refuses_the_overflow() {
    var (_, rig, hoppers, _) = Standing();
    var slot = new DummySlot(
      new ItemStack(Coal(rig), IiexValues.HopperTopCapacity + 10)
    );

    hoppers[0].TryDeposit(slot, wholeStack: true);

    Assert.Equal(IiexValues.HopperTopCapacity, hoppers[0].TankCount);
    Assert.Equal(10, slot.StackSize);
  }

  // Fails when breaking the block stops dropping the tank beside it.
  [Fact]
  public void Breaking_the_hopper_drops_its_tank() {
    var (_, rig, hoppers, _) = Standing();
    hoppers[0]
      .TryDeposit(
        new DummySlot(new ItemStack(Coal(rig), 40)),
        wholeStack: true
      );

    ItemStack[] drops = hoppers[0]
      .Block.GetDrops(rig.World.World, hoppers[0].Pos, null);

    Assert.Contains(drops, d => d.StackSize == 40);
  }

  #endregion

  #region The top face

  // Fails when the click stops depositing, or Ctrl stops moving the whole stack.
  [Theory]
  [InlineData(false, 1)]
  [InlineData(true, 30)]
  public void A_click_on_the_top_face_pours_in_one_or_the_stack(
    bool ctrl,
    int expected
  ) {
    var (_, rig, hoppers, _) = Standing();
    var (player, _) = PlayerHolding(rig, Bituminous, 30, ctrl);

    bool handled = Click(hoppers[0], player, BlockFacing.UP);

    Assert.True(handled);
    Assert.Equal(expected, hoppers[0].TankCount);
  }

  // Fails when a click on a side face deposits instead of falling through.
  [Fact]
  public void A_click_on_a_side_face_does_nothing() {
    var (_, rig, hoppers, _) = Standing();
    var (player, _) = PlayerHolding(rig, Bituminous, 30);

    bool handled = Click(hoppers[0], player, BlockFacing.NORTH);

    Assert.False(handled);
    Assert.Equal(0, hoppers[0].TankCount);
  }

  // Fails when an empty hand, with or without ctrl, takes the tank back (mutant: Use restoring TryWithdraw and the
  // give-back for an empty hand).
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void An_empty_hand_on_the_top_face_leaves_the_tank(bool ctrl) {
    var (_, rig, hoppers, _) = Standing();
    hoppers[0]
      .TryDeposit(
        new DummySlot(new ItemStack(Coal(rig), 40)),
        wholeStack: true
      );
    var (player, _) = PlayerHolding(rig, null, ctrl: ctrl);

    bool handled = Click(hoppers[0], player, BlockFacing.UP);

    Assert.True(handled);
    Assert.Equal(40, hoppers[0].TankCount);
    player
      .InventoryManager.DidNotReceive()
      .TryGiveItemstack(Arg.Any<ItemStack>());
  }

  // Fails when the top face help offers a take line over a filled tank (mutant: the take line restored in
  // BlockEntityChargeHopper.InteractionHelp).
  [Fact]
  public void The_help_has_no_take_line_over_a_filled_tank() {
    var (_, rig, hoppers, _) = Standing();
    hoppers[0]
      .TryDeposit(
        new DummySlot(new ItemStack(Coal(rig), 40)),
        wholeStack: true
      );

    WorldInteraction[] help = hoppers[0]
      .Block.GetPlacedBlockInteractionHelp(
        hoppers[0].Api.World,
        new BlockSelection {
          Position = hoppers[0].Pos.Copy(),
          Face = BlockFacing.UP,
        },
        null!
      );

    Assert.NotEmpty(help);
    Assert.DoesNotContain(
      help,
      line => line.ActionLangCode.EndsWith("-help-take")
    );
  }

  // Fails when the oven's top hopper takes burden or reports it as a grade mismatch.
  [Fact]
  public void Burden_is_refused_by_name() {
    var (_, rig, hoppers, _) = Standing();
    var (player, errors) = PlayerHolding(rig, "iiex:burden");

    Click(hoppers[0], player, BlockFacing.UP);

    Assert.Equal(["iiex-hoppertop-cokeoven-refuses"], errors);
    Assert.Equal(0, hoppers[0].TankCount);
  }

  private static void AssertSounded(
    StructureRig rig,
    AssetLocation sound,
    IPlayer player,
    int times
  ) => HandSounds.AssertSounded(rig.World.World, sound, player, times);

  private static int SoundsPlayed(StructureRig rig) =>
    rig
      .World.World.ReceivedCalls()
      .Count(c => c.GetMethodInfo().Name == "PlaySoundAt");

  private static void OnClient(StructureRig rig) {
    rig.World.World.Side.Returns(EnumAppSide.Client);
    rig.World.Api.Side.Returns(EnumAppSide.Client);
  }

  private static IClientPlayer ClientOf(IServerPlayer server) {
    EntityPlayer entity = server.Entity;
    IPlayerInventoryManager inventory = server.InventoryManager;
    var client = Substitute.For<IClientPlayer>();
    client.Entity.Returns(entity);
    client.InventoryManager.Returns(inventory);
    return client;
  }

  // Fails when a deposit plays no sound, or plays it to the depositing player too (the player left out of the call).
  [Fact]
  public void A_deposit_sounds_for_the_others_with_the_player_passed() {
    var (_, rig, hoppers, _) = Standing();
    var (player, _) = PlayerHolding(rig, Bituminous, 30);

    Click(hoppers[0], player, BlockFacing.UP);

    AssertSounded(rig, IiexSounds.CharcoalPile, player, 1);
    Assert.Equal(1, SoundsPlayed(rig));
  }

  // Fails when a refused stack sounds as a deposit (mutant: the sound moved above the refusal checks).
  [Fact]
  public void A_refused_deposit_is_silent() {
    var (_, rig, hoppers, _) = Standing();
    var (player, errors) = PlayerHolding(rig, "iiex:burden");

    Click(hoppers[0], player, BlockFacing.UP);

    Assert.Equal(["iiex-hoppertop-cokeoven-refuses"], errors);
    Assert.Equal(0, SoundsPlayed(rig));
  }

  // Fails when the client sounds a stack the server will refuse (mutant: TakesOnClient true) or a full tank it will
  // pass over (mutant: the IsFull test dropped), or stays silent for one it will take.
  [Theory]
  [InlineData(Bituminous, false, 1)]
  [InlineData("iiex:burden", false, 0)]
  [InlineData(Bituminous, true, 0)]
  public void The_client_sounds_a_click_only_for_a_stack_the_hopper_takes(
    string code,
    bool full,
    int times
  ) {
    var (_, rig, hoppers, _) = Standing();
    if (full)
      hoppers[0]
        .TryDeposit(
          new DummySlot(new ItemStack(Coal(rig), IiexValues.HopperTopCapacity)),
          wholeStack: true
        );
    var (server, _) = PlayerHolding(rig, code, 30);
    IClientPlayer player = ClientOf(server);
    OnClient(rig);
    int tank = hoppers[0].TankCount;

    Click(hoppers[0], player, BlockFacing.UP);

    AssertSounded(rig, IiexSounds.CharcoalPile, player, times);
    Assert.Equal(times, SoundsPlayed(rig));
    Assert.Equal(tank, hoppers[0].TankCount);
  }

  #endregion

  #region The lid

  // Fails when an open lid stops handing a held stack to the hopper under it.
  [Fact]
  public void An_open_lid_pours_a_held_stack_into_the_hopper() {
    var (_, rig, hoppers, lids) = Standing();
    lids[0].ToggleMain();
    var (player, _) = PlayerHolding(rig, Bituminous, 30, ctrl: true);

    bool handled = lids[0]
      .Block.OnBlockInteractStart(
        rig.World.World,
        player,
        new BlockSelection {
          Position = lids[0].Pos.Copy(),
          Face = BlockFacing.UP,
        }
      );

    Assert.True(handled);
    Assert.Equal(30, hoppers[0].TankCount);
  }

  // Fails when a shut lid lets a held stack through, or stops naming why.
  [Fact]
  public void A_shut_lid_refuses_a_held_stack() {
    var (_, rig, hoppers, lids) = Standing();
    var (player, errors) = PlayerHolding(rig, Bituminous, 30);

    lids[0]
      .Block.OnBlockInteractStart(
        rig.World.World,
        player,
        new BlockSelection {
          Position = lids[0].Pos.Copy(),
          Face = BlockFacing.UP,
        }
      );

    Assert.Equal(["iiex-hoppertop-lidshut"], errors);
    Assert.Equal(0, hoppers[0].TankCount);
    Assert.False(lids[0].MainOpen);
  }

  // Fails when the lid or the hopper under it leaves a short box to fill from the off hand (mutant:
  // LeavesToPlacement on BlockChargeDoor or BlockHopperTop).
  [Theory]
  [InlineData(true, false)]
  [InlineData(true, true)]
  [InlineData(false, true)]
  public void A_short_box_is_not_filled_at_a_lid_or_a_top_hopper(
    bool lid,
    bool open
  ) {
    var (_, rig, hoppers, lids) = Standing();
    if (open)
      lids[0].ToggleMain();
    rig.World.RegisterItem("iiex:chargingbox");
    var (player, errors) = PlayerHolding(rig, "iiex:chargingbox");
    var off = new DummySlot(
      new ItemStack(rig.World.World.GetItem(new AssetLocation("game:coke")), 5)
    );
    player.Entity.LeftHandItemSlot.Returns(off);
    BlockEntity at = lid ? lids[0] : hoppers[0];

    bool handled = at.Block.OnBlockInteractStart(
      rig.World.World,
      player,
      new BlockSelection { Position = at.Pos.Copy(), Face = BlockFacing.UP }
    );

    Assert.True(handled);
    Assert.Single(errors);
    Assert.Equal(5, off.StackSize);
  }

  // Fails when an empty hand stops swinging a lid that has a hopper under it.
  [Fact]
  public void An_empty_hand_still_swings_the_lid() {
    var (_, rig, _, lids) = Standing();
    var (player, _) = PlayerHolding(rig, null);

    lids[0]
      .Block.OnBlockInteractStart(
        rig.World.World,
        player,
        new BlockSelection {
          Position = lids[0].Pos.Copy(),
          Face = BlockFacing.UP,
        }
      );

    Assert.True(lids[0].MainOpen);
  }

  // Fails when the client's lid click stops reaching the hopper (mutant: the side test back around Use in
  // BlockChargeDoor), or a shut lid sounds a pour.
  [Theory]
  [InlineData(true, 1)]
  [InlineData(false, 0)]
  public void The_client_sounds_a_pour_through_an_open_lid_only(
    bool open,
    int times
  ) {
    var (_, rig, hoppers, lids) = Standing();
    if (open)
      lids[0].ToggleMain();
    var (server, _) = PlayerHolding(rig, Bituminous, 30);
    IClientPlayer player = ClientOf(server);
    OnClient(rig);

    lids[0]
      .Block.OnBlockInteractStart(
        rig.World.World,
        player,
        new BlockSelection {
          Position = lids[0].Pos.Copy(),
          Face = BlockFacing.UP,
        }
      );

    AssertSounded(rig, IiexSounds.CharcoalPile, player, times);
    Assert.Equal(0, hoppers[0].TankCount);
  }

  #endregion

  #region Text

  // Fails when a locale lacks the text of a refusal the top hopper sends.
  [Fact]
  public void Every_refusal_has_its_text_in_every_locale() {
    string[] codes =
    [
      BlockEntityChargeHopper.RefusalOf(new BlockEntityCokeOven(), "hoppertop"),
      BlockEntityChargeHopper.RefusalOf(
        new BlockEntityCalciningKiln(),
        "hoppertop"
      ),
      "iiex-hoppertop-wronggrade",
      "iiex-hoppertop-lidshut",
    ];
    string langDir = Path.Combine(RepoPaths.Assets("iiex"), "lang");
    var missing = new List<string>();
    foreach (string locale in new[] { "en.json", "ru.json", "uk.json" }) {
      var lang = JObject.Parse(File.ReadAllText(Path.Combine(langDir, locale)));
      foreach (string code in codes)
        if (
          lang["game:ingameerror-" + code]
            is not JValue { Type: JTokenType.String } value
          || string.IsNullOrWhiteSpace((string?)value)
        )
          missing.Add($"{locale}: {code}");
    }
    Assert.True(missing.Count == 0, string.Join("\n", missing));
  }

  #endregion
}
