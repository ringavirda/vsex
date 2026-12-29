using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Firebox;
using IronIndustryExpanded.Structures.Furnaces.Heating;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// Pins <see cref="BlockEntityFireboxFurnace"/>'s charge reading, rejection and capacity,
/// asserted on both <see cref="BlockEntityPuddlingFurnace"/> and <see cref="BlockEntityHeatingFurnace"/>.
/// </summary>
public class FireboxChargeTests {
  #region Harness

  private static readonly BlockPos Anchor = new(0, 16, 0);

  /// <summary>The puddling furnace stood on its hearth with empty fireboxes, and the heating hearth, each on a real
  /// oriented block code.</summary>
  private static IEnumerable<BlockEntityFireboxFurnace> Hearths() {
    var puddling = new BlockEntityPuddlingFurnace();
    StructureRig rig = Stand(
      puddling,
      BlockPuddlingHearth.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-puddlinghearth",
      "north"
    );
    LoadFireboxes(rig, puddling, 0, lit: false);
    yield return puddling;

    var heating = new BlockEntityHeatingFurnace { Pos = Anchor.Copy() };
    OrientWithLayout(
      heating,
      BlockHeatingFurnaceCore.Definitions("iiex").Single(),
      "iiex:furnace-heatingcore-tier1-n",
      "north"
    );
    yield return heating;
  }

  /// <summary>Builds one <see cref="BEBehaviorFuelBed"/> bed per stack in <paramref name="stacks"/>, with no standing structure.</summary>
  private static object Firebox(TestWorld world, params ItemStack[] stacks) {
    var beds = new List<(BlockPos pos, BEBehaviorFuelBed bed)>();
    for (int i = 0; i < stacks.Length; i++) {
      var be = new BlockEntityFirebox { Pos = Anchor.AddCopy(0, 1, i) };
      var bed = new BEBehaviorFuelBed(be);
      bed.TryAdd(stacks[i], stacks[i].StackSize);
      beds.Add((be.Pos, bed));
    }
    return beds;
  }

  /// <summary>Runs the furnace's own <c>ReadChargeMix</c> and hands back everything it reported.</summary>
  private static (
    int count,
    bool isFull,
    BurdenMix mix,
    int rejectedCount
  ) Read(BlockEntityFurnaceCore be, object firebox) {
    object?[] args = [firebox, null, null, null];
    int count = (int)ReflectionHelpers.Invoke(be, "ReadChargeMix", args)!;
    return (count, (bool)args[1]!, (BurdenMix)args[2]!, (int)args[3]!);
  }

  private static int Threshold(BlockEntityFurnaceCore be) =>
    (int)ReflectionHelpers.GetProperty(be, "ChargeCapacityUnits")!;

  /// <summary>Each bed's own capacity: both beds of a puddling firebox part once, through its fillers, and a plain
  /// cell's bed where the world resolves, else <see cref="IiexConfig.FireboxMixPerCell"/> a cell.</summary>
  private static int[] Capacities(BlockEntityFireboxFurnace be) {
    if (be.Api is null)
      return Enumerable
        .Repeat(IiexValues.FireboxMixPerCell, Cells(be))
        .ToArray();
    var parts = new HashSet<BlockEntityPuddlingFirebox>();
    var capacities = new List<int>();
    foreach (BlockPos cell in be.FireboxCells) {
      if (
        BlockEntityStructureFiller.PrincipalEntityAt<BlockEntityPuddlingFirebox>(
          be.Api.World,
          cell
        ) is { } part
      ) {
        if (parts.Add(part))
          capacities.AddRange([
            part.Grate!.CellCapacity,
            part.Fireplace!.CellCapacity,
          ]);
        continue;
      }
      capacities.Add(
        be.Api.World.BlockAccessor.GetBlockEntity(cell)
          ?.GetBehavior<BEBehaviorFuelBed>()
          ?.CellCapacity
          ?? IiexValues.FireboxMixPerCell
      );
    }
    return [.. capacities];
  }

  private static int Cells(BlockEntityFireboxFurnace be) =>
    (int)ReflectionHelpers.GetProperty(be, "FireboxCellCount")!;

  #endregion

  #region B8, third cause - a firebox of plain fuel must not read as zero

  /// <summary>A firebox reads its beds directly, not filtered on <c>IsChargeItem</c>, so plain fuel counts.</summary>
  [Fact]
  public void A_firebox_of_plain_coke_is_counted_rather_than_scored_at_zero() {
    var world = new TestWorld();
    Item coke = world.RegisterItem("game:coke");

    foreach (BlockEntityFireboxFurnace hearth in Hearths()) {
      var read = Read(
        hearth,
        Firebox(world, new ItemStack(coke, 12), new ItemStack(coke, 4))
      );

      Assert.Equal(16, read.count);
      // Pure fuel: no ore or flux fraction.
      Assert.Equal(1f, read.mix.FuelFrac);
      Assert.Equal(0f, read.mix.IronFrac);
    }
  }

  /// <summary>An empty firebox reads zero.</summary>
  [Fact]
  public void An_empty_firebox_still_reads_zero() {
    var world = new TestWorld();

    foreach (BlockEntityFireboxFurnace hearth in Hearths()) {
      Assert.Equal(0, Read(hearth, Firebox(world)).count);
      Assert.False(Read(hearth, Firebox(world)).isFull);
    }
  }

  #endregion

  #region B8, first cause - the threshold is the firebox's own capacity

  /// <summary>The firebox cell count comes off the layout's <c>FurnaceCellRoles.Firebox</c> marks.</summary>
  [Fact]
  public void The_firebox_cell_count_comes_from_the_geometry_the_machine_declares() {
    List<BlockEntityFireboxFurnace> hearths = Hearths().ToList();
    Assert.Equal(2, Cells(hearths[0]));
    Assert.Equal(2, Cells(hearths[1]));
  }

  /// <summary>Each hearth's charge threshold is its own cell count times the per-cell constant.</summary>
  [Fact]
  public void Each_hearth_fires_on_its_own_fireboxs_capacity_not_a_shared_constant() {
    var thresholds = new List<int>();

    foreach (BlockEntityFireboxFurnace hearth in Hearths()) {
      Assert.Equal(Capacities(hearth).Sum(), Threshold(hearth));
      thresholds.Add(Threshold(hearth));
    }

    Assert.Equal(2, thresholds.Count);
    Assert.Equal(12, IiexValues.FireboxMixPerCell);
    Assert.Equal(new[] { 21, 24 }, thresholds);
    Assert.NotEqual(thresholds[0], thresholds[1]);
  }

  /// <summary>The firebox reads full at its own threshold, and not full one unit under it.</summary>
  [Fact]
  public void The_firebox_reads_full_at_its_own_threshold_and_not_one_unit_under() {
    var world = new TestWorld();
    Item coke = world.RegisterItem("game:coke");

    foreach (BlockEntityFireboxFurnace hearth in Hearths()) {
      int[] capacities = Capacities(hearth);
      int cells = capacities.Length;

      var brimmed = new ItemStack[cells];
      for (int i = 0; i < cells; i++)
        brimmed[i] = new ItemStack(coke, capacities[i]);
      Assert.True(Read(hearth, Firebox(world, brimmed)).isFull);

      brimmed[cells - 1] = new ItemStack(coke, capacities[cells - 1] - 1);
      Assert.False(Read(hearth, Firebox(world, brimmed)).isFull);
    }
  }

  /// <summary>A hearth whose drawing marks no firebox counts zero cells, not one.</summary>
  [Fact]
  public void A_hearth_whose_drawing_marks_no_firebox_counts_no_cells() {
    BlockEntityFireboxFurnace hearth = NoFireboxHearth(out _);

    Assert.Null(ShaftBoxOf(hearth));
    Assert.Equal(0, Cells(hearth));
  }

  /// <summary>A hearth with no firebox has no capacity and no bed to light, however much a stray bed holds.</summary>
  [Fact]
  public void A_hearth_with_no_firebox_has_no_capacity_whatever_a_stray_bed_holds() {
    BlockEntityFireboxFurnace hearth = NoFireboxHearth(out StructureRig rig);

    BlockPos cell = rig.Cell(0, 1, 0);
    var firebox = new BlockEntityFirebox { Pos = cell.Copy() };
    var bed = new BEBehaviorFuelBed(firebox);
    bed.TryAdd(
      new ItemStack(new TestWorld().RegisterItem("game:coke"), 99),
      99
    );
    ReflectionHelpers.SetField(
      firebox,
      "Behaviors",
      new List<BlockEntityBehavior> { bed }
    );
    rig.Occupy(
      cell,
      TestBlocks.Configure(
        new Block(),
        "iiex:furnace-firebox-tier1-n",
        900,
        ("side", "north")
      ),
      firebox
    );

    Assert.Equal(0, Threshold(hearth));
    Assert.Empty(Beds(hearth));
    Assert.False(Ignites(hearth, Beds(hearth)));
  }

  /// <summary>A heating hearth stood on a drawing whose fuel bed carries no <c>Firebox</c> role.</summary>
  private static BlockEntityHeatingFurnace NoFireboxHearth(out StructureRig rig) {
    ExBlockDef def = ExBlockDef
      .Create("iiex", "furnace")
      .MultiblockLayout(s =>
        s.Origin(0, 0)
          .Legend('C', "iiex:furnace-heatingcore-*")
          .Legend('F', FireboxGlyph)
          .Layer(0, "C")
          .Layer(1, "F")
      );

    var hearth = new BlockEntityHeatingFurnace();
    rig = Stand(hearth, def, Anchor, "iiex:furnace-heatingcore-tier1", "north");
    return hearth;
  }

  /// <summary>Invokes the furnace's protected <c>CollectCharge</c>, which returns the firebox beds here.</summary>
  private static List<(BlockPos pos, BEBehaviorFuelBed bed)> Beds(
    BlockEntityFurnaceCore be
  ) =>
    (List<(BlockPos, BEBehaviorFuelBed)>)
      ReflectionHelpers.Invoke(be, "CollectCharge")!;

  private static bool Ignites(BlockEntityFurnaceCore be, object firebox) =>
    (bool)ReflectionHelpers.Invoke(be, "TryIgniteCharge", firebox)!;

  /// <summary>No firebox in any loaded assembly asks for more fuel than its cells can hold.</summary>
  [Fact]
  public void No_firebox_asks_for_more_fuel_than_its_cells_can_hold() =>
    FurnaceBranchGuards.NoFireboxAsksForMoreThanItsCellsCanHold();

  /// <summary>No firebox carries a disruption floor above its own charge capacity.</summary>
  [Fact]
  public void No_firebox_carries_a_disruption_floor_above_its_own_capacity() =>
    FurnaceBranchGuards.NoFireboxCarriesAFloorAboveItsOwnCapacity();

  /// <summary>Every firebox reaches its own process temperature at its own drawn chimney.</summary>
  [Fact]
  public void Every_firebox_reaches_its_own_process_temperature() =>
    FurnaceBranchGuards.EveryFireboxReachesItsOwnProcessTemperature();

  #endregion

  #region B8's companion - a firebox refuses nothing

  /// <summary>A firebox reports no rejected charge, whatever is in it.</summary>
  [Fact]
  public void A_firebox_reports_no_rejected_charge_whatever_is_in_it() {
    var world = new TestWorld();
    var charcoal = new ItemStack(world.RegisterItem("game:charcoal"), 8);

    foreach (BlockEntityFireboxFurnace hearth in Hearths()) {
      var read = Read(hearth, Firebox(world, charcoal));

      Assert.Equal(8, read.count);
      Assert.Equal(0, read.rejectedCount);
    }
  }

  /// <summary>A bed accepts a stack by burn temperature alone, whatever the item.</summary>
  [Theory]
  [InlineData("game:coke", 0f, 0f, true)]
  [InlineData("game:charcoal", 0f, 0f, true)]
  [InlineData("game:ore-bituminouscoal", 0f, 0f, true)]
  [InlineData("game:ore-anthracite", 0f, 0f, true)]
  [InlineData("game:ore-lignite", 0f, 0f, true)]
  [InlineData("iiex:remeltburden", 600f, 1500f, false)]
  [InlineData("game:ingot-iron", 0f, 0f, false)]
  public void A_bed_takes_whatever_burns_hot_enough_and_nothing_else(
    string code,
    float burnTemperature,
    float burnDuration,
    bool accepted
  ) {
    var world = new TestWorld();
    var stack = new ItemStack(
      world.RegisterItem(
        code,
        burnTemperature: burnTemperature,
        burnDuration: burnDuration
      ),
      4
    );

    var bed = new BEBehaviorFuelBed(
      new BlockEntityFirebox { Pos = Anchor.Copy() }
    );

    Assert.Equal(accepted, BEBehaviorFuelBed.IsFuel(stack));
    Assert.Equal(accepted ? 4 : 0, bed.TryAdd(stack, 4));
  }

  /// <summary>A bed holding one fuel refuses a second until it is emptied.</summary>
  [Fact]
  public void A_bed_holding_one_fuel_refuses_a_second_until_it_is_emptied() {
    var world = new TestWorld();
    var coke = new ItemStack(world.RegisterItem("game:coke"), 4);
    var charcoal = new ItemStack(world.RegisterItem("game:charcoal"), 4);

    var bed = new BEBehaviorFuelBed(
      new BlockEntityFirebox { Pos = Anchor.Copy() }
    );

    Assert.Equal(4, bed.TryAdd(coke, 4));
    Assert.Equal(0, bed.TryAdd(charcoal, 4));

    Assert.Equal(4, bed.Consume(4));
    Assert.Equal(4, bed.TryAdd(charcoal, 4));
  }

  /// <summary>A bed fills to its drawn courses and no further.</summary>
  [Fact]
  public void A_bed_fills_to_its_drawn_courses_and_stops() {
    var world = new TestWorld();
    var coke = new ItemStack(world.RegisterItem("game:coke"), 999);

    var bed = new BEBehaviorFuelBed(
      new BlockEntityFirebox { Pos = Anchor.Copy() }
    );

    Assert.Equal(bed.CellCapacity, bed.TryAdd(coke, 999));
    Assert.True(bed.IsFull);
    Assert.Equal(bed.LayersPerCell, bed.LayerCount);
    Assert.Equal(0, bed.TryAdd(coke, 999));

    Assert.Equal(6, FuelBedText.DefaultLayersPerCell);
    Assert.Equal(2, FuelBedText.DefaultUnitsPerLayer);
    Assert.Equal(12, FuelBedText.DefaultCellCapacity);
  }

  // Fails when a part-filled course draws (mutant: LayerCount rounding up again).
  [Fact]
  public void A_course_stands_only_once_its_units_are_in() {
    var world = new TestWorld();
    var coke = new ItemStack(world.RegisterItem("game:coke"), 999);
    var bed = new BEBehaviorFuelBed(
      new BlockEntityFirebox { Pos = Anchor.Copy() }
    );

    bed.TryAdd(coke, bed.UnitsPerLayer - 1);
    Assert.Equal(0, bed.LayerCount);
    bed.TryAdd(coke, 1);
    Assert.Equal(1, bed.LayerCount);
    bed.TryAdd(coke, 1);
    Assert.Equal(1, bed.LayerCount);
    bed.TryAdd(coke, bed.CellCapacity);
    Assert.Equal(bed.LayersPerCell, bed.LayerCount);
  }

  // Fails when an empty hand on the bed takes a course back out or swallows the click (mutant: the empty-hand
  // Pass in BlockFirebox.Fuel replaced by a take and return true).
  [Fact]
  public void An_empty_hand_on_the_bed_takes_nothing_and_leaves_the_click_unhandled() {
    var (world, be, bed) = Standing();
    bed.TryAdd(new ItemStack(world.RegisterItem("game:coke"), 999), 999);
    int before = bed.Units;
    var player = world.Player();

    Assert.False(
      be.Block.OnBlockInteractStart(
        world.World,
        player.Player,
        new BlockSelection { Position = be.Pos.Copy() }
      )
    );
    Assert.Equal(before, bed.Units);
    Assert.Empty(player.Hotbar.Where(slot => slot.Itemstack != null));
  }

  // Fails when the bed is left holding coke and a different fuel is charged in (mutant: Accepts ignores FuelCode).
  [Fact]
  public void A_mismatched_fuel_is_refused_and_stays_in_hand() {
    var (world, be, bed) = Standing();
    bed.TryAdd(new ItemStack(world.RegisterItem("game:coke"), 8), 8);
    var player = world.Player();
    player.Hold(new ItemStack(world.RegisterItem("game:charcoal"), 4));

    Assert.True(
      be.Block.OnBlockInteractStart(
        world.World,
        player.Player,
        new BlockSelection { Position = be.Pos.Copy() }
      )
    );
    Assert.Equal(8, bed.Units);
    Assert.Equal(4, player.ActiveSlot.StackSize);
  }

  // Fails when a broken firebox keeps its fuel (mutant: the Contents drop out of BlockFirebox.OnBlockBroken).
  [Fact]
  public void Breaking_the_block_drops_the_fuel_in_the_bed() {
    var (world, be, bed) = Standing();
    bed.TryAdd(new ItemStack(world.RegisterItem("game:coke"), 8), 8);

    be.Block.OnBlockBroken(world.World, be.Pos.Copy(), world.Player().Player);

    world
      .World.Received()
      .SpawnItemEntity(
        Arg.Is<ItemStack>(s => s.StackSize == 8),
        Arg.Any<Vec3d>(),
        Arg.Any<Vec3d>()
      );
    Assert.Equal(0, bed.Units);
  }

  private static (
    TestWorld World,
    BlockEntityFirebox Be,
    BEBehaviorFuelBed Bed
  ) Standing() {
    var world = new TestWorld();
    var be = new BlockEntityFirebox { Pos = Anchor.Copy() };
    be.Block = TestBlocks.Configure(
      new BlockFirebox(),
      "iiex:furnace-firebox-n",
      903,
      ("side", "n")
    );
    world.Place(be.Pos, be.Block, be);
    world.Attach(be);
    var bed = new BEBehaviorFuelBed(be);
    be.Behaviors.Add(bed);
    // The bed stores a fuel code, not a resolved collectible: rebuilding the stack needs an Api.
    ReflectionHelpers.SetField(bed, "Api", world.Api);
    return (world, be, bed);
  }

  // Fails when the take line comes back to the help, empty bed or full (mutant: the removed take WorldInteraction
  // restored in GetPlacedBlockInteractionHelp).
  [Fact]
  public void The_help_has_no_take_line() {
    var world = new TestWorld();
    var be = new BlockEntityFirebox { Pos = Anchor.Copy() };
    be.Block = TestBlocks.Configure(
      new BlockFirebox(),
      "iiex:furnace-firebox-n",
      903,
      ("side", "n")
    );
    world.Place(be.Pos, be.Block, be);
    world.Attach(be);
    var bed = new BEBehaviorFuelBed(be);
    be.Behaviors.Add(bed);

    string[] Help() =>
      [
        .. be
          .Block.GetPlacedBlockInteractionHelp(
            world.World,
            new BlockSelection { Position = be.Pos.Copy() },
            null!
          )
          .Select(w => w.ActionLangCode),
      ];

    Assert.DoesNotContain("iiex:firebox-help-take", Help());
    Assert.Contains("iiex:firebox-help-charge", Help());

    bed.TryAdd(new ItemStack(world.RegisterItem("game:coke"), 8), 8);
    Assert.DoesNotContain("iiex:firebox-help-take", Help());
  }

  #endregion

  #region The pool that is gone

  /// <summary>Neither hearth pools anything, so neither can back up on its own output.</summary>
  [Fact]
  public void Neither_hearth_pools_anything_so_neither_can_back_up_on_its_own_output() {
    foreach (BlockEntityFireboxFurnace hearth in Hearths()) {
      Assert.False(
        (bool)ReflectionHelpers.GetProperty(hearth, "LiquidCapacityReached")!
      );
      Assert.Empty(hearth.PoolCells);
      Assert.Null(ReflectionHelpers.GetProperty(hearth, "SolidProductBlock"));
    }
  }

  #endregion

  #region Client side

  // Fails when the side check is dropped and the client charges the bed from the held fuel.
  [Fact]
  public void A_client_click_with_fuel_leaves_the_bed_to_the_server() {
    var world = new TestWorld();
    var be = new BlockEntityFirebox();
    var bed = new BEBehaviorFuelBed(be);
    ReflectionHelpers.SetField(
      be,
      "Behaviors",
      new List<BlockEntityBehavior> { bed }
    );
    var block = TestBlocks.Configure(
      new BlockFirebox(),
      "iiex:furnace-firebox-tier1-n",
      900,
      ("side", "north")
    );
    world.Place(Anchor, block, be);
    world.Attach(be);
    var player = world.Player();
    player.Hold(new ItemStack(world.RegisterItem("game:coke"), 4));

    ClientTwin twin = ClientTwin.Stand(world, be)[0];
    var clientBed = new BEBehaviorFuelBed((BlockEntityFirebox)twin.Twin);
    ReflectionHelpers.SetField(
      twin.Twin,
      "Behaviors",
      new List<BlockEntityBehavior> { clientBed }
    );
    Assert.True(
      block.OnBlockInteractStart(
        world.ClientApi.World,
        player.Player,
        new BlockSelection { Position = Anchor.Copy() }
      )
    );
    Assert.Equal(4, player.ActiveSlot.StackSize);
    Assert.Equal(0, bed.Units);
    Assert.Equal(0, clientBed.Units);
  }

  #endregion
}
