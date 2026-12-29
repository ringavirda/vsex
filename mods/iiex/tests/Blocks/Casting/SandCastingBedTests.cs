using System.Collections.Generic;
using System.Linq;
using ExpandedLib;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Casting.BlockEntities;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the sand casting bed's mass-critical logic: harvest denomination and the internal flow edge.</summary>
public class SandCastingBedTests {
  private const string Iron = "game:ingot-iron";
  private const string Steel = "game:ingot-steel";

  #region Denomination (mass conservation)

  // Fails when the sow is denominated greedily with the furrows (270 + 195 u reads as 6 pigs and 15 chunks) or the
  // partial furrow is dropped: the sow is 10 chunks and 4 bits, a full furrow a pig, a partial one chunks and bits.
  [Theory]
  [InlineData(1620, 18, 10, 4)] // a full row: 18 pigs, the 270 u sow as 10 chunks and 4 bits
  [InlineData(465, 2, 11, 8)] // row 1 of the 7500 u tap: sow, 2 pigs, a 45 u furrow as a chunk and 4 bits
  [InlineData(270, 0, 10, 4)] // the sow alone
  [InlineData(100, 0, 4, 0)] // a half-filled sow: chunks only
  [InlineData(3, 0, 0, 0)] // sub-bit crumb: nothing collectable
  [InlineData(345, 1, 10, 4)] // sow and one furrow, exactly
  public void DenominateRow_fills_the_sow_then_the_furrows_in_order(
    int units,
    int pigs,
    int chunks,
    int bits
  ) {
    Assert.Equal(
      (pigs, chunks, bits),
      BlockEntitySandCastingBed.DenominateRow(units)
    );
  }

  // Values sit either side of a furrow and a chunk boundary.
  [Theory]
  [InlineData(0)]
  [InlineData(7)]
  [InlineData(269)]
  [InlineData(271)]
  [InlineData(344)] // one unit short of the first pig
  [InlineData(346)]
  [InlineData(452)]
  [InlineData(1619)]
  public void DenominateRow_never_creates_matter(int units) {
    (int pigs, int chunks, int bits) = BlockEntitySandCastingBed.DenominateRow(
      units
    );
    int recovered =
      pigs * ItemPig.PigUnits
      + chunks * ItemPig.ChunkUnits
      + bits * ItemPig.BitUnits;
    Assert.True(recovered <= units);
    Assert.True(units - recovered < 2 * ItemPig.BitUnits); // a sub-bit crumb from the sow and from one furrow
  }

  #endregion

  #region What a cell yields

  [Fact]
  public void Only_a_carved_mold_yields_a_casting() {
    // The yield depends only on whether a cavity was cut there, not on the metal.
    Assert.True(BlockEntitySandCastingBed.YieldsCasting(BedSlotState.Mold));
  }

  [Fact]
  public void A_runners_stranded_charge_is_scrap_however_good_the_metal_was() {
    // A runner is a conduit, not a cavity.
    Assert.False(BlockEntitySandCastingBed.YieldsCasting(BedSlotState.Runner));
  }

  [Fact]
  public void Uncarved_sand_casts_nothing_whatever_is_in_it() {
    // A charge in a slot that was never cut, or has been shaken out, comes back only as bits.
    Assert.False(BlockEntitySandCastingBed.YieldsCasting(BedSlotState.Sand));
  }

  // Fails when the pig-iron check in BuildHarvest is dropped and a copper mold shakes out pigs.
  [Fact]
  public void A_copper_mold_harvests_copper_bits_and_no_pig() {
    var w = NewWorld();
    w.RegisterItem("iiex:pig");
    w.RegisterItem("iiex:metalchunk-pigiron");
    w.RegisterItem("iiex:metalbit-pigiron");
    w.RegisterItem("game:metalbit-copper");
    var bed = new BlockEntitySandCastingBed { Api = w.Api };

    List<ItemStack> stacks = bed.BuildHarvest(
      400,
      BedSlotState.Mold,
      "game:ingot-copper",
      900f
    );

    Assert.NotEmpty(stacks);
    Assert.All(
      stacks,
      st => Assert.Equal("game:metalbit-copper", st.Collectible.Code.ToString())
    );
  }

  // Fails when every metal is routed through recovery and pig iron shakes out bits instead of pigs, or when the
  // sub-chunk remainder is paid as a code other than metalbit-pigiron.
  [Fact]
  public void A_pig_iron_mold_still_harvests_pigs() {
    var w = NewWorld();
    w.RegisterItem("iiex:pig");
    w.RegisterItem("iiex:metalchunk-pigiron");
    w.RegisterItem("iiex:metalbit-pigiron");
    w.RegisterItem("game:metalbit-iron");
    var bed = new BlockEntitySandCastingBed { Api = w.Api };

    List<ItemStack> stacks = bed.BuildHarvest(
      465,
      BedSlotState.Mold,
      BlockEntitySandCastingBed.PigIronCode,
      1200f
    );

    Assert.Equal(
      ["iiex:pig", "iiex:metalchunk-pigiron", "iiex:metalbit-pigiron"],
      stacks.Select(st => st.Collectible.Code.ToString())
    );
    Assert.Equal([2, 11, 8], stacks.Select(st => st.StackSize));
  }

  #endregion

  #region Feed

  private const string RowCell =
    "{ \"capacity\": 1620, \"drainFitting\": true }";

  [Fact]
  public void Feed_moves_one_flow_rate_from_the_fuller_cell_into_the_emptier() {
    var w = NewWorld();
    var main = Cell(w, "{ \"capacity\": 555 }", 300);
    var row = Cell(w, RowCell, 0);

    int moved = BlockEntitySandCastingBed.Feed(main, row, w.World);

    Assert.Equal(IndustryValues.MoltenFlowRate, moved);
    Assert.Equal(moved, row.CellAmount);
    Assert.Equal(300, main.CellAmount + row.CellAmount);
  }

  // Fails when Feed drops its unlike-metal guard: the steel row takes the iron.
  [Fact]
  public void Unlike_metals_do_not_mix_across_the_feed() {
    var w = NewWorld();
    var a = Cell(w, "{ \"capacity\": 555 }", 60, Iron);
    var b = Cell(w, RowCell, 20, Steel);

    Assert.Equal(0, BlockEntitySandCastingBed.Feed(a, b, w.World));

    Assert.Equal(60, a.CellAmount);
    Assert.Equal(20, b.CellAmount);
  }

  // Fails when a slag row drops the units past its last brick (mutant: no lumps for units % SlagBrickUnits), or
  // rounds a rest under one lump up to one.
  [Theory]
  [InlineData(1620, 21, 9)]
  [InlineData(465, 6, 3)]
  [InlineData(453, 6, 0)]
  public void A_slag_row_gives_its_rest_as_lumps(
    int units,
    int bricks,
    int lumps
  ) {
    var w = SlagWorld();
    w.RegisterItem("iiex:slagbrick");
    w.RegisterItem(SlagItemDefinitions.MoltenCode, 720f);
    var bed = new BlockEntitySandCastingBed { Api = w.Api };

    List<ItemStack> stacks = bed.BuildHarvest(
      units,
      BedSlotState.Mold,
      SlagItemDefinitions.MoltenCode,
      900f
    );

    Assert.Equal(
      bricks,
      stacks
        .Where(st => st.Collectible.Code.ToString() == "iiex:slagbrick")
        .Sum(st => st.StackSize)
    );
    Assert.Equal(
      lumps,
      stacks
        .Where(st => st.Collectible.Code.ToString() != "iiex:slagbrick")
        .Sum(st => st.StackSize)
    );
  }

  // Fails when BuildHarvest counts pigs from the metal under the slag: the part-filled row gives a pig.
  [Fact]
  public void A_pig_row_that_took_slag_gives_chunks_bits_and_lumps_and_no_pig() {
    var w = SlagWorld();
    var basin = Cell(w, "{ \"capacity\": 200 }", 200, Slag);
    var row = Cell(w, "{ \"capacity\": 100 }", 60, Pig);
    var bed = new BlockEntitySandCastingBed { Api = w.Api };

    while (BlockEntitySandCastingBed.Feed(basin, row, w.World) > 0) { }
    List<ItemStack> stacks = bed.BuildHarvest(
      row.CellAmount,
      BedSlotState.Mold,
      Pig,
      row.CellTemperature,
      row.SlagAmount
    );

    Assert.Equal(40, row.SlagAmount);
    Assert.Equal(160, basin.CellAmount);
    Assert.DoesNotContain(
      stacks,
      st => st.Collectible.Code.ToString() == "iiex:pig"
    );
    Assert.Equal(
      [
        ("iiex:metalchunk-pigiron", 2),
        ("iiex:metalbit-pigiron", 2),
        (SlagDrop, 8),
      ],
      stacks.Select(st => (st.Collectible.Code.ToString(), st.StackSize))
    );
    Assert.Equal(
      row.HeldAmount,
      2 * ItemPig.ChunkUnits + 2 * ItemPig.BitUnits + 8 * ItemPig.BitUnits
    );
  }

  // Fails when the row's full check counts only the metal: the row of iron under slag is named while it has no room.
  [Fact]
  public void A_row_full_of_iron_and_slag_keeps_its_pigs_and_the_next_empty_row_takes_the_slag() {
    var w = SlagWorld();
    var basin = Cell(w, "{ \"capacity\": 200 }", 200, Slag);
    var main = Cell(w, "{ \"capacity\": 100 }", 100, Pig);
    var empty = Cell(w, "{ \"capacity\": 100 }", 0, Pig);
    var mixed = Cell(w, "{ \"capacity\": 100 }", 60, Pig);
    mixed.RunIn(40, Slag, 1200f, w.World);
    var full = Cell(w, "{ \"capacity\": 100 }", 100, Pig);

    Assert.Equal(
      empty,
      BlockEntitySandCastingBed.NextRow(main, basin, [empty, mixed, full])
    );
    BlockEntitySandCastingBed.Feed(basin, empty, w.World);

    Assert.Equal(Slag, empty.CellMetalType);
    Assert.Equal(100, full.CellAmount);
    Assert.Equal(100, mixed.HeldAmount);
    Assert.Equal(200, basin.CellAmount + empty.HeldAmount);
  }

  // Fails when the main channel's full check counts only its metal: slag never fills the rest, or passes on at once.
  [Fact]
  public void A_part_filled_main_channel_fills_with_slag_and_then_passes_it_on() {
    var w = SlagWorld();
    var basin = Cell(w, "{ \"capacity\": 200 }", 200, Slag);
    var main = Cell(w, "{ \"capacity\": 100 }", 60, Pig);
    var row = Cell(w, RowCell, 0, Pig);

    Assert.Null(BlockEntitySandCastingBed.NextRow(main, basin, [row]));
    while (BlockEntitySandCastingBed.Feed(basin, main, w.World) > 0) { }

    Assert.Equal(60, main.CellAmount);
    Assert.Equal(40, main.SlagAmount);
    Assert.Equal(row, BlockEntitySandCastingBed.NextRow(main, basin, [row]));
    Assert.Equal(160, basin.CellAmount);
  }

  // Fails when the mix rule lets any metal through: copper behind a full iron channel is named a row to fill.
  [Fact]
  public void Copper_behind_iron_still_waits_in_the_basin() {
    var w = SlagWorld();
    w.RegisterItem("game:ingot-copper", 1080f);
    var basin = Cell(w, "{ \"capacity\": 200 }", 50, "game:ingot-copper");
    var main = Cell(w, "{ \"capacity\": 100 }", 100, Iron);
    var row = Cell(w, RowCell, 0, Iron);

    Assert.Null(BlockEntitySandCastingBed.NextRow(main, basin, [row]));
    Assert.Equal(0, BlockEntitySandCastingBed.Feed(basin, main, w.World));
    Assert.Equal(50, basin.CellAmount);
  }

  // Fails when FeedRows walks the rows nearest first: the 7500 u tap then fills rows 1 to 4 and leaves row 5 at 1020; it also fails when FeedRows draws from main, which then ends empty.
  [Fact]
  public void A_7500_unit_tap_fills_main_then_rows_5_to_2_and_part_of_row_1() {
    var w = NewWorld();
    var basin = Cell(w, "{ \"capacity\": 7500 }", 7500);
    var main = Cell(w, "{ \"capacity\": 555 }", 0);
    BEBehaviorMoltenCell[] rows =
    [
      .. Enumerable
        .Range(0, SandBedLayout.Rows)
        .Select(_ => Cell(w, RowCell, 0)),
    ];

    for (int tick = 0; tick < 1000; tick++) {
      BlockEntitySandCastingBed.Feed(basin, main, w.World);
      BlockEntitySandCastingBed.FeedRows(main, basin, rows, w.World);
    }

    Assert.Equal(0, basin.CellAmount);
    Assert.Equal(555, main.CellAmount);
    Assert.Equal([465, 1620, 1620, 1620, 1620], rows.Select(r => r.CellAmount));
  }

  // Fails when FeedRows hands metal to the nearest carved row: row 1 takes it while row 3 stays empty.
  [Fact]
  public void The_farthest_carved_row_takes_the_metal_and_an_uncarved_one_is_shut_off() {
    var w = NewWorld();
    var basin = Cell(w, "{ \"capacity\": 200 }", 200);
    var main = Cell(w, "{ \"capacity\": 555 }", 555);
    var row1 = Cell(w, RowCell, 0);
    var row3 = Cell(w, RowCell, 0);

    BlockEntitySandCastingBed.FeedRows(
      main,
      basin,
      [row1, null, row3, null, null],
      w.World
    );

    Assert.Equal(IndustryValues.MoltenFlowRate, row3.CellAmount);
    Assert.Equal(0, row1.CellAmount);
    Assert.Equal(555, main.CellAmount);
  }

  // Fails when FeedRows drops its full-main guard: a main channel still filling hands metal to a row.
  [Fact]
  public void A_main_channel_below_its_charge_passes_nothing_to_the_rows() {
    var w = NewWorld();
    var basin = Cell(w, "{ \"capacity\": 200 }", 200);
    var main = Cell(w, "{ \"capacity\": 555 }", 554);
    var row = Cell(w, RowCell, 0);

    BlockEntitySandCastingBed.FeedRows(main, basin, [row], w.World);

    Assert.Equal(0, row.CellAmount);
    Assert.Equal(200, basin.CellAmount);
  }

  // Fails when NextRow drops its solidified guard: a set basin and channel still name an open row that never fills.
  [Fact]
  public void A_set_basin_and_channel_name_no_row_to_fill() {
    var w = NewWorld();
    var basin = Cell(w, "{ \"capacity\": 200 }", 200, temperature: 20f);
    var main = Cell(w, "{ \"capacity\": 555 }", 555, temperature: 20f);
    var row = Cell(w, RowCell, 0);
    basin.UpdateThermal(w.World);
    main.UpdateThermal(w.World);
    Assert.True(basin.Solidified);
    Assert.True(main.Solidified);

    Assert.Null(BlockEntitySandCastingBed.NextRow(main, basin, [row]));
  }

  // Fails when FeedRows drops the heat step: the 8 C a tick the runner loses sets it under pig iron's 1150 C
  // before row 1 is full and the rest of the pour stays in the basin.
  [Fact]
  public void A_bed_fed_at_1450_C_fills_all_five_rows_while_the_runner_cools_each_tick() {
    var w = PigWorld();
    var basin = Cell(w, "{ \"capacity\": 20000 }", 0, Pig, 1450f);
    var main = Cell(w, "{ \"capacity\": 555 }", 0, Pig, 1450f);
    BEBehaviorMoltenCell[] rows =
    [
      .. Enumerable
        .Range(0, SandBedLayout.Rows)
        .Select(_ => Cell(w, RowCell, 0, Pig, 1450f)),
    ];

    for (int tick = 0; tick < 3000; tick++) {
      basin.PushMetalRaw(100, Pig, 1450f, w.World);
      BlockEntitySandCastingBed.Feed(basin, main, w.World);
      BlockEntitySandCastingBed.FeedRows(main, basin, rows, w.World);
      CoolRunner(w, main, 8f);
      if (rows.All(r => r.CellAmount >= SandBedLayout.RowCapacity))
        break;
    }

    Assert.False(main.Solidified);
    Assert.All(
      rows,
      r => Assert.Equal(SandBedLayout.RowCapacity, r.CellAmount)
    );
  }

  // Fails when FeedRows drops the heat step: the runner stays at its fill temperature.
  [Fact]
  public void Metal_passing_to_a_row_heats_the_runner_to_the_basins_temperature() {
    var w = PigWorld();
    var basin = Cell(w, "{ \"capacity\": 200 }", 200, Pig, 1450f);
    var main = Cell(w, "{ \"capacity\": 555 }", 555, Pig, 1300f);
    var row = Cell(w, RowCell, 0, Pig, 1450f);

    BlockEntitySandCastingBed.FeedRows(main, basin, [row], w.World);

    Assert.True(row.CellAmount > 0);
    Assert.Equal(1450f, main.CellTemperature, 1f);
  }

  // Fails when FeedRows heats a runner that has already set: it passes nothing and its latch stays.
  [Fact]
  public void A_runner_set_before_the_pour_reached_it_stays_set() {
    var w = PigWorld();
    var basin = Cell(w, "{ \"capacity\": 200 }", 200, Pig, 1450f);
    var main = Cell(w, "{ \"capacity\": 555 }", 555, Pig, 900f);
    var row = Cell(w, RowCell, 0, Pig, 1450f);
    main.UpdateThermal(w.World);
    Assert.True(main.Solidified);

    BlockEntitySandCastingBed.FeedRows(main, basin, [row], w.World);

    Assert.Equal(0, row.CellAmount);
    Assert.True(main.Solidified);
    Assert.Equal(900f, main.CellTemperature, 1f);
  }

  // Fails when SlotState reads the thermal class before the latch: a set runner at 1000 C reads liquid.
  [Fact]
  public void A_latched_cell_never_reads_liquid_at_1000_C() {
    var w = PigWorld();
    var main = Cell(w, "{ \"capacity\": 555 }", 555, Pig, 1000f);
    main.UpdateThermal(w.World);
    Assert.True(main.Solidified);
    Assert.Equal(MoltenState.Liquid, main.CellState);

    Assert.NotEqual(
      MoltenState.Liquid,
      BlockEntitySandCastingBed.SlotState(main)
    );
  }

  #endregion

  #region Fixture

  private static TestWorld NewWorld() {
    var w = new TestWorld();
    w.RegisterItem(Iron, 1500f);
    w.RegisterItem(Steel, 1500f);
    return w;
  }

  private const string Pig = BlockEntitySandCastingBed.PigIronCode;

  private static string Slag => MetalRegistry.MoltenItemOf("slag").ToString();

  private static string SlagDrop =>
    MetalRegistry.SolidDropOf(MetalRegistry.MoltenItemOf("slag")).ToString();

  private static TestWorld SlagWorld() {
    TestWorld w = PigWorld();
    w.RegisterItem(Slag, 720f);
    w.RegisterItem(SlagDrop);
    w.RegisterItem("iiex:metalchunk-pigiron");
    w.RegisterItem("iiex:metalbit-pigiron");
    return w;
  }

  private static TestWorld PigWorld() {
    TestWorld w = NewWorld();
    w.RegisterItem(Pig, 1150f);
    return w;
  }

  // Stands in for sand contact: the cell's metal drops by degrees unless it has already set.
  private static void CoolRunner(
    TestWorld w,
    BEBehaviorMoltenCell cell,
    float degrees
  ) {
    if (cell.Solidified)
      return;
    int amount = cell.CellAmount;
    float temperature = cell.CellTemperature - degrees;
    cell.ClearContents();
    cell.PushMetalRaw(amount, Pig, temperature, w.World);
    cell.UpdateThermal(w.World);
  }

  private static BEBehaviorMoltenCell Cell(
    TestWorld world,
    string props,
    int amount,
    string metal = Iron,
    float temperature = 1500f
  ) {
    var filler = TestBlocks.Configure(
      new BlockStructureFiller(),
      "exlib:structurefiller",
      70
    );
    var be = new BlockEntityStructureFiller();
    world.Place(new BlockPos(0, 0, 0), filler, be);
    world.Attach(be);
    var cell = new BEBehaviorMoltenCell(be);
    be.Behaviors.Add(cell);
    cell.ConfigureFromFiller(null, null, new JsonObject(JToken.Parse(props)));
    if (amount > 0)
      cell.PushMetalRaw(amount, metal, temperature, world.World);
    return cell;
  }

  #endregion
}
