using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.BeddingFloor;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Firebox;
using IronIndustryExpanded.Structures.Furnaces.Heating;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The furnace's ownership of its charge: one <see cref="ChargeColumn"/> per <c>(x, z)</c> of the shaft
/// box, keyed structure-local, persisted per column, and switched off entirely on a reverberatory hearth.
/// </summary>
public class ShaftColumnsTests {
  #region Harness

  private const string Coke = "game:coke";
  private const string Burden = "iiex:burden";
  private const string Charcoal = "game:charcoal";

  /// <summary>U+2212 MINUS SIGN, as sv-SE, fi-FI and lt-LT format a negative number.</summary>
  private const string MinusSign = "\u2212";

  private static readonly BurdenMix Fluxed = new(70f, 10f, 20f);
  private static readonly BurdenMix Lean = new(60f, 20f, 20f);

  private static readonly BlockPos Anchor = new(0, 16, 0);

  /// <summary>The nine columns of the shipped blast-furnace shaft, in <see cref="Keys"/> order.</summary>
  private static readonly (int X, int Z)[] BlastFurnaceColumns =
  [
    (-1, -1),
    (-1, 0),
    (-1, 1),
    (0, -1),
    (0, 0),
    (0, 1),
    (1, -1),
    (1, 0),
    (1, 1),
  ];

  /// <summary>The 3x2 asymmetric column set.</summary>
  private static readonly (int X, int Z)[] AsymmetricColumns =
  [
    (-1, 0),
    (-1, 1),
    (0, 0),
    (0, 1),
    (1, 0),
    (1, 1),
  ];

  /// <summary>A furnace whose shaft box is 3 cells on x, 2 on z, and off-centre on z.</summary>
  private static ExBlockDef AsymmetricDef() =>
    ShaftBoxDef(new Vec3i(-1, 1, 0), new Vec3i(1, 5, 1));

  /// <summary>Registers the charge codes, which a load drops when its world holds no such item.</summary>
  private static void RegisterCharge(TestWorld world) {
    foreach (string code in new[] { Coke, Burden, Charcoal })
      world.RegisterItem(code);
  }

  private static BlockEntityBlastFurnaceCold Cold(string side = "north") {
    var be = new BlockEntityBlastFurnaceCold { Pos = Anchor.Copy() };
    RegisterCharge(
      OrientWithLayout(
        be,
        BlockColdBlastHearth.Definitions("iiex").Single(),
        $"iiex:furnace-coldblasthearth-{side}",
        side
      )
    );
    return be;
  }

  private static BlockEntityCupolaFurnace Cupola(string side = "north") {
    var be = new BlockEntityCupolaFurnace { Pos = Anchor.Copy() };
    OrientWithLayout(
      be,
      BlockCupolaHearth.Definitions("iiex").Single(),
      $"iiex:furnace-cupolahearth-{side}",
      side
    );
    return be;
  }

  private static BlockEntityPuddlingFurnace Puddling() {
    var be = new BlockEntityPuddlingFurnace { Pos = Anchor.Copy() };
    OrientWithLayout(
      be,
      BlockPuddlingHearth.Definitions("iiex").Single(),
      "iiex:furnace-puddlinghearth-n",
      "north"
    );
    return be;
  }

  private static BlockEntityHeatingFurnace Heating() {
    var be = new BlockEntityHeatingFurnace { Pos = Anchor.Copy() };
    OrientWithLayout(
      be,
      BlockHeatingFurnaceCore.Definitions("iiex").Single(),
      "iiex:furnace-heatingcore-tier1-n",
      "north"
    );
    return be;
  }

  private static BlockEntityBlastFurnaceCold Asymmetric(string side = "north") {
    var be = new BlockEntityBlastFurnaceCold { Pos = Anchor.Copy() };
    RegisterCharge(
      OrientWithLayout(
        be,
        AsymmetricDef(),
        $"iiex:furnace-coldblasthearth-{side}",
        side
      )
    );
    return be;
  }

  private static (int X, int Z)[] Keys(BlockEntityFurnaceCore be) =>
    be.ShaftColumns.Keys.OrderBy(k => k.X).ThenBy(k => k.Z).ToArray();

  private static string[] TreeKeys(BlockEntity be) {
    var tree = new TreeAttribute();
    be.ToTreeAttributes(tree);
    return tree.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray();
  }

  /// <summary>The save key the furnace writes per column.</summary>
  private static string ColumnKeyOf((int X, int Z) column) =>
    string.Create(
      CultureInfo.InvariantCulture,
      $"chargeCol_{column.X}_{column.Z}"
    );

  private static string[] ColumnKeysOf(BlockEntityFurnaceCore be) =>
    be
      .ShaftColumns.Keys.Select(ColumnKeyOf)
      .OrderBy(k => k, StringComparer.Ordinal)
      .ToArray();

  /// <summary>Runs <paramref name="body"/> with <paramref name="culture"/> installed on the calling
  /// thread, restoring the previous culture afterward.</summary>
  private static void InCulture(CultureInfo culture, Action body) {
    CultureInfo previous = CultureInfo.CurrentCulture;
    CultureInfo.CurrentCulture = culture;
    try {
      body();
    } finally {
      CultureInfo.CurrentCulture = previous;
    }
  }

  /// <summary>A culture that formats a negative sign as U+2212 MINUS SIGN, not ASCII hyphen.</summary>
  private static CultureInfo Hostile() {
    var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
    var numbers = (NumberFormatInfo)culture.NumberFormat.Clone();
    numbers.NegativeSign = MinusSign;
    culture.NumberFormat = numbers;
    return culture;
  }

  /// <summary>The tree round-tripped through binary attribute serialization.</summary>
  private static TreeAttribute Serialized(TreeAttribute tree) {
    var read = new TreeAttribute();
    read.FromBytes(tree.ToBytes());
    return read;
  }

  private static TreeAttribute Saved(BlockEntityFurnaceCore be) {
    var tree = new TreeAttribute();
    be.ToTreeAttributes(tree);
    return Serialized(tree);
  }

  #endregion

  #region Geometry

  [Fact]
  public void The_cold_furnace_owns_one_column_per_cell_of_its_shaft() {
    BlockEntityBlastFurnaceCold be = Cold();

    Assert.Equal(BlastFurnaceColumns, Keys(be));
  }

  /// <summary>Pins the shaft box the hot blast furnace inherits from the shared core defaults.</summary>
  [Fact]
  public void The_shaft_box_the_hot_furnace_inherits_is_the_core_default_nine() {
    BlockEntityBlastFurnaceCold be = Cold();

    Assert.Equal((new Vec3i(-1, 1, -1), new Vec3i(1, 8, 1)), ShaftBoxOf(be));
    Assert.Equal(9, be.ShaftColumns.Count);
  }

  private static int FloorOf(BlockEntityFurnaceCore be, (int X, int Z) key) =>
    (int)ReflectionHelpers.Invoke(be, "ColumnFloorY", key.X, key.Z)!;

  [Fact]
  public void Hearth_columns_level_with_the_bosh_columns() {
    BlockEntityBlastFurnaceCold be = Cold();
    (int X, int Z) low = BlastFurnaceColumns
      .OrderBy(k => FloorOf(be, k))
      .First();
    (int X, int Z) high = BlastFurnaceColumns
      .OrderBy(k => FloorOf(be, k))
      .Last();
    int rise = FloorOf(be, high) - FloorOf(be, low);
    Assert.True(rise > 0, "the cold furnace has columns on one floor only");
    int perBlock = be.ChargeUnitsPerBlock;
    HashSet<(int X, int Z)> pair = [low, high];

    be.ChargeColumnAt(low.X, low.Z)!
      .Push(Burden, rise * perBlock - perBlock / 2, 20f, default);
    Assert.Same(
      be.ChargeColumnAt(low.X, low.Z),
      be.NextChargeColumn(Burden, pair, out _)
    );

    be.ChargeColumnAt(low.X, low.Z)!.Push(Burden, perBlock, 20f, default);
    Assert.Same(
      be.ChargeColumnAt(high.X, high.Z),
      be.NextChargeColumn(Burden, pair, out _)
    );
  }

  [Fact]
  public void Equal_surfaces_break_ties_on_x_then_z() {
    BlockEntityBlastFurnaceCold be = Cold();
    HashSet<(int X, int Z)> pair = [(0, -1), (-1, 1)];
    Assert.Equal(FloorOf(be, (0, -1)), FloorOf(be, (-1, 1)));

    Assert.Same(
      be.ChargeColumnAt(-1, 1),
      be.NextChargeColumn(Burden, pair, out _)
    );
  }

  [Fact]
  public void The_cupola_shaft_is_a_single_column() {
    Assert.Equal(new (int X, int Z)[] { (0, 0) }, Keys(Cupola()));
  }

  [Fact]
  public void Every_column_is_its_own_charge_stack() {
    BlockEntityBlastFurnaceCold be = Cold();

    be.ChargeColumnAt(-1, -1)!.Push(Coke, 5, 20f, default);

    Assert.Equal(5, be.ShaftChargeUnits);
    foreach (var entry in be.ShaftColumns)
      Assert.Equal(entry.Key == (-1, -1) ? 5 : 0, entry.Value.TotalUnits);
  }

  [Fact]
  public void A_cell_that_is_not_a_shaft_column_has_no_column() {
    BlockEntityBlastFurnaceCold be = Cold();

    Assert.NotNull(be.ChargeColumnAt(1, 1));
    Assert.Null(be.ChargeColumnAt(2, 1));
    Assert.Null(be.ChargeColumnAt(0, -2));
  }

  [Fact]
  public void The_column_set_spans_the_shaft_box_on_each_axis_independently() {
    Assert.Equal(AsymmetricColumns, Keys(Asymmetric()));
  }

  [Theory]
  [InlineData("north")]
  [InlineData("south")]
  [InlineData("east")]
  [InlineData("west")]
  public void Column_keys_are_in_the_furnace_frame_so_turning_it_does_not_move_them(
    string side
  ) {
    Assert.Equal(AsymmetricColumns, Keys(Asymmetric(side)));
  }

  /// <summary>The shipped layout's chargeable cells inside the shaft box.</summary>
  private static List<Vec3i> ChargeCellsInShaft(BlockEntityFurnaceCore be) {
    var (min, max) = ShaftBoxOf(be)!.Value;
    var layout = LayoutOf(BlockColdBlastHearth.Definitions("iiex").Single());
    return ChargeCells(layout, ShaftGlyph)
      .Concat(ChargeCells(layout, HearthGlyph))
      .Where(c =>
        c.X >= min.X
        && c.X <= max.X
        && c.Y >= min.Y
        && c.Y <= max.Y
        && c.Z >= min.Z
        && c.Z <= max.Z
      )
      .ToList();
  }

  /// <summary>Pins the charge volume on the shipped furnace, 44 cells over eight levels, inside a tight
  /// shaft box.</summary>
  [Fact]
  public void The_shaft_box_is_exactly_the_charge_volume_on_the_shipped_furnace() {
    BlockEntityBlastFurnaceCold be = Cold();
    List<Vec3i> charge = ChargeCellsInShaft(be);

    // The crucible course is the three pool cells, which the bed's first fuel fills; the taps stand beside them.
    // The hearth course is one row, the boshes and belly the full 3x3, the bore a plus and then one cell.
    int[] perLevel = [3, 3, 9, 9, 9, 5, 5, 1];
    for (int i = 0; i < perLevel.Length; i++)
      Assert.Equal(perLevel[i], charge.Count(c => c.Y == 1 + i));
    Assert.Equal(44, charge.Count);

    // The box is tight around exactly those cells.
    var (min, max) = ShaftBoxOf(be)!.Value;
    Assert.Equal(
      $"{new Vec3i(-1, 1, -1)}..{new Vec3i(1, 8, 1)}",
      $"{min}..{max}"
    );

    // Every column is chargeable somewhere up the shaft.
    foreach (var (x, z) in Keys(be))
      Assert.Contains(charge, c => c.X == x && c.Z == z);
  }

  [Theory]
  [InlineData("north", "shipped")]
  [InlineData("south", "shipped")]
  [InlineData("east", "shipped")]
  [InlineData("west", "shipped")]
  [InlineData("north", "asymmetric")]
  [InlineData("south", "asymmetric")]
  [InlineData("east", "asymmetric")]
  [InlineData("west", "asymmetric")]
  public void Every_chargeable_cell_of_the_rotated_layout_belongs_to_a_column(
    string side,
    string shaft
  ) {
    BlockEntityBlastFurnaceCold be =
      shaft == "asymmetric" ? Asymmetric(side) : Cold(side);
    int angle = AngleFromSide(side);
    Dictionary<Vec3i, string> layout = RotatedLayoutOf(
      BlockColdBlastHearth.Definitions("iiex").Single(),
      angle
    );

    List<Vec3i> cells = ChargeCellsInShaft(be);

    // 44 cells in the shipped box, 24 in the 3x2 one, the crucible course's three included.
    Assert.Equal(shaft == "asymmetric" ? 24 : 44, cells.Count);

    foreach (Vec3i cell in cells) {
      Assert.Contains((cell.X, cell.Z), be.ShaftColumns.Keys);
      AssertRotatedCell(
        be,
        layout,
        be.Pos,
        angle,
        cell,
        [ShaftGlyph, HearthGlyph],
        $"column ({cell.X}, {cell.Z}) at y={cell.Y}"
      );
    }
  }

  [Fact]
  public void One_named_corner_column_is_a_different_world_cell_at_every_facing() {
    var cells = new List<BlockPos>();
    foreach (string side in new[] { "north", "east", "south", "west" }) {
      BlockEntityBlastFurnaceCold be = Cold(side);
      Assert.Contains((-1, -1), be.ShaftColumns.Keys);

      Vec3i local = new(-1, 2, -1); // the shaft's north-west corner, on its lowest charge level
      Vec3i rotated = ExOrientation.RotateOffset(local, AngleFromSide(side));
      BlockPos world = Global(be, local);

      Assert.Equal(
        new BlockPos(
          Anchor.X + rotated.X,
          Anchor.Y + rotated.Y,
          Anchor.Z + rotated.Z,
          Anchor.dimension
        ),
        world
      );
      cells.Add(world);
    }

    Assert.Equal(4, cells.Distinct().Count());
  }

  [Fact]
  public void Every_column_of_a_built_cold_furnace_stands_inside_the_structure_it_completed() {
    // The footprint the furnace actually completed, not the authored layout.
    ColdBlastFurnaceRig rig = ColdBlastFurnaceScenes.Complete();
    var (min, max) = ShaftBoxOf(rig.Core)!.Value;

    Assert.Equal(BlastFurnaceColumns, Keys(rig.Core));
    foreach (var (x, z) in Keys(rig.Core))
      for (int y = min.Y; y <= max.Y; y++)
        Assert.True(
          rig.Core.OwnsCell(Global(rig.Core, new Vec3i(x, y, z))),
          $"column ({x}, {z}) at y={y} is outside the footprint the furnace completed"
        );
  }

  [Fact]
  public void The_shaft_burden_read_counts_the_layers_above_the_melting_zone() {
    BlockEntityCupolaFurnace be = Cupola();
    int perBlock = be.ChargeUnitsPerBlock;
    ChargeColumn column = be.ChargeColumnAt(Keys(be)[0].X, Keys(be)[0].Z)!;

    column.Push(Coke, 3, 20f, default);
    column.Push(Burden, 3 * perBlock, 20f, Fluxed);

    Assert.Equal(perBlock - 3, be.ZoneBurdenUnits);
    Assert.Equal(3 * perBlock, be.ShaftBurdenUnits);
  }

  #endregion

  #region The branch that carries the invariant

  /// <summary>Pins the puddling and heating hearths to the firebox branch, never the shaft branch.</summary>
  [Fact]
  public void The_reverberatory_hearths_are_on_the_firebox_branch_not_the_shaft_branch() {
    foreach (
      Type hearth in new[]
      {
        typeof(BlockEntityPuddlingFurnace),
        typeof(BlockEntityHeatingFurnace),
      }
    ) {
      Assert.True(
        typeof(BlockEntityFireboxFurnace).IsAssignableFrom(hearth),
        $"{hearth.Name} is a hearth and must extend BlockEntityFireboxFurnace"
      );
      Assert.False(
        typeof(BlockEntityShaftFurnace).IsAssignableFrom(hearth),
        $"{hearth.Name} is a hearth and must not be a shaft furnace"
      );
    }

    // The converse assertion.
    Assert.True(
      typeof(BlockEntityShaftFurnace).IsAssignableFrom(
        typeof(BlockEntityBlastFurnaceCold)
      )
    );
    Assert.False(
      typeof(BlockEntityFireboxFurnace).IsAssignableFrom(
        typeof(BlockEntityShaftFurnace)
      )
    );
  }

  /// <summary>The layered-charge flag is declared once, on the branch, never on a leaf.</summary>
  [Fact]
  public void No_concrete_furnace_declares_the_layered_charge_flag_itself() =>
    FurnaceBranchGuards.TheBranchOwnsTheLayeredChargeFlag();

  /// <summary>The furnace state label exposes no setter.</summary>
  [Fact]
  public void No_furnace_exposes_a_settable_state() =>
    FurnaceBranchGuards.NoFurnaceExposesASettableState();

  #endregion

  #region Opt-out - the reverberatory hearths

  [Fact]
  public void The_reverberatory_hearths_allocate_no_columns_at_all() {
    BlockEntityPuddlingFurnace puddling = Puddling();
    BlockEntityHeatingFurnace heating = Heating();

    foreach (
      BlockEntityFurnaceCore hearth in new BlockEntityFurnaceCore[]
      {
        puddling,
        heating,
      }
    ) {
      Assert.False(
        (bool)ReflectionHelpers.GetProperty(hearth, "ShaftHoldsLayeredCharge")!
      );
      Assert.Empty(hearth.ShaftColumns);
      Assert.Equal(0, hearth.ShaftChargeUnits);
    }

    // Not even at their own firebox cells.
    Assert.Null(puddling.ChargeColumnAt(-2, -1));
    Assert.Null(heating.ChargeColumnAt(-5, 0));
    Assert.Null(heating.ChargeColumnAt(-5, 1));
  }

  [Fact]
  public void A_hearth_over_chargeable_cells_still_allocates_no_columns() {
    var hearth = new BlockEntityPuddlingFurnace { Pos = Anchor.Copy() };
    OrientWithLayout(
      hearth,
      BlockColdBlastHearth.Definitions("iiex").Single(),
      "iiex:furnace-coldblasthearth-north",
      "north"
    );

    Assert.NotEmpty(hearth.ChargeableCells);
    Assert.Empty(hearth.ShaftColumns);
  }

  [Fact]
  public void A_puddling_furnace_writes_the_heating_hearths_tree_its_beds_state_and_its_doors() {
    BlockEntityPuddlingFurnace puddling = Puddling();
    var bed = new ExBlockState();
    puddling.Hearth.Declare(bed);

    string[] puddlingKeys = TreeKeys(puddling);
    string[] heatingKeys = TreeKeys(Heating());

    Assert.Equal(
      bed.Keys.Where(k => k != "chargeHeat")
        .Append("fettleHeat")
        .Append("placeHeat0")
        .Append("placeHeat1")
        .Append("placeHeat2")
        .Append("placeHeat3")
        .Append(BlockEntityPuddlingFurnace.MainOpenKey)
        .Append("smallOpen")
        .Append("plugged")
        .Append("strokeCount")
        .Append("strokeDrawingOut")
        .Append("streamPouring")
        .Append("streamMetal")
        .Append("streamTemperature")
        .Append("casingfits")
        .Append("lined")
        .Append("linedCourses")
        .Append("stackMetres")
        .Append("glow")
        .Append("glowLowerSince")
        .Append("work")
        .OrderBy(k => k, StringComparer.Ordinal),
      puddlingKeys.Except(heatingKeys).OrderBy(k => k, StringComparer.Ordinal)
    );
    Assert.Empty(heatingKeys.Except(puddlingKeys));
  }

  [Fact]
  public void A_heating_hearth_writes_the_shaft_furnaces_tree_minus_the_columns_and_the_pools() {
    BlockEntityHeatingFurnace hearth = Heating();
    BlockEntityBlastFurnaceCold shaft = Cold();

    string[] hearthKeys = TreeKeys(hearth);
    string[] shaftKeys = TreeKeys(shaft);

    // A hearth writes no pool key; only its columns, blow-in and pool differ, and the firebox's own two.
    Assert.Equal(
      FireboxOnlyKeys,
      hearthKeys.Except(shaftKeys).OrderBy(k => k, StringComparer.Ordinal)
    );
    Assert.Equal(
      ShaftOnlyKeys(shaft),
      shaftKeys.Except(hearthKeys).OrderBy(k => k, StringComparer.Ordinal)
    );
  }

  /// <summary>The keys a firebox furnace writes that a shaft does not: its lit flag and the burn owed.</summary>
  private static readonly string[] FireboxOnlyKeys =
  [
    "bedBurnOwed",
    "fireboxLit",
  ];

  private static readonly string[] ColdKeys =
  [
    "bands",
    "ironPlugged",
    "ironStreamMetal",
    "ironStreamPouring",
    "ironStreamTemperature",
    "lined",
    "slagPlugged",
    "slagStreamMetal",
    "slagStreamPouring",
    "slagStreamTemperature",
  ];

  /// <summary>The keys a shaft writes that a hearth does not: its columns, bank, blownIn, hearthPool, ironMade, lastOut and meltCarry, and the cold
  /// furnace's two taps and lining.</summary>
  private static IEnumerable<string> ShaftOnlyKeys(
    BlockEntityFurnaceCore shaft
  ) =>
    ColumnKeysOf(shaft)
      .Append("bank")
      .Append("blownIn")
      .Append("glow")
      .Append("glowLowerSince")
      .Append("hearthPool")
      .Append("ironMade")
      .Append("lastOut")
      .Append("meltCarry")
      .Concat(shaft is BlockEntityBlastFurnaceCold ? ColdKeys : [])
      .OrderBy(k => k, StringComparer.Ordinal);

  [Fact]
  public void Reading_the_column_api_on_a_hearth_does_not_make_it_start_saving_columns() {
    BlockEntityHeatingFurnace hearth = Heating();
    string[] before = TreeKeys(hearth);

    _ = hearth.ShaftColumns;
    _ = hearth.ChargeColumnAt(-5, 0);
    _ = hearth.ShaftChargeUnits;

    // The column set is built lazily; reading it first must not trigger a write.
    Assert.Equal(before, TreeKeys(hearth));
    Assert.DoesNotContain(
      TreeKeys(hearth),
      k => k.StartsWith("chargeCol", StringComparison.Ordinal)
    );
  }

  #endregion

  #region Persistence

  [Fact]
  public void A_multi_column_multi_segment_shaft_round_trips_every_column_and_every_band() {
    BlockEntityBlastFurnaceCold saved = Cold();
    saved.ChargeColumnAt(-1, -1)!.Push(Coke, 3, 1180.5f, default);
    saved.ChargeColumnAt(-1, -1)!.Push(Burden, 9, 1140.25f, Fluxed);
    saved.ChargeColumnAt(0, 0)!.Push(Burden, 11, 940.125f, Lean);
    saved.ChargeColumnAt(1, 1)!.Push(Charcoal, 4, 980f, default);

    BlockEntityBlastFurnaceCold loaded = Cold();
    loaded.FromTreeAttributes(Saved(saved), loaded.Api.World);

    Assert.Equal(27, loaded.ShaftChargeUnits);
    Assert.Equal(
      saved.ChargeColumnAt(-1, -1)!.Segments,
      loaded.ChargeColumnAt(-1, -1)!.Segments
    );
    Assert.Equal(
      saved.ChargeColumnAt(0, 0)!.Segments,
      loaded.ChargeColumnAt(0, 0)!.Segments
    );
    Assert.Equal(
      saved.ChargeColumnAt(1, 1)!.Segments,
      loaded.ChargeColumnAt(1, 1)!.Segments
    );
    // Spot-check the fields a per-column write could transpose between columns.
    Assert.Equal(Lean, loaded.ChargeColumnAt(0, 0)!.Segments[0].Mix);
    Assert.Equal(
      1180.5f,
      loaded.ChargeColumnAt(-1, -1)!.Segments[0].Temperature
    );

    // The six untouched columns come back empty.
    foreach (var entry in loaded.ShaftColumns)
      if (entry.Key != (-1, -1) && entry.Key != (0, 0) && entry.Key != (1, 1))
        Assert.Empty(entry.Value.Segments);
  }

  [Fact]
  public void A_saved_column_outside_the_current_shaft_box_is_dropped_without_disturbing_a_valid_one() {
    BlockEntityBlastFurnaceCold saved = Cold();
    saved.ChargeColumnAt(0, 0)!.Push(Burden, 11, 940f, Lean);

    var tree = new TreeAttribute();
    saved.ToTreeAttributes(tree);

    // A stray key from a save the current shaft box does not describe.
    var strayColumn = new ChargeColumn();
    strayColumn.Push(Charcoal, 99, 500f, default);
    var stray = new TreeAttribute();
    strayColumn.ToTree(stray);
    tree["chargeCol_7_-4"] = stray;

    BlockEntityBlastFurnaceCold loaded = Cold();
    loaded.FromTreeAttributes(Serialized(tree), loaded.Api.World); // must not throw

    Assert.Null(loaded.ChargeColumnAt(7, -4));
    // Dropped, not folded onto a valid key.
    Assert.Equal(11, loaded.ShaftChargeUnits);
    Assert.Equal(Burden, loaded.ChargeColumnAt(0, 0)!.TopMaterial);
  }

  [Fact]
  public void A_column_the_save_does_not_describe_comes_back_empty() {
    BlockEntityBlastFurnaceCold saved = Cold();
    saved.ChargeColumnAt(0, 0)!.Push(Burden, 11, 940f, Lean);

    var tree = new TreeAttribute();
    saved.ToTreeAttributes(tree);
    tree.RemoveAttribute("chargeCol_-1_-1");

    BlockEntityBlastFurnaceCold loaded = Cold();
    loaded.ChargeColumnAt(-1, -1)!.Push(Coke, 5, 20f, default);
    loaded.FromTreeAttributes(Serialized(tree), loaded.Api.World);

    // The save replaces the column's prior contents.
    Assert.Equal(0, loaded.ChargeColumnAt(-1, -1)!.TotalUnits);
    Assert.Equal(11, loaded.ShaftChargeUnits);
  }

  [Fact]
  public void A_tree_that_mentions_no_column_at_all_leaves_the_shaft_alone() {
    BlockEntityBlastFurnaceCold be = Cold();
    be.ChargeColumnAt(0, 0)!.Push(Burden, 11, 940f, Lean);

    var tree = new TreeAttribute();
    be.ToTreeAttributes(tree);
    foreach (string key in ColumnKeysOf(be))
      tree.RemoveAttribute(key);

    be.FromTreeAttributes(Serialized(tree), be.Api.World);

    // Absence of any column key is not read as "empty".
    Assert.Equal(11, be.ShaftChargeUnits);
  }

  [Fact]
  public void The_save_is_keyed_in_the_furnace_frame_so_a_reload_facing_elsewhere_keeps_each_corner() {
    BlockEntityBlastFurnaceCold north = Cold("north");
    north.ChargeColumnAt(-1, -1)!.Push(Coke, 3, 1180f, default);
    north.ChargeColumnAt(1, 1)!.Push(Burden, 9, 1140f, Fluxed);

    BlockEntityBlastFurnaceCold west = Cold("west");
    west.FromTreeAttributes(Saved(north), west.Api.World);

    Assert.Equal(Coke, west.ChargeColumnAt(-1, -1)!.TopMaterial);
    Assert.Equal(Burden, west.ChargeColumnAt(1, 1)!.TopMaterial);

    // The same key names a different world cell at each facing.
    Assert.NotEqual(
      Global(north, new Vec3i(-1, 1, -1)),
      Global(west, new Vec3i(-1, 1, -1))
    );
  }

  [Theory]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void An_asymmetric_shaft_reloads_both_its_far_corners_after_a_quarter_turn(
    string side
  ) {
    BlockEntityBlastFurnaceCold north = Asymmetric("north");
    north.ChargeColumnAt(-1, 0)!.Push(Coke, 30, 1180f, default);
    north.ChargeColumnAt(1, 1)!.Push(Burden, 40, 1140f, Fluxed);

    BlockEntityBlastFurnaceCold turned = Asymmetric(side);
    turned.FromTreeAttributes(Saved(north), turned.Api.World);

    // Reached through ColumnKey and the tree, independent of the Geometry region's key-set check.
    Assert.NotNull(turned.ChargeColumnAt(-1, 0));
    Assert.NotNull(turned.ChargeColumnAt(1, 1));
    Assert.Equal(70, turned.ShaftChargeUnits);
    Assert.Equal(30, turned.ChargeColumnAt(-1, 0)!.TotalUnits);
    Assert.Equal(Coke, turned.ChargeColumnAt(-1, 0)!.TopMaterial);
    Assert.Equal(40, turned.ChargeColumnAt(1, 1)!.TotalUnits);
    Assert.Equal(Burden, turned.ChargeColumnAt(1, 1)!.TopMaterial);
  }

  [Fact]
  public void A_shaft_saved_where_minus_is_not_a_hyphen_reloads_whole_somewhere_it_is() {
    TreeAttribute? saved = null;

    InCulture(
      Hostile(),
      () => {
        // Eight of the nine column keys carry a sign; only (0, 0) does not.
        BlockEntityBlastFurnaceCold be = Cold();
        be.ChargeColumnAt(-1, -1)!.Push(Coke, 30, 1180f, default);
        be.ChargeColumnAt(-1, 0)!.Push(Burden, 40, 1140f, Fluxed);
        be.ChargeColumnAt(0, -1)!.Push(Burden, 50, 1100f, Lean);
        be.ChargeColumnAt(0, 0)!.Push(Burden, 60, 1060f, Lean);
        Assert.Equal(180, be.ShaftChargeUnits);

        saved = Saved(be);

        // Confirms the culture actually formats a negative sign as U+2212.
        Assert.Equal(
          MinusSign + "1",
          (-1).ToString(CultureInfo.CurrentCulture)
        );
      }
    );

    InCulture(
      CultureInfo.InvariantCulture,
      () => {
        // A culture-formatted key matches only the sign-free column.
        BlockEntityBlastFurnaceCold loaded = Cold();
        loaded.FromTreeAttributes(saved!, loaded.Api.World);

        Assert.Equal(180, loaded.ShaftChargeUnits);
        Assert.Equal(30, loaded.ChargeColumnAt(-1, -1)!.TotalUnits);
        Assert.Equal(40, loaded.ChargeColumnAt(-1, 0)!.TotalUnits);
        Assert.Equal(50, loaded.ChargeColumnAt(0, -1)!.TotalUnits);
        Assert.Equal(60, loaded.ChargeColumnAt(0, 0)!.TotalUnits);
      }
    );

    // The hostile culture's key is ASCII throughout.
    Assert.Contains("chargeCol_-1_-1", saved!.Keys);
    Assert.DoesNotContain(
      saved.Keys,
      k => k.Contains(MinusSign, StringComparison.Ordinal)
    );
  }

  #endregion

  #region The shaft with no box

  // No shipped furnace reaches a box-less state; these cases are pinned by hand-built fixtures.

  /// <summary>A shaft furnace drawn with real shaft cells and no <c>Chargeable</c> role.</summary>
  private static ExBlockDef NoFuelRoleDef() =>
    ExBlockDef
      .Create("iiex", "furnace")
      .MultiblockLayout(s =>
        s.Origin(0, 0)
          .Legend('C', "iiex:furnace-coldblasthearth-*")
          .Legend('c', ShaftGlyph)
          .Layer(0, "C")
          .Layer(1, "c")
          .Layer(2, "c")
      );

  private static BlockEntityBlastFurnaceCold BoxLess(out StructureRig rig) {
    var be = new BlockEntityBlastFurnaceCold();
    rig = Stand(
      be,
      NoFuelRoleDef(),
      Anchor,
      "iiex:furnace-coldblasthearth",
      "north"
    );
    return be;
  }

  [Fact]
  public void A_shaft_with_no_box_holds_no_charge_rather_than_charge_over_an_invented_box() {
    BlockEntityBlastFurnaceCold be = BoxLess(out StructureRig rig);

    // A shaft cell the drawing never marks Chargeable.
    BlockPos cell = rig.Cell(0, 2, 0);

    Assert.Null(ShaftBoxOf(be));
    Assert.Empty(be.ShaftColumns);
    Assert.Null(be.ChargeColumnAt(cell, out int index));
    Assert.Equal(-1, index);

    // Positive control: the same cell on a furnace that does mark its shaft.
    var marked = new BlockEntityBlastFurnaceCold();
    StructureRig markedRig = Stand(
      marked,
      BlockColdBlastHearth.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-coldblasthearth",
      "north"
    );

    Assert.NotEmpty(marked.ShaftColumns);
    Assert.NotNull(
      marked.ChargeColumnAt(markedRig.Cell(0, 2, 0), out int markedIndex)
    );
    Assert.Equal(1, markedIndex);
  }

  [Fact]
  public void A_shaft_with_no_box_saves_and_loads_without_a_column_and_without_throwing() {
    BlockEntityBlastFurnaceCold be = BoxLess(out _);

    // ToTreeAttributes must not throw when no columns exist.
    Assert.Empty(be.ShaftColumns);
    Assert.DoesNotContain(
      TreeKeys(be),
      k => k.StartsWith("chargeCol", StringComparison.Ordinal)
    );

    // A tree with columns loaded onto a furnace with no box; the keys are left unread.
    BlockEntityBlastFurnaceCold charged = Cold();
    charged.ChargeColumnAt(0, 0)!.Push(Burden, 11, 940f, Lean);
    TreeAttribute saved = Saved(charged);

    be.FromTreeAttributes(saved, be.Api.World);

    Assert.Empty(be.ShaftColumns);
    Assert.Equal(0, be.ShaftChargeUnits);
  }

  [Fact]
  public void A_shaft_asked_for_its_columns_before_its_drawing_arrives_still_gets_them() {
    // FromTreeAttributes runs before Initialize; neither the box nor the column set may cache an empty
    // result found there.
    var be = new BlockEntityBlastFurnaceCold();
    Orient(be, "iiex:furnace-coldblasthearth-n", "north"); // a block carrying no attributes at all

    Assert.Null(ShaftBoxOf(be));
    Assert.Empty(be.ShaftColumns);
    Assert.Equal(0, be.ShaftChargeUnits); // the read that has the shaft build its columns

    // The drawing arrives and the furnace recovers, charge included.
    Stand(
      be,
      BlockColdBlastHearth.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-coldblasthearth",
      "north"
    );

    Assert.Equal(BlastFurnaceColumns, Keys(be));
    be.ChargeColumnAt(-1, -1)!.Push(Coke, 7, 1180f, default);
    Assert.Equal(7, be.ShaftChargeUnits);
  }

  #endregion
}
