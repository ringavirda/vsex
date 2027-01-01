using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Machines;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Materials;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.BeddingFloor;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Kilns;
using IronIndustryExpanded.Structures.Furnaces.Tapping;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>The shaft top's charging door: a one-stack burden tank that drips into the furnace shaft below, while its shutter
/// stands lifted.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class TunnelDoorTests {
  private static readonly BlockPos Anchor = new(0, 16, 0);

  /// <summary>A standing cold blast furnace with its real top part, shutter lifted, in the cell its drawing puts one
  /// in.</summary>
  private static (
    BlockEntityBlastFurnaceCold core,
    StructureRig rig,
    BlockEntityTunnelDoor hopper
  ) Standing(string side = "north") {
    var core = new BlockEntityBlastFurnaceCold();
    StructureRig rig = Stand(
      core,
      BlockColdBlastHearth.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-coldblasthearth",
      side
    );

    rig.World.RegisterItem("iiex:burden");
    rig.World.RegisterItem("iiex:remeltburden");
    rig.World.RegisterItem("game:coke");
    rig.World.RegisterItem("iiex:chargingbox");
    // The shaft's second fuel.
    rig.World.RegisterItem("game:charcoal");

    // The charge pile and its entity class.
    rig.World.RegisterBlockEntityFactory(
      "iiex.BlockEntityChargePile",
      () => new BlockEntityChargePile()
    );
    Block pile = TestBlocks.Configure(
      new Block(),
      BlockChargePile.PileCode.ToShortString(),
      950,
      ("type", "chargepile")
    );
    pile.EntityClass = "iiex.BlockEntityChargePile";
    rig.World.Register(pile);

    // The hopper cell and the code it wants come off the raised structure.
    var (hopperPos, wanted) = rig.Cells.Single(c =>
      c.Wanted.StartsWith("iiex:furnace-coldblasttop", StringComparison.Ordinal)
    );
    var block = TestBlocks.Configure(
      new BlockColdBlastTop(),
      wanted,
      80,
      ("side", wanted[(wanted.LastIndexOf('-') + 1)..])
    );
    var hopper = new BlockEntityTunnelDoor {
      Pos = hopperPos.Copy(),
      Block = block,
    };
    rig.World.Place(hopperPos, block, hopper);
    rig.World.Attach(hopper);
    hopper.OnBlockPlaced();
    hopper.Toggle();

    return (core, rig, hopper);
  }

  private static Item BurdenItem(StructureRig rig) =>
    rig.World.World.GetItem(new AssetLocation("iiex:burden"))!;

  private static void Deposit(
    BlockEntityTunnelDoor be,
    Item burden,
    int units
  ) =>
    be.TryDeposit(
      new DummySlot(new ItemStack(burden, units)),
      wholeStack: true
    );

  private static void Tick(BlockEntityTunnelDoor be) =>
    ReflectionHelpers.Invoke(be, "OnServerTick", 1f);

  /// <summary>Every column of the furnace's shaft, in the deterministic ascending-<c>(x, z)</c> order the
  /// selection rule breaks its ties on.</summary>
  private static List<ChargeColumn> Columns(BlockEntityBlastFurnaceCold core) =>
    [
      .. core
        .ShaftColumns.OrderBy(kv => kv.Key.X)
        .ThenBy(kv => kv.Key.Z)
        .Select(kv => kv.Value),
    ];

  /// <summary>Charge units one burden item adds to a column.</summary>
  private static int BurdenUnitsPerItem(BlockEntityBlastFurnaceCold core) =>
    ChargeColumn.FuelUnitsPerItem(core.ChargeUnitsPerBlock);

  private static int ShaftUnits(BlockEntityBlastFurnaceCold core) =>
    core.ShaftChargeUnits;

  /// <summary>The column a first drip lands on: the lowest floor of the stack (the centre row, on the crucible floor), ascending <c>(x, z)</c> first.</summary>
  private static ChargeColumn LowestColumn(BlockEntityBlastFurnaceCold core) =>
    core.ShaftColumns[(-1, 0)];

  /// <summary>Height of each column's stock surface in structure-local blocks, in the order of <see cref="Columns"/>.</summary>
  private static List<double> Surfaces(BlockEntityBlastFurnaceCold core) =>
    [
      .. core
        .ShaftColumns.OrderBy(kv => kv.Key.X)
        .ThenBy(kv => kv.Key.Z)
        .Select(kv =>
          (int)
            ReflectionHelpers.Invoke(core, "ColumnFloorY", kv.Key.X, kv.Key.Z)!
          + (double)kv.Value.TotalUnits / core.ChargeUnitsPerBlock
        ),
    ];

  /// <summary>Drips until the shaft's stock surface is level across all nine columns: the three crucible-floor
  /// columns take four drips each to reach the floor-3 columns, then one drip each more.</summary>
  private static void FillLevel(
    BlockEntityBlastFurnaceCold core,
    StructureRig rig,
    BlockEntityTunnelDoor be
  ) {
    int per = IiexValues.ChargeDropPerSecond;
    Deposit(be, BurdenItem(rig), per * 12);
    for (int i = 0; i < 12; i++)
      Tick(be);
    Deposit(be, BurdenItem(rig), per * core.ShaftColumns.Count);
    for (int i = 0; i < core.ShaftColumns.Count; i++)
      Tick(be);
  }

  private static IPlayer PlayerHolding(ItemSlot active, bool ctrl) {
    var player = Substitute.For<IPlayer>();
    var entity = Substitute.For<EntityPlayer>();
    entity.Controls.CtrlKey = ctrl; // Controls is a real field on the proxy
    player.Entity.Returns(entity);
    var inv = Substitute.For<IPlayerInventoryManager>();
    inv.ActiveHotbarSlot.Returns(active);
    player.InventoryManager.Returns(inv);
    return player;
  }

  #region Tank fill / cap

  [Fact]
  public void Deposits_burden_into_the_tank() {
    var (_, rig, be) = Standing();
    var slot = new DummySlot(new ItemStack(BurdenItem(rig), 50));

    Assert.True(be.TryDeposit(slot, wholeStack: true));

    Assert.Equal(50, be.TankCount);
    Assert.True(slot.Empty);
  }

  [Fact]
  public void A_plain_deposit_takes_one_unit() {
    var (_, rig, be) = Standing();
    var slot = new DummySlot(new ItemStack(BurdenItem(rig), 50));

    Assert.True(be.TryDeposit(slot, wholeStack: false));

    Assert.Equal(1, be.TankCount);
    Assert.Equal(49, slot.StackSize);
  }

  [Fact]
  public void Same_burden_stacks_into_the_tank() {
    var (_, rig, be) = Standing();

    Deposit(be, BurdenItem(rig), 30);
    Deposit(be, BurdenItem(rig), 20);

    Assert.Equal(50, be.TankCount);
  }

  [Fact]
  public void The_tank_fills_to_capacity_and_refuses_the_overflow() {
    var (_, rig, be) = Standing();
    Item burden = BurdenItem(rig);
    int cap = IiexValues.TunnelDoorCapacity;

    Assert.True(be.TryDeposit(new DummySlot(new ItemStack(burden, 100)), true));
    Assert.Equal(100, be.TankCount);

    // Only the remaining room (cap - 100) fits; the rest stays in hand.
    var overflow = new DummySlot(new ItemStack(burden, 100));
    Assert.True(be.TryDeposit(overflow, true));
    Assert.Equal(cap, be.TankCount);
    Assert.Equal(100 - (cap - 100), overflow.StackSize);
    Assert.True(be.IsFull);

    // A full tank accepts nothing more.
    var more = new DummySlot(new ItemStack(burden, 10));
    Assert.False(be.TryDeposit(more, true));
    Assert.Equal(10, more.StackSize);
  }

  [Fact]
  public void A_different_grade_is_refused_once_the_tank_is_loaded() {
    var (_, rig, be) = Standing();
    Item burden = BurdenItem(rig);

    var first = new ItemStack(burden, 20);
    Burden.Write(first, new BurdenMix(80f, 10f, 10f));
    Assert.True(be.TryDeposit(new DummySlot(first), true));

    // One stack cannot carry two grades: a differently-stamped burden does not merge.
    var other = new ItemStack(burden, 15);
    Burden.Write(other, new BurdenMix(60f, 10f, 30f));
    var otherSlot = new DummySlot(other);
    Assert.False(be.TryDeposit(otherSlot, true));

    Assert.Equal(20, be.TankCount);
    Assert.Equal(15, otherSlot.StackSize);
  }

  #endregion

  #region Continuous drip

  // Fails when the drip lands on a column other than the one the core nominates (mutant: the last column taking the drip).
  [Fact]
  public void Open_door_drips_onto_the_lowest_column() {
    var (core, rig, be) = Standing();
    Deposit(be, BurdenItem(rig), 50);

    Tick(be);

    int per = IiexValues.ChargeDropPerSecond;
    int units = per * BurdenUnitsPerItem(core);
    Assert.Equal(units, ShaftUnits(core)); // one drip landed in the shaft
    Assert.Equal(50 - per, be.TankCount); // and the tank fell by exactly the same

    // The centre row stands on the stack's lowest floor, so the drip lands there item by item, each on the lowest
    // of its three columns, ties on ascending (x, z): 3, 3 and 2 items.
    ChargeColumn lowest = LowestColumn(core);
    Assert.Equal(3 * BurdenUnitsPerItem(core), lowest.TotalUnits);
    Assert.Equal(
      [3, 3, 2],
      Enumerable
        .Range(-1, 3)
        .Select(x =>
          core.ShaftColumns[(x, 0)].TotalUnits / BurdenUnitsPerItem(core)
        )
    );
    Assert.All(
      Columns(core).Where(c => c.TotalUnits > 0),
      c =>
        Assert.Contains(
          c,
          Enumerable.Range(-1, 3).Select(x => core.ShaftColumns[(x, 0)])
        )
    );
  }

  // Fails when a shut door drips (mutant: the open gate removed from the drip).
  [Fact]
  public void Shut_door_holds_its_tank() {
    var (core, rig, be) = Standing();
    Deposit(be, BurdenItem(rig), 50);
    be.Toggle();
    Assert.False(be.IsOpen);

    Tick(be);

    Assert.Equal(0, ShaftUnits(core));
    Assert.Equal(50, be.TankCount);
  }

  // Fails when a shut door takes a deposit (mutant: the refusal removed), and when it refuses without saying so.
  [Fact]
  public void Shut_door_refuses_a_deposit() {
    var (_, rig, be) = Standing();
    be.Toggle();
    var (player, errors) = Holding(be, "iiex:burden", 20);

    Click(be, player);

    Assert.Equal(["iiex-tunneldoor-shut"], errors);
    Assert.Equal(0, be.TankCount);
    Assert.False(
      be.Accepts(
        new ItemStack(
          rig.World.World.GetItem(new AssetLocation("iiex:burden")),
          1
        )
      )
    );
  }

  // Fails when the tunnel door drips by game hours: an hour of calendar would then empty the tank in one tick.
  [Fact]
  public void The_tunnel_door_keeps_its_drip_in_real_ticks() {
    var (core, rig, be) = Standing();
    Deposit(be, BurdenItem(rig), 50);

    core.Api.World.Calendar.Add(1f);
    Tick(be);

    Assert.Equal(
      IiexValues.ChargeDropPerSecond * BurdenUnitsPerItem(core),
      ShaftUnits(core)
    );
  }

  private static int TicksToEmpty(BlockEntityTunnelDoor be) {
    int ticks = 0;
    for (; ticks < 12 && be.TankCount > 0; ticks++)
      Tick(be);
    return ticks;
  }

  // Fails when the door drips by item count, not the box's kind (mutant: DripCostOf is one unit an item): a fuel box drips
  // in 2 s, not 4.5 s; or by the contents (mutant: burden cost read off the item's units): a lighter box drips faster.
  [Fact]
  public void The_blast_furnace_door_drips_a_burden_box_in_1_5_s_and_a_fuel_box_in_4_5_s() {
    var (_, rig, burdenDoor) = Standing();
    Deposit(burdenDoor, BurdenItem(rig), ItemChargingBox.ItemMeasure);
    Assert.Equal(2, TicksToEmpty(burdenDoor));

    var (_, _, cokeDoor) = Standing();
    Deposit(
      cokeDoor,
      cokeDoor.Api.World.GetItem(new AssetLocation("game:coke"))!,
      ItemChargingBox.ItemMeasure
    );
    Assert.Equal(5, TicksToEmpty(cokeDoor));

    var (_, _, charcoalDoor) = Standing();
    Deposit(
      charcoalDoor,
      charcoalDoor.Api.World.GetItem(new AssetLocation("game:charcoal"))!,
      ItemChargingBox.ItemMeasure
    );
    Assert.Equal(5, TicksToEmpty(charcoalDoor));
  }

  [Fact]
  public void The_shaft_fills_in_level_courses_rather_than_one_tower() {
    // Selection is lowest-surface-first: the three columns on the lower floor take every drip until their surface
    // meets the other six, and only then do all nine rise together.
    var (core, rig, be) = Standing();
    int per = IiexValues.ChargeDropPerSecond;
    Deposit(be, BurdenItem(rig), per * 12);

    for (int i = 0; i < 12; i++)
      Tick(be);

    Assert.Equal(0, be.TankCount);
    Assert.Equal(
      [0, 64, 0, 0, 64, 0, 0, 64, 0],
      Columns(core).Select(c => c.TotalUnits)
    );
    Assert.All(Surfaces(core), s => Assert.Equal(3.0, s));

    Deposit(be, BurdenItem(rig), per * core.ShaftColumns.Count);
    for (int i = 0; i < core.ShaftColumns.Count; i++)
      Tick(be);

    Assert.Equal(0, be.TankCount);
    Assert.All(Surfaces(core), s => Assert.Equal(3.5, s));
  }

  [Fact]
  public void A_load_spread_over_many_ticks_stays_ONE_band_per_column() {
    // Temperature quantisation: ChargeColumn.Push merges only within 1 C.
    var (core, rig, be) = Standing();
    int columnCount = core.ShaftColumns.Count;
    Deposit(be, BurdenItem(rig), IiexValues.TunnelDoorCapacity);

    for (int i = 0; i < columnCount * 3; i++)
      Tick(be);

    Assert.All(
      Columns(core),
      c =>
        Assert.True(
          c.Segments.Count <= 1,
          $"a column took {c.Segments.Count} segments from one grade of one tank"
        )
    );
  }

  [Fact]
  public void Drips_what_the_furnace_below_declares_chargeable() {
    // The hopper lays whatever the machine below declares chargeable; it holds no opinion of its own.
    var (core, rig, be) = Standing();
    Item burden = BurdenItem(rig);

    Deposit(be, burden, 20);
    Tick(be);

    Assert.True(be.TankCount < 20);
    Assert.Equal("iiex:burden", LowestColumn(core).Segments[0].Material);
  }

  [Fact]
  public void The_hopper_takes_the_furnaces_own_FUEL_as_well_as_its_burden() {
    // A shaft furnace charges coke as its own bands; the tank takes fuel as well as burden.
    var (core, rig, be) = Standing();
    Item coke = rig.World.World.GetItem(new AssetLocation("game:coke"))!;

    Assert.True(
      be.Accepts(new ItemStack(coke, 4)),
      "a shaft furnace charges coke"
    );
    Deposit(be, coke, 16);
    Tick(be);

    // `"coke"`, not `"game:coke"`: a segment stores `Code.ToShortString()`, which drops the implicit
    // `game:` domain.
    Assert.Equal("coke", LowestColumn(core).Segments[0].Material);
  }

  // Fails when the door refuses fuel onto fuel (mutant: BlockEntityTunnelDoor.FuelOnFuel false) - the further coke
  // then stays in the tank.
  [Fact]
  public void A_further_coke_box_lies_on_a_column_topped_with_coke() {
    var (core, rig, be) = Standing();
    Item coke = rig.World.World.GetItem(new AssetLocation("game:coke"))!;
    TopEveryColumnWithCoke(core);
    Assert.All(Columns(core), c => Assert.Equal("coke", c.TopMaterial));

    be.TryWithdraw();
    Deposit(be, coke, ItemChargingBox.ItemMeasure);
    int before = ShaftUnits(core);
    Tick(be);

    Assert.True(ShaftUnits(core) > before);
    Assert.True(be.TankCount < ItemChargingBox.ItemMeasure);
  }

  // Fails when fuel is refused onto fuel at the door (mutant: BlockEntityTunnelDoor.FuelOnFuel false) - the second coke
  // box stays in the tank and the metal box due is refused as a wrong grade.
  [Fact]
  public void Two_coke_boxes_in_a_row_charge_a_one_column_cupola() {
    BlockEntityTunnelDoor be = OverCupola();
    Assert.Single(((BlockEntityShaftFurnace)be.Furnace!).ShaftColumns);

    Assert.Empty(TipBox(be, "game:coke"));
    Tick(be);
    Assert.Empty(TipBox(be, "game:coke"));
    for (int i = 0; i < 15 && be.TankCount > 0; i++)
      Tick(be);

    Assert.Equal(0, be.TankCount);
    Assert.False(be.CokeDue);
    Assert.Empty(TipBox(be, "iiex:pig"));
  }

  // Fails when the door tank is smaller than the metal box (mutant: TunnelDoorCapacity 128) - the box is refused for room.
  [Fact]
  public void A_box_of_150_bits_tips_into_an_empty_cupola_door() {
    BlockEntityTunnelDoor be = OverCupola();
    IWorldAccessor world = be.Api.World;
    Item bit = world.GetItem(new AssetLocation("game:metalbit-iron"))!;
    bit.CombustibleProps = new CombustibleProperties { SmeltedRatio = 20 };
    var box = new ItemStack(
      world.GetItem(new AssetLocation("iiex:chargingbox"))
    );
    ItemChargingBox.Fill(
      world,
      box,
      new DummySlot(new ItemStack(bit, 200)),
      out _
    );
    var (player, errors) = HoldingStack(box);

    Click(be, player);

    Assert.Empty(errors);
    Assert.Equal(150, be.TankCount);
  }

  [Fact]
  public void Charcoal_goes_onto_a_column_topped_with_COKE() {
    // The cupola is the shaft that charges charcoal; the door lays any fuel on any fuel.
    BlockEntityTunnelDoor be = OverCupola();
    var core = (BlockEntityShaftFurnace)be.Furnace!;
    Item coke = be.Api.World.GetItem(new AssetLocation("game:coke"))!;
    Item charcoal = be.Api.World.GetItem(new AssetLocation("game:charcoal"))!;
    var columns = core
      .ShaftColumns.OrderBy(kv => kv.Key.X)
      .ThenBy(kv => kv.Key.Z)
      .Select(kv => kv.Value)
      .ToList();
    int columnCount = columns.Count;

    // A complete course of coke, laid the way a player lays one - through the tank, not by hand.
    Deposit(be, coke, IiexValues.ChargeDropPerSecond * columnCount);
    for (int i = 0; i < columnCount; i++)
      Tick(be);
    Assert.All(columns, c => Assert.Equal("coke", c.TopMaterial));

    // The hopper still accepts charcoal: the refusal is about where it may go, not what it is.
    be.TryWithdraw();
    Assert.True(
      be.Accepts(new ItemStack(charcoal, 4)),
      "the cupola charges charcoal - it is a fuel-role grant like coke"
    );
    Deposit(be, charcoal, 32);

    int before = core.ShaftChargeUnits;
    Tick(be);
    Assert.True(core.ShaftChargeUnits > before);
    Assert.True(be.TankCount < 32);
  }

  // Fails when the cold blast furnace's hopper turns charcoal away or charges none of it into the column.
  [Fact]
  public void The_blast_furnace_hopper_takes_charcoal_into_the_column() {
    var (core, rig, be) = Standing();
    Item charcoal = rig.World.World.GetItem(
      new AssetLocation("game:charcoal")
    )!;
    var (player, errors) = HoldingBox(be, "game:charcoal");
    int before = ShaftUnits(core);

    Click(be, player);
    Tick(be);

    Assert.Empty(errors);
    Assert.True(be.Accepts(new ItemStack(charcoal, 4)));
    Assert.True(
      ShaftUnits(core) > before,
      $"charcoal should charge the column; {before} -> {ShaftUnits(core)}"
    );
  }

  // Fails when the cupola's hopper turns charcoal away, or the refusal reaches every shaft.
  [Fact]
  public void The_cupola_hopper_still_takes_charcoal() {
    BlockEntityTunnelDoor be = OverCupola();
    var (player, errors) = HoldingBox(be, "game:charcoal");

    Click(be, player);

    Assert.Empty(errors);
    Assert.Equal(12, be.TankCount);
  }

  // Burden onto a coke course goes in at once, on the blast furnace.
  [Fact]
  public void Burden_goes_onto_a_coke_course_at_once() {
    var (core, rig, be) = Standing();
    TopEveryColumnWithCoke(core);
    Assert.All(Columns(core), c => Assert.Equal("coke", c.TopMaterial));
    int before = ShaftUnits(core);

    be.TryWithdraw();
    Deposit(be, BurdenItem(rig), 32);
    Tick(be);
    Assert.True(ShaftUnits(core) > before);
  }

  private static void TopEveryColumnWithCoke(BlockEntityBlastFurnaceCold core) {
    foreach (var (x, z) in core.ShaftColumns.Keys)
      core.ChargeColumnAt(x, z)!.Push("coke", 8, 20f, default);
  }

  [Fact]
  public void Holds_the_load_when_the_shaft_is_full() {
    var (core, rig, be) = Standing();

    // Fill every column to its own ceiling by hand.
    foreach (var (x, z) in core.ShaftColumns.Keys)
      core.ChargeColumnAt(x, z)!
        .Push("iiex:burden", core.Shaft().Capacity(x, z), 20f, default);
    int full = ShaftUnits(core);

    Deposit(be, BurdenItem(rig), 20);
    Tick(be);

    // Nowhere to put it: the tank keeps it, and the shaft total is unchanged.
    Assert.Equal(20, be.TankCount);
    Assert.Equal(full, ShaftUnits(core));
  }

  #endregion

  #region Rotated structure

  /// <summary>A hopper at any facing charges its own furnace's columns: the same set, in the same
  /// order.</summary>
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void A_hopper_charges_the_same_column_set_at_every_facing(string side) {
    var (core, rig, be) = Standing(side);
    int columnCount = core.ShaftColumns.Count;

    FillLevel(core, rig, be);

    // Nine columns, every one of them charged to the same surface, whichever way the furnace faces.
    Assert.Equal(9, columnCount);
    Assert.All(Surfaces(core), s => Assert.Equal(3.5, s));

    // The same nine local keys at all four facings.
    Assert.Equal(
      "(-1,-1) (-1,0) (-1,1) (0,-1) (0,0) (0,1) (1,-1) (1,0) (1,1)",
      string.Join(
        " ",
        core.ShaftColumns.Keys.OrderBy(k => k.X)
          .ThenBy(k => k.Z)
          .Select(k => $"({k.X},{k.Z})")
      )
    );
  }

  #endregion

  #region The charging readout

  // The four lines the hopper surfaces are all derived: no field is persisted for them.

  private static string Hud(BlockEntityTunnelDoor be) {
    var sb = new System.Text.StringBuilder();
    be.GetBlockInfo(null!, sb);
    return sb.ToString();
  }

  // The info a player reads while looking at the tally board's box.
  private static string HudAtBoard(BlockEntityTunnelDoor be) =>
    HudLookingAt(be, be.Pos.Copy(), TunnelDoorVerbs.TallyControl);

  private static string HudLookingAt(
    BlockEntityTunnelDoor be,
    BlockPos looked,
    string? box = null
  ) {
    var player = Substitute.For<IPlayer>();
    player.CurrentBlockSelection.Returns(
      new BlockSelection {
        Position = looked,
        Face = BlockFacing.NORTH,
        SelectionBoxId = box,
      }
    );
    var sb = new System.Text.StringBuilder();
    be.GetBlockInfo(player, sb);
    return sb.ToString();
  }

  /// <summary>Lays <paramref name="bands"/> bands of <paramref name="material"/> onto every
  /// column.</summary>
  private static void Course(
    BlockEntityBlastFurnaceCold core,
    string material,
    int bands,
    BurdenMix mix
  ) {
    int perBand = core.ChargeUnitsPerBlock / ChargeColumn.BandsPerBlock;
    foreach (ChargeColumn column in Columns(core))
      column.Push(material, bands * perBand, 20f, mix);
  }

  [Fact]
  public void The_course_line_reports_the_top_course_of_the_column_being_filled() {
    var (core, _, be) = Standing();

    // A proper round, laid level across the shaft: 4 bands of coke, then 3 of burden on top.
    Course(core, "coke", 4, default);
    Course(core, "iiex:burden", 3, new BurdenMix(75f, 5f, 20f));

    var course = core.TopCourse;
    Assert.Equal(4, course.FuelBands);
    Assert.Equal(3, course.BurdenBands);
    Assert.Equal(ChargeColumn.BandsPerBlock, course.Bands);
    Assert.Contains("iiex:bf-info-course", HudAtBoard(be));

    // It follows the lowest column, the one the hopper fills next.
    int perBand = core.ChargeUnitsPerBlock / ChargeColumn.BandsPerBlock;
    Columns(core)[^1].Push("coke", 20 * perBand, 20f, default);

    Assert.Equal(4, core.TopCourse.FuelBands);
    Assert.Equal(3, core.TopCourse.BurdenBands);
  }

  [Fact]
  public void The_course_line_names_the_fuel_laid_and_refuses_to_name_a_mixed_course() {
    // A charcoal band is 0.28 of the carbon of a coke one (`BlockEntityFurnaceCore.CarbonPerUnit`).
    var (burnt, _, burntBe) = Standing();
    Course(burnt, "charcoal", 4, default);
    Course(burnt, "iiex:burden", 3, new BurdenMix(75f, 5f, 20f));

    Assert.Equal(4, burnt.TopCourse.FuelBands);
    Assert.Equal("charcoal", burnt.TopCourse.FuelMaterial);
    Assert.Contains("iiex:bf-info-course", HudAtBoard(burntBe));

    // A course holding both fuels has no single name: the material goes null.
    var (mixed, _, _) = Standing();
    Course(mixed, "coke", 2, default);
    Course(mixed, "charcoal", 2, default);

    Assert.Equal(4, mixed.TopCourse.FuelBands);
    Assert.Null(mixed.TopCourse.FuelMaterial);

    // The null reads as mixed only alongside a non-zero FuelBands.
    var (bare, _, _) = Standing();
    Course(bare, "iiex:burden", 3, new BurdenMix(75f, 5f, 20f));

    Assert.Equal(0, bare.TopCourse.FuelBands);
    Assert.Null(bare.TopCourse.FuelMaterial);
  }

  /// <summary>What the course line prints for its fuel, reached by reflection.</summary>
  private static string FuelName(BlockEntityBlastFurnaceCold core) =>
    (string)ReflectionHelpers.Invoke(core, "CourseFuelName", core.TopCourse)!;

  [Fact]
  public void TopCourse_tells_a_charcoal_course_from_a_coke_course() {
    // Two furnaces with the same round differ only in which fuel is laid.
    var grade = new BurdenMix(95f, 5f, 0f);

    var (coked, _, cokedBe) = Standing();
    Course(coked, "coke", 4, default);
    Course(coked, "iiex:burden", 3, grade);

    var (charred, _, charredBe) = Standing();
    Course(charred, "charcoal", 4, default);
    Course(charred, "iiex:burden", 3, grade);

    // A course reader that knows only coke counts charcoal bands as burden: 0 of 4 fuel, 7 of burden.
    Assert.Equal(coked.TopCourse.FuelBands, charred.TopCourse.FuelBands);
    Assert.Equal(coked.TopCourse.BurdenBands, charred.TopCourse.BurdenBands);
    Assert.Equal(4, charred.TopCourse.FuelBands);
    Assert.Equal(3, charred.TopCourse.BurdenBands);

    // The two courses must not answer with the same fuel name.
    Assert.Equal("coke", coked.TopCourse.FuelMaterial);
    Assert.Equal("charcoal", charred.TopCourse.FuelMaterial);

    // Both HUDs carry the course line; the discriminator is the fuel name inside it.
    Assert.Contains("iiex:bf-info-course", HudAtBoard(cokedBe));
    Assert.Contains("iiex:bf-info-course", HudAtBoard(charredBe));
    Assert.NotEqual(FuelName(coked), FuelName(charred));
  }

  [Fact]
  public void The_verdict_flips_between_a_charge_that_melts_and_one_that_chills() {
    // The verdict reads ComputeHeatBalance directly, not a re-derived coke threshold. The shaft is
    // charged to capacity: cold-charge loss scales with the charge standing in it.
    var (core, _, be) = Standing();
    int bands =
      core.Shaft().Capacity(0, 0)
      / (core.ChargeUnitsPerBlock / ChargeColumn.BandsPerBlock);
    var grade = new BurdenMix(95f, 5f, 0f);

    // A tenth of the round laid as coke, 9 burden units a coke unit past the 6.79 break-even, settles below iron's melt line on cold blast.
    Course(core, "coke", bands / 10, default);
    Course(core, "iiex:burden", bands - (bands / 10), grade);
    core.GetBehavior<BEBehaviorProductionMachine>().DriveProductionTick(1f);

    Assert.Contains("iiex:bf-info-chargechills", HudAtBoard(be));
    Assert.DoesNotContain("iiex:bf-info-chargemelts", HudAtBoard(be));

    // The control: the same furnace, the same number of bands, more of them coke. Without it the case
    // passes on a verdict hard-wired to "chills".
    var (rich, _, richBe) = Standing();
    Course(rich, "coke", bands / 5, default);
    Course(rich, "iiex:burden", bands - (bands / 5), grade);
    rich.GetBehavior<BEBehaviorProductionMachine>().DriveProductionTick(1f);

    Assert.Contains("iiex:bf-info-chargemelts", HudAtBoard(richBe));
    Assert.DoesNotContain("iiex:bf-info-chargechills", HudAtBoard(richBe));
  }

  [Fact]
  public void The_charge_verdict_tells_a_coke_round_from_a_charcoal_round_at_the_same_band_count() {
    // Two shafts at the same height and fuel-band count differ only in fuel: coke melts, charcoal chills.
    // Equal height matters: cold-charge loss scales with the charge standing in the furnace.
    var grade = new BurdenMix(75f, 5f, 20f);

    var (coked, _, cokedBe) = Standing();
    int bands =
      coked.Shaft().Capacity(0, 0)
      / (coked.ChargeUnitsPerBlock / ChargeColumn.BandsPerBlock);
    // 5.5 burden units a fuel unit: past charcoal's 4.34 break-even, inside coke's 6.79, where the two fuels diverge.
    int fuelBands = (int)MathF.Round(bands / 6.5f);
    Course(coked, "coke", fuelBands, default);
    Course(coked, "iiex:burden", bands - fuelBands, grade);
    coked.GetBehavior<BEBehaviorProductionMachine>().DriveProductionTick(1f);

    var (charred, _, charredBe) = Standing();
    Course(charred, "charcoal", fuelBands, default);
    Course(charred, "iiex:burden", bands - fuelBands, grade);
    charred.GetBehavior<BEBehaviorProductionMachine>().DriveProductionTick(1f);

    // The two rounds share volume, height and fuel-band count; the only difference is CarbonPerUnit.
    Assert.Equal(coked.ShaftChargeUnits, charred.ShaftChargeUnits);
    Assert.Equal(coked.TopCourse.FuelBands, charred.TopCourse.FuelBands);

    Assert.Contains("iiex:bf-info-chargemelts", HudAtBoard(cokedBe));
    Assert.DoesNotContain("iiex:bf-info-chargechills", HudAtBoard(cokedBe));

    Assert.Contains("iiex:bf-info-chargechills", HudAtBoard(charredBe));
    Assert.DoesNotContain("iiex:bf-info-chargemelts", HudAtBoard(charredBe));
  }

  [Fact]
  public void The_readout_is_derived_so_it_survives_a_save_round_trip_unchanged() {
    var (core, rig, be) = Standing();
    int perBand = core.ChargeUnitsPerBlock / ChargeColumn.BandsPerBlock;
    Columns(core)[0].Push("coke", 5 * perBand, 20f, default);
    core.GetBehavior<BEBehaviorProductionMachine>().DriveProductionTick(1f);
    string before = HudAtBoard(be);

    // Round-trips the core; the readout is entirely its state.
    var tree = new TreeAttribute();
    core.ToTreeAttributes(tree);
    var reloaded = new BlockEntityBlastFurnaceCold {
      Pos = core.Pos.Copy(),
      Block = core.Block,
    };
    rig.World.Attach(reloaded);
    reloaded.ApplyStructureRotation();
    reloaded.FromTreeAttributes(tree, rig.World.World);

    Assert.Equal(core.TopCourse, reloaded.TopCourse);
    Assert.Equal(core.ShaftChargeUnits, reloaded.ShaftChargeUnits);
    Assert.Contains("iiex:bf-info-shaftfull", before);
  }

  [Fact]
  public void An_incomplete_structure_says_nothing_about_the_shaft() {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var (core, rig, be) = Standing();
    BlockPos brick = rig
      .Cells.First(c =>
        !c.Pos.Equals(core.Pos)
        && !c.Pos.Equals(be.Pos)
        && rig.World.GetBlock(c.Pos).Id != 0
      )
      .Pos;
    rig.World.Accessor.SetBlock(0, brick);
    rig.World.AdvanceBlockEntityTime(3000);
    Assert.False(core.StructureComplete);

    string hud = HudAtBoard(be);

    // The tank line is the hopper's own and stays; every shaft line is the furnace's and goes silent.
    Assert.Contains("Door: empty", hud);
    foreach (
      string key in new[]
      {
        "iiex:bf-info-course",
        "iiex:bf-info-chargemelts",
        "iiex:bf-info-chargechills",
        "iiex:bf-info-shaftfull",
      }
    )
      Assert.DoesNotContain(key, hud);
  }

  #endregion

  #region Interaction by cell

  private BlockStructureFiller PlaceFiller(
    TestWorld world,
    BlockPos principalPos
  ) {
    var fillerPos = principalPos.UpCopy();
    var filler = TestBlocks.Configure(
      new BlockStructureFiller(),
      "exlib:structurefiller",
      81
    );
    var fillerBe = new BlockEntityStructureFiller {
      Pos = fillerPos,
      Principal = principalPos,
    };
    world.Place(fillerPos, filler, fillerBe);
    world.Attach(fillerBe);
    return filler;
  }

  private static BlockSelection DoorSel(BlockEntityTunnelDoor be) =>
    new() {
      Position = be.Pos.Copy(),
      Face = BlockFacing.UP,
      SelectionBoxId = TunnelDoorVerbs.DoorControl,
    };

  // Fails when the door cell stops taking the charge (mutant: the charge verb left off the body).
  [Fact]
  public void A_click_on_the_door_cell_tips_a_box_into_the_door() {
    var (_, rig, be) = Standing();
    rig.World.World.Side.Returns(EnumAppSide.Server);
    var (player, _) = HoldingStack(BoxOf(rig.World, "iiex:burden", 12));

    bool handled = be.Block.OnBlockInteractStart(
      rig.World.World,
      player,
      DoorSel(be)
    );

    Assert.True(handled);
    Assert.Equal(12, be.TankCount);
  }

  // Fails when a tip plays no sound, or plays it to the tipping player too (the player left out of the call).
  [Fact]
  public void A_tip_sounds_for_the_others_with_the_player_passed() {
    BlockEntityTunnelDoor be = OverCupola();
    var (player, _) = HoldingBox(be, "game:coke");

    Click(be, player);

    HandSounds.AssertSounded(be.Api.World, IiexSounds.CharcoalPile, player, 1);
  }

  // Fails when the client sounds a box the server will refuse to tip (part-full) or stays silent for a full one
  // (mutant: TakesOnClient true, or the client branch of Use left out). The client tips nothing.
  [Theory]
  [InlineData(12, 1)]
  [InlineData(5, 0)]
  public void The_client_sounds_a_tip_only_for_a_full_box(int items, int times) {
    BlockEntityTunnelDoor be = OverCupola();
    be.Api.World.Side.Returns(EnumAppSide.Client);
    be.Api.Side.Returns(EnumAppSide.Client);
    var (server, _) = HoldingBox(be, "game:coke", items);
    EntityPlayer entity = server.Entity;
    IPlayerInventoryManager inventory = server.InventoryManager;
    var player = Substitute.For<IClientPlayer>();
    player.Entity.Returns(entity);
    player.InventoryManager.Returns(inventory);

    Click(be, player);

    Assert.Equal(
      times,
      be.Api.World.ReceivedCalls()
        .Count(c => c.GetMethodInfo().Name == "PlaySoundAt")
    );
    Assert.Equal(0, be.TankCount);
  }

  // Fails when an empty hand with ctrl takes a tipped charge back out of the door (mutant: a ctrl branch calling
  // TryWithdraw restored in TunnelDoorVerbs.Door) or stops working the shutter (mutant: Toggle out).
  [Fact]
  public void An_empty_hand_with_ctrl_leaves_the_charge_and_works_the_shutter() {
    var (_, rig, be) = Standing();
    rig.World.World.Side.Returns(EnumAppSide.Server);
    Deposit(be, BurdenItem(rig), 40);
    bool was = be.IsOpen;
    var player = PlayerHolding(new DummySlot(), ctrl: true);
    player
      .InventoryManager.TryGiveItemstack(Arg.Any<ItemStack>())
      .Returns(call => {
        call.Arg<ItemStack>().StackSize = 0;
        return true;
      });

    be.Block.OnBlockInteractStart(rig.World.World, player, DoorSel(be));

    Assert.Equal(40, be.TankCount);
    Assert.Equal(!was, be.IsOpen);
    player
      .InventoryManager.DidNotReceive()
      .TryGiveItemstack(Arg.Any<ItemStack>());
  }

  // Fails when the door help offers a take line over a tipped charge (mutant: the take line restored in
  // BlockEntityChargeHopper.InteractionHelp).
  [Fact]
  public void The_door_help_has_no_take_line_over_a_tipped_charge() {
    var (_, rig, be) = Standing();
    rig.World.World.Side.Returns(EnumAppSide.Server);
    Deposit(be, BurdenItem(rig), 40);
    if (!be.IsOpen)
      be.Toggle();

    Assert.Equal(40, be.TankCount);
    Assert.DoesNotContain(
      Help(be),
      line => line.ActionLangCode.EndsWith("-help-take")
    );
  }

  private static int Dropped(StructureRig rig, string code) =>
    rig
      .World.Drops.Where(d => d.Collectible.Code.ToString() == code)
      .Sum(d => d.StackSize);

  // Fails when the break drops no charge, drops it for a creative player or twice (mutants: the drop, the creative check, the clear removed).
  [Fact]
  public void Breaking_the_furnace_returns_the_shaft_charge_once_and_to_a_survival_player_only() {
    var (core, rig, be) = Standing();
    rig.World.World.Side.Returns(EnumAppSide.Server);
    Deposit(be, BurdenItem(rig), 20);
    for (int i = 0; i < 30 && be.TankCount > 0; i++)
      Tick(be);
    Deposit(be, rig.World.World.GetItem(new AssetLocation("game:coke"))!, 8);
    for (int i = 0; i < 30 && be.TankCount > 0; i++)
      Tick(be);
    Assert.Equal(0, be.TankCount);
    rig.World.Drops.Clear();

    TestPlayer creative = rig.World.Player();
    creative.GameMode = EnumGameMode.Creative;
    core.OnBlockBroken(creative.Player);
    Assert.Empty(rig.World.Drops);

    TestPlayer survival = rig.World.Player();
    core.OnBlockBroken(survival.Player);
    Assert.Equal(20, Dropped(rig, "iiex:burden"));
    Assert.Equal(8, Dropped(rig, "game:coke"));
    int first = rig.World.Drops.Count;

    core.OnBlockBroken(survival.Player);
    Assert.Equal(first, rig.World.Drops.Count);
  }

  // Fails when the lever cell's brick takes the charge verb (mutant: the clicked-cell guard removed from Charge).
  [Fact]
  public void A_click_on_the_lever_cell_brick_does_not_deposit() {
    var (_, rig, be) = Standing();
    TestWorld world = rig.World;
    world.World.Side.Returns(EnumAppSide.Server);
    BlockStructureFiller filler = PlaceFiller(world, be.Pos);
    var (player, _) = HoldingStack(BoxOf(rig.World, "iiex:burden", 12));

    filler.OnBlockInteractStart(
      world.World,
      player,
      new BlockSelection { Position = be.Pos.UpCopy(), Face = BlockFacing.UP }
    );

    Assert.Equal(0, be.TankCount);
  }

  // Fails when the lever cell's brick lets an empty hand take the tank.
  [Fact]
  public void An_empty_handed_click_on_the_lever_cell_brick_leaves_the_tank() {
    var (_, rig, be) = Standing();
    TestWorld world = rig.World;
    world.World.Side.Returns(EnumAppSide.Server);
    Deposit(be, BurdenItem(rig), 40);
    BlockStructureFiller filler = PlaceFiller(world, be.Pos);
    var player = PlayerHolding(new DummySlot(), ctrl: false);

    filler.OnBlockInteractStart(
      world.World,
      player,
      new BlockSelection { Position = be.Pos.UpCopy(), Face = BlockFacing.UP }
    );

    Assert.Equal(40, be.TankCount);
  }

  #endregion

  #region Help and refusals

  // A real shaft top, shutter lifted, in the cell the furnace's drawing puts one in, beside the items given.
  private static BlockEntityTunnelDoor HopperOver(
    BlockEntityFurnaceCore core,
    ExBlockDef def,
    string code,
    params string[] items
  ) {
    StructureRig rig = Stand(core, def, Anchor, code, "north");
    foreach (string item in items)
      rig.World.RegisterItem(item);
    var (hopperPos, wanted) = rig.Cells.First(c =>
      c.Wanted.StartsWith("iiex:furnace-coldblasttop", StringComparison.Ordinal)
      || c.Wanted.StartsWith("iiex:furnace-cupolatop", StringComparison.Ordinal)
    );
    var block = TestBlocks.Configure(
      wanted.StartsWith("iiex:furnace-cupolatop", StringComparison.Ordinal)
        ? (BlockFilledMegastructure)new BlockCupolaTop()
        : new BlockColdBlastTop(),
      wanted,
      80,
      ("side", wanted[(wanted.LastIndexOf('-') + 1)..])
    );
    var hopper = new BlockEntityTunnelDoor {
      Pos = hopperPos.Copy(),
      Block = block,
    };
    rig.World.Place(hopperPos, block, hopper);
    rig.World.Attach(hopper);
    hopper.OnBlockPlaced();
    hopper.Toggle();
    return hopper;
  }

  private static readonly string[] Everything =
  [
    "iiex:chargingbox",
    "iiex:burden",
    "game:coke",
    "game:charcoal",
    "game:ore-bituminouscoal",
    "game:ore-lignite",
    "game:metalbit-iron",
    "iiex:pig",
    "game:stick",
  ];

  private static BlockEntityTunnelDoor OverBlastFurnace() =>
    HopperOver(
      new BlockEntityBlastFurnaceCold(),
      BlockColdBlastHearth.Definitions("iiex").Single(),
      "iiex:furnace-coldblasthearth",
      Everything
    );

  private static BlockEntityTunnelDoor OverCupola() =>
    HopperOver(
      new BlockEntityCupolaFurnace(),
      BlockCupolaHearth.Definitions("iiex").Single(),
      "iiex:furnace-cupolahearth",
      Everything
    );

  // A hopper standing on the ground, in a world holding every item the furnaces charge.
  private static BlockEntityTunnelDoor OverNothing() {
    var world = new TestWorld();
    world.World.Side.Returns(EnumAppSide.Server);
    foreach (string item in Everything)
      world.RegisterItem(item);
    var block = TestBlocks.Configure(
      new BlockColdBlastTop(),
      "iiex:furnace-coldblasttop-n",
      80,
      ("side", "n")
    );
    var hopper = new BlockEntityTunnelDoor {
      Pos = Anchor.Copy(),
      Block = block,
    };
    world.Place(hopper.Pos, block, hopper);
    world.Attach(hopper);
    hopper.OnBlockPlaced();
    hopper.Toggle();
    return hopper;
  }

  private static WorldInteraction[] Help(BlockEntityTunnelDoor be) =>
    be.Block.GetPlacedBlockInteractionHelp(
      be.Api.World,
      new BlockSelection {
        Position = be.Pos.Copy(),
        Face = BlockFacing.UP,
        SelectionBoxId = TunnelDoorVerbs.DoorControl,
      },
      Substitute.For<IPlayer>()
    );

  private static WorldInteraction[] LeverCellHelp(BlockEntityTunnelDoor be) =>
    ((IFillerInteractionTarget)be.Block).GetFillerInteractionHelp(
      be.Api.World,
      new BlockSelection { Position = be.Pos.Copy(), Face = BlockFacing.UP },
      Substitute.For<IPlayer>(),
      be.Pos.UpCopy()
    );

  // The codes each add line names, one set per line.
  private static string[][] AddLines(BlockEntityTunnelDoor be) =>
    [
      .. Help(be)
        .Where(line =>
          line.ActionLangCode.StartsWith(
            "iiex:tunneldoor-help-tip",
            StringComparison.Ordinal
          )
        )
        .Select(line =>
          line.Itemstacks.Select(s => s.Collectible.Code.ToString())
            .Order(StringComparer.Ordinal)
            .ToArray()
        ),
    ];

  // The one tip line, naming the charging box.
  private static void AssertTipLine(BlockEntityTunnelDoor be) {
    string[][] lines = AddLines(be);
    Assert.Single(lines);
    Assert.Equal(["iiex:chargingbox"], lines[0]);
  }

  private static (IServerPlayer Player, List<string> Errors) Holding(
    BlockEntityTunnelDoor be,
    string code,
    int units = 1
  ) {
    var errors = new List<string>();
    var player = Substitute.For<IServerPlayer>();
    var entity = Substitute.For<EntityPlayer>();
    player.Entity.Returns(entity);
    var slot = new DummySlot(
      new ItemStack(be.Api.World.GetItem(new AssetLocation(code)), units)
    );
    var inv = Substitute.For<IPlayerInventoryManager>();
    inv.ActiveHotbarSlot.Returns(slot);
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

  // A player holding a charging box filled to its measure with `code`.
  private static (IServerPlayer Player, List<string> Errors) HoldingBox(
    BlockEntityTunnelDoor be,
    string code,
    int items = 12
  ) {
    IWorldAccessor world = be.Api.World;
    var box = new ItemStack(
      world.GetItem(new AssetLocation("iiex:chargingbox"))
    );
    ItemChargingBox.Fill(
      world,
      box,
      new DummySlot(
        new ItemStack(world.GetItem(new AssetLocation(code)), items)
      ),
      out _
    );
    return HoldingStack(box);
  }

  private static List<string> TipBox(BlockEntityTunnelDoor be, string code) {
    var (player, errors) = HoldingBox(be, code);
    Click(be, player);
    return errors;
  }

  private static void Click(BlockEntityTunnelDoor be, IPlayer player) =>
    be.Block.OnBlockInteractStart(be.Api.World, player, DoorSel(be));

  // Fails when the lever cell's brick, which takes a click and does nothing, advertises a tip line (mutant: the
  // lever-cell guard out of DoorHelp).
  [Fact]
  public void The_lever_cell_offers_no_tip_line() {
    BlockEntityTunnelDoor be = OverBlastFurnace();

    Assert.NotEmpty(AddLines(be));
    Assert.DoesNotContain(
      LeverCellHelp(be),
      line =>
        line.ActionLangCode.StartsWith(
          "iiex:tunneldoor-help-tip",
          StringComparison.Ordinal
        )
    );
  }

  // Fails when a blast furnace's door offers a part by hand (mutant: the cupola check dropped from TakesByHand).
  [Fact]
  public void A_blast_furnace_door_offers_no_part_by_hand() {
    var (_, rig, be) = Standing();
    rig.World.Register(
      new Block {
        Code = new AssetLocation("iiex:castiron-beam-n"),
        BlockId = 9000,
      }
    );
    if (!be.IsOpen)
      be.Toggle();

    Assert.NotEmpty(AddLines(be));
    Assert.DoesNotContain(
      Help(be),
      line => line.ActionLangCode == "iiex:tunneldoor-help-part"
    );
  }

  // Fails when the tip line shows while the hopper stands over no furnace.
  [Fact]
  public void Over_no_furnace_the_help_offers_no_tip_line() =>
    Assert.Empty(AddLines(OverNothing()));

  // Fails when the door's help offers loose stock in place of the box.
  [Fact]
  public void Over_a_blast_furnace_the_help_offers_the_box_tip() =>
    AssertTipLine(OverBlastFurnace());

  [Fact]
  public void Over_a_cupola_the_help_offers_the_box_tip() =>
    AssertTipLine(OverCupola());

  // Fails when a stack the furnace does not charge is reported as a grade mismatch, or taken.
  [Theory]
  [InlineData("blast", "iiex:pig", "iiex-tunneldoor-blastfurnace-refuses")]
  [InlineData("cupola", "iiex:burden", "iiex-tunneldoor-cupola-refuses")]
  public void A_stack_the_furnace_does_not_charge_is_refused_by_name(
    string furnace,
    string held,
    string error
  ) {
    BlockEntityTunnelDoor be = furnace switch {
      "cupola" => OverCupola(),
      _ => OverBlastFurnace(),
    };
    var (player, errors) = HoldingBox(be, held);

    Click(be, player);

    Assert.Equal([error], errors);
    Assert.Equal(0, be.TankCount);
  }

  // Fails when a real grade mismatch stops being reported as one.
  [Fact]
  public void A_second_grade_over_a_loaded_tank_is_reported_as_the_wrong_grade() {
    BlockEntityTunnelDoor be = OverBlastFurnace();
    Deposit(be, be.Api.World.GetItem(new AssetLocation("iiex:burden"))!, 10);
    var (player, errors) = HoldingBox(be, "game:coke");

    Click(be, player);

    Assert.Equal(["iiex-tunneldoor-wronggrade"], errors);
    Assert.Equal(10, be.TankCount);
  }

  // Fails when a held stack over no furnace is refused or taken.
  [Fact]
  public void Over_no_furnace_a_held_stack_is_neither_taken_nor_refused() {
    BlockEntityTunnelDoor be = OverNothing();
    var (player, errors) = HoldingBox(be, "iiex:burden");

    Click(be, player);

    Assert.Empty(errors);
    Assert.Equal(0, be.TankCount);
  }

  // Fails when a locale lacks the text of a refusal the hopper sends.
  [Fact]
  public void Every_refusal_has_its_text_in_every_locale() {
    string[] codes =
    [
      .. new BlockEntityFurnaceCore[]
      {
        new BlockEntityBlastFurnaceCold(),
        new BlockEntityCokeOven(),
        new BlockEntityCupolaFurnace(),
      }.Select(f => BlockEntityChargeHopper.RefusalOf(f, "tunneldoor")),
      "iiex-tunneldoor-wronggrade",
    ];
    Assert.Equal(4, codes.Distinct().Count());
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

  #region Outline verb and formation

  // Fails when Ctrl+Shift+RMB on the door deposits instead of showing the furnace's outline (mutant: the verb left on the
  // hopper path, the projection toggle removed from the door's interaction).
  [Fact]
  public void Outline_verb_on_the_door() {
    var (core, rig, be) = Standing();
    BlockPos brick = rig
      .Cells.First(c =>
        !c.Pos.Equals(core.Pos)
        && !c.Pos.Equals(be.Pos)
        && rig.World.GetBlock(c.Pos).Id != 0
      )
      .Pos;
    rig.World.Accessor.SetBlock(0, brick);
    rig.World.AdvanceBlockEntityTime(3000);
    Assert.False(core.StructureComplete);
    var (player, _) = HoldingStack(
      BoxOf(rig.World, "iiex:burden", 12),
      ctrl: true
    );
    player.Entity.Controls.ShiftKey = true;

    bool handled = be.Block.OnBlockInteractStart(
      rig.World.World,
      player,
      DoorSel(be)
    );

    Assert.True(handled);
    Assert.Equal(0, be.TankCount);
  }

  public static TheoryData<string, string, string, int, int, int> Forms =>
    new()
    {
      {
        "blast",
        "iiex:furnace-coldblasthearth",
        ColdBlastFurnaceLayout.TopCode,
        -1,
        10,
        0
      },
      {
        "cupola",
        "iiex:furnace-cupolahearth",
        "iiex:furnace-cupolatop-n",
        1,
        5,
        0
      },
    };

  // Fails when a furnace's door cell wants anything but its top part (mutant: the door's legend on the
  // old side, a hopper in the cell).
  [Theory]
  [MemberData(nameof(Forms))]
  public void The_furnace_forms_with_the_door_in_its_door_cell(
    string furnace,
    string code,
    string wanted,
    int x,
    int y,
    int z
  ) {
    BlockEntityFurnaceCore core =
      furnace == "cupola"
        ? new BlockEntityCupolaFurnace()
        : new BlockEntityBlastFurnaceCold();
    ExBlockDef def =
      furnace == "cupola"
        ? BlockCupolaHearth.Definitions("iiex").Single()
        : BlockColdBlastHearth.Definitions("iiex").Single();
    StructureRig rig = Stand(core, def, Anchor, code, "north");

    BlockPos door = core.CellsWithRole(FurnaceCellRoles.ChargeDoor).Single();

    Assert.Equal(Anchor.AddCopy(x, y, z), door);
    Assert.Equal(wanted, rig.Cells.Single(c => c.Pos.Equals(door)).Wanted);
  }

  #endregion

  #region Persistence

  [Fact]
  public void The_tank_round_trips_through_the_tree() {
    var (_, rig, be) = Standing();
    Deposit(be, BurdenItem(rig), 77);

    var tree = new TreeAttribute();
    be.ToTreeAttributes(tree);

    var dst = new BlockEntityTunnelDoor {
      Pos = be.Pos.Copy(),
      Block = be.Block,
    };
    rig.World.Attach(dst);
    dst.FromTreeAttributes(tree, rig.World.World);

    Assert.Equal(77, dst.TankCount);
  }

  [Fact]
  public void An_empty_tank_serializes_as_empty() {
    var (_, rig, be) = Standing();

    var tree = new TreeAttribute();
    be.ToTreeAttributes(tree);

    var dst = new BlockEntityTunnelDoor {
      Pos = be.Pos.Copy(),
      Block = be.Block,
    };
    rig.World.Attach(dst);
    dst.FromTreeAttributes(tree, rig.World.World);

    Assert.Equal(0, dst.TankCount);
  }

  #endregion

  #region Flame, smoke and the top loss

  private static List<SimpleParticleProperties> Spawned(StructureRig rig) =>
    [
      .. rig
        .World.World.ReceivedCalls()
        .Where(c =>
          c.GetMethodInfo().Name == nameof(IWorldAccessor.SpawnParticles)
        )
        .Select(c => c.GetArguments()[0])
        .OfType<SimpleParticleProperties>(),
    ];

  private static void BlowIn(BlockEntityShaftFurnace core) {
    ReflectionHelpers.SetField(core, "<BlownIn>k__BackingField", true);
    ReflectionHelpers.SetField(core, "_lastBurnFrac", 1f);
  }

  private static BlockPos ChimneyTop(
    BlockEntityBlastFurnaceCold core,
    int topY
  ) =>
    (BlockPos)
      ReflectionHelpers.Invoke(core, "GlobalOf", new Vec3i(0, topY, 0))!;

  private static float TopLoss(BlockEntityBlastFurnaceCold core) =>
    (
      (HeatBalance)
        ReflectionHelpers.Invoke(
          core,
          "ComputeHeatBalance",
          new BurdenMix(0.75f, 0.05f, 0.2f),
          1f,
          20f,
          1408
        )!
    ).TLoss;

  // Fails when the doorway burst is spawned at its old large size (mutant: the door tongue's smoke back to
  // ExParticles.Spawn with 0.6 to 1.6 quads, or PlumeQuads.Cap dropped from Flame).
  [Fact]
  public void The_doorway_burst_is_small_quads() {
    var (core, rig, door) = Standing();
    BlowIn(core);

    core.EmitFlame();

    List<SimpleParticleProperties> tongue =
    [
      .. Spawned(rig)
        .Where(p => Math.Abs(p.MinPos.Y + 0.25 - (door.Pos.Y + 0.5)) < 1e-3),
    ];
    Assert.Contains(tongue, p => p.Color == ExParticles.GlowSpark);
    Assert.Contains(tongue, p => p.Color == ExParticles.Smoke);
    Assert.All(
      tongue,
      p => Assert.True(p.MaxSize <= ExParticles.MaxPlumeQuadSize)
    );
  }

  // Fails when the doorway tongue keeps its fixed quantities (mutant: Spawn's flame and smoke back to 2 and 3 whatever
  // the burn).
  [Fact]
  public void The_doorway_tongue_follows_the_burn() {
    var (core, rig, door) = Standing();
    BlowIn(core);

    float Tongue(float burn, int color) {
      ReflectionHelpers.SetField(core, "_lastBurnFrac", burn);
      rig.World.World.ClearReceivedCalls();
      core.EmitFlame();
      return Spawned(rig)
        .Where(p =>
          p.Color == color
          && Math.Abs(p.MinPos.Y + 0.25 - (door.Pos.Y + 0.5)) < 1e-3
        )
        .Sum(p => p.MinQuantity + p.AddQuantity);
    }

    foreach (int color in new[] { ExParticles.GlowSpark, ExParticles.Smoke }) {
      float full = Tongue(1f, color);
      Assert.True(full > 0f);
      Assert.True(Tongue(0.25f, color) < full / 2f);
      Assert.Equal(0f, Tongue(0f, color));
    }
  }

  // Under the plume the smoke's box runs from the stock's surface to the plume's start; the plume's is 0.4 of a block
  // high. The faint air's starts 0.4 of a block under the edge and ends below it.
  private static void AssertInsideTheMouth(
    BlockPos top,
    double surface,
    SimpleParticleProperties smoke
  ) {
    if (smoke.Color == ExParticles.AirTint) {
      Assert.Equal(top.Y - 0.4, smoke.MinPos.Y, 3);
      Assert.InRange(smoke.AddPos.Y, 0, 0.399);
      return;
    }
    double start = top.Y - PlumeQuads.BoreDepth;
    if (smoke.AddVelocity.X == 0f) {
      Assert.Equal(surface, smoke.MinPos.Y, 3);
      Assert.Equal(start, smoke.MinPos.Y + smoke.AddPos.Y, 3);
    } else {
      Assert.Equal(Math.Max(start, surface), smoke.MinPos.Y, 3);
      Assert.Equal(0.4, smoke.AddPos.Y, 3);
    }
  }

  // Fails when the smoke starts at another height than the stock's surface (mutant: Plume given a depth of 2.5).
  [Fact]
  public void Chimney_top_emits_only_while_blown_in() {
    var (core, rig, door) = Standing();
    door.Toggle();
    BlockPos top = ChimneyTop(core, core.ChimneyTopY);

    core.EmitFlame();
    Assert.Empty(Spawned(rig));

    BlowIn(core);
    core.EmitFlame();

    List<SimpleParticleProperties> burst = Spawned(rig);
    Assert.NotEmpty(burst);
    Assert.All(
      burst.Where(p => p.Color != ExParticles.GlowSpark),
      p => AssertInsideTheMouth(top, core.ThroatMouths()[0].Min.Y, p)
    );
    Assert.Equal(15, core.ChimneyTopY);
    Assert.Equal(9, new BlockEntityCupolaFurnace().ChimneyTopY);
  }

  // Fails when the air at the top waits for the blow-in, or goes on when the blast has stopped.
  [Fact]
  public void Chimney_top_shows_faint_air_while_blast_passes_lit_or_not() {
    var (core, rig, door) = Standing();
    door.Toggle();
    BlockPos top = ChimneyTop(core, core.ChimneyTopY);

    core.EmitFlame();
    Assert.Empty(Spawned(rig));

    ReflectionHelpers.SetField(core, "_blastPassing", true);
    core.EmitFlame();

    List<SimpleParticleProperties> air = Spawned(rig);
    Assert.All(air, p => Assert.Equal(ExParticles.AirTint, p.Color));
    Assert.Single(air, p => p.MinPos.Y < top.Y - 1);
    Assert.Single(air, p => p.MinPos.Y >= top.Y - 0.5);

    BlowIn(core);
    core.EmitFlame();
    Assert.Contains(Spawned(rig).Skip(2), p => p.Color == ExParticles.AirTint);
    Assert.Contains(Spawned(rig), p => p.Color == ExParticles.CoalSmoke);

    int before = Spawned(rig).Count;
    ReflectionHelpers.SetField(core, "_blastPassing", false);
    core.EmitFlame();
    Assert.DoesNotContain(
      Spawned(rig).Skip(before),
      p => p.Color == ExParticles.AirTint
    );
  }

  // Fails when the flame ignores the burn (mutant: the burst's quantity not scaled by the burn in EmitFlame, or a floor
  // put back under it).
  [Fact]
  public void A_full_blast_throws_a_bigger_flame_burst_from_the_top() {
    var (core, rig, door) = Standing();
    door.Toggle();
    BlowIn(core);

    float half = TopFlame(core, rig, 0.5f);
    float blown = TopFlame(core, rig, 1f);

    Assert.True(blown > half, $"{blown} vs {half}");
    Assert.True(blown >= 6f, $"{blown} quads at full blast");
  }

  // Fails when a furnace whose burn is nil still throws a flame burst from the throat (mutant: the burn <= 0 return
  // removed from EmitFlame).
  [Fact]
  public void No_burn_throws_no_flame_from_the_top() {
    var (core, rig, door) = Standing();
    door.Toggle();
    BlowIn(core);
    ReflectionHelpers.SetField(core, "_lastBurnFrac", 0f);

    rig.World.World.ClearReceivedCalls();
    core.EmitFlame();

    Assert.DoesNotContain(Spawned(rig), p => p.Color == ExParticles.GlowSpark);
  }

  private static float TopFlame(
    BlockEntityShaftFurnace core,
    StructureRig rig,
    float supply
  ) {
    ReflectionHelpers.SetField(core, "_lastBurnFrac", supply);
    rig.World.World.ClearReceivedCalls();
    core.EmitFlame();
    SimpleParticleProperties flame = Assert.Single(
      Spawned(rig),
      p => p.Color == ExParticles.GlowSpark
    );
    return flame.MinQuantity + flame.AddQuantity;
  }

  // Fails when a shut door throws a tongue or its smoke leaves the chimney's mouth (mutant: Rim of ThroatMouths
  // at top.Y + 1).
  [Fact]
  public void Doorway_tongue_only_while_open() {
    var (core, rig, door) = Standing();
    BlowIn(core);
    BlockPos top = ChimneyTop(core, core.ChimneyTopY);
    BlockFacing face = core.DoorMouthFace!;

    door.Toggle();
    core.EmitFlame();
    Assert.All(
      Spawned(rig).Where(p => p.Color != ExParticles.GlowSpark),
      p => AssertInsideTheMouth(top, core.ThroatMouths()[0].Min.Y, p)
    );
    int shut = Spawned(rig).Count;

    door.Toggle();
    core.EmitFlame();

    List<SimpleParticleProperties> tongue = [.. Spawned(rig).Skip(shut * 2)];
    Assert.NotEmpty(tongue);
    Assert.All(
      tongue,
      p => {
        Assert.Equal(door.Pos.Y + 0.5, p.MinPos.Y + 0.25, 3);
        Assert.True(p.MinVelocity.X * face.Normali.X >= 0f);
        Assert.True(
          p.MinVelocity.Z * face.Normali.Z > 0f || face.Normali.Z == 0
        );
        Assert.True(
          p.MinVelocity.X * face.Normali.X > 0f || face.Normali.X == 0
        );
      }
    );
  }

  // Fails when the burst starts at the door's outer face (mutant: the AddCopy shift into the shaft removed from the
  // door burst in EmitFlame) or leaves the opening (mutant: OutVel taken on the opposite face).
  [Fact]
  public void The_doorway_burst_starts_inside_the_shaft_and_leaves_through_the_door() {
    var (core, rig, door) = Standing();
    BlowIn(core);
    BlockFacing face = core.DoorMouthFace!;
    Assert.True(core.ChargeDoorOpen);

    core.EmitFlame();

    Vec3d outer = ExParticles.FaceCenter(door.Pos, face);
    List<SimpleParticleProperties> tongue =
    [
      .. Spawned(rig)
        .Where(p => Math.Abs(p.MinPos.Y + 0.25 - (door.Pos.Y + 0.5)) < 1e-3),
    ];
    Assert.NotEmpty(tongue);
    Assert.All(
      tongue,
      p => {
        double depth =
          ((outer.X - (p.MinPos.X + p.AddPos.X)) * face.Normali.X)
          + ((outer.Z - (p.MinPos.Z + p.AddPos.Z)) * face.Normali.Z);
        Assert.True(depth >= 0.5, $"{depth} behind the door's outer face");
        Assert.True(
          (p.MinVelocity.X * face.Normali.X)
            + (p.MinVelocity.Z * face.Normali.Z)
            > 0f
        );
      }
    );
  }

  [Fact]
  public void Open_door_costs_the_top_loss() {
    var (core, _, door) = Standing();
    door.Toggle();
    float shut = TopLoss(core);
    door.Toggle();

    Assert.True(core.ChargeDoorOpen);
    Assert.Equal(IiexValues.BfOpenDoorTopLoss, TopLoss(core) - shut, 3);
    Assert.Equal(10f, IiexValues.BfOpenDoorTopLoss);
  }

  [Fact]
  public void Shut_door_costs_none() {
    var (core, _, door) = Standing();
    float open = TopLoss(core);
    door.Toggle();

    Assert.False(core.ChargeDoorOpen);
    Assert.Equal(IiexValues.BfOpenDoorTopLoss, open - TopLoss(core), 3);
    Assert.Equal(
      IiexValues.BfRadiationLossBase
        + IiexValues.BfChargeLossFull
        + IiexValues.BfAmbientLossPerDegree
          * Math.Max(0f, IiexValues.BfAmbientReferenceTemp - 20f),
      TopLoss(core),
      1
    );
  }

  #endregion

  #region Charging boxes

  private static ItemStack BoxOf(TestWorld world, string code, int items) {
    var box = new ItemStack(
      world.World.GetItem(new AssetLocation("iiex:chargingbox"))
    );
    ItemChargingBox.Fill(
      world.World,
      box,
      new DummySlot(
        new ItemStack(world.World.GetItem(new AssetLocation(code)), items)
      ),
      out _
    );
    return box;
  }

  private static (IServerPlayer Player, List<string> Errors) HoldingStack(
    ItemStack held,
    bool ctrl = false
  ) {
    var errors = new List<string>();
    var player = Substitute.For<IServerPlayer>();
    var entity = Substitute.For<EntityPlayer>();
    entity.Controls.CtrlKey = ctrl;
    player.Entity.Returns(entity);
    var inv = Substitute.For<IPlayerInventoryManager>();
    inv.ActiveHotbarSlot.Returns(new DummySlot(held));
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

  // Fails when the box stays full after it tips (mutant: Empty left out of the tip).
  [Fact]
  public void A_full_box_tips_twelve_into_the_tank_and_goes_empty() {
    var (_, rig, be) = Standing();
    rig.World.World.Side.Returns(EnumAppSide.Server);
    ItemStack box = BoxOf(rig.World, "game:coke", 12);
    var (player, errors) = HoldingStack(box);

    Click(be, player);

    Assert.Equal(12, be.TankCount);
    Assert.Equal("game:coke", be.TankContents!.Collectible.Code.ToString());
    Assert.Null(ItemChargingBox.LoadOf(rig.World.World, box));
    Assert.Empty(errors);
  }

  // Fails when a part-full box tips (mutant: Use takes LoadOf where it takes FullLoad).
  [Fact]
  public void A_part_full_box_does_not_tip() {
    var (_, rig, be) = Standing();
    rig.World.World.Side.Returns(EnumAppSide.Server);
    ItemStack box = BoxOf(rig.World, "game:coke", 7);
    var (player, errors) = HoldingStack(box);

    Click(be, player);

    Assert.Equal(0, be.TankCount);
    Assert.Equal(7, ItemChargingBox.LoadOf(rig.World.World, box)!.StackSize);
    Assert.Equal(["iiex-tunneldoor-boxpart"], errors);
  }

  // Fails when a charging door hands a short box to its off hand fill (mutant: LeavesToPlacement on
  // BlockShaftTop for a box with stock beside it). The empty selection is the brick.
  [Theory]
  [InlineData(false, TunnelDoorVerbs.DoorControl, "iiex-tunneldoor-boxpart")]
  [InlineData(false, "", "iiex-tunneldoor-offdoor")]
  [InlineData(true, TunnelDoorVerbs.DoorControl, "iiex-tunneldoor-boxpart")]
  [InlineData(true, "", "iiex-tunneldoor-offdoor")]
  public void A_short_box_is_refused_at_every_door_that_takes_a_box(
    bool cupola,
    string box,
    string line
  ) {
    TestWorld world;
    BlockEntityTunnelDoor be;
    if (cupola) {
      CupolaRig rig = new CupolaRig().WithTunnelDoor();
      rig.Stock("iiex:chargingbox");
      rig.Stock("game:coke");
      (world, be) = (rig.World, rig.Door!);
    } else {
      var (_, rig, door) = Standing();
      rig.World.World.Side.Returns(EnumAppSide.Server);
      (world, be) = (rig.World, door);
    }
    ItemStack held = BoxOf(world, "game:coke", 7);
    var (player, errors) = HoldingStack(held);
    var off = new DummySlot(
      new ItemStack(world.World.GetItem(new AssetLocation("game:coke")), 5)
    );
    player.Entity.LeftHandItemSlot.Returns(off);
    BlockSelection at = DoorSel(be);
    at.SelectionBoxId = box;

    bool handled = be.Block.OnBlockInteractStart(be.Api.World, player, at);

    Assert.True(handled);
    Assert.Equal([line], errors);
    Assert.Equal(7, ItemChargingBox.MeasuredIn(world.World, held));
    Assert.Equal(5, off.StackSize);
    Assert.Equal(0, be.TankCount);
  }

  // Fails when loose stock still goes in per item or whole (mutant: the door no longer takes boxes only).
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Loose_stock_at_the_door_is_refused(bool ctrl) {
    var (_, rig, be) = Standing();
    rig.World.World.Side.Returns(EnumAppSide.Server);
    var held = new ItemStack(
      rig.World.World.GetItem(new AssetLocation("game:coke")),
      30
    );
    var (player, errors) = HoldingStack(held, ctrl);

    Click(be, player);

    Assert.Equal(0, be.TankCount);
    Assert.Equal(30, held.StackSize);
    Assert.Equal(["iiex-tunneldoor-loose"], errors);
  }

  // Fails when a piece goes in by hand at a furnace other than the cupola (mutant: the cupola check dropped from
  // TakesByHand).
  [Theory]
  [InlineData("iiex:pig")]
  [InlineData("iiex:metalchunk-pigiron")]
  [InlineData("iiex:metalbit-pigiron")]
  [InlineData("game:coke")]
  [InlineData("iiex:castrollerblank")]
  public void The_blast_furnace_door_takes_nothing_by_the_piece(string code) {
    var (_, rig, be) = Standing();
    rig.World.World.Side.Returns(EnumAppSide.Server);
    var held = new ItemStack(
      rig.World.World.GetItem(new AssetLocation(code))
        ?? rig.World.RegisterItem(code),
      2
    );
    var (player, errors) = HoldingStack(held);

    Click(be, player);

    Assert.Equal(0, be.TankCount);
    Assert.Equal(2, held.StackSize);
    Assert.Equal(["iiex-tunneldoor-loose"], errors);
  }

  // Fails when a box whose load does not fit tips anyway (mutant: the room check dropped from the stack deposit).
  [Fact]
  public void A_box_that_does_not_fit_the_tank_stays_full() {
    var (_, rig, be) = Standing();
    rig.World.World.Side.Returns(EnumAppSide.Server);
    Deposit(
      be,
      rig.World.World.GetItem(new AssetLocation("game:coke")),
      be.Capacity - 5
    );
    ItemStack box = BoxOf(rig.World, "game:coke", 12);
    var (player, errors) = HoldingStack(box);

    Click(be, player);

    Assert.Equal(be.Capacity - 5, be.TankCount);
    Assert.NotNull(ItemChargingBox.FullLoad(rig.World.World, box));
    Assert.Equal(["iiex-tunneldoor-boxroom"], errors);
  }

  #endregion

  #region Tally board

  private static List<string> Tip(
    BlockEntityTunnelDoor be,
    StructureRig rig,
    string code
  ) {
    var (player, errors) = HoldingStack(BoxOf(rig.World, code, 12));
    Click(be, player);
    return errors;
  }

  // Clears the tank, which holds one material at a time.
  private static void Drain(BlockEntityTunnelDoor be) => be.TryWithdraw();

  // Fails when the round names the wrong box (mutant: CokeDue reads >= for <, burden first) or the round's length
  // moves (mutant: BurdenBoxesPerRound 4).
  [Fact]
  public void The_round_runs_one_coke_box_then_five_burden_boxes() {
    var (core, rig, be) = Standing();
    Course(core, "coke", 1, default);
    rig.World.World.Side.Returns(EnumAppSide.Server);
    Assert.Equal(
      (1, 5),
      (
        BlockEntityTunnelDoor.CokeBoxesPerRound,
        BlockEntityTunnelDoor.BurdenBoxesPerRound
      )
    );

    var due = new List<bool>();
    foreach (
      string code in new[]
      {
        "game:coke",
        "iiex:burden",
        "iiex:burden",
        "iiex:burden",
        "iiex:burden",
        "iiex:burden",
      }
    ) {
      due.Add(be.CokeDue);
      Tip(be, rig, code);
      Drain(be);
    }
    due.Add(be.CokeDue);

    Assert.Equal([true, false, false, false, false, false, true], due);
  }

  // Drips the tank dry the way ticks do, to the shaft.
  private static void DripOut(BlockEntityTunnelDoor be) {
    for (int i = 0; i < 10 && be.TankCount > 0; i++)
      Tick(be);
  }

  // Charge units in one full box of 12 items.
  private const int BoxUnits = 24;

  private static void TipAndDrip(
    BlockEntityTunnelDoor be,
    StructureRig rig,
    string code
  ) {
    Assert.Empty(Tip(be, rig, code));
    DripOut(be);
  }

  // Fuel and other units in the shaft by charging round.
  private static SortedDictionary<int, (int Fuel, int Burden)> Rounds(
    BlockEntityBlastFurnaceCold core
  ) {
    var rounds = new SortedDictionary<int, (int Fuel, int Burden)>();
    foreach (ChargeSegment s in Columns(core).SelectMany(c => c.Segments)) {
      var (fuel, burden) = rounds.GetValueOrDefault(s.Round);
      rounds[s.Round] = s.Material.EndsWith("burden", StringComparison.Ordinal)
        ? (fuel, burden + s.Units)
        : (fuel + s.Units, burden);
    }
    return rounds;
  }

  // Eight bed boxes dripped, then the ninth and the round's fuel box as `timing` says.
  private static void LayBedAndFirstFuel(
    BlockEntityTunnelDoor be,
    StructureRig rig,
    string fuel,
    string timing
  ) {
    for (int i = 0; i < 7; i++)
      TipAndDrip(be, rig, fuel);
    Assert.Empty(Tip(be, rig, fuel));
    if (timing != "two waiting")
      DripOut(be);
    Assert.Empty(Tip(be, rig, fuel));
    if (timing == "drained")
      DripOut(be);
    else if (timing == "dripping" || timing == "saved")
      Tick(be);
    else if (timing == "one left")
      while (be.TankCount > 1)
        Tick(be);
    Assert.Equal(0, be.BedBoxesLeft);
    var errors = Tip(be, rig, fuel);
    Assert.True(
      errors.Count == 0,
      $"{string.Join(",", errors)} tank {be.TankCount}"
    );
    if (timing == "saved") {
      var tree = new TreeAttribute();
      be.ToTreeAttributes(tree);
      ReflectionHelpers.SetField(be, "_bedLoad", false);
      ReflectionHelpers.SetField(be, "_roundItems", 0);
      be.FromTreeAttributes(tree, rig.World.World);
    }
    // Three boxes outlast one DripOut.
    while (be.TankCount > 0)
      Tick(be);
  }

  // Fails when a box tipped behind a dripping bed box is laid as bed (mutant: LaysBed returns _bedLoad), or a save
  // drops where the bed ends (mutant: no Persist on _roundItems).
  [Theory]
  [InlineData("game:charcoal", "drained")]
  [InlineData("game:charcoal", "dripping")]
  [InlineData("game:charcoal", "one left")]
  [InlineData("game:charcoal", "two waiting")]
  [InlineData("game:charcoal", "saved")]
  [InlineData("game:coke", "drained")]
  [InlineData("game:coke", "dripping")]
  [InlineData("game:coke", "one left")]
  [InlineData("game:coke", "two waiting")]
  [InlineData("game:coke", "saved")]
  public void The_box_after_the_bed_is_the_first_rounds_fuel(
    string fuel,
    string timing
  ) {
    var (core, rig, be) = Standing();
    rig.World.World.Side.Returns(EnumAppSide.Server);
    int perRound = BlockEntityTunnelDoor.BurdenBoxesFor(fuel);

    LayBedAndFirstFuel(be, rig, fuel, timing);
    for (int round = 0; round < 3; round++) {
      if (round > 0)
        TipAndDrip(be, rig, fuel);
      for (int i = 0; i < perRound; i++)
        TipAndDrip(be, rig, "iiex:burden");
    }

    var expected = (BoxUnits, perRound * BoxUnits);
    Assert.Equal(
      [(9 * BoxUnits, 0), expected, expected, expected],
      Rounds(core).Values
    );
  }

  // Fails when a save without "rounditems" lays its tank as round fuel (mutant: LaysBed returns
  // _bedLoad && _roundItems > 0).
  [Fact]
  public void A_tank_saved_without_a_count_is_all_bed() {
    var (core, rig, be) = Standing();
    rig.World.World.Side.Returns(EnumAppSide.Server);
    // Eight boxes fill the columns to the crucible's volume, so only the door lays the ninth as bed.
    for (int i = 0; i < 8; i++)
      TipAndDrip(be, rig, "game:charcoal");
    Assert.Empty(Tip(be, rig, "game:charcoal"));
    var tree = new TreeAttribute();
    be.ToTreeAttributes(tree);
    tree.RemoveAttribute("rounditems");
    be.FromTreeAttributes(tree, rig.World.World);

    DripOut(be);

    Assert.Equal([BlockEntityShaftFurnace.CrucibleRound], Rounds(core).Keys);
  }

  // Fails when the bed is not counted from the empty columns (mutant: BedBoxesLeft returns 0), so a shaft charged as
  // the board calls holds burden at some raceways and refuses the torch.
  [Fact]
  public void An_empty_shaft_charged_as_the_board_calls_lights_at_the_tap() {
    var (core, rig, be) = Standing();
    rig.World.World.Side.Returns(EnumAppSide.Server);
    Assert.Equal(9, core.ShaftColumns.Count);

    int bed = be.BedBoxesLeft;
    Assert.Equal(9, bed);
    for (int i = 0; i < bed; i++) {
      Assert.True(be.CokeDue);
      Assert.Empty(Tip(be, rig, "game:coke"));
      DripOut(be);
    }
    Assert.Equal(0, be.BedBoxesLeft);
    for (int i = 0; i < 6; i++) {
      string code = be.CokeDue ? "game:coke" : "iiex:burden";
      Assert.Equal(i == 0, be.CokeDue);
      Assert.Empty(Tip(be, rig, code));
      DripOut(be);
    }

    Assert.Equal(0, core.ColumnsWithoutRacewayFuel);
    ReflectionHelpers.SetField(core, "_blastPassing", true);
    Assert.True(core.TryLightFromTap(core.Pos));
  }

  // Fails when the round is called before the bed is down (mutant: CokeDue without the bed term, the tally shown
  // at BedBoxesLeft above 0) or a bed box moves the round on (mutant: OnBoxTipped advances at BedBoxesLeft above 0).
  [Fact]
  public void The_board_calls_coke_for_the_bed_before_the_round_counts() {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var (core, rig, be) = Standing();
    rig.World.World.Side.Returns(EnumAppSide.Server);

    string board = HudAtBoard(be);
    Assert.Contains("Bed: ", board);
    Assert.DoesNotContain("Round: ", board);
    Assert.Contains("Due: a fuel box", board);

    Tip(be, rig, "game:coke");
    DripOut(be);
    Assert.True(be.CokeDue);
    Assert.Equal(0, ReflectionHelpers.GetField(be, "_tipped"));
    ReflectionHelpers.SetField(be, "_tipped", 2);
    Assert.True(be.CokeDue);
    ReflectionHelpers.SetField(be, "_tipped", 0);

    while (be.BedBoxesLeft > 0) {
      Tip(be, rig, "game:coke");
      DripOut(be);
    }
    board = HudAtBoard(be);
    Assert.Contains("Round: ", board);
    Assert.DoesNotContain("Bed: ", board);
    Assert.True(be.CokeDue);
  }

  // Fails when the bed's size follows the live count (mutant: BedBoxesTotal returns BedBoxesLeft), so the line reads
  // "8 of 8" after one box, or when the size is not dropped once the bed is laid (mutant: BeforeBoxTipped keeps the total at 0 left).
  [Fact]
  public void The_bed_line_keeps_its_size_from_the_first_box_to_the_round() {
    var (_, rig, be) = Standing();
    rig.World.World.Side.Returns(EnumAppSide.Server);

    Assert.Equal(9, be.BedBoxesLeft);
    Assert.Equal(9, be.BedBoxesTotal);

    Tip(be, rig, "game:coke");
    DripOut(be);

    Assert.Equal(8, be.BedBoxesLeft);
    Assert.Equal(9, be.BedBoxesTotal);

    while (be.BedBoxesLeft > 0) {
      Tip(be, rig, "game:coke");
      DripOut(be);
    }
    Assert.Equal(0, be.BedBoxesLeft);
    Tip(be, rig, "iiex:burden");
    DripOut(be);
    Assert.Equal(0, be.BedBoxesTotal);
  }

  // Fails when the door's load is left out of the count (mutant: BedBoxesLeft skips the tank): a box tipped and not yet
  // dripped is already laid, so the board does not call it again.
  [Fact]
  public void A_bed_box_in_the_door_tank_counts_before_it_drips() {
    var (_, rig, be) = Standing();
    rig.World.World.Side.Returns(EnumAppSide.Server);
    int bed = be.BedBoxesLeft;

    Assert.Empty(Tip(be, rig, "game:coke"));

    Assert.True(be.TankCount > 0);
    Assert.Equal(bed - 1, be.BedBoxesLeft);
    DripOut(be);
    Assert.Equal(bed - 1, be.BedBoxesLeft);
  }

  // Fails when a furnace already blown in still calls the bed (mutant: BedBoxesLeft without the BlownIn guard).
  [Fact]
  public void A_blown_in_furnace_calls_no_bed() {
    var (core, rig, be) = Standing();
    rig.World.World.Side.Returns(EnumAppSide.Server);
    Course(core, "coke", 1, default);
    ReflectionHelpers.SetField(core, "_blastPassing", true);
    Assert.True(core.TryLightFromTap(core.Pos));
    foreach (ChargeColumn column in Columns(core))
      column.Take(column.TotalUnits);

    Assert.Equal(0, be.BedBoxesLeft);
  }

  // Fails when the refusal never counts the columns (mutant: BlowInRefusal always answers iiex-tapnocoke), counts the
  // ones with fuel, or says the plural of the one column that lacks coke.
  [Fact]
  public void The_torch_refusal_counts_the_columns_without_coke() {
    var (core, _, _) = Standing();
    var errors = new List<(string, object[])>();

    errors.Add(FurnaceTapVerbs.BlowInRefusal(core));
    Course(core, "coke", 1, default);
    List<ChargeColumn> columns = Columns(core);
    columns[0].Take(columns[0].TotalUnits);
    columns[1].Take(columns[1].TotalUnits);
    columns[1].Push("iiex:burden", 20, 20f, default);
    errors.Add(FurnaceTapVerbs.BlowInRefusal(core));
    columns[1].Take(columns[1].TotalUnits);
    columns[1].Push("coke", 20, 20f, default);
    errors.Add(FurnaceTapVerbs.BlowInRefusal(core));

    Assert.Equal("iiex-tapnocoke-columns", errors[0].Item1);
    Assert.Equal(9, errors[0].Item2.Single());
    Assert.Equal("iiex-tapnocoke-columns", errors[1].Item1);
    Assert.Equal(2, errors[1].Item2.Single());
    Assert.Equal("iiex-tapnocoke", errors[2].Item1);
  }

  // Fails when charcoal keeps coke's round (mutant: BurdenBoxesFor returns 5) or the round ignores the last fuel
  // tipped (mutant: _lastFuel not set in OnBoxTipped or not persisted).
  [Fact]
  public void A_charcoal_box_makes_the_round_three_burden_boxes_and_a_coke_box_five() {
    var (core, rig, be) = Standing();
    rig.World.World.Side.Returns(EnumAppSide.Server);
    Course(core, "coke", 1, default);

    var due = new List<bool>();
    foreach (
      string code in new[]
      {
        "game:charcoal",
        "iiex:burden",
        "iiex:burden",
        "iiex:burden",
        "game:coke",
        "iiex:burden",
        "iiex:burden",
        "iiex:burden",
        "iiex:burden",
        "iiex:burden",
      }
    ) {
      due.Add(be.CokeDue);
      Tip(be, rig, code);
      Drain(be);
    }
    due.Add(be.CokeDue);

    Assert.Equal(
      [
        true,
        false,
        false,
        false,
        true,
        false,
        false,
        false,
        false,
        false,
        true,
      ],
      due
    );
    Assert.Equal(
      (5, 3),
      (
        BlockEntityTunnelDoor.BurdenBoxesFor("game:coke"),
        BlockEntityTunnelDoor.BurdenBoxesFor("game:charcoal")
      )
    );

    var tree = new TreeAttribute();
    be.ToTreeAttributes(tree);
    Assert.Equal("coke", tree.GetString("lastfuel"));
  }

  // Fails when a box tipped in turn or out leaves the round where it was (mutant: OnBoxTipped does not advance).
  [Fact]
  public void A_box_out_of_turn_tips_in_and_moves_the_round_on() {
    var (core, rig, be) = Standing();
    Course(core, "coke", 1, default);
    rig.World.World.Side.Returns(EnumAppSide.Server);
    Assert.True(be.CokeDue);

    List<string> errors = Tip(be, rig, "iiex:burden");

    Assert.Empty(errors);
    Assert.Equal(12, be.TankCount);
    Assert.False(be.CokeDue);
  }

  // Fails when the place in the round is lost with the block entity (mutant: the Persist off _tipped).
  [Fact]
  public void The_place_in_the_round_survives_a_save() {
    var (core, rig, be) = Standing();
    Course(core, "coke", 1, default);
    rig.World.World.Side.Returns(EnumAppSide.Server);
    Tip(be, rig, "game:coke");
    Drain(be);
    Tip(be, rig, "iiex:burden");
    Assert.False(be.CokeDue);

    var tree = new TreeAttribute();
    be.ToTreeAttributes(tree);
    var dst = new BlockEntityTunnelDoor {
      Pos = be.Pos.Copy(),
      Block = be.Block,
    };
    rig.World.Attach(dst);
    dst.FromTreeAttributes(tree, rig.World.World);
    Assert.False(dst.CokeDue);
    Assert.Equal(2, ReflectionHelpers.GetField(dst, "_tipped"));
  }

  // Fails when the block info names the wrong box or leaves out the round (mutant: the due line swapped) or the burden
  // grade (mutant: the grade line dropped from the board).
  [Fact]
  public void The_block_info_names_the_round_and_the_box_due() {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var (core, rig, be) = Standing();
    Course(core, "coke", 1, default);
    rig.World.World.Side.Returns(EnumAppSide.Server);

    Assert.Contains("Round: ", Hud(be));
    Assert.Contains("Due: a fuel box", Hud(be));
    Assert.Contains("Burden: Grade: ", Hud(be));
    Tip(be, rig, "game:coke");

    Assert.Contains("Due: a burden box", Hud(be));
    Assert.DoesNotContain("Due: a fuel box", Hud(be));
  }

  // Fails when the loaded courses show off the board (mutant: ShowsShaftChargeInfo true) or not on it (mutant: false),
  // or when the board loses the box due (mutant: the board's info built without the base lines).
  [Fact]
  public void The_board_lists_the_loaded_courses_and_the_top_does_not() {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var (core, _, be) = Standing();
    Course(core, "coke", 4, default);
    Course(core, "iiex:burden", 3, new BurdenMix(75f, 5f, 20f));

    string board = HudAtBoard(be);
    Assert.Contains("Top course:", board);
    Assert.Contains("Due: a fuel box", board);
    Assert.DoesNotContain("Top course:", Hud(be));
    Assert.DoesNotContain("Top course:", HudLookingAt(be, be.Pos.Copy()));
  }

  // Fails when the courses show on the board's cell whatever box is looked at (mutant: ShowsShaftChargeInfo keyed to the
  // cell above the door), on the door's box or on the body, or not on the tally box (mutant: the id compared to the door's).
  [Fact]
  public void The_courses_are_listed_at_the_tally_box_and_at_no_other_box() {
    var (core, _, be) = Standing();
    Course(core, "coke", 4, default);

    Assert.Contains("iiex:bf-info-course", HudAtBoard(be));
    Assert.DoesNotContain(
      "iiex:bf-info-course",
      HudLookingAt(be, be.Pos.Copy(), TunnelDoorVerbs.DoorControl)
    );
    Assert.DoesNotContain(
      "iiex:bf-info-course",
      HudLookingAt(be, be.Pos.UpCopy())
    );
  }

  // Fails when the bed line is left off the board (mutant: the line out of GetBlockInfo), counts the bed in items
  // (mutant: BoxesOf without the item measure) or reads the metal (mutant: BedBoxes past the first metal segment).
  [Fact]
  public void The_cupola_board_counts_the_bed_in_coke_boxes() {
    BlockEntityTunnelDoor be = CupolaOver(376, 1, open: true);
    var core = (BlockEntityCupolaFurnace)be.Furnace!;

    Assert.Contains(IiexLang.BfInfoChargedbed, HudAtBoard(be));
    Assert.Equal(1f / 6f, core.BedBoxes, 3);

    ChargeColumn column = core.ShaftColumns.Values.Single();
    column.Push("coke", 376 * 5, 20f, default);
    Assert.Equal(1f / 6f, core.BedBoxes, 3);

    column.Push("pig", 376 * 5, 20f, default);
    Assert.Equal(1f / 6f, core.BedBoxes, 3);
  }

  // Fails when the cupola counts every box, not the metal ones since the last fuel box (mutant: a fuel box leaves
  // _droppedBurden), or the count leaves the save (mutant: Persist off it) or the board (mutant: GetBlockInfo drops the line).
  [Fact]
  public void The_cupola_board_counts_the_metal_boxes_dropped_since_the_last_fuel_box() {
    BlockEntityTunnelDoor be = OverCupola();
    Assert.Equal(0, be.DroppedBurdenBoxes);
    Assert.Contains("iiex:tunneldoor-dropped-cupola", HudAtBoard(be));

    TipBox(be, "game:coke");
    Drain(be);
    TipBox(be, "iiex:pig");
    Drain(be);
    TipBox(be, "iiex:pig");
    Drain(be);
    Assert.Equal(2, be.DroppedBurdenBoxes);

    var tree = new TreeAttribute();
    be.ToTreeAttributes(tree);
    var dst = new BlockEntityTunnelDoor {
      Pos = be.Pos.Copy(),
      Block = be.Block,
    };
    dst.FromTreeAttributes(tree, be.Api.World);
    Assert.Equal(2, dst.DroppedBurdenBoxes);

    TipBox(be, "game:coke");
    Assert.Equal(0, be.DroppedBurdenBoxes);
  }

  // Fails when a blast furnace's round forgets the fuel boxes of the round (mutant: a fuel box sets _droppedFuel to 1
  // whatever came before), or keeps them into the next round (mutant: a fuel box after burden adds to _droppedFuel).
  [Fact]
  public void The_blast_furnace_board_counts_the_boxes_of_the_round_and_starts_over_after_burden() {
    BlockEntityTunnelDoor be = OverBlastFurnace();
    TipBox(be, "game:coke");
    Drain(be);
    TipBox(be, "game:coke");
    Drain(be);
    TipBox(be, "iiex:burden");
    Drain(be);
    Assert.Equal(2, be.DroppedFuelBoxes);
    Assert.Equal(1, be.DroppedBurdenBoxes);
    Assert.Contains("iiex:tunneldoor-dropped-round", HudAtBoard(be));

    Drain(be);
    TipBox(be, "game:coke");
    Assert.Equal(1, be.DroppedFuelBoxes);
    Assert.Equal(0, be.DroppedBurdenBoxes);
  }

  // Fails when the cupola's board lists no courses (mutant: ShowsShaftChargeInfo false at a cupola) or its top does, or
  // when the course line calls the charge burden (mutant: the cupola's CourseInfoKey override removed).
  [Fact]
  public void The_cupola_board_lists_the_loaded_courses_and_names_the_box_due() {
    BlockEntityTunnelDoor be = CupolaOver(376, 1, open: true);

    string board = HudAtBoard(be);
    Assert.Contains("iiex:cupola-info-course", board);
    Assert.DoesNotContain("iiex:bf-info-course", board);
    Assert.Contains("iiex:tunneldoor-due-coke", board);
    Assert.DoesNotContain(
      "iiex:cupola-info-course",
      HudLookingAt(be, be.Pos.Copy())
    );
  }

  #endregion

  #region The cupola's board

  // A cupola door over `bed` units of coke, the first of them the well's, and `metalBoxes` metal boxes of pig, the shutter lifted when `open`, the last
  // tick's blast share at `blast` and the flame at 1500 C.
  private static BlockEntityTunnelDoor CupolaOver(
    int bed,
    int metalBoxes,
    float blast = 0f,
    bool open = false,
    bool blownIn = true
  ) {
    BlockEntityTunnelDoor be = OverCupola();
    if (!open)
      be.Toggle();
    var core = (BlockEntityCupolaFurnace)be.Furnace!;
    ReflectionHelpers.SetField(core, "<BlownIn>k__BackingField", blownIn);
    if (blownIn) {
      ReflectionHelpers.SetField(core, "_state", FurnaceState.Firing);
      ReflectionHelpers.SetField(core, "<BlastFlowLps>k__BackingField", 5f);
    }
    ChargeColumn column = core.ShaftColumns.Values.Single();
    int well = Math.Min(bed, core.CrucibleUnits(0, 0));
    if (well > 0)
      column.Push(
        "coke",
        well,
        20f,
        default,
        BlockEntityShaftFurnace.CrucibleRound
      );
    if (bed > well)
      column.Push("coke", bed - well, 20f, default);
    if (metalBoxes > 0)
      column.Push(
        "pig",
        metalBoxes * ItemChargingBox.MetalMeasure,
        20f,
        default
      );
    ReflectionHelpers.SetField(core, "_lastBlastSupplyFrac", blast);
    ReflectionHelpers.SetProperty(core, "_internalTemp", 1500f);
    return be;
  }

  private static CupolaBox Due(BlockEntityTunnelDoor be) =>
    ((BlockEntityCupolaFurnace)be.Furnace!).BoxDue(be.TankLoads);

  // Fails when the limit melts nothing (mutant: BedMeltLimit returns 0 at once) - one metal box over a half bed reads
  // as more than the bed can melt.
  [Fact]
  public void A_low_bed_under_a_little_metal_calls_a_coke_box() {
    BlockEntityTunnelDoor be = CupolaOver(376, 1, open: true);

    Assert.Equal(CupolaBox.Coke, Due(be));
    Assert.True(be.CokeDue);
    Assert.Contains("iiex:tunneldoor-due-coke", Hud(be));
    Assert.DoesNotContain(IiexLang.CupolaInfoRundown, Hud(be));
  }

  // Fails when the call takes a bed of four items as under it (mutant: bed > BedCallUnits), counts the well of a lit
  // cupola (mutant: the BlownIn test out of BedCallUnits) or leaves it out of an unlit one's.
  [Fact]
  public void The_bed_calls_under_four_items_of_coke_and_not_at_four() {
    var core = (BlockEntityCupolaFurnace)OverCupola().Furnace!;
    Assert.Equal(3000, core.CrucibleUnits(0, 0));
    Assert.Equal(752 + 3000, core.BedCallUnits);

    Assert.Equal(CupolaBox.Coke, Due(CupolaOver(3751, 1, blownIn: false)));
    Assert.Equal(CupolaBox.Metal, Due(CupolaOver(3752, 1, blownIn: false)));
    Assert.Equal(CupolaBox.Coke, Due(CupolaOver(751, 1, blast: 1f)));
    Assert.Equal(CupolaBox.Metal, Due(CupolaOver(752, 1, blast: 1f)));
  }

  // Fails when a deep bed calls metal unlimited (mutant: BoxDue returns Metal at BedCallUnits) or BedMeltLimit lays
  // the called metal box with coke over it or not at all (two mutants).
  [Fact]
  public void A_deep_bed_calls_metal_only_while_it_can_melt_the_metal_and_the_called_box() {
    Assert.Equal(CupolaBox.Metal, Due(CupolaOver(3752, 154, blast: 0.5f)));

    BlockEntityTunnelDoor be = CupolaOver(3752, 155, blast: 0.5f);
    Assert.Equal(CupolaBox.None, Due(be));
    Assert.False(be.CokeDue);
    string hud = Hud(be);
    Assert.Contains("iiex:tunneldoor-due-none", hud);
    Assert.Contains(IiexLang.CupolaInfoRundown, hud);
  }

  // Fails when the called metal box is left out of the metal BoxDue measures on a deep bed (mutant: its
  // `metal += ItemChargingBox.MetalMeasure` out) - a bare bed that cannot melt one box reads as calling metal.
  [Fact]
  public void A_deep_bed_that_cannot_melt_one_box_calls_no_box() {
    Assert.Equal(CupolaBox.Metal, Due(CupolaOver(8500, 0)));
    Assert.Equal(CupolaBox.None, Due(CupolaOver(9000, 0)));
  }

  // Fails when BoxDue skips the BedMeltLimit test, CokeDue reads _tipped at a cupola, or AppendRunDownInfo tests
  // != None (three mutants).
  [Fact]
  public void Metal_over_more_than_the_bed_can_melt_calls_no_box() {
    BlockEntityTunnelDoor be = CupolaOver(751, 14, blast: 0.5f);

    Assert.Equal(CupolaBox.None, Due(be));
    Assert.False(be.CokeDue);
    string hud = Hud(be);
    Assert.Contains("iiex:tunneldoor-due-none", hud);
    Assert.Contains(IiexLang.CupolaInfoRundown, hud);
  }

  // Fails when the waiting lines print before the furnace is blown in (mutant: the BlownIn test dropped from
  // AppendRunDownInfo) or the light line outlives the blow-in.
  [Fact]
  public void An_unlit_cupola_door_says_to_light_it_and_a_blown_in_one_waits() {
    BlockEntityTunnelDoor unlit = CupolaOver(
      3751,
      400,
      blast: 0.5f,
      blownIn: false
    );
    BlockEntityTunnelDoor lit = CupolaOver(751, 14, blast: 0.5f);

    Assert.Equal(CupolaBox.None, Due(unlit));
    string hud = Hud(unlit);
    Assert.Contains(IiexLang.CupolaInfoUnlit, hud);
    Assert.DoesNotContain(IiexLang.CupolaInfoRundown, hud);
    Assert.DoesNotContain(IiexLang.CupolaInfoCokedown, hud);
    string litHud = Hud(lit);
    Assert.Contains(IiexLang.CupolaInfoRundown, litHud);
    Assert.DoesNotContain(IiexLang.CupolaInfoUnlit, litHud);
  }

  // Fails when an unlit cupola's limit reads the blast of its last tick, which is none (mutant: supply back to
  // _lastBlastSupplyFrac in BedMeltLimit) - the first metal box is then never called.
  [Fact]
  public void An_unlit_cupola_calls_its_first_metal_box_at_the_rated_blast() {
    BlockEntityTunnelDoor unlit = CupolaOver(
      3751,
      5,
      blast: 0f,
      blownIn: false
    );
    BlockEntityTunnelDoor lit = CupolaOver(751, 5, blast: 0f);

    Assert.Equal(CupolaBox.None, Due(lit));
    Assert.NotEqual(CupolaBox.None, Due(unlit));
    Assert.DoesNotContain(IiexLang.CupolaInfoUnlit, Hud(unlit));
  }

  private static BlockEntityTunnelDoor OpenCupolaDoorWithScrapUnits() {
    BlockEntityTunnelDoor be = OverCupola();
    be.Api.World.GetItem(new AssetLocation("iiex:pig")).Attributes =
      new JsonObject(JToken.Parse($"{{ materialUnits: {ItemPig.PigUnits} }}"));
    be.Api.World.GetItem(new AssetLocation("game:metalbit-iron")).Attributes =
      new JsonObject(JToken.Parse("{ materialUnits: 5 }"));
    return be;
  }

  private static (BlockEntityTunnelDoor, int) DripAMetalBox(
    string code,
    int items
  ) {
    BlockEntityTunnelDoor be = OpenCupolaDoorWithScrapUnits();
    var (player, _) = HoldingBox(be, code, items);
    Click(be, player);
    int ticks = 0;
    for (; ticks < 12 && be.TankCount > 0; ticks++)
      Tick(be);
    return (be, ticks);
  }

  // Fails when the cupola's door drips items, not column units (mutant: DripUnitsPerSecond is ChargeDropPerSecond at a
  // cupola): bits then take 19 s, pigs 1.25 s and a coke box 1.5 s.
  [Fact]
  public void The_cupola_door_drips_a_metal_box_in_1_5_s_in_any_form_and_a_coke_box_in_4_5_s() {
    Assert.Equal(
      2,
      DripAMetalBox(
        "iiex:pig",
        ItemChargingBox.MetalMeasure / ItemPig.PigUnits
      ).Item2
    );
    Assert.Equal(
      2,
      DripAMetalBox(
        "game:metalbit-iron",
        ItemChargingBox.MetalMeasure / 5
      ).Item2
    );
    Assert.Equal(5, DripAMetalBox("game:coke", 12).Item2);
  }

  // Fails when the door keeps one stack and refuses a second form (mutant: QueuesMetal false) or drips the queue out of
  // order (mutant: TakeNextStack takes the last).
  [Fact]
  public void The_cupola_door_queues_a_mixed_box_and_drips_it_first_form_first() {
    BlockEntityTunnelDoor be = OpenCupolaDoorWithScrapUnits();
    IWorldAccessor world = be.Api.World;
    int bits = (ItemChargingBox.MetalMeasure - 3 * ItemPig.PigUnits) / 5;
    var box = new ItemStack(
      world.GetItem(new AssetLocation("iiex:chargingbox"))
    );
    ItemChargingBox.Fill(
      world,
      box,
      new DummySlot(
        new ItemStack(world.GetItem(new AssetLocation("iiex:pig")), 3)
      ),
      out _
    );
    ItemChargingBox.Fill(
      world,
      box,
      new DummySlot(
        new ItemStack(
          world.GetItem(new AssetLocation("game:metalbit-iron")),
          bits
        )
      ),
      out _
    );
    var (player, _) = HoldingStack(box);

    Click(be, player);

    Assert.Equal(
      ["iiex:pig", "game:metalbit-iron"],
      be.TankLoads.Select(l => l.Collectible.Code.ToString())
    );
    Assert.Equal(ItemChargingBox.MetalMeasure, be.TankUnits);
    var second = new ItemStack(
      world.GetItem(new AssetLocation("iiex:chargingbox"))
    );
    ItemChargingBox.Fill(
      world,
      second,
      new DummySlot(
        new ItemStack(
          world.GetItem(new AssetLocation("iiex:pig")),
          ItemChargingBox.MetalMeasure / ItemPig.PigUnits
        )
      ),
      out _
    );
    var (again, _) = HoldingStack(second);
    Click(be, again);
    Assert.Equal(
      ["iiex:pig", "game:metalbit-iron", "iiex:pig"],
      be.TankLoads.Select(l => l.Collectible.Code.ToString())
    );
    Tick(be);
    Assert.Equal(
      ["game:metalbit-iron", "iiex:pig"],
      be.TankLoads.Select(l => l.Collectible.Code.ToString())
    );
  }

  // Fails when the limit runs at a fixed blast (mutant: 1f for _lastBlastSupplyFrac in BedMeltLimit) - three boxes the
  // natural draught cannot melt read as callable.
  [Fact]
  public void The_limit_reads_the_blast_the_last_tick_drew() {
    Assert.Equal(CupolaBox.None, Due(CupolaOver(751, 5, blast: 0f)));
    Assert.Equal(CupolaBox.Coke, Due(CupolaOver(751, 5, blast: 1f)));
  }

  // Fails when the called box is left out of the shaft's fill (mutant: the fill summed before the called box is laid) -
  // the lighter shaft loses less heat and fourteen boxes read as callable.
  [Fact]
  public void The_called_box_counts_in_the_fill() {
    Assert.Equal(CupolaBox.Coke, Due(CupolaOver(751, 13, blast: 0.5f)));
    Assert.Equal(CupolaBox.None, Due(CupolaOver(751, 14, blast: 0.5f)));
  }

  // Fails when a box is called over coke already standing above the metal (mutant: BoxDue's fuel-above-metal return
  // names Metal or Coke), in the tank and once it has dripped, or when the info leaves out the coke-down line.
  [Fact]
  public void No_coke_box_is_called_while_coke_stands_over_the_metal() {
    BlockEntityTunnelDoor be = CupolaOver(376, 1, open: true);
    Assert.Equal(CupolaBox.Coke, Due(be));

    Assert.Empty(TipBox(be, "game:coke"));
    Assert.Equal(CupolaBox.None, Due(be));
    Assert.Contains("iiex:tunneldoor-due-none", Hud(be));
    Assert.Contains(IiexLang.CupolaInfoCokedown, Hud(be));
    Assert.DoesNotContain(IiexLang.CupolaInfoRundown, Hud(be));
    for (int i = 0; i < ItemChargingBox.ItemMeasure && be.TankCount > 0; i++)
      Tick(be);

    Assert.Equal(0, be.TankCount);
    Assert.Equal(CupolaBox.None, Due(be));
    Assert.False(be.CokeDue);
  }

  // Fails when the cupola door refuses a box the board does not name (mutant: DepositRefusal refuses at a cupola while
  // CokeDue is false).
  [Fact]
  public void The_cupola_door_refuses_no_box() {
    BlockEntityTunnelDoor be = CupolaOver(3751, 153, blast: 0.5f, open: true);
    Assert.Equal(CupolaBox.None, Due(be));

    Assert.Empty(TipBox(be, "game:coke"));
    Assert.Equal(ItemChargingBox.ItemMeasure, be.TankCount);
    Drain(be);
    Assert.Empty(TipBox(be, "iiex:pig"));
  }

  // Fails when the tick leaves the blast share where it was (mutant: the _lastBlastSupplyFrac update out of the tick),
  // or when the share is not saved for the client (mutant: its Persist off).
  [Fact]
  public void The_cupola_keeps_the_blast_share_its_last_tick_drew() {
    var rig = new CupolaRig().FeedBlast().BlowIn().Tick(3);
    float share = (float)
      ReflectionHelpers.GetField(rig.Furnace, "_lastBlastSupplyFrac")!;

    var tree = new TreeAttribute();
    rig.Furnace.ToTreeAttributes(tree);

    Assert.InRange(share, 0.01f, 1f);
    Assert.Equal(share, tree.GetFloat("blastSupply"));
  }

  #endregion
}
