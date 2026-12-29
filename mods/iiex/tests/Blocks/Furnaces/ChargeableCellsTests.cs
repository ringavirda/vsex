using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Firebox;
using IronIndustryExpanded.Structures.Furnaces.Heating;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// Pins <c>BlockEntityFurnaceCore.ChargeableCells</c> as the layout's
/// <see cref="FurnaceCellRoles.Chargeable"/> cells, element-wise and at all four facings.
/// </summary>
public class ChargeableCellsTests {
  #region Harness

  // Plain concrete helpers only: a generic game-type constraint fails xUnit's discovery before
  // VsAssemblyResolver registers.

  private static readonly BlockPos Anchor = new(0, 16, 0);

  private static readonly AssetLocation ChargePile = new(
    "iiex:furnace-chargepile"
  );

  /// <summary>Vanilla's pile, inside the shaft glyph's alternation.</summary>
  private static readonly AssetLocation CoalPile = new("game:coalpile");

  /// <summary>The block a fuel bed takes; a firebox stands only in a firebox cell.</summary>
  private static readonly AssetLocation Firebox = new(
    "iiex:furnace-firebox-tier1-n"
  );

  /// <summary>The block the puddling furnace's fuel cells take: the firebox part's own fillers over its grates.</summary>
  private static readonly AssetLocation Filler = new(ExCodes.Filler);

  private static ExBlockDef CupolaDef() =>
    BlockCupolaHearth.Definitions("iiex").Single();

  private static ExBlockDef ColdDef() =>
    BlockColdBlastHearth.Definitions("iiex").Single();

  private static ExBlockDef PuddlingDef() =>
    BlockPuddlingHearth.Definitions("iiex").Single();

  private static ExBlockDef HeatingDef() =>
    BlockHeatingFurnaceCore.Definitions("iiex").Single();

  /// <summary>Chargeable cells of a hand-drawn cold-furnace footprint, chiral: an L in (x, z)
  /// plus one cell a level up.</summary>
  private static readonly Vec3i[] SkewCharge =
  [
    new(0, 1, 0),
    new(1, 1, 0),
    new(0, 1, 1),
    new(1, 2, 0),
  ];

  /// <summary>The chiral fixture, drawn through <c>MultiblockLayout</c> so a role can attach to
  /// a glyph.</summary>
  private static ExBlockDef SkewChargeDef() =>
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
            c .
            """
          )
          .Layer(2, ". c")
      );

  private static BlockEntityBlastFurnaceCold Cold(string side = "north") {
    var core = new BlockEntityBlastFurnaceCold();
    Stand(core, ColdDef(), Anchor, "iiex:furnace-coldblasthearth", side);
    return core;
  }

  private static BlockEntityCupolaFurnace Cupola(string side = "north") {
    var core = new BlockEntityCupolaFurnace();
    Stand(core, CupolaDef(), Anchor, "iiex:furnace-cupolahearth", side);
    return core;
  }

  private static BlockEntityBlastFurnaceCold Skew(string side = "north") {
    var core = new BlockEntityBlastFurnaceCold();
    Stand(core, SkewChargeDef(), Anchor, "iiex:furnace-coldblasthearth", side);
    return core;
  }

  /// <summary>Structure-local cells as one ordered, printable string.</summary>
  private static string RenderLocal(IEnumerable<Vec3i> cells) =>
    string.Join(
      ", ",
      cells
        .Select(c => $"({c.X},{c.Y},{c.Z})")
        .OrderBy(s => s, System.StringComparer.Ordinal)
    );

  /// <summary>Cells as one ordered, printable string.</summary>
  private static string Render(IEnumerable<BlockPos> cells) =>
    string.Join(
      ", ",
      cells
        .Select(p => $"({p.X},{p.Y},{p.Z})")
        .OrderBy(s => s, System.StringComparer.Ordinal)
    );

  /// <summary>Where a set of structure-local cells lands at <paramref name="angle"/>, computed
  /// through the shared rotation math.</summary>
  private static string ExpectedAt(IEnumerable<Vec3i> local, int angle) =>
    Render(
      local.Select(c => {
        Vec3i r = ExOrientation.RotateOffset(c, angle);
        return Anchor.AddCopy(r.X, r.Y, r.Z);
      })
    );

  /// <summary>The layout's chargeable cells, read off the shipped definition by its authored
  /// glyph.</summary>
  private static List<Vec3i> AuthoredChargeCells(ExBlockDef def) {
    Dictionary<Vec3i, string> layout = LayoutOf(def);
    return
    [
      .. ChargeCells(layout, ShaftGlyph),
      .. ChargeCells(layout, HearthGlyph),
    ];
  }

  #endregion

  #region The shipped furnaces

  [Fact]
  public void Cold_stack_has_44_chargeable_cells() {
    BlockEntityBlastFurnaceCold core = Cold();
    List<Vec3i> authored = AuthoredChargeCells(ColdDef());

    // y1 the crucible's row of 3, y2 one row of 3, y3-y5 the full 3x3, y6-y7 a plus, y8 one cell.
    Assert.Equal(44, authored.Count);
    Assert.Equal(ExpectedAt(authored, 0), Render(core.ChargeableCells));
  }

  [Fact]
  public void The_cold_furnaces_crucible_is_one_row_under_its_burden() {
    BlockEntityBlastFurnaceCold core = Cold();

    // The crucible course, which also holds the two taps, is one row; the hearth course is one row; the boshes and belly
    // open the full 3x3; the bore narrows above.
    int[] perLevel = [3, 3, 9, 9, 9, 5, 5, 1];
    for (int i = 0; i < perLevel.Length; i++)
      Assert.Equal(
        perLevel[i],
        core.ChargeableCells.Count(c => c.Y == Anchor.Y + 1 + i)
      );
    Assert.Equal(44, core.ChargeableCells.Count);
  }

  [Fact]
  public void The_cupola_offers_the_well_and_the_four_cells_of_its_single_column() {
    BlockEntityCupolaFurnace core = Cupola();
    List<Vec3i> authored = AuthoredChargeCells(CupolaDef());

    // Four shaft cells over the well's one, which is also pool.
    Assert.Equal(5, authored.Count);
    Assert.Equal(ExpectedAt(authored, 0), Render(core.ChargeableCells));
    // One column; on this furnace the ShaftBox is exactly the charge volume.
    Assert.All(
      core.ChargeableCells,
      c => Assert.Equal((Anchor.X, Anchor.Z), (c.X, c.Z))
    );
  }

  [Fact]
  public void Cupola_keeps_its_well_and_four_shaft_cells() {
    List<Vec3i> authored = AuthoredChargeCells(CupolaDef());

    Assert.Equal(
      [
        new Vec3i(0, 1, 0),
        new Vec3i(0, 2, 0),
        new Vec3i(0, 3, 0),
        new Vec3i(0, 4, 0),
        new Vec3i(0, 5, 0),
      ],
      authored.OrderBy(c => c.Y)
    );
  }

  [Fact]
  public void Every_chargeable_cell_lies_inside_the_shaft_box_and_the_footprint() {
    // Two invariants: the box contains the charge volume, and every chargeable cell is owned by
    // the furnace.
    foreach (
      BlockEntityFurnaceCore core in new BlockEntityFurnaceCore[]
      {
        Cold(),
        Cupola(),
      }
    ) {
      var (min, max) = ShaftBoxOf(core)!.Value;
      Assert.NotEmpty(core.ChargeableCells);
      // The box is tight: each of its six faces is touched by at least one chargeable cell.
      List<Vec3i> local = core.ChargeableCells.Select(core.LocalOf).ToList();
      Assert.Equal(
        $"{min}..{max}",
        $"{new Vec3i(local.Min(c => c.X), local.Min(c => c.Y), local.Min(c => c.Z))}"
          + $"..{new Vec3i(local.Max(c => c.X), local.Max(c => c.Y), local.Max(c => c.Z))}"
      );
      foreach (BlockPos cell in core.ChargeableCells)
        Assert.True(
          core.OwnsCell(cell),
          $"{core.GetType().Name}: chargeable cell {core.LocalOf(cell)} is outside the footprint it completed"
        );
    }
  }

  #endregion

  #region Rotation

  [Theory]
  [InlineData("north")]
  [InlineData("south")]
  [InlineData("east")]
  [InlineData("west")]
  public void The_shipped_charge_volume_turns_with_the_furnace(string side) {
    BlockEntityBlastFurnaceCold core = Cold(side);

    Assert.Equal(
      ExpectedAt(AuthoredChargeCells(ColdDef()), AngleFromSide(side)),
      Render(core.ChargeableCells)
    );
  }

  [Theory]
  [InlineData("north")]
  [InlineData("south")]
  [InlineData("east")]
  [InlineData("west")]
  public void A_chiral_charge_volume_turns_with_the_furnace(string side) {
    // This footprint is congruent to none of its rotations.
    BlockEntityBlastFurnaceCold core = Skew(side);

    Assert.Equal(
      ExpectedAt(SkewCharge, AngleFromSide(side)),
      Render(core.ChargeableCells)
    );
  }

  [Fact]
  public void The_four_facings_of_a_chiral_volume_are_four_different_footprints() {
    // A mapping that ignored the angle would agree with itself at every facing.
    var sets = new[] { "north", "east", "south", "west" }
      .Select(side => Render(Skew(side).ChargeableCells))
      .ToList();

    Assert.Equal(4, sets.Distinct().Count());
  }

  [Fact]
  public void One_named_cell_of_the_shipped_shaft_moves_at_every_facing() {
    // (1,2,0) sits off-centre on x: a different world cell at each facing.
    var cells = new List<BlockPos>();
    foreach (string side in new[] { "north", "east", "south", "west" }) {
      BlockEntityBlastFurnaceCold core = Cold(side);
      Vec3i r = ExOrientation.RotateOffset(
        new Vec3i(1, 2, 0),
        AngleFromSide(side)
      );
      BlockPos world = Anchor.AddCopy(r.X, r.Y, r.Z);

      Assert.Contains(world, core.ChargeableCells);
      cells.Add(world);
    }

    Assert.Equal(4, cells.Distinct().Count());
  }

  #endregion

  #region The firebox branch

  [Fact]
  public void A_reverberatory_hearth_offers_no_chargeable_cell_at_all() {
    // A hearth's drawing marks its fuel cells Firebox; `@(air|coalpile)` is domainless and
    // cannot admit `iiex:furnace-chargepile`.
    foreach (BlockEntityFireboxFurnace hearth in Hearths()) {
      Assert.Empty(hearth.ChargeableCells);
      Assert.Empty(hearth.CellsAccepting(ChargePile));

      // The same footprint answers a non-empty set for the block its fuel cells do take.
      Assert.NotEmpty(
        hearth.CellsAccepting(
          hearth is BlockEntityPuddlingFurnace ? Filler : Firebox
        )
      );
    }
  }

  [Fact]
  public void A_reverberatory_hearth_marks_a_fuel_bed_instead_of_a_burden_column() {
    // Empty for Chargeable means something only alongside a non-empty Firebox.
    foreach (BlockEntityFireboxFurnace hearth in Hearths()) {
      Assert.Empty(hearth.CellsWithRole(FurnaceCellRoles.Chargeable));
      Assert.NotEmpty(hearth.CellsWithRole(FurnaceCellRoles.Firebox));

      // The heating hearth's fuel bed is exactly the cells that take a firebox; the puddling furnace's is two of
      // the cells that take a filler, the firebox part's over its grates.
      if (hearth is BlockEntityPuddlingFurnace) {
        Assert.Equal(2, hearth.CellsWithRole(FurnaceCellRoles.Firebox).Count());
        Assert.Subset(
          hearth.CellsAccepting(Filler).ToHashSet(),
          hearth.CellsWithRole(FurnaceCellRoles.Firebox).ToHashSet()
        );
      } else
        Assert.Equal(
          Render(hearth.CellsAccepting(Firebox)),
          Render(hearth.CellsWithRole(FurnaceCellRoles.Firebox))
        );
    }
  }

  [Fact]
  public void A_shaft_furnace_offers_the_same_cells_to_a_coal_pile_and_a_charge_pile() {
    // The shaft glyph is domain-wildcarded, so both codes land in the same cells.
    BlockEntityBlastFurnaceCold core = Cold();

    // NotEmpty guards against both renders being empty strings.
    Assert.NotEmpty(core.CellsAccepting(CoalPile));

    Assert.Equal(
      Render(core.CellsAccepting(CoalPile)),
      Render(core.CellsAccepting(ChargePile))
    );
  }

  private static IEnumerable<BlockEntityFireboxFurnace> Hearths() {
    var puddling = new BlockEntityPuddlingFurnace();
    Stand(
      puddling,
      BlockPuddlingHearth.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-puddlinghearth",
      "north",
      complete: false
    );
    yield return puddling;

    var heating = new BlockEntityHeatingFurnace();
    Stand(
      heating,
      BlockHeatingFurnaceCore.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-heatingcore-tier1",
      "north",
      complete: false
    );
    yield return heating;
  }

  #endregion

  #region The role migration

  [Theory]
  [InlineData("north")]
  [InlineData("south")]
  [InlineData("east")]
  [InlineData("west")]
  public void The_role_answers_exactly_the_cells_the_charge_pile_code_does(
    string side
  ) {
    // Element-wise, not by count: CellsAccepting resolves each transformed offset's code,
    // CellsWithRole reads the transformed offset at the authored index.
    foreach (
      BlockEntityFurnaceCore core in new BlockEntityFurnaceCore[]
      {
        Cold(side),
        Cupola(side),
      }
    ) {
      Assert.NotEmpty(core.ChargeableCells);
      Assert.Equal(
        Render(core.CellsAccepting(ChargePile)),
        Render(core.CellsWithRole(FurnaceCellRoles.Chargeable))
      );
      // The crucible's cells are pool and chargeable both; a pool cell that is not chargeable takes no pile.
      Assert.NotEmpty(core.PoolCells.Intersect(core.ChargeableCells));
      Assert.Empty(
        core.PoolCells.Except(core.ChargeableCells)
          .Intersect(core.CellsAccepting(ChargePile))
      );
      // The furnace's own accessor is that role, not something beside it.
      Assert.Same(
        core.CellsWithRole(FurnaceCellRoles.Chargeable),
        core.ChargeableCells
      );
    }
  }

  [Theory]
  [InlineData("north")]
  [InlineData("south")]
  [InlineData("east")]
  [InlineData("west")]
  public void Every_role_cell_is_a_cell_the_furnace_owns(string side) {
    // Ownership of a role cell is a structural tautology; this pins that OwnsCell
    // discriminates, via the negative control below.
    foreach (
      BlockEntityFurnaceCore core in new BlockEntityFurnaceCore[]
      {
        Cold(side),
        Cupola(side),
        Skew(side),
      }
    ) {
      Assert.NotEmpty(core.ChargeableCells);

      // The cell one step under the anchor: below layer 0, outside the footprint at every facing.
      Assert.False(
        core.OwnsCell(core.Pos.AddCopy(0, -1, 0)),
        $"{core.GetType().Name} at {side}: the cell under the anchor is not part of any layer, so it "
          + "must not be owned"
      );

      foreach (BlockPos cell in core.ChargeableCells)
        Assert.True(
          core.OwnsCell(cell),
          $"{core.GetType().Name} at {side}: role cell {core.LocalOf(cell)} is outside the "
            + "footprint it completed"
        );
    }
  }

  [Fact]
  public void Every_shipped_furnace_marks_its_fuel_cells_one_way_and_not_the_other() {
    // Read off the emitted attribute, compared against the literal-glyph route as an
    // independent second source.
    (
      ExBlockDef Def,
      CellRole Role,
      CellRole Other,
      int Count,
      List<Vec3i>? Drawn
    )[] furnaces =
    [
      (
        ColdDef(),
        FurnaceCellRoles.Chargeable,
        FurnaceCellRoles.Firebox,
        44,
        null
      ),
      (
        CupolaDef(),
        FurnaceCellRoles.Chargeable,
        FurnaceCellRoles.Firebox,
        5,
        null
      ),
      // The puddling furnace's two are fillers, which no glyph route tells apart: the cells over the firebox
      // part's two grates, as drawn.
      (
        PuddlingDef(),
        FurnaceCellRoles.Firebox,
        FurnaceCellRoles.Chargeable,
        2,
        [new(-2, 1, -1), new(-2, 1, 0)]
      ),
      (
        HeatingDef(),
        FurnaceCellRoles.Firebox,
        FurnaceCellRoles.Chargeable,
        2,
        null
      ),
    ];

    foreach (var (def, role, other, count, drawn) in furnaces) {
      Assert.Contains(role.ToString(), RoleNamesOf(def));
      Assert.DoesNotContain(other.ToString(), RoleNamesOf(def));

      List<Vec3i> declared = RoleCellsOf(def, role);
      List<Vec3i> byGlyph =
        drawn
        ?? (
          role == FurnaceCellRoles.Chargeable
            ? AuthoredChargeCells(def)
            : FireboxCells(LayoutOf(def))
        );

      Assert.Equal(count, declared.Count);
      Assert.Equal(RenderLocal(byGlyph), RenderLocal(declared));
    }
  }

  #endregion

  #region Caching

  [Fact]
  public void The_answer_is_computed_once_and_handed_back() {
    // Same instance, not merely equal contents.
    BlockEntityBlastFurnaceCold core = Cold();

    Assert.Same(core.ChargeableCells, core.ChargeableCells);
  }

  #endregion
}
