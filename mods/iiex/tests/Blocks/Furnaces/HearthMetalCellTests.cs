using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.BlockStructures.Products.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The hearth: melting puts the metal into the furnace's pool and a
/// <c>iiex:hearthmetal-{metal}</c> window into every pool cell.</summary>
public class HearthMetalCellTests {
  private const string HearthCode = "iiex:hearthmetal-pigiron";

  #region Rig

  /// <summary>A blast furnace carrying its shipped layout, with the hearth block registered to a
  /// factory that hosts the two molten cells.</summary>
  private static (TestWorld World, BlockEntityBlastFurnaceCold Furnace) Rig(
    bool complete = false
  ) {
    var world = new TestWorld();
    world.RegisterItem(
      ExpandedLib
        .Industry.Metals.MetalRegistry.MoltenItemOf("pigiron")
        .ToString(),
      1500f
    );
    world.RegisterItem("iiex:slag", 1500f);
    world.RegisterItem("iiex:burden");
    world.RegisterItem("game:ingot-slag", 1500f);
    // Chisel recovery resolves through MetalRegistry.SolidDropOf.
    world.RegisterItem(
      ExpandedLib
        .Industry.Metals.MetalRegistry.SolidDropOf(
          ExpandedLib.Industry.Metals.MetalRegistry.MoltenItemOf("pigiron")
        )
        .ToString()
    );

    HearthRig.Register(world, HearthCode, 951);

    var furnace = new BlockEntityBlastFurnaceCold {
      Pos = new BlockPos(0, 16, 0),
      Block = TestBlocks.Configure(
        new BlockColdBlastHearth(),
        "iiex:furnace-coldblasthearth-n",
        1,
        ("side", "north")
      ),
    };
    world.Place(furnace.Pos, furnace.Block, furnace);
    world.Attach(furnace);
    FurnaceLayoutRig.BandHearth(furnace);
    StructureRig structure = StructureRig.Around(
      world,
      furnace,
      BlockColdBlastHearth.Definitions("iiex").Single()
    );
    if (complete)
      structure.Complete();
    furnace.ApplyStructureRotation();
    ReflectionHelpers.Invoke(furnace, "CacheAttributes");
    return (world, furnace);
  }

  /// <summary>Drives one melt directly: the furnace's own columns, no tick loop, no
  /// completion.</summary>
  private static void Melt(BlockEntityBlastFurnaceCold furnace, int units) {
    ChargeColumn column = furnace.ChargeColumnAt(0, 0)!;
    if (column.TotalUnits < units)
      column.Push(
        "iiex:burden",
        units * 2,
        IiexValues.BfIronMeltingPoint + 100f,
        new BurdenMix(65f, 5f, 30f)
      );

    ReflectionHelpers.Invoke(
      furnace,
      "ConsumeForMelting",
      furnace.ShaftColumns,
      units
    );
  }

  private static void Heat(
    BlockEntityBlastFurnaceCold furnace,
    float celsius
  ) => ReflectionHelpers.SetProperty(furnace, "_internalTemp", celsius);

  #endregion

  #region The pool becomes blocks

  [Fact]
  public void Melting_puts_hearth_metal_into_every_pool_cell() {
    var (world, furnace) = Rig();

    Melt(furnace, 200);

    // The drawing decides where the crucible floor is.
    Assert.NotEmpty(furnace.PoolCells);
    Assert.All(
      furnace.PoolCells,
      pos =>
        Assert.Equal(
          HearthCode,
          world.Accessor.GetBlock(pos)?.Code?.ToShortString()
        )
    );
    Assert.True(furnace.PooledMetalUnits > 0);
  }

  [Fact]
  public void A_second_melt_raises_the_same_block_rather_than_replacing_it() {
    var (world, furnace) = Rig();

    Melt(furnace, 200);
    int after1 = furnace.PooledMetalUnits;
    Melt(furnace, 200);
    int after2 = furnace.PooledMetalUnits;

    // A campaign fills one hearth block; it is never replaced per cycle.
    Assert.True(after1 > 0);
    Assert.True(after2 > after1);
  }

  #endregion

  #region The pool is the furnace's

  // Fails when the capacities count one cell, not the pool's cells, or the level reads per cell.
  [Fact]
  public void The_pool_is_one_level_across_every_pool_cell() {
    var (_, furnace) = Rig();
    int cells = furnace.PoolCells.Count;
    Assert.True(cells > 1);

    ReflectionHelpers.Invoke(furnace, "PoolIntoHearth", 4 * cells * 640, 0);

    Assert.Equal(6d, furnace.Pool.IronTopBand(cells), 6);
    Assert.Equal(8 * cells * 640, furnace.IronCapacityUnits);
    Assert.Equal(14 * cells * 640, furnace.PoolCapacityUnits);
  }

  // Fails when PoolIntoHearth stops writing the pool, or the pool leaves the saved state.
  [Fact]
  public void The_pool_survives_a_save() {
    var (world, furnace) = Rig();
    Melt(furnace, 400);
    int iron = furnace.PooledMetalUnits;
    Assert.True(iron > 0);

    var tree = new TreeAttribute();
    furnace.ToTreeAttributes(tree);
    furnace.Pool.FromTree(new TreeAttribute());
    Assert.Equal(0, furnace.PooledMetalUnits);
    furnace.FromTreeAttributes(tree, world.World);

    Assert.Equal(iron, furnace.PooledMetalUnits);
  }

  #endregion

  #region Draining and freezing

  [Fact]
  public void Opening_the_iron_tap_drains_the_cells() {
    var (world, furnace) = Rig();
    Melt(furnace, 400);
    int before = furnace.PooledMetalUnits;

    FurnaceTapHole tap = furnace.IronHole;
    BlockEntityMoltenCanalStart canal = CanalBelow(world, tap);
    tap.SetPlugged(false);
    ReflectionHelpers.Invoke(furnace, "DrainProducts", false);

    int after = furnace.PooledMetalUnits;
    Assert.True(after < before);
    Assert.True(canal.CellAmount > 0);
  }

  /// <summary>A canal start in the cell the tap pours into.</summary>
  private static BlockEntityMoltenCanalStart CanalBelow(
    TestWorld world,
    FurnaceTapHole tap
  ) {
    BlockPos pos = tap.SpoutPos()!;
    var start = new BlockEntityMoltenCanalStart {
      Block = TestBlocks.Configure(
        new Block(),
        "iiex:moltencanalstart-ns",
        3,
        ("type", "start"),
        ("orientation", "ns")
      ),
    };
    world.Place(pos, start.Block, start);
    world.Attach(start);
    return start;
  }

  // Fails when the production tick stops cooling the pool, or CoolPool stops setting a layer under its melting point or drops its units doing so.
  [Fact]
  public void A_cooled_layer_sets_where_it_lies_and_keeps_its_units() {
    var (world, furnace) = Rig();
    Heat(furnace, 1600f);
    Melt(furnace, 400);
    int liquid = furnace.Pool.LiquidIronUnits;
    Assert.True(liquid > 0);

    Heat(furnace, 1000f);
    ReflectionHelpers.Invoke(furnace, "OnProductionTick", 1f);

    Assert.Equal(0, furnace.Pool.LiquidIronUnits);
    Assert.Equal(liquid, furnace.PooledMetalUnits);
    Assert.All(
      furnace.Pool.Segments.Where(s => s.Material == PoolMaterial.Iron),
      s => Assert.True(s.Set)
    );
  }

  // Fails when CoolPool sets a layer that is still above its melting point.
  [Fact]
  public void A_layer_above_its_melting_point_stays_liquid() {
    var (_, furnace) = Rig();
    Heat(furnace, 1600f);
    Melt(furnace, 400);
    int liquid = furnace.Pool.LiquidIronUnits;

    Heat(furnace, 1550f);
    ReflectionHelpers.Invoke(furnace, "CoolPool");

    Assert.Equal(liquid, furnace.Pool.LiquidIronUnits);
    Assert.Equal(1550f, furnace.Pool.Segments[0].Temperature, 1);
  }

  #endregion

  #region Cooling

  private static void GoOut(BlockEntityBlastFurnaceCold furnace) {
    ReflectionHelpers.SetField(furnace, "_state", FurnaceState.Idle);
    Heat(furnace, 20f);
  }

  private static string PoolInfo(
    TestWorld world,
    BlockEntityBlastFurnaceCold furnace
  ) {
    var window = (BlockEntityHearthMetal)
      world.Accessor.GetBlockEntity(furnace.PoolCells.First())!;
    var info = new StringBuilder();
    window.GetBlockInfo(null!, info);
    return info.ToString();
  }

  // Fails when the info drops the set-first line while liquid or keeps it once the pool has set.
  [Fact]
  public void A_liquid_pool_says_it_must_set_before_it_breaks_out() {
    var (world, furnace) = Rig();
    GoOut(furnace);
    furnace.Pool.AddLiquid(PoolMaterial.Iron, 4 * 640, 1600f);
    furnace.SyncPool();

    Assert.Contains("hearthmetal-setfirst", PoolInfo(world, furnace));

    furnace.Pool.SetAll();
    furnace.SyncPool();

    Assert.DoesNotContain("hearthmetal-setfirst", PoolInfo(world, furnace));
  }

  // Fails when the window block keeps vanilla's tool tier line.
  [Fact]
  public void The_pool_block_prints_no_tool_tier_line() {
    var (world, _) = Rig();
    Block block = world.Accessor.GetBlock(new AssetLocation(HearthCode));
    var info = new StringBuilder();

    block.AddMiningTierInfo(info, world.World, new BlockPos(0, 16, 0));

    Assert.Empty(info.ToString());
  }

  // Fails when CoolPool skips set segments: the setting heat is kept for good and the chisel never bites.
  [Fact]
  public void A_set_layer_keeps_cooling_to_ambient() {
    var (world, furnace) = Rig();
    GoOut(furnace);
    furnace.Pool.AddLiquid(PoolMaterial.Iron, 4 * 640, 1600f);
    furnace.Pool.SetAll();
    furnace.SyncPool();
    var window = (BlockEntityHearthMetal)
      world.GetBlockEntity(furnace.PoolCells[0])!;
    var chisel = (IChiselableMolten)window;
    ReflectionHelpers.Invoke(furnace, "CoolPool");
    Assert.False(chisel.CanChiselOut);
    Assert.True(chisel.CanBreakOut);

    world.AdvanceHours(2);
    ReflectionHelpers.Invoke(furnace, "CoolPool");
    float afterTwo = furnace.Pool.Segments[0].Temperature;
    Assert.InRange(afterTwo, 20f, 1599f);
    Assert.Equal(afterTwo, window.SurfaceTemperature!.Value);

    world.AdvanceHours(48);
    ReflectionHelpers.Invoke(furnace, "CoolPool");
    Assert.True(furnace.Pool.Segments[0].Temperature < afterTwo);
    Assert.True(chisel.CanChiselOut);
  }

  private static ItemStack ChiselTool(TestWorld world) {
    Item chisel = world.RegisterItem("game:chisel-iron");
    chisel.Tool = EnumTool.Chisel;
    return new ItemStack(chisel);
  }

  private static ItemStack HammerTool(TestWorld world) {
    Item hammer = world.RegisterItem("game:hammer-iron");
    hammer.Tool = EnumTool.Hammer;
    hammer.StorageFlags =
      EnumItemStorageFlags.General | EnumItemStorageFlags.Offhand;
    return new ItemStack(hammer);
  }

  private static bool Chisel(
    TestWorld world,
    BlockEntityBlastFurnaceCold furnace
  ) {
    var window = world.GetBlockEntity(furnace.PoolCells[0])!;
    var player = world.Player();
    player.Hold(ChiselTool(world));
    player.HoldOffHand(HammerTool(world));
    return window.Block.OnBlockInteractStart(
      world.World,
      player.Player,
      new BlockSelection { Position = window.Pos.Copy() }
    );
  }

  // Fails when the hearth window's interact leaves out the chisel branch: a chisel and hammer on a hardened set pool break nothing out.
  [Fact]
  public void A_chisel_and_hammer_break_a_use_out_of_a_hardened_set_pool() {
    var (world, furnace) = Rig();
    GoOut(furnace);
    furnace.Pool.AddLiquid(PoolMaterial.Iron, 4 * 640, 20f);
    furnace.Pool.SetAll();
    furnace.SyncPool();
    int before = furnace.Pool.TotalUnits;

    Assert.True(Chisel(world, furnace));

    Assert.Equal(before - HearthPool.BreakOutUnits, furnace.Pool.TotalUnits);
  }

  // Fails when the chisel branch skips the hardened gate: a pool still hot is chiselled.
  [Fact]
  public void A_chisel_breaks_nothing_out_of_a_set_pool_that_is_still_hot() {
    var (world, furnace) = Rig();
    GoOut(furnace);
    furnace.Pool.AddLiquid(PoolMaterial.Iron, 4 * 640, 1600f);
    furnace.Pool.SetAll();
    furnace.SyncPool();
    int before = furnace.Pool.TotalUnits;

    Chisel(world, furnace);

    Assert.Equal(before, furnace.Pool.TotalUnits);
  }

  // Fails when the help line is offered without the hardened gate or left out when hardened.
  [Fact]
  public void The_window_help_offers_the_chisel_only_on_a_hardened_set_pool() {
    var (world, furnace) = Rig();
    GoOut(furnace);
    furnace.Pool.AddLiquid(PoolMaterial.Iron, 4 * 640, 1600f);
    furnace.Pool.SetAll();
    furnace.SyncPool();
    var window = world.GetBlockEntity(furnace.PoolCells[0])!;
    var selection = new BlockSelection { Position = window.Pos.Copy() };
    bool Offers() =>
      window
        .Block.GetPlacedBlockInteractionHelp(
          world.World,
          selection,
          world.Player().Player
        )
        .Any(i => i.ActionLangCode == "iiex:blockhelp-hearthmetal-chisel");
    ReflectionHelpers.Invoke(furnace, "CoolPool");
    Assert.False(Offers());

    world.AdvanceHours(48);
    ReflectionHelpers.Invoke(furnace, "CoolPool");

    Assert.True(Offers());
  }

  private static void Light(BlockEntityBlastFurnaceCold furnace, float celsius) {
    ReflectionHelpers.SetField(furnace, "_state", FurnaceState.Melting);
    Heat(furnace, celsius);
  }

  /// <summary>Runs the pool to its hearth as a tick that covered <paramref name="hours"/> game hours does.</summary>
  private static void CoolPoolFor(
    BlockEntityBlastFurnaceCold furnace,
    float hours
  ) {
    ReflectionHelpers.SetField(furnace, "_poolHours", hours);
    ReflectionHelpers.Invoke(furnace, "CoolPool");
  }

  // Fails when CoolPool leaves a set layer set while the chamber stands above its melting point.
  [Fact]
  public void A_set_layer_thaws_while_the_chamber_is_above_its_melting_point() {
    var (world, furnace) = Rig(complete: true);
    Light(furnace, 20f);
    furnace.Pool.AddLiquid(PoolMaterial.Iron, 4 * 640, 1000f);
    furnace.Pool.SetAll();
    furnace.SyncPool();
    ReflectionHelpers.Invoke(furnace, "CoolPool");
    Assert.True(furnace.Pool.Segments[0].Set);

    Heat(furnace, 1600f);
    ReflectionHelpers.Invoke(furnace, "CoolPool");

    Assert.False(furnace.Pool.Segments[0].Set);
    Assert.Equal(4 * 640, furnace.Pool.LiquidIronUnits);
    Assert.Equal(1600f, furnace.Pool.Segments[0].Temperature, 1);
  }

  // Fails when the thaw ignores the melting point: a set layer in a lit chamber that is still too cool melts; or when a
  // layer is left hotter than the chamber.
  [Fact]
  public void A_set_layer_stays_set_while_the_chamber_is_below_its_melting_point() {
    var (_, furnace) = Rig(complete: true);
    Light(furnace, 900f);
    furnace.Pool.AddLiquid(PoolMaterial.Iron, 4 * 640, 1000f);
    furnace.Pool.SetAll();
    furnace.SyncPool();

    CoolPoolFor(furnace, 1f);

    Assert.True(furnace.Pool.Segments[0].Set);
    Assert.Equal(900f, furnace.Pool.Segments[0].Temperature, 1);
  }

  // Fails when a lit furnace leaves a layer colder than its chamber cold: iron carried over a bank pours cool for good.
  [Fact]
  public void A_lit_chamber_heats_a_liquid_layer_up_to_its_own_heat() {
    var (_, furnace) = Rig(complete: true);
    Light(furnace, 1700f);
    furnace.Pool.AddLiquid(PoolMaterial.Iron, 4 * 640, 1520f);
    furnace.SyncPool();

    ReflectionHelpers.Invoke(furnace, "CoolPool");

    Assert.Equal(1700f, furnace.Pool.Segments[0].Temperature, 1);
    Assert.Equal(4 * 640, furnace.Pool.LiquidIronUnits);
  }

  // Fails when only an out furnace sets its pool: liquid stands under its melting point in a lit chamber; or when a lit
  // layer drops to its chamber's heat at once, or cools twice for one tick's hours.
  [Fact]
  public void A_lit_chamber_under_the_melting_point_sets_a_liquid_layer_over_time() {
    var (_, furnace) = Rig(complete: true);
    Light(furnace, 1400f);
    furnace.Pool.AddLiquid(PoolMaterial.Iron, 4 * 640, 1600f);
    furnace.SyncPool();

    CoolPoolFor(furnace, 0.5f);
    ReflectionHelpers.Invoke(furnace, "CoolPool");

    Assert.False(furnace.Pool.Segments[0].Set);
    Assert.Equal(
      1600f - 0.5f * IiexValues.ShaftCoolRatePerHour,
      furnace.Pool.Segments[0].Temperature,
      1
    );

    CoolPoolFor(furnace, 1f);

    Assert.True(furnace.Pool.Segments[0].Set);
    Assert.Equal(4 * 640, furnace.PooledMetalUnits);
  }

  // Fails when the thaw is applied with the furnace out: a cold set layer melts with nothing lit.
  [Fact]
  public void A_set_layer_does_not_thaw_in_a_furnace_that_is_out() {
    var (_, furnace) = Rig();
    GoOut(furnace);
    Heat(furnace, 1600f);
    furnace.Pool.AddLiquid(PoolMaterial.Iron, 4 * 640, 1000f);
    furnace.Pool.SetAll();
    furnace.SyncPool();

    ReflectionHelpers.Invoke(furnace, "CoolPool");

    Assert.True(furnace.Pool.Segments[0].Set);
    Assert.Equal(1000f, furnace.Pool.Segments[0].Temperature, 1);
  }

  #endregion
}
