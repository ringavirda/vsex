using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Molten.Puddles;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Tapping;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>The windows: every <c>Pool</c> cell of a shaft furnace holds an <c>iiex:hearthmetal-*</c> block that
/// draws the furnace's pool, and its verbs cut that window's share out of it.</summary>
public class HearthWindowTests(ITestOutputHelper output) {
  private const string HearthCode = "iiex:hearthmetal-pigiron";
  private const int Band = 640;

  #region Rig

  internal static (TestWorld World, BlockEntityShaftFurnace Furnace) Rig(
    bool cupola,
    bool complete = false
  ) {
    var world = new TestWorld();
    foreach (string metal in new[] { "pigiron", "castiron" })
      world.RegisterItem(MetalRegistry.MoltenItemOf(metal).ToString(), 1500f);
    world.RegisterItem("iiex:slag", 1500f);
    world.RegisterItem("game:ingot-slag", 1500f);
    foreach (string metal in new[] { "pigiron", "castiron", "slag" })
      world.RegisterItem(
        MetalRegistry.SolidDropOf(MetalRegistry.MoltenItemOf(metal)).ToString()
      );
    HearthRig.Register(world, HearthCode, 951);
    HearthRig.Register(world, "iiex:hearthmetal-castiron", 952);
    world.Register(TestBlocks.Configure(new Block(), "game:rock-granite", 953));

    BlockEntityShaftFurnace furnace = cupola
      ? new BlockEntityCupolaFurnace()
      : new BlockEntityBlastFurnaceCold();
    furnace.Pos = new BlockPos(0, 16, 0);
    furnace.Block = TestBlocks.Configure(
      new Block(),
      cupola ? "iiex:furnace-cupolahearth-n" : "iiex:furnace-coldblasthearth-n",
      1,
      ("side", "north")
    );
    world.Place(furnace.Pos, furnace.Block, furnace);
    world.Attach(furnace);
    if (furnace is BlockEntityBlastFurnaceCold hearth)
      FurnaceLayoutRig.BandHearth(hearth);
    else if (furnace is BlockEntityCupolaFurnace cupolaHearth)
      FurnaceLayoutRig.HoopHearth(world, cupolaHearth);
    StructureRig structure = StructureRig.Around(
      world,
      furnace,
      cupola
        ? BlockCupolaHearth.Definitions("iiex").Single()
        : BlockColdBlastHearth.Definitions("iiex").Single()
    );
    if (complete)
      structure.Complete();
    furnace.ApplyStructureRotation();
    ReflectionHelpers.Invoke(furnace, "CacheAttributes");
    return (world, furnace);
  }

  private static BlockEntityHearthMetal Window(TestWorld world, BlockPos pos) =>
    (BlockEntityHearthMetal)world.GetBlockEntity(pos)!;

  private string Print(IEnumerable<BlockHearthMetal.HearthSlab> slabs) =>
    string.Join(
      " | ",
      slabs.Select(s => $"{s.Layer} {s.FromY * 16:0.##}-{s.ToY * 16:0.##}")
    );

  private static void Fill(
    BlockEntityShaftFurnace furnace,
    int ironBands,
    int slagBands,
    bool set
  ) {
    int cells = furnace.PoolCells.Count;
    furnace.Pool.AddLiquid(PoolMaterial.Iron, ironBands * cells * Band, 1600f);
    furnace.Pool.AddLiquid(PoolMaterial.Slag, slagBands * cells * Band, 1500f);
    if (set)
      furnace.Pool.SetAll();
    furnace.SyncPool();
  }

  #endregion

  #region Drawing the pool

  // Fails when SyncPoolBlocks stops placing a window in a pool cell, or a window stops drawing the pool's runs at these heights.
  [Theory]
  [InlineData(false, 0, 0, false, "Sand 0-2 | LiquidIron 2-2")]
  [InlineData(false, 5, 0, false, "Sand 0-2 | LiquidIron 2-7")]
  [InlineData(
    false,
    8,
    2,
    false,
    "Sand 0-2 | LiquidIron 2-10 | LiquidSlag 10-12"
  )]
  [InlineData(false, 8, 2, true, "Sand 0-2 | SetIron 2-10 | SetSlag 10-12")]
  [InlineData(true, 0, 0, false, "Sand 0-2 | LiquidIron 2-2")]
  [InlineData(true, 5, 0, false, "Sand 0-2 | LiquidIron 2-7")]
  [InlineData(
    true,
    8,
    2,
    false,
    "Sand 0-2 | LiquidIron 2-10 | LiquidSlag 10-12"
  )]
  [InlineData(true, 8, 2, true, "Sand 0-2 | SetIron 2-10 | SetSlag 10-12")]
  public void Every_pool_cell_draws_the_pools_runs(
    bool cupola,
    int iron,
    int slag,
    bool set,
    string expected
  ) {
    var (world, furnace) = Rig(cupola);
    Assert.NotEmpty(furnace.PoolCells);
    if (iron + slag == 0)
      furnace.Pool.AddLiquid(PoolMaterial.Iron, 1, 1600f);
    else
      Fill(furnace, iron, slag, set);
    furnace.SyncPool();

    output.WriteLine(
      $"{(cupola ? "cupola" : "cold")} cells={furnace.PoolCells.Count} iron={iron} slag={slag} set={set}: {expected}"
    );
    foreach (BlockPos pos in furnace.PoolCells) {
      Assert.StartsWith(
        "iiex:hearthmetal",
        world.GetBlock(pos).Code.ToString()
      );
      Assert.Equal(expected, Print(Window(world, pos).Slabs));
    }
  }

  // Fails when a window's run list for the four fills drifts: the sand bottom and a sliver of iron, 5 bands of liquid iron, 8 iron and 2 slag, all set.
  [Theory]
  [InlineData(0, 0, false, "Sand 0-2 | LiquidIron 2-2")]
  [InlineData(5, 0, false, "Sand 0-2 | LiquidIron 2-7")]
  [InlineData(8, 2, false, "Sand 0-2 | LiquidIron 2-10 | LiquidSlag 10-12")]
  [InlineData(8, 2, true, "Sand 0-2 | SetIron 2-10 | SetSlag 10-12")]
  public void The_four_fills_draw_these_slabs(
    int iron,
    int slag,
    bool set,
    string expected
  ) {
    var (world, furnace) = Rig(false);
    if (iron + slag == 0)
      furnace.Pool.AddLiquid(PoolMaterial.Iron, 1, 1600f);
    else
      Fill(furnace, iron, slag, set);
    furnace.SyncPool();

    string drawn = Print(Window(world, furnace.PoolCells[0]).Slabs);
    output.WriteLine($"iron={iron} slag={slag} set={set}: {drawn}");

    Assert.Equal(expected, drawn);
  }

  // Fails when SolidHeightOf counts the sand bottom or a liquid stripe, or HeightOf stops at the set layers.
  [Fact]
  public void Boxes_follow_the_drawn_and_the_set_height() {
    var (world, furnace) = Rig(false);
    Fill(furnace, 3, 0, false);
    BlockEntityHearthMetal window = Window(world, furnace.PoolCells[0]);
    Assert.Equal(5f / 16f, window.FillHeight, 4);
    Assert.Equal(0f, window.SolidHeight);

    furnace.Pool.SetAll();
    furnace.SyncPool();
    Assert.Equal(5f / 16f, window.SolidHeight, 4);
    Assert.Equal(window.FillHeight, window.SolidHeight);
  }

  #endregion

  #region Coke bed

  private static void LayBed(
    BlockEntityShaftFurnace furnace,
    string material,
    float temperature = 20f
  ) {
    ChargeColumn column = Assert.Single(furnace.ShaftColumns.Values);
    column.Push(material, furnace.ChargeUnitsPerBlock, temperature, default);
  }

  // Fails when the bed's band is not read off its column (mutant: bedBand dropped) or the bed is not drawn by the
  // fuel rule (mutant: HeatOfSlab passes fuel false).
  [Theory]
  [InlineData("game:charcoal", 1650f, 16, "16f")]
  [InlineData("game:coke", 710f, 4, "4f")]
  [InlineData("game:charcoal", 300f, 0, "")]
  public void A_hot_bed_draws_as_fuel_in_its_band(
    string fuel,
    float temperature,
    int band,
    string key
  ) {
    var (world, furnace) = Rig(true, complete: true);
    LayBed(furnace, fuel, temperature);
    Fill(furnace, 6, 0, false);

    BlockHearthMetal.HearthSlab bed = Window(world, furnace.PoolCells[0])
      .Slabs.Single(s => BlockHearthMetal.IsBed(s.Layer));
    Assert.Equal(band, bed.Band);
    Assert.Equal(key, BlockHearthMetal.HeatOfSlab(bed).Key);
  }

  // Fails when the cube keeps its own codes (mutant: the Retextured loop out), the mesh is keyed without its heat
  // (mutant: heat.Key out of OnTesselation's key) or built cold (mutant: the Heated call out).
  [Fact]
  public void A_window_is_tesselated_once_a_band_in_the_layer_s_texture() {
    var (world, furnace) = Rig(false);
    Fill(furnace, 3, 0, false);
    BlockEntityHearthMetal window = Window(world, furnace.PoolCells[0]);
    window.Block.Shape = new CompositeShape {
      Base = new AssetLocation("game:block/basic/cube"),
    };
    window.Api = world.ClientApi;
    var tesselator = Substitute.For<ITesselatorAPI>();
    List<Shape> drawn = ChargePileGlowTests.Draws(
      world.ClientApi,
      tesselator,
      "cube",
      "up"
    );
    ReflectionHelpers.SetField(
      window,
      "_slabs",
      new BlockHearthMetal.HearthSlab[]
      {
        new(PoolLayer.SetIron, 0f, 0.25f, 4),
        new(PoolLayer.SetIron, 0.25f, 0.5f, 6),
        new(PoolLayer.SetIron, 0.5f, 0.75f, 4),
      }
    );

    window.OnTesselation(Substitute.For<ITerrainMeshPool>(), tesselator);

    string key = BlockHearthMetal.TextureKeyOf(PoolLayer.SetIron);
    Assert.Equal(
      [$"heat~s4~{key}", $"heat~s6~{key}"],
      drawn.Select(s => s.Elements[0].FacesResolved[0].Texture)
    );
  }

  // Fails when a layer takes a fixed band (mutant: 9 in SlabsOf) or set layers lose
  // theirs (mutant: the band only for a liquid layer).
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_layer_liquid_or_set_is_drawn_in_the_band_of_its_heat(bool set) {
    var (world, furnace) = Rig(false);
    int cells = furnace.PoolCells.Count;
    furnace.Pool.AddLiquid(PoolMaterial.Iron, 3 * cells * Band, 900f);
    furnace.Pool.AddLiquid(PoolMaterial.Slag, 2 * cells * Band, 700f);
    if (set)
      furnace.Pool.SetAll();
    furnace.SyncPool();

    var slabs = Window(world, furnace.PoolCells[0]).Slabs;

    Assert.Equal([0, 8, 4], slabs.Select(s => (int)s.Band));
    Assert.Equal(
      ["", "8s", "4s"],
      slabs.Select(s => BlockHearthMetal.HeatOfSlab(s).Key)
    );
  }

  // Fails when a cold set layer is drawn hot (mutant: the band taken as at least 1).
  [Fact]
  public void A_cold_set_pool_draws_cold_and_gives_no_light() {
    var (world, furnace) = Rig(false);
    int cells = furnace.PoolCells.Count;
    furnace.Pool.AddLiquid(PoolMaterial.Iron, 3 * cells * Band, 20f);
    furnace.Pool.SetAll();
    furnace.SyncPool();

    BlockEntityHearthMetal window = Window(world, furnace.PoolCells[0]);

    Assert.All(window.Slabs, s => Assert.Equal(0, s.Band));
    Assert.Equal(0, window.LitGlow);
  }

  // Fails when a set layer gives no block light (mutant: GlowLightLevel reads the liquid layers only).
  [Fact]
  public void A_hot_set_pool_gives_light_as_a_liquid_one() {
    var (world, furnace) = Rig(false);
    int cells = furnace.PoolCells.Count;
    furnace.Pool.AddLiquid(PoolMaterial.Iron, 3 * cells * Band, 900f);
    furnace.Pool.SetAll();
    furnace.SyncPool();

    Assert.Equal(16, Window(world, furnace.PoolCells[0]).LitGlow);
  }

  // Fails when the coke stripe starts at a fixed band instead of the top of the pool, or a window draws no coke over a coke bed.
  [Theory]
  [InlineData(0, 0, "Sand 0-2 | Coke 2-16")]
  [InlineData(6, 0, "Sand 0-2 | LiquidIron 2-8 | Coke 8-16")]
  [InlineData(
    8,
    4,
    "Sand 0-2 | LiquidIron 2-10 | LiquidSlag 10-14 | Coke 14-16"
  )]
  public void A_coke_bed_fills_the_window_above_the_pool(
    int iron,
    int slag,
    string expected
  ) {
    var (world, furnace) = Rig(true, complete: true);
    LayBed(furnace, "game:coke");
    if (iron + slag == 0)
      Assert.Equal(
        expected,
        Print(
          BlockHearthMetal.SlabsOf(furnace.Pool.BandRuns(1), PoolLayer.Coke)
        )
      );
    else {
      Fill(furnace, iron, slag, false);
      Assert.Equal(expected, Print(Window(world, furnace.PoolCells[0]).Slabs));
    }
  }

  // Fails when the bed check is dropped, so a column of metal or no column at all draws coke.
  [Theory]
  [InlineData("game:coke", true)]
  [InlineData("iiex:pig", false)]
  public void Only_a_column_standing_on_fuel_draws_the_bed(
    string bottom,
    bool coke
  ) {
    var (world, furnace) = Rig(true, complete: true);
    LayBed(furnace, bottom);
    Fill(furnace, 6, 0, false);

    Assert.Equal(
      coke,
      Window(world, furnace.PoolCells[0])
        .Slabs.Any(s => BlockHearthMetal.IsBed(s.Layer))
    );
  }

  // Fails when a cupola's bed draws coke whatever fuel it is (mutant: the bed always the coke layer).
  [Theory]
  [InlineData("game:coke", "Coke")]
  [InlineData("game:charcoal", "Charcoal")]
  public void A_cupola_bed_draws_its_own_fuel(string fuel, string layer) {
    var (world, furnace) = Rig(true, complete: true);
    LayBed(furnace, fuel);
    Fill(furnace, 6, 0, false);

    Assert.Equal(
      $"Sand 0-2 | LiquidIron 2-8 | {layer} 8-16",
      Print(Window(world, furnace.PoolCells[0]).Slabs)
    );
  }

  // Fails when a window misses its column, draws a bed under burden (bed check dropped) or coke over charcoal (bed
  // always the coke layer).
  [Theory]
  [InlineData("game:coke", "Coke")]
  [InlineData("game:charcoal", "Charcoal")]
  [InlineData("iiex:burden", null)]
  public void A_cold_blast_window_draws_the_bed_of_its_column(
    string bottom,
    string? bed
  ) {
    var (world, furnace) = Rig(false, complete: true);
    var columns = new HashSet<ChargeColumn>();
    foreach (BlockPos cell in furnace.PoolCells) {
      Vec3i local = furnace.LocalOf(cell);
      ChargeColumn? column = furnace.ChargeColumnAt(local.X, local.Z);
      Assert.NotNull(column);
      columns.Add(column);
    }
    foreach (ChargeColumn column in columns)
      column.Push(bottom, furnace.ChargeUnitsPerBlock, 20f, default);
    Fill(furnace, 6, 0, false);

    Assert.True(furnace.PoolCells.Count > 1);
    Assert.All(
      furnace.PoolCells,
      cell =>
        Assert.Equal(
          bed != null
            ? $"Sand 0-2 | LiquidIron 2-8 | {bed} 8-16"
            : "Sand 0-2 | LiquidIron 2-8",
          Print(Window(world, cell).Slabs)
        )
    );
  }

  // Fails when the bed check is dropped, so a window with an empty column draws coke.
  [Fact]
  public void No_bed_draws_the_pool_alone() {
    var (world, furnace) = Rig(true, complete: true);
    Fill(furnace, 6, 0, false);

    Assert.Equal(
      "Sand 0-2 | LiquidIron 2-8",
      Print(Window(world, furnace.PoolCells[0]).Slabs)
    );
  }

  // Fails when a pool at the top of the block still draws a coke stripe, or the boxes count the coke.
  [Fact]
  public void A_full_pool_draws_no_coke_and_the_boxes_ignore_the_bed() {
    var (world, furnace) = Rig(true, complete: true);
    LayBed(furnace, "game:coke");
    Fill(furnace, 6, 0, false);
    BlockEntityHearthMetal window = Window(world, furnace.PoolCells[0]);
    Assert.Equal(8f / 16f, window.FillHeight, 4);

    Fill(furnace, 8, 0, false);

    Assert.Equal("Sand 0-2 | LiquidIron 2-16", Print(window.Slabs));
  }

  #endregion

  #region Occupied and empty cells

  // Fails when SyncPoolBlocks overwrites a cell holding another block, or loses that cell's share.
  [Fact]
  public void An_occupied_pool_cell_is_skipped_and_its_share_is_not_lost() {
    var (world, furnace) = Rig(false);
    BlockPos taken = furnace.PoolCells[0];
    Block granite = world.Api.World.GetBlock(
      new AssetLocation("game:rock-granite")
    )!;
    world.Place(taken, granite);

    Fill(furnace, 5, 0, false);

    Assert.Equal("game:rock-granite", world.GetBlock(taken).Code.ToString());
    foreach (BlockPos pos in furnace.PoolCells.Skip(1))
      Assert.IsType<BlockEntityHearthMetal>(world.GetBlockEntity(pos));
    Assert.Equal(5 * furnace.PoolCells.Count * Band, furnace.PooledMetalUnits);
  }

  // Fails when SyncPoolBlocks skips a pile in a pool cell (mutant: the pile case of its place test out), the window costs
  // the column its units, or the emptied pool leaves the cell bare (mutant: the `removed` re-sync out).
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_window_replaces_a_charge_pile_in_a_pool_cell_and_gives_it_back_empty(
    bool cupola
  ) {
    var (world, furnace) = Rig(cupola, complete: true);
    world.RegisterBlockEntityFactory(
      "iiex.BlockEntityChargePile",
      () => new BlockEntityChargePile()
    );
    Block pile = TestBlocks.Configure(
      new Block(),
      BlockChargePile.PileCode.ToShortString(),
      955,
      ("type", "chargepile")
    );
    pile.EntityClass = "iiex.BlockEntityChargePile";
    world.Register(pile);

    BlockPos cell = furnace.PoolCells[0];
    Vec3i local = furnace.LocalOf(cell);
    ChargeColumn column = furnace.ShaftColumns[(local.X, local.Z)];
    column.Push(
      "game:coke",
      furnace.CrucibleUnits(local.X, local.Z),
      20f,
      default,
      BlockEntityShaftFurnace.CrucibleRound
    );
    int units = column.TotalUnits;
    furnace.SyncChargeBlocks();
    Assert.Equal(pile.BlockId, world.GetBlock(cell).Id);

    Fill(furnace, 5, 0, false);
    Assert.IsType<BlockEntityHearthMetal>(world.GetBlockEntity(cell));
    Assert.Equal(units, column.TotalUnits);

    furnace.Pool.FromTree(new Vintagestory.API.Datastructures.TreeAttribute());
    furnace.SyncPool();
    Assert.Equal(pile.BlockId, world.GetBlock(cell).Id);
    Assert.Equal(units, column.TotalUnits);
  }

  // Fails when SyncPoolBlocks leaves the windows standing once the pool is empty.
  [Fact]
  public void An_empty_pool_removes_the_windows() {
    var (world, furnace) = Rig(false);
    Fill(furnace, 5, 0, false);
    Assert.All(
      furnace.PoolCells,
      pos => Assert.NotEqual(0, world.GetBlock(pos).Id)
    );

    furnace.Pool.FromTree(new Vintagestory.API.Datastructures.TreeAttribute());
    furnace.SyncPool();

    Assert.All(
      furnace.PoolCells,
      pos => Assert.Equal(0, world.GetBlock(pos).Id)
    );
  }

  #endregion

  #region Breaking

  // Fails when SurfaceLiquid is false for a liquid pool, or true once every layer is set.
  [Fact]
  public void A_break_with_liquid_in_the_pool_is_held_back() {
    var (world, furnace) = Rig(false);
    Fill(furnace, 5, 0, false);
    BlockPos pos = furnace.PoolCells[0];

    Assert.True(Window(world, pos).SurfaceLiquid);
    Assert.True(MoltenBreakGuard.HoldsLiquid(world.World, pos));

    furnace.Pool.SetAll();
    furnace.SyncPool();
    Assert.False(Window(world, pos).SurfaceLiquid);
    Assert.False(MoltenBreakGuard.HoldsLiquid(world.World, pos));
  }

  // Fails when a sneaking break stops landing the window's liquid share or leaves it in the pool.
  [Fact]
  public void A_sneaking_break_spills_the_windows_liquid_share() {
    var (world, furnace) = Rig(false);
    world.RegisterBlockEntityFactory(
      "iiex.BlockEntityMoltenPuddle",
      () => new BlockEntityMoltenPuddle()
    );
    Block puddle = TestBlocks.Configure(
      new BlockMoltenPuddle(),
      BlockMoltenPuddle.PuddleCode.ToString(),
      960
    );
    puddle.EntityClass = "iiex.BlockEntityMoltenPuddle";
    world.Register(puddle);
    Fill(furnace, 5, 0, false);
    BlockPos pos = furnace.PoolCells[0];
    world.Place(pos.DownCopy(), SpillRig.CastFloor(961));
    int cells = furnace.PoolCells.Count;
    int before = furnace.Pool.LiquidIronUnits;
    var player = world.Player("breaker");
    player.GameMode = EnumGameMode.Survival;

    world.GetBlock(pos).OnBlockBroken(world.World, pos, player.Player);

    int share = (before + cells - 1) / cells;
    Assert.Equal(before - share, furnace.Pool.LiquidIronUnits);
    Assert.Equal(
      BlockMoltenPuddle.PuddleCode.ToString(),
      world.GetBlock(pos).Code.ToString()
    );
  }

  // Fails when ChiselOut takes a share of the set layers instead of 320 units from the top down, or drops no bits for it.
  [Fact]
  public void A_crowbar_on_a_set_pool_drops_a_use_from_the_top_layer_down() {
    var (world, furnace) = Rig(false);
    Fill(furnace, 6, 2, true);
    int cells = furnace.PoolCells.Count;
    int ironBefore = furnace
      .Pool.Segments.First(s => s.Material == PoolMaterial.Iron)
      .Units;
    int slagBefore = furnace
      .Pool.Segments.First(s => s.Material == PoolMaterial.Slag)
      .Units;
    BlockEntityHearthMetal window = Window(world, furnace.PoolCells[0]);
    double topBefore = furnace.Pool.TopBand(cells);

    ItemStack? drop = ((IChiselableMolten)window).ChiselOut();

    Assert.NotNull(drop);
    Assert.Equal(64, drop!.StackSize);
    Assert.Equal(
      MetalRegistry.SolidDropOf(MetalRegistry.MoltenItemOf("slag")).ToString(),
      drop.Collectible.Code.ToString()
    );
    Assert.Equal(
      ironBefore,
      furnace.Pool.Segments.First(s => s.Material == PoolMaterial.Iron).Units
    );
    Assert.Equal(
      slagBefore - HearthPool.BreakOutUnits,
      furnace.Pool.Segments.First(s => s.Material == PoolMaterial.Slag).Units
    );
    Assert.True(furnace.Pool.TopBand(cells) < topBefore);
  }

  // Fails when a use is a share of the pool, so a full cupola heat takes other than 16 uses of 64 bits.
  [Fact]
  public void A_full_cupola_heat_takes_sixteen_uses_each_dropping_64_bits() {
    var (world, furnace) = Rig(true);
    Fill(furnace, 8, 0, true);
    BlockPos pos = furnace.PoolCells[0];
    Assert.Equal(5120, furnace.Pool.TotalUnits);
    BlockEntityHearthMetal window = Window(world, pos);

    var drops = new List<int>();
    while (
      world.GetBlock(pos).Id != 0
      && ((IChiselableMolten)window).CanBreakOut
      && drops.Count < 40
    ) {
      ItemStack? drop = ((IChiselableMolten)window).ChiselOut();
      Assert.NotNull(drop);
      drops.Add(drop!.StackSize);
    }

    Assert.Equal(Enumerable.Repeat(64, 16), drops);
    Assert.True(furnace.Pool.IsEmpty);
    Assert.Equal(0, world.GetBlock(pos).Id);
  }

  // Fails when a use drops the recovery of the wrong metal for a set slag layer.
  [Fact]
  public void A_set_slag_layer_drops_its_slag_recovery() {
    var (world, furnace) = Rig(false);
    Fill(furnace, 0, 2, true);
    Assert.All(
      furnace.Pool.Segments,
      s => Assert.Equal(PoolMaterial.Slag, s.Material)
    );

    ItemStack? drop = (
      (IChiselableMolten)Window(world, furnace.PoolCells[0])
    ).ChiselOut();

    Assert.NotNull(drop);
    Assert.Equal(64, drop!.StackSize);
    Assert.Equal(
      MetalRegistry.SolidDropOf(MetalRegistry.MoltenItemOf("slag")).ToString(),
      drop.Collectible.Code.ToString()
    );
  }

  // Fails when a completed pickaxe break of a set window takes no use, drops nothing, or removes a window that still has set metal behind it.
  [Fact]
  public void A_mined_set_window_breaks_out_its_share() {
    var (world, furnace) = Rig(false);
    Fill(furnace, 6, 2, true);
    BlockPos pos = furnace.PoolCells[0];
    int before = furnace.Pool.TotalUnits;
    var player = world.Player("miner");
    player.GameMode = EnumGameMode.Survival;

    world.GetBlock(pos).OnBlockBroken(world.World, pos, player.Player);

    Assert.Equal(before - HearthPool.BreakOutUnits, furnace.Pool.TotalUnits);
    (ItemStack drop, _) = Assert.Single(world.Spawns);
    Assert.Equal(64, drop.StackSize);
    Assert.IsType<BlockEntityHearthMetal>(world.GetBlockEntity(pos));
  }

  // Fails when a refused break spills the liquid, cuts the set metal or digs the coke, or asks twice.
  [Theory]
  [InlineData("liquid")]
  [InlineData("set")]
  [InlineData("coke")]
  public void A_refused_break_leaves_the_window_and_what_is_behind_it(
    string held
  ) {
    var (world, furnace) = Rig(true);
    world.RegisterItem("game:coke");
    Item shovel = world.RegisterItem("game:shovel-iron");
    shovel.Tool = EnumTool.Shovel;
    Fill(furnace, 6, 2, held == "set");
    ChargeColumn column = Assert.Single(furnace.ShaftColumns.Values);
    column.Push("game:coke", 40, 20f, default);
    furnace.SyncPool();
    BlockPos pos = furnace.PoolCells[0];
    int metal = furnace.Pool.TotalUnits,
      charge = column.TotalUnits;
    var player = world.Player("stranger");
    player.GameMode = EnumGameMode.Survival;
    if (held == "coke")
      player.Player.InventoryManager.ActiveHotbarSlot.Returns(
        new DummySlot(new ItemStack(shovel))
      );
    Block block = world.GetBlock(pos);
    var refusal = new BreakRefusal(block);
    block.BlockBehaviors = [refusal];
    block.CollectibleBehaviors = [.. block.BlockBehaviors];

    block.OnBlockBroken(world.World, pos, player.Player);

    Assert.Equal(1, refusal.Asked);
    Assert.Equal(metal, furnace.Pool.TotalUnits);
    Assert.Equal(charge, column.TotalUnits);
    Assert.Empty(world.Spawns);
    Assert.IsType<BlockEntityHearthMetal>(world.GetBlockEntity(pos));
  }

  // Fails when a dig that takes units and yields no stack falls through to the pool: the break then spills the
  // liquid or cuts the set metal (mutant: BlockHearthMetal returns only when a stack came out).
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_shovel_taking_the_last_coke_leaves_the_pool_alone(bool set) {
    var (world, furnace) = Rig(true);
    Item coke = world.RegisterItem("game:coke");
    Item shovel = world.RegisterItem("game:shovel-iron");
    shovel.Tool = EnumTool.Shovel;
    Fill(furnace, 3, 0, set);
    ChargeColumn column = Assert.Single(furnace.ShaftColumns.Values);
    column.Push("game:coke", 1, 20f, default);
    BlockPos pos = furnace.PoolCells[0];
    Assert.True(furnace.ChargeUnitsOf(new ItemStack(coke)) > 1);
    int before = furnace.Pool.TotalUnits;
    var player = world.Player("digger");
    player.GameMode = EnumGameMode.Survival;
    player.Player.InventoryManager.ActiveHotbarSlot.Returns(
      new DummySlot(new ItemStack(shovel))
    );

    world.GetBlock(pos).OnBlockBroken(world.World, pos, player.Player);

    Assert.Equal(0, column.TotalUnits);
    Assert.Equal(before, furnace.Pool.TotalUnits);
    Assert.Empty(world.Spawns);
    Assert.IsType<BlockEntityHearthMetal>(world.GetBlockEntity(pos));
  }

  // Fails when the furnace's splice drops its server-side check and a client cuts the pool itself.
  [Fact]
  public void A_client_chisel_leaves_the_pool_to_the_server() {
    var (world, furnace) = Rig(false);
    Fill(furnace, 3, 0, true);
    BlockEntityHearthMetal window = Window(world, furnace.PoolCells[0]);
    int before = furnace.Pool.TotalUnits;
    furnace.Api = world.ClientApi;
    window.Api = world.ClientApi;

    Assert.Null(((IChiselableMolten)window).ChiselOut());
    Assert.Empty(furnace.SplicePoolUse());
    Assert.Equal(before, furnace.Pool.TotalUnits);
  }

  // Fails when a window shows no crowbar help over set metal, or shows it over liquid metal.
  [Fact]
  public void A_window_shows_the_crowbar_help_over_set_metal_only() {
    var (world, furnace) = Rig(false);
    Fill(furnace, 3, 0, false);
    BlockPos pos = furnace.PoolCells[0];
    var player = world.Player("breaker");
    CrowbarTool.In(world);
    Block block = world.GetBlock(pos);

    WorldInteraction[] Help() =>
      block.GetPlacedBlockInteractionHelp(
        world.World,
        new BlockSelection { Position = pos },
        player.Player
      );

    Assert.DoesNotContain(Help(), i => i.ActionLangCode.Contains("crowbar"));

    furnace.Pool.SetAll();
    furnace.SyncPool();

    WorldInteraction help = Assert.Single(
      Help(),
      i => i.ActionLangCode.Contains("crowbar")
    );
    Assert.Equal("exlib:blockhelp-crowbar-breakout", help.ActionLangCode);
  }

  // Fails when SpliceLiquidShare takes a set layer or a layer's whole units.
  [Fact]
  public void The_liquid_share_leaves_the_set_layers_alone() {
    var pool = new HearthPool(Band, 2);
    pool.AddLiquid(PoolMaterial.Iron, 3000, 1600f);
    pool.SetLayer(PoolMaterial.Iron);
    pool.AddLiquid(PoolMaterial.Iron, 2000, 1600f);
    pool.AddLiquid(PoolMaterial.Slag, 1000, 1500f);

    List<PoolSegment> taken = pool.SpliceLiquidShare(3);

    Assert.Equal([667, 334], taken.Select(s => s.Units));
    Assert.All(taken, s => Assert.False(s.Set));
    Assert.Equal(3000, pool.Segments.Single(s => s.Set).Units);
    Assert.Equal(1333, pool.LiquidIronUnits);
    Assert.Equal(666, pool.LiquidSlagUnits);
  }

  #endregion

  #region Light and orphans

  private static void SetCold(HearthPool pool) {
    pool.SetAll();
    for (int i = 0; i < pool.Segments.Count; i++)
      pool.SetSegmentTemperature(i, 20f);
  }

  // Fails when the glow reads the coolest layer, or the liquid layers only.
  [Fact]
  public void Light_follows_the_hottest_layer_liquid_or_set() {
    var (world, furnace) = Rig(false);
    int cells = furnace.PoolCells.Count;
    furnace.Pool.AddLiquid(PoolMaterial.Iron, cells * Band, 1650f);
    furnace.Pool.AddLiquid(PoolMaterial.Slag, cells * Band, 1300f);
    furnace.SyncPool();
    BlockEntityHearthMetal window = Window(world, furnace.PoolCells[0]);

    Assert.Equal(MoltenMetal.GlowLevel(1650f), window.GlowLightLevel);
    Assert.True(window.GlowLightLevel > 0);

    furnace.Pool.SetLayer(PoolMaterial.Iron);
    furnace.SyncPool();
    Assert.Equal(MoltenMetal.GlowLevel(1650f), window.GlowLightLevel);

    SetCold(furnace.Pool);
    furnace.SyncPool();
    Assert.Equal(0, window.GlowLightLevel);
  }

  // Fails when Initialize leaves the last glow at 0: a window loaded lit never takes its light out when the pool sets.
  [Fact]
  public void A_window_loaded_lit_removes_its_loaded_light_when_the_pool_sets() {
    var (world, furnace) = Rig(false);
    int cells = furnace.PoolCells.Count;
    furnace.Pool.AddLiquid(PoolMaterial.Iron, cells * Band, 1650f);
    furnace.SyncPool();
    BlockEntityHearthMetal window = Window(world, furnace.PoolCells[0]);
    byte lit = window.GlowLightLevel;
    Assert.True(lit > 0);
    ReflectionHelpers.SetField(window, "_lastGlow", (byte)0);
    world.Initialize(window);
    world.Accessor.ClearReceivedCalls();

    SetCold(furnace.Pool);
    furnace.SyncPool();
    world.AdvanceHours(GlowHold.Hours + 0.01);
    furnace.SyncPool();

    Assert.Equal(0, window.GlowLightLevel);
    GlowRelightTests.ReceivedRemoval(world.Accessor, lit, window.Pos);
  }

  // Fails when a window syncs its pool as MarkDirty(true): the redraw packet is a same-id exchange that removes and
  // places the lit cell's light a second time beside the relight.
  [Fact]
  public void A_window_syncs_the_entity_and_sends_no_redraw_packet() {
    var (world, furnace) = Rig(false);
    int cells = furnace.PoolCells.Count;
    furnace.Pool.AddLiquid(PoolMaterial.Iron, cells * Band, 1650f);
    furnace.SyncPool();
    BlockEntityHearthMetal window = Window(world, furnace.PoolCells[0]);
    Assert.True(window.LitGlow > 0);
    world.Accessor.ClearReceivedCalls();

    SetCold(furnace.Pool);
    furnace.SyncPool();
    world.AdvanceHours(GlowHold.Hours + 0.01);
    furnace.SyncPool();

    Assert.Equal(0, window.LitGlow);
    world.Accessor.Received().MarkBlockEntityDirty(window.Pos);
    world
      .Accessor.DidNotReceive()
      .MarkBlockDirty(window.Pos, Arg.Any<IPlayer>());
  }

  // Fails when the window's relight drops the removal of the last lit light: a set pool stays lit.
  [Fact]
  public void A_window_that_sets_removes_the_light_it_last_showed() {
    var (world, furnace) = Rig(false);
    int cells = furnace.PoolCells.Count;
    furnace.Pool.AddLiquid(PoolMaterial.Iron, cells * Band, 1650f);
    furnace.SyncPool();
    BlockEntityHearthMetal window = Window(world, furnace.PoolCells[0]);
    byte lit = window.GlowLightLevel;
    Assert.True(lit > 0);
    world.Accessor.ClearReceivedCalls();

    SetCold(furnace.Pool);
    furnace.SyncPool();
    world.AdvanceHours(GlowHold.Hours + 0.01);
    furnace.SyncPool();

    Assert.Equal(0, window.GlowLightLevel);
    GlowRelightTests.ReceivedRemoval(world.Accessor, lit, window.Pos);
  }

  // Fails when a window with no furnace draws or holds anything.
  [Fact]
  public void An_orphan_draws_nothing() {
    var world = new TestWorld();
    HearthRig.Register(world, HearthCode, 951);
    var pos = new BlockPos(5, 16, 5);
    var orphan = new BlockEntityHearthMetal();
    world.Place(
      pos,
      world.Api.World.GetBlock(new AssetLocation(HearthCode))!,
      orphan
    );
    world.Attach(orphan);

    orphan.OnPoolChanged();

    Assert.False(orphan.BelongsToFurnace);
    Assert.Empty(orphan.LiveSlabs());
    Assert.Empty(orphan.Slabs);
    Assert.Equal(0f, orphan.FillHeight);
    Assert.False(orphan.SurfaceLiquid);
    Assert.Equal(0, orphan.GlowLightLevel);
  }

  #endregion

  #region Cooling and the idle tick

  private static void Light(BlockEntityShaftFurnace furnace, bool burning) {
    ReflectionHelpers.SetField(
      furnace,
      "_state",
      burning ? FurnaceState.Melting : FurnaceState.Idle
    );
    ReflectionHelpers.SetProperty(
      furnace,
      "_internalTemp",
      burning ? 1500f : 20f
    );
  }

  // Fails when a changed tick redraws unconditionally (mutant: MarkDirty(true) restored): the redraw packet is a same-id
  // exchange sent to every client each second the furnace changes.
  [Fact]
  public void A_tick_that_changes_state_but_not_the_drawn_hearth_sends_no_redraw() {
    var (world, furnace) = Rig(false);
    Light(furnace, false);
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", 600f);
    world.Accessor.ClearReceivedCalls();

    ReflectionHelpers.Invoke(furnace, "OnProductionTick", 1f);

    world.Accessor.Received().MarkBlockEntityDirty(furnace.Pos);
    world
      .Accessor.DidNotReceive()
      .MarkBlockDirty(furnace.Pos, Arg.Any<IPlayer>());
  }

  // Fails when a burning furnace's liquid layer cools or sets, or an out furnace's liquid layer holds its heat.
  [Fact]
  public void A_heat_held_in_a_burning_cupola_stays_liquid_and_sets_once_it_is_out() {
    var (world, furnace) = Rig(true, complete: true);
    Light(furnace, true);
    furnace.Pool.AddLiquid(PoolMaterial.Iron, 5120, 1450f);
    ReflectionHelpers.Invoke(furnace, "CoolPool");

    world.AdvanceHours(24);
    ReflectionHelpers.Invoke(furnace, "CoolPool");

    Assert.Equal(5120, furnace.Pool.LiquidIronUnits);
    Assert.Equal(1500f, furnace.Pool.Segments[0].Temperature, 1);

    Light(furnace, false);
    world.AdvanceHours(24);
    ReflectionHelpers.Invoke(furnace, "CoolPool");

    Assert.Equal(0, furnace.Pool.LiquidIronUnits);
    Assert.All(furnace.Pool.Segments, s => Assert.True(s.Set));
  }

  // Fails when an out furnace stops running CoolPool and SyncPoolBlocks from its idle tick.
  [Fact]
  public void A_breached_cold_furnace_still_sets_its_pool() {
    var (world, furnace) = Rig(false);
    Light(furnace, false);
    Fill(furnace, 3, 0, false);
    BlockEntityHearthMetal window = Window(world, furnace.PoolCells[0]);
    ReflectionHelpers.Invoke(furnace, "OnIdleProductionTick", 1f);
    Assert.True(window.SurfaceLiquid);

    world.AdvanceHours(48);
    ReflectionHelpers.Invoke(furnace, "OnIdleProductionTick", 1f);

    Assert.False(window.SurfaceLiquid);
    Assert.Equal(0, furnace.Pool.LiquidIronUnits);
    Assert.Equal(window.FillHeight, window.SolidHeight);
  }

  // Fails when an idle tick leaves the windows missing after a load: the server-side slabs stay empty.
  [Fact]
  public void An_idle_tick_rebuilds_the_windows_of_a_loaded_pool() {
    var (world, furnace) = Rig(false);
    Light(furnace, false);
    furnace.Pool.AddLiquid(
      PoolMaterial.Iron,
      3 * furnace.PoolCells.Count * Band,
      1600f
    );
    Assert.All(
      furnace.PoolCells,
      pos => Assert.Equal(0, world.GetBlock(pos).Id)
    );

    ReflectionHelpers.Invoke(furnace, "OnIdleProductionTick", 1f);

    Assert.All(
      furnace.PoolCells,
      pos => Assert.NotEmpty(Window(world, pos).Slabs)
    );
  }

  // Fails when CoolPool sets a layer without marking the core dirty, or the client core stops telling its windows.
  [Fact]
  public void A_layer_that_sets_reaches_the_client_windows() {
    var (world, furnace) = Rig(false);
    Light(furnace, false);
    Fill(furnace, 3, 0, false);
    BlockEntityHearthMetal window = Window(world, furnace.PoolCells[0]);
    ReflectionHelpers.Invoke(furnace, "CoolPool");
    ClientTwin[] twins = ClientTwin.Stand(world, furnace, window);
    twins[0].Sync();
    twins[1].Sync();
    var clientWindow = (BlockEntityHearthMetal)twins[1].Twin;
    Assert.Contains(clientWindow.Slabs, s => s.Layer == PoolLayer.LiquidIron);

    world.AdvanceHours(48);
    ReflectionHelpers.Invoke(furnace, "CoolPool");

    Assert.True(twins[0].Sync());
    Assert.Contains(clientWindow.Slabs, s => s.Layer == PoolLayer.SetIron);
    Assert.DoesNotContain(
      clientWindow.Slabs,
      s => s.Layer == PoolLayer.LiquidIron
    );
  }

  // Fails when the client relights on its sync (mutant: FromTreeAttributes calls GlowRelight.Apply) or keeps a stale
  // glow (mutant: _lastGlow not set).
  [Fact]
  public void A_synced_window_that_sets_takes_the_glow_and_sends_no_relight_on_the_client() {
    var (world, furnace) = Rig(false);
    Light(furnace, false);
    Fill(furnace, 3, 0, false);
    BlockEntityHearthMetal window = Window(world, furnace.PoolCells[0]);
    ClientTwin[] twins = ClientTwin.Stand(world, furnace, window);
    twins[0].Sync();
    twins[1].Sync();
    var clientWindow = (BlockEntityHearthMetal)twins[1].Twin;
    byte lit = clientWindow.GlowLightLevel;
    Assert.True(lit > 0);
    world.ClientApi.World.BlockAccessor.ClearReceivedCalls();

    SetCold(furnace.Pool);
    furnace.SyncPool();
    world.AdvanceHours(GlowHold.Hours + 0.01);
    furnace.SyncPool();
    SetCold(((BlockEntityBlastFurnaceCold)twins[0].Twin).Pool);
    twins[1].Sync();

    Assert.Equal(0, clientWindow.GlowLightLevel);
    Assert.Equal(0, clientWindow.LitGlow);
    IBlockAccessor client = world.ClientApi.World.BlockAccessor;
    client
      .DidNotReceive()
      .RemoveBlockLight(Arg.Any<byte[]>(), Arg.Any<BlockPos>());
    client.DidNotReceive().ExchangeBlock(Arg.Any<int>(), Arg.Any<BlockPos>());
  }

  // Fails when the client window relights on its load re-read (mutant: the Side == Server test out of OnPoolChanged).
  [Fact]
  public void A_client_window_that_re_reads_its_pool_sends_no_relight() {
    var (world, furnace) = Rig(false);
    Light(furnace, false);
    Fill(furnace, 3, 0, false);
    BlockEntityHearthMetal window = Window(world, furnace.PoolCells[0]);
    ClientTwin[] twins = ClientTwin.Stand(world, furnace, window);
    twins[0].Sync();
    twins[1].Sync();
    var clientWindow = (BlockEntityHearthMetal)twins[1].Twin;
    Assert.True(clientWindow.GlowLightLevel > 0);
    SetCold(((BlockEntityBlastFurnaceCold)twins[0].Twin).Pool);
    IBlockAccessor client = world.ClientApi.World.BlockAccessor;
    client.ClearReceivedCalls();

    clientWindow.OnPoolChanged();

    Assert.Equal(0, clientWindow.LitGlow);
    client
      .DidNotReceive()
      .RemoveBlockLight(Arg.Any<byte[]>(), Arg.Any<BlockPos>());
    client.DidNotReceive().ExchangeBlock(Arg.Any<int>(), Arg.Any<BlockPos>());
  }

  // Fails when the furnace tells no window (mutant: the TellParts callback out, or the window's ReadFurnace override
  // out) or, with the furnace standing at once, the window's failed scan still holds the next (mutant: Rescan empty).
  [Theory]
  [InlineData(0, 0)]
  [InlineData(500, 60_000)]
  public void A_client_window_loaded_before_its_furnace_draws_once_the_furnace_stands(
    int settleMs,
    int laterMs
  ) {
    var (world, furnace) = Rig(false);
    Light(furnace, false);
    Fill(furnace, 3, 0, false);
    BlockEntityHearthMetal window = Window(world, furnace.PoolCells[0]);
    var clientWindow = (BlockEntityHearthMetal)
      ClientTwin.Stand(world, window)[0].Twin;
    // Apart: a callback due inside one step runs with the clock already at the step's end.
    world.AdvanceBlockEntityTime(settleMs);
    world.AdvanceBlockEntityTime(laterMs);
    Assert.Empty(clientWindow.Slabs);

    ClientTwin.Stand(world, furnace);
    world.AdvanceBlockEntityTime(500);

    Assert.Contains(clientWindow.Slabs, s => s.Layer == PoolLayer.LiquidIron);
  }

  // Fails when the iron line leaves out what has set: a furnace holding only set iron prints it whole, as set.
  [Fact]
  public void The_iron_line_counts_what_has_set() {
    var (_, furnace) = Rig(false, complete: true);
    int cells = furnace.PoolCells.Count;
    furnace.Pool.AddLiquid(PoolMaterial.Iron, 2 * cells * Band, 1600f);
    furnace.Pool.AddLiquid(PoolMaterial.Slag, cells * Band, 1500f);
    furnace.Pool.SetLayer(PoolMaterial.Iron);
    var iron = new System.Text.StringBuilder();
    var slag = new System.Text.StringBuilder();

    furnace.AppendMoltenMetalInfo(iron);
    furnace.AppendMoltenSlagInfo(slag);

    Assert.Contains("iiex:bf-info-hearthset", iron.ToString());
    Assert.Contains("iiex:bf-info-moltenslag", slag.ToString());
  }

  // Fails when a window stops printing the pool lines (metal and slag) beside the pool it draws.
  [Fact]
  public void A_pool_window_prints_the_pool_lines() {
    var (world, furnace) = Rig(false, complete: true);
    Fill(furnace, 4, 2, false);
    var window = Window(world, furnace.PoolCells[0]);
    var sb = new System.Text.StringBuilder();

    window.GetBlockInfo(null!, sb);

    Assert.Contains("iiex:bf-info-hearth", sb.ToString());
    Assert.Contains("iiex:bf-info-moltenslag", sb.ToString());
    Assert.DoesNotContain("furnacepart-nofurnace", sb.ToString());
  }

  #endregion

  // Fails when a broken window leaves its light (mutant: the GlowRelight.Clear call of
  // BlockEntityHearthMetal.OnBlockRemoved removed).
  [Fact]
  public void A_broken_lit_window_takes_its_light_out() {
    var (world, furnace) = Rig(false);
    int cells = furnace.PoolCells.Count;
    furnace.Pool.AddLiquid(PoolMaterial.Iron, cells * Band, 1650f);
    furnace.SyncPool();
    BlockEntityHearthMetal window = Window(world, furnace.PoolCells[0]);
    byte lit = window.LitGlow;
    Assert.True(lit > 0);
    world.Accessor.ClearReceivedCalls();

    window.OnBlockRemoved();

    GlowRelightTests.ReceivedRemoval(world.Accessor, lit, window.Pos);
    Assert.Equal(0, window.LitGlow);
  }

  [Fact]
  public void A_pasted_cupola_reads_its_outlets_again() {
    var (world, furnace) = Rig(cupola: true, complete: true);
    var tree = new TreeAttribute();
    furnace.ToTreeAttributes(tree);
    var tuyeres = Tuyeres(furnace);
    Assert.NotEmpty(tuyeres);
    furnace.OnBlockUnloaded();

    var copy = new BlockEntityCupolaFurnace {
      Pos = furnace.Pos.Copy(),
      Block = furnace.Block,
    };
    world.Place(copy.Pos, copy.Block, copy);
    world.Initialize(copy);
    copy.FromTreeAttributes(tree, world.World);
    world.FireBlockEntityTicks();

    Assert.Equal(tuyeres, Tuyeres(copy));
  }

  private static BlockPos[] Tuyeres(BlockEntityShaftFurnace furnace) =>
    [
      .. (IReadOnlyList<BlockPos>)
        ReflectionHelpers.GetField(furnace, "_tuyeres")!,
    ];
}
