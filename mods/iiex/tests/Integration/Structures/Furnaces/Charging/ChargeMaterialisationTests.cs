using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>Materialisation: the furnace matches the world to its columns by placing and removing
/// <c>iiex:furnace-chargepile</c>. A column's floor is its own, not the shaft box's.</summary>
public class ChargeMaterialisationTests {
  #region Harness

  private const string Coke = "game:coke";
  private static readonly BlockPos Anchor = new(0, 16, 0);
  private static readonly BurdenMix Fluxed = new(70f, 10f, 20f);

  /// <summary>One ore block of charge: 16 bands x <c>ChargeItemsPerBand</c> = 32 items.</summary>
  private static int PerBlock =>
    ChargeColumn.BandsPerBlock * IiexValues.ChargeItemsPerBand;

  /// <summary>A standing cold blast furnace whose world knows the charge-pile block and its entity class.</summary>
  private static (BlockEntityBlastFurnaceCold Core, StructureRig Rig) Cold(
    string side = "north"
  ) => Stood(BlockColdBlastHearth.Definitions("iiex").Single(), side);

  /// <summary>The same, wearing <paramref name="def"/>, not the shipped drawing.</summary>
  private static (BlockEntityBlastFurnaceCold Core, StructureRig Rig) Stood(
    ExBlockDef def,
    string side = "north"
  ) {
    var be = new BlockEntityBlastFurnaceCold();
    StructureRig rig = Stand(
      be,
      def,
      Anchor,
      "iiex:furnace-coldblasthearth",
      side
    );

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

    return (be, rig);
  }

  private static void Sync(BlockEntityFurnaceCore be) =>
    ReflectionHelpers.Invoke(be, "SyncChargeBlocks");

  /// <summary>Every world cell of <paramref name="be"/>'s footprint that currently holds a charge pile,
  /// as structure-local offsets.</summary>
  private static List<Vec3i> PlacedCells(
    BlockEntityFurnaceCore be,
    StructureRig rig
  ) =>
    [
      .. be
        .ChargeableCells.Where(c =>
          rig.World.Accessor.GetBlock(c)?.Code?.ToShortString()
          == BlockChargePile.PileCode.ToShortString()
        )
        .Select(be.LocalOf)
        .OrderBy(l => l.X)
        .ThenBy(l => l.Z)
        .ThenBy(l => l.Y),
    ];

  private static void Charge(
    BlockEntityFurnaceCore be,
    int x,
    int z,
    int units
  ) => be.ChargeColumnAt(x, z)!.Push(Coke, units, 20f, Fluxed);

  #endregion

  #region Height follows the column

  [Fact]
  public void An_empty_furnace_places_nothing() {
    (BlockEntityBlastFurnaceCold be, StructureRig rig) = Cold();

    Sync(be);

    Assert.Empty(PlacedCells(be, rig));
  }

  [Theory]
  [InlineData(1, 1)]
  [InlineData(31, 1)]
  [InlineData(32, 1)]
  [InlineData(33, 2)]
  [InlineData(64, 2)]
  [InlineData(65, 3)]
  public void A_columns_block_count_is_its_units_rounded_up_to_a_block(
    int units,
    int blocks
  ) {
    // 32 items per ore block: 16 bands x 2 items. A part-filled block still draws as a whole block.
    (BlockEntityBlastFurnaceCold be, StructureRig rig) = Cold();
    Assert.Equal(32, PerBlock);

    Charge(be, 0, 0, units);
    Sync(be);

    Assert.Equal(blocks, PlacedCells(be, rig).Count);
  }

  [Theory]
  [InlineData(16, 1)]
  [InlineData(17, 2)]
  [InlineData(32, 2)]
  public void A_fuel_column_fills_a_block_at_sixteen_items(
    int items,
    int blocks
  ) {
    (BlockEntityBlastFurnaceCold be, StructureRig rig) = Cold();
    rig.World.RegisterItem("game:charcoal");
    var charcoal = new ItemStack(
      rig.World.World.GetItem(new AssetLocation("game:charcoal"))!
    );
    int perItem = be.ChargeUnitsOf(charcoal);
    Assert.Equal(2, perItem);

    be.ChargeColumnAt(0, 0)!
      .Push("game:charcoal", items * perItem, 20f, default);
    Sync(be);

    Assert.Equal(blocks, PlacedCells(be, rig).Count);
  }

  [Fact]
  public void Blocks_stack_upward_from_the_bottom_with_no_gaps() {
    (BlockEntityBlastFurnaceCold be, StructureRig rig) = Cold();

    Charge(be, 0, 0, 2 * PerBlock);
    Sync(be);

    List<Vec3i> placed = PlacedCells(be, rig);
    Assert.Equal(2, placed.Count);
    Assert.Equal(placed[0].Y + 1, placed[1].Y);
  }

  [Fact]
  public void Draining_a_column_removes_every_block_it_had() {
    (BlockEntityBlastFurnaceCold be, StructureRig rig) = Cold();

    Charge(be, 0, 0, 3 * PerBlock);
    Sync(be);
    Assert.Equal(3, PlacedCells(be, rig).Count);

    be.ChargeColumnAt(0, 0)!.Take(3 * PerBlock);
    Sync(be);

    Assert.Empty(PlacedCells(be, rig));
  }

  [Fact]
  public void Syncing_twice_changes_nothing() {
    // Sync is idempotent: every caller syncs unconditionally, not tracking what it last placed.
    (BlockEntityBlastFurnaceCold be, StructureRig rig) = Cold();

    Charge(be, 0, 0, PerBlock + 5);
    Sync(be);
    List<Vec3i> first = PlacedCells(be, rig);
    BlockEntity? entity = rig.World.Accessor.GetBlockEntity(
      be.ChargeableCells.First(c => be.LocalOf(c).Equals(first[0]))
    );

    Sync(be);

    Assert.Equal(first, PlacedCells(be, rig));
    // The same entity object, not merely an equal cell set: a re-spawn loses any state a pile held and
    // resets the snapshot the client draws from.
    Assert.Same(
      entity,
      rig.World.Accessor.GetBlockEntity(
        be.ChargeableCells.First(c => be.LocalOf(c).Equals(first[0]))
      )
    );
  }

  [Fact]
  public void Every_column_materialises_independently() {
    (BlockEntityBlastFurnaceCold be, StructureRig rig) = Cold();

    Charge(be, 0, 0, PerBlock);
    Charge(be, 1, 1, 2 * PerBlock);
    Sync(be);

    List<Vec3i> placed = PlacedCells(be, rig);
    Assert.Equal(1, placed.Count(l => l.X == 0 && l.Z == 0));
    Assert.Equal(2, placed.Count(l => l.X == 1 && l.Z == 1));
    Assert.Equal(3, placed.Count);
  }

  #endregion

  #region The uneven floor

  /// <summary>The rig's stepped two-column shaft.</summary>
  private static (BlockEntityBlastFurnaceCold Core, StructureRig Rig) Stepped(
    string side = "north"
  ) => Stood(SteppedShaftDef(), side);

  [Fact]
  public void A_column_fills_from_its_own_floor_not_the_shaft_boxs() {
    (BlockEntityBlastFurnaceCold be, StructureRig rig) = Stepped();

    // The premise, asserted, not assumed: a flattened layout makes the rest of this test vacuous.
    Assert.Equal(1, ReadFloor(be, 0, 0));
    Assert.Equal(2, ReadFloor(be, 0, 1));

    Charge(be, 0, 1, 1);
    Sync(be);

    // The box floor is brick under this column; only the column's own floor is chargeable.
    Vec3i only = Assert.Single(PlacedCells(be, rig));
    Assert.Equal(new Vec3i(0, 2, 1), only);
  }

  [Fact]
  public void The_first_block_of_every_column_draws_the_bottom_of_that_column() {
    // `BlocksTall` counts from the column's own base; the render window must match it.
    (BlockEntityBlastFurnaceCold be, StructureRig rig) = Stepped();

    Charge(be, 0, 0, 1);
    Charge(be, 0, 1, 1);
    Sync(be);

    Assert.Equal(2, PlacedCells(be, rig).Count);
    foreach (Vec3i local in PlacedCells(be, rig)) {
      BlockPos world = be.ChargeableCells.First(c =>
        be.LocalOf(c).Equals(local)
      );
      Assert.NotNull(be.ChargeColumnAt(world, out int index));
      Assert.Equal(0, index);
    }
  }

  [Fact]
  public void A_cell_below_a_columns_floor_belongs_to_no_block_of_it() {
    // The brick course under the stepped column is not part of the column at all, even at a level
    // its neighbour charges.
    (BlockEntityBlastFurnaceCold be, _) = Stepped();

    // Found by walking down from a cell of that column: the local-to-world map turns with the facing.
    BlockPos floorCell = be.ChargeableCells.First(c =>
      be.LocalOf(c).Equals(new Vec3i(0, 2, 1))
    );
    BlockPos below = floorCell.DownCopy();

    Assert.Null(be.ChargeColumnAt(below, out int index));
    Assert.Equal(-1, index);
  }

  [Fact]
  public void The_cold_shaft_stands_on_two_floors_and_the_cupolas_on_one() {
    // The cold stack's centre row stands on the crucible floor, two blocks below its other six columns; the cupola's
    // single column stands on its well's floor.
    (BlockEntityBlastFurnaceCold cold, _) = Cold();
    Assert.Equal(9, cold.ShaftColumns.Count);
    foreach (var (x, z) in cold.ShaftColumns.Keys)
      Assert.Equal(z == 0 ? 1 : 3, ReadFloor(cold, x, z));

    var cupola = new BlockEntityCupolaFurnace();
    Stand(
      cupola,
      BlockCupolaHearth.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-cupolahearth",
      "north"
    );
    foreach (var (x, z) in cupola.ShaftColumns.Keys)
      Assert.Equal(1, ReadFloor(cupola, x, z));
  }

  private static int ReadFloor(BlockEntityFurnaceCore be, int x, int z) =>
    (int)ReflectionHelpers.Invoke(be, "ColumnFloorY", x, z)!;

  #endregion

  #region A hole in the column

  /// <summary>A single-column shaft with a cell missing from the middle: chargeable at y=1, y=2 and y=4, brick at y=3.</summary>
  private static ExBlockDef HoleyDef() =>
    ExBlockDef
      .Create("iiex", "furnace")
      .MultiblockLayout(s =>
        s.Origin(0, 0)
          .Legend('C', "iiex:furnace-coldblasthearth-*")
          .Legend('#', "game:refractorybricks-good-tier*")
          .Legend('c', ShaftGlyph)
          .Role('c', FurnaceCellRoles.Chargeable)
          .Layer(0, "C")
          .Layer(1, "c")
          .Layer(2, "c")
          .Layer(3, "#")
          .Layer(4, "c")
      );

  [Fact]
  public void A_column_with_a_hole_stacks_around_it_rather_than_stopping_at_it() {
    (BlockEntityBlastFurnaceCold be, StructureRig rig) = Stood(HoleyDef());

    // The premise: three chargeable cells, and the third is two levels above the second.
    Assert.Equal(
      [1, 2, 4],
      be.ChargeableCells.Select(c => be.LocalOf(c).Y).OrderBy(y => y)
    );

    Charge(be, 0, 0, 3 * PerBlock);
    Sync(be);

    Assert.Equal(
      [new Vec3i(0, 1, 0), new Vec3i(0, 2, 0), new Vec3i(0, 4, 0)],
      PlacedCells(be, rig)
    );
  }

  [Fact]
  public void A_blocks_index_is_its_position_in_the_column_not_its_height_above_the_floor() {
    // Placement fills the cell list from index 0: the pile at y=4 is the column's third block, not its fourth.
    (BlockEntityBlastFurnaceCold be, _) = Stood(HoleyDef());

    foreach ((int y, int expected) in new[] { (1, 0), (2, 1), (4, 2) }) {
      BlockPos cell = be.ChargeableCells.First(c => be.LocalOf(c).Y == y);
      Assert.NotNull(be.ChargeColumnAt(cell, out int index));
      Assert.Equal(expected, index);
    }
  }

  [Fact]
  public void A_shaft_has_a_column_for_every_chargeable_footprint_and_no_others() {
    // Columns are minted per chargeable footprint, not per (x,z) of the shaft bounding box. The shipped
    // shafts are solid rectangles; the L-shaped fixture is what distinguishes the two.
    (BlockEntityBlastFurnaceCold be, _) = Stood(LShapedDef());

    var footprints = be
      .ChargeableCells.Select(c => (be.LocalOf(c).X, be.LocalOf(c).Z))
      .ToHashSet();

    Assert.Equal(3, footprints.Count);
    Assert.Equal(
      footprints.OrderBy(f => f.Item1).ThenBy(f => f.Item2),
      be.ShaftColumns.Keys.OrderBy(k => k.X).ThenBy(k => k.Z)
    );
    // The hole in the L sits inside the box, not outside it; the case is not vacuous.
    Assert.DoesNotContain((1, 1), footprints);
    Assert.Null(be.ChargeColumnAt(1, 1));
  }

  /// <summary>An L in plan: three of the box's four footprints are chargeable, the fourth is brick.</summary>
  private static ExBlockDef LShapedDef() =>
    ExBlockDef
      .Create("iiex", "furnace")
      .MultiblockLayout(s =>
        s.Origin(0, 0)
          .Legend('C', "iiex:furnace-coldblasthearth-*")
          .Legend('#', "game:refractorybricks-good-tier*")
          .Legend('c', ShaftGlyph)
          .Role('c', FurnaceCellRoles.Chargeable)
          .Layer(0, "C #")
          .Layer(
            1,
            """
            c c
            c #
            """
          )
      );

  #endregion

  #region Cells the furnace does not own

  /// <summary>An occupant block the furnace does not own; placement must skip it, not overwrite it.</summary>
  private const string Foreign = "game:coalpile";

  private static void PlaceForeign(StructureRig rig, BlockPos pos) {
    Block block = TestBlocks.Configure(new Block(), Foreign, 951);
    rig.World.Register(block);
    rig.World.Accessor.SetBlock(block.BlockId, pos);
  }

  // Compared in full, not through ToShortString, which drops the `game:` this code carries.
  private static bool HoldsForeign(StructureRig rig, BlockPos pos) =>
    rig.World.Accessor.GetBlock(pos)?.Code?.ToString() == Foreign;

  [Fact]
  public void A_cell_holding_someone_elses_block_is_skipped_not_overwritten() {
    (BlockEntityBlastFurnaceCold be, StructureRig rig) = Cold();

    // The middle column's own floor, the crucible's cell: the lowest cell the walk writes to.
    BlockPos floor = be.ChargeableCells.First(c =>
      be.LocalOf(c).Equals(new Vec3i(0, 1, 0))
    );
    PlaceForeign(rig, floor);

    Charge(be, 0, 0, 2 * PerBlock);
    Sync(be);

    Assert.True(HoldsForeign(rig, floor), "the coal pile was overwritten");
    // The column draws the one block it can, above the obstruction, not none at all.
    Assert.Equal([new Vec3i(0, 2, 0)], PlacedCells(be, rig));
  }

  [Fact]
  public void An_obstructed_column_still_holds_all_of_its_units() {
    // Drawing short does not lose charge; the units stay in the column, what the hopper readout reports
    // and what descent consumes.
    (BlockEntityBlastFurnaceCold be, StructureRig rig) = Cold();

    PlaceForeign(
      rig,
      be.ChargeableCells.First(c => be.LocalOf(c).Equals(new Vec3i(0, 1, 0)))
    );
    Charge(be, 0, 0, 2 * PerBlock);
    Sync(be);

    Assert.Equal(2 * PerBlock, be.ChargeColumnAt(0, 0)!.TotalUnits);
    Assert.Equal(2 * PerBlock, be.ShaftChargeUnits);
  }

  [Fact]
  public void Clearing_the_obstruction_lets_the_column_heal_itself() {
    // Nothing records that a cell was skipped: the heal falls out of reconciling the world to the columns.
    (BlockEntityBlastFurnaceCold be, StructureRig rig) = Cold();

    BlockPos floor = be.ChargeableCells.First(c =>
      be.LocalOf(c).Equals(new Vec3i(0, 1, 0))
    );
    PlaceForeign(rig, floor);
    Charge(be, 0, 0, 2 * PerBlock);
    Sync(be);
    Assert.Single(PlacedCells(be, rig));

    rig.World.Accessor.SetBlock(0, floor);
    Sync(be);

    Assert.Equal(
      [new Vec3i(0, 1, 0), new Vec3i(0, 2, 0)],
      PlacedCells(be, rig)
    );
  }

  #endregion

  #region Redraw

  [Fact]
  public void A_surviving_pile_is_told_its_column_moved() {
    // `OnColumnChanged` is the only route that republishes the snapshot the tesselation thread reads.
    (BlockEntityBlastFurnaceCold be, StructureRig rig) = Cold();

    Charge(be, 0, 0, IiexValues.ChargeItemsPerBand);
    Sync(be);

    BlockPos cell = be.ChargeableCells.First(c =>
      rig.World.Accessor.GetBlockEntity(c) is BlockEntityChargePile
    );
    var pile = (BlockEntityChargePile)rig.World.Accessor.GetBlockEntity(cell)!;
    Assert.Single(pile.RenderSlabs);

    // A band of burden on top of the band of coke: still one block tall; only the stripes change.
    be.ChargeColumnAt(0, 0)!
      .Push("iiex:burden", IiexValues.ChargeItemsPerBand, 20f, Fluxed);
    Sync(be);

    Assert.Single(PlacedCells(be, rig));
    Assert.Equal(2, pile.RenderSlabs.Count);
  }

  [Fact]
  public void A_pile_the_furnace_removed_leaves_no_block_entity_behind() {
    (BlockEntityBlastFurnaceCold be, StructureRig rig) = Cold();

    Charge(be, 0, 0, PerBlock);
    Sync(be);
    BlockPos cell = be.ChargeableCells.First(c =>
      rig.World.Accessor.GetBlockEntity(c) is BlockEntityChargePile
    );

    be.ChargeColumnAt(0, 0)!.Take(PerBlock);
    Sync(be);

    Assert.Null(rig.World.Accessor.GetBlockEntity(cell));
    Assert.Null(rig.World.Accessor.GetBlock(cell)?.EntityClass);
  }

  #endregion
}
