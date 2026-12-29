using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Crucible;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Firebox;
using IronIndustryExpanded.Structures.Furnaces.Heating;
using IronIndustryExpanded.Structures.Furnaces.Kilns;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the five cell roles a furnace reads off its own drawing, not declared in C#:
/// Tuyere, GasOutlet, Pool, MetalTap and SlagTap.</summary>
public class FurnaceRoleCellsTests {
  #region Harness

  // Plain concrete helpers only: xUnit's discovery reflection runs before VsAssemblyResolver
  // registers.

  private static readonly BlockPos Anchor = new(0, 16, 0);

  /// <summary>The roles every shaft furnace answers non-empty for.</summary>
  private static readonly CellRole[] Migrated =
  [
    FurnaceCellRoles.Tuyere,
    FurnaceCellRoles.GasOutlet,
    FurnaceCellRoles.MetalTap,
    FurnaceCellRoles.SlagTap,
    FurnaceCellRoles.Pool,
  ];

  private static ExBlockDef ColdHearthDef() =>
    BlockColdBlastHearth.Definitions("iiex").Single();

  private static ExBlockDef CupolaDef() =>
    BlockCupolaHearth.Definitions("iiex").Single();

  private static ExBlockDef PuddlingDef() =>
    BlockPuddlingHearth.Definitions("iiex").Single();

  private static ExBlockDef HeatingDef() =>
    BlockHeatingFurnaceCore.Definitions("iiex").Single();

  private static ExBlockDef CokeOvenDef() =>
    BlockCokeOvenCore.Definitions("iiex").Single();

  private static ExBlockDef CrucibleDef() =>
    BlockCrucibleFurnaceCore.Definitions("iiex").Single();

  private static BlockEntityFurnaceCore Shaft(string furnace, string side) =>
    furnace switch {
      "cupola" => Cupola(side),
      _ => ColdHearth(side),
    };

  private static BlockEntityBlastFurnaceCold ColdHearth(string side) {
    var core = new BlockEntityBlastFurnaceCold();
    Stand(core, ColdHearthDef(), Anchor, "iiex:furnace-coldblasthearth", side);
    return core;
  }

  private static BlockEntityCupolaFurnace Cupola(string side) {
    var core = new BlockEntityCupolaFurnace();
    Stand(core, CupolaDef(), Anchor, "iiex:furnace-cupolahearth", side);
    return core;
  }

  /// <summary>The two reverberatory hearths, raised but not completed.</summary>
  private static IEnumerable<BlockEntityFireboxFurnace> Hearths() {
    var puddling = new BlockEntityPuddlingFurnace();
    Stand(
      puddling,
      PuddlingDef(),
      Anchor,
      "iiex:furnace-puddlinghearth",
      "north",
      complete: false
    );
    yield return puddling;

    var heating = new BlockEntityHeatingFurnace();
    Stand(
      heating,
      HeatingDef(),
      Anchor,
      "iiex:furnace-heatingcore-tier1",
      "north",
      complete: false
    );
    yield return heating;
  }

  /// <summary>Cells as one ordered, printable string.</summary>
  private static string Render(IEnumerable<BlockPos> cells) =>
    string.Join(
      ", ",
      cells
        .Select(p => $"({p.X},{p.Y},{p.Z})")
        .OrderBy(s => s, System.StringComparer.Ordinal)
    );

  /// <summary>Where a set of structure-local cells lands at <paramref name="angle"/>, computed
  /// independently of the block entity's own rotation.</summary>
  private static string ExpectedAt(IEnumerable<Vec3i> local, int angle) =>
    Render(
      local.Select(c => {
        Vec3i r = ExOrientation.RotateOffset(c, angle);
        return Anchor.AddCopy(r.X, r.Y, r.Z);
      })
    );

  #endregion

  #region The migration is exact

  [Theory]
  [InlineData("cupola", "north")]
  [InlineData("cupola", "south")]
  [InlineData("cupola", "east")]
  [InlineData("cupola", "west")]
  [InlineData("coldhearth", "north")]
  [InlineData("coldhearth", "south")]
  [InlineData("coldhearth", "east")]
  [InlineData("coldhearth", "west")]
  public void Every_role_accessor_reads_its_own_role_and_nothing_beside_it(
    string furnace,
    string side
  ) {
    BlockEntityFurnaceCore core = Shaft(furnace, side);

    // Reference identity, not equal contents: Pool is a subset of Chargeable on a shipped layout.
    Assert.Same(core.CellsWithRole(FurnaceCellRoles.Pool), core.PoolCells);

    Assert.Equal(
      core.CellsWithRole(FurnaceCellRoles.MetalTap).Single(),
      core.MetalTapPos
    );
    if (furnace == "cupola") {
      Assert.Empty(core.CellsWithRole(FurnaceCellRoles.SlagTap));
      Assert.Null(core.SlagTapPos);
    } else
      Assert.Equal(
        core.CellsWithRole(FurnaceCellRoles.SlagTap).Single(),
        core.SlagTapPos
      );
  }

  [Theory]
  [InlineData("cupola", "north")]
  [InlineData("cupola", "south")]
  [InlineData("cupola", "east")]
  [InlineData("cupola", "west")]
  [InlineData("coldhearth", "north")]
  [InlineData("coldhearth", "south")]
  [InlineData("coldhearth", "east")]
  [InlineData("coldhearth", "west")]
  public void Every_role_cell_is_a_cell_the_furnace_owns(
    string furnace,
    string side
  ) {
    // Not a rotation check: CellsWithRole and OwnsCell both read TransformedOffsets.
    BlockEntityFurnaceCore core = Shaft(furnace, side);

    // One step under the anchor: below layer 0, outside the footprint at every facing.
    Assert.False(
      core.OwnsCell(core.Pos.AddCopy(0, -1, 0)),
      $"{furnace} at {side}: the cell under the anchor is not part of any layer, so it must not be owned"
    );

    foreach (
      CellRole role in new[]
      {
        FurnaceCellRoles.Tuyere,
        FurnaceCellRoles.Pool,
        FurnaceCellRoles.MetalTap,
        FurnaceCellRoles.SlagTap,
      }
    ) {
      // The cupola has no slag notch.
      if (furnace == "cupola" && role == FurnaceCellRoles.SlagTap)
        continue;
      Assert.NotEmpty(core.CellsWithRole(role));
      foreach (BlockPos cell in core.CellsWithRole(role))
        Assert.True(
          core.OwnsCell(cell),
          $"{furnace} at {side}: {role} cell {core.LocalOf(cell)} is outside the footprint it completed"
        );
    }
  }

  #endregion

  #region Tuyeres - the role landed on the tuyere glyph

  [Theory]
  [InlineData("cupola", "north")]
  [InlineData("cupola", "south")]
  [InlineData("cupola", "east")]
  [InlineData("cupola", "west")]
  [InlineData("coldhearth", "north")]
  [InlineData("coldhearth", "south")]
  [InlineData("coldhearth", "east")]
  [InlineData("coldhearth", "west")]
  public void The_tuyere_role_answers_the_hearth_parts_two_tuyere_cells(
    string furnace,
    string side
  ) {
    BlockEntityFurnaceCore core = Shaft(furnace, side);

    // The tuyeres are cells of the hearth part: fillers, with the blast port on the part.
    int z = furnace == "cupola" ? 1 : 2;
    Assert.Equal(
      ExpectedAt(
        [new Vec3i(0, 2, -z), new Vec3i(0, 2, z)],
        AngleFromSide(side)
      ),
      Render(core.CellsWithRole(FurnaceCellRoles.Tuyere))
    );
  }

  [Fact]
  public void The_cupola_and_the_blast_furnace_take_two_tuyeres() {
    Assert.Equal(2, RoleCellsOf(CupolaDef(), FurnaceCellRoles.Tuyere).Count);
    Assert.Equal(
      2,
      RoleCellsOf(ColdHearthDef(), FurnaceCellRoles.Tuyere).Count
    );
  }

  [Fact]
  public void The_furnace_draws_its_blast_through_the_cells_the_role_names() {
    // The production wiring, not the accessor: ScanForOutlets fills the tick's field from the role.
    foreach (string furnace in new[] { "cupola", "coldhearth" }) {
      BlockEntityFurnaceCore core = Shaft(furnace, "east");
      var tuyeres =
        (IReadOnlyList<BlockPos>)ReflectionHelpers.GetField(core, "_tuyeres")!;

      Assert.Equal(
        Render(core.CellsWithRole(FurnaceCellRoles.Tuyere)),
        Render(tuyeres)
      );
      Assert.NotEmpty(tuyeres);
    }
  }

  #endregion

  #region The two taps

  [Theory]
  [InlineData("cupola", "north")]
  [InlineData("cupola", "south")]
  [InlineData("cupola", "east")]
  [InlineData("cupola", "west")]
  [InlineData("coldhearth", "north")]
  [InlineData("coldhearth", "south")]
  [InlineData("coldhearth", "east")]
  [InlineData("coldhearth", "west")]
  public void Each_tap_role_is_its_own_cell_of_the_hearth_part(
    string furnace,
    string side
  ) {
    BlockEntityFurnaceCore core = Shaft(furnace, side);

    // The taps are cells of the hearth part: the cupola's iron tap west, the cold furnace's iron hole east and
    // slag hole west.
    int angle = AngleFromSide(side);
    int x = furnace == "cupola" ? -1 : 2;
    Assert.Equal(
      ExpectedAt([new Vec3i(x, 1, 0)], angle),
      Render(core.CellsWithRole(FurnaceCellRoles.MetalTap))
    );
    Assert.Equal(
      ExpectedAt([new Vec3i(x, 1, 0)], angle),
      Render([core.MetalTapPos!])
    );
    if (furnace == "cupola") {
      Assert.Empty(core.CellsWithRole(FurnaceCellRoles.SlagTap));
      return;
    }
    Assert.Equal(
      ExpectedAt([new Vec3i(-x, 1, 0)], angle),
      Render(core.CellsWithRole(FurnaceCellRoles.SlagTap))
    );
    Assert.Equal(
      ExpectedAt([new Vec3i(-x, 1, 0)], angle),
      Render([core.SlagTapPos!])
    );
  }

  [Fact]
  public void The_two_taps_are_distinct_cells_on_opposite_walls() {
    // Level, on opposite walls: DrainProducts pulls each pool independently of tap height.
    BlockEntityFurnaceCore core = Shaft("coldhearth", "north");

    BlockPos metal = Assert.IsType<BlockPos>(core.MetalTapPos);
    BlockPos slag = Assert.IsType<BlockPos>(core.SlagTapPos);
    Assert.NotEqual(metal, slag);
    // Opposite walls: same course, and on opposite sides of the core on one axis.
    Assert.Equal(metal.Y, slag.Y);
    Assert.True(
      (metal.X - core.Pos.X) * (slag.X - core.Pos.X) < 0
        || (metal.Z - core.Pos.Z) * (slag.Z - core.Pos.Z) < 0,
      $"taps are not on opposite walls: metal {metal}, slag {slag}, core {core.Pos}"
    );
  }

  [Fact]
  public void Each_tap_is_exactly_one_cell_and_the_build_refuses_a_second() {
    // The [SingleCell] arity guard, stated on the real tap glyph.
    foreach (ExBlockDef def in new[] { CupolaDef(), ColdHearthDef() }) {
      Assert.Single(RoleCellsOf(def, FurnaceCellRoles.MetalTap));
    }
    Assert.Single(RoleCellsOf(ColdHearthDef(), FurnaceCellRoles.SlagTap));

    InvalidOperationException ex = Assert.Throws<InvalidOperationException>(
      () =>
        ExBlockDef
          .Create("iiex", "twodrainfurnacecore")
          .MultiblockLayout(s =>
            s.Origin(0, 0)
              .Legend('C', "iiex:furnace-coldblasthearth-*")
              .Legend('T', "exlib:structurefiller")
              .Role('T', FurnaceCellRoles.MetalTap)
              .Layer(0, "C")
              // The same glyph twice: two drains, one role.
              .Layer(1, "T T")
          )
    );

    Assert.Contains("MetalTap", ex.Message);
    Assert.Contains("2", ex.Message);
  }

  [Fact]
  public void Two_glyphs_cannot_split_one_drain_between_them() {
    // The other route into the same guard: two glyphs sharing a single-cell role. The guard counts
    // drawn cells.
    InvalidOperationException ex = Assert.Throws<InvalidOperationException>(
      () =>
        ExBlockDef
          .Create("iiex", "splitdrainfurnacecore")
          .MultiblockLayout(s =>
            s.Origin(0, 0)
              .Legend('C', "iiex:furnace-coldblasthearth-*")
              .Legend('T', "exlib:structurefiller")
              .Legend('S', "game:air")
              .Role('T', FurnaceCellRoles.SlagTap)
              .Role('S', FurnaceCellRoles.SlagTap)
              .Layer(0, "C")
              .Layer(1, "T S")
          )
    );

    Assert.Contains("SlagTap", ex.Message);
  }

  #endregion

  #region Gas outlets - an absence the drawing states

  [Fact]
  public void The_open_topped_furnaces_mark_no_outlet_and_have_none_to_mark() {
    // No GasOutlet key in the emitted attribute.
    foreach (ExBlockDef def in new[] { CupolaDef(), ColdHearthDef() }) {
      Assert.DoesNotContain(
        FurnaceCellRoles.GasOutlet.ToString(),
        RoleNamesOf(def)
      );
    }

    foreach (string furnace in new[] { "cupola", "coldhearth" }) {
      BlockEntityFurnaceCore core = Shaft(furnace, "north");
      Assert.Empty(core.CellsWithRole(FurnaceCellRoles.GasOutlet));
      Assert.Empty(
        (IReadOnlyList<BlockPos>)
          ReflectionHelpers.GetField(core, "_gasOutlets")!
      );
      // The same footprint answers for roles it does mark: the drawing loaded.
      Assert.NotEmpty(core.CellsWithRole(FurnaceCellRoles.Tuyere));
    }
  }

  [Fact]
  public void No_iwex_furnace_declares_a_gas_outlet_because_none_of_them_vents() {
    // Venting belongs to the hot blast furnace, in smex.
    foreach (
      ExBlockDef def in new[]
      {
        CupolaDef(),
        ColdHearthDef(),
        PuddlingDef(),
        HeatingDef(),
      }
    )
      Assert.Empty(RoleCellsOf(def, FurnaceCellRoles.GasOutlet));
  }

  #endregion

  #region The crucible - the role with no code oracle

  [Theory]
  [InlineData("cupola", "north")]
  [InlineData("cupola", "south")]
  [InlineData("cupola", "east")]
  [InlineData("cupola", "west")]
  [InlineData("coldhearth", "north")]
  [InlineData("coldhearth", "south")]
  [InlineData("coldhearth", "east")]
  [InlineData("coldhearth", "west")]
  public void The_crucible_is_the_course_directly_below_the_burden(
    string furnace,
    string side
  ) {
    // The crucible is the course the charge volume's floor stands in.
    BlockEntityFurnaceCore core = Shaft(furnace, side);

    Assert.NotEmpty(core.PoolCells);
    int floorY = core.ChargeableCells.Min(c => c.Y);
    Assert.All(core.PoolCells, c => Assert.Equal(floorY, c.Y));
  }

  [Theory]
  [InlineData("cupola")]
  [InlineData("coldhearth")]
  public void The_crucible_is_also_chargeable(string furnace) {
    // The bed's first fuel fills the crucible; its pool takes the cell from the pile as it melts.
    BlockEntityFurnaceCore core = Shaft(furnace, "north");

    Assert.NotEmpty(core.PoolCells);
    Assert.All(core.PoolCells, c => Assert.Contains(c, core.ChargeableCells));
  }

  #endregion

  #region The reverberatory hearths

  [Fact]
  public void A_hearth_marks_no_crucible_and_the_old_declaration_pointed_at_brick() {
    // A hearth marks no crucible and pools no metal: SolidProductBlock is null and DrainedMetalUnits
    // is 0 on the firebox branch.
    foreach (BlockEntityFireboxFurnace hearth in Hearths()) {
      Assert.Empty(hearth.PoolCells);
      Assert.Empty(hearth.CellsWithRole(FurnaceCellRoles.Tuyere));
      Assert.Empty(hearth.CellsWithRole(FurnaceCellRoles.GasOutlet));
      // The drawing did load: the role it does mark answers.
      Assert.NotEmpty(hearth.CellsWithRole(FurnaceCellRoles.Firebox));
    }

    Dictionary<Vec3i, string> layout = LayoutOf(HeatingDef());
    Assert.Equal("game:air", At(layout, new Vec3i(0, 1, 0)));
    Assert.Equal(
      "game:refractorybricks-good-tier*",
      At(layout, new Vec3i(1, 1, 0))
    );
  }

  [Fact]
  public void A_hearth_has_no_metal_tap_and_only_the_puddling_furnace_has_a_cinder_tap() {
    // A reverberatory hearth has no metal tap; the puddling furnace's slag tap is its cinder tap and the
    // heating furnace has none.
    foreach (BlockEntityFireboxFurnace hearth in Hearths()) {
      Assert.Empty(hearth.CellsWithRole(FurnaceCellRoles.MetalTap));
      Assert.Null(hearth.MetalTapPos);
      bool puddling = hearth is BlockEntityPuddlingFurnace;
      Assert.Equal(
        puddling ? 1 : 0,
        hearth.CellsWithRole(FurnaceCellRoles.SlagTap).Count()
      );
      Assert.Equal(puddling, hearth.SlagTapPos != null);
      // The drawing loaded: the nulls are an absence, not a read failure.
      Assert.NotEmpty(hearth.CellsWithRole(FurnaceCellRoles.Firebox));
    }

    // The heating hearth reaches no further than local x=1, and its front wall carries no tap.
    Assert.DoesNotContain(new Vec3i(2, 1, 0), LayoutOf(HeatingDef()).Keys);
    Assert.Equal(
      "game:refractorybricks-good-tier*",
      At(LayoutOf(HeatingDef()), new Vec3i(-2, 2, 0))
    );
  }

  /// <summary>Every firebox machine's exact role set, one entry per drawing; none carry the shaft
  /// roles.</summary>
  [Theory]
  [InlineData("puddling")]
  [InlineData("heating")]
  [InlineData("cokeoven")]
  [InlineData("crucible")]
  public void A_firebox_machine_declares_only_the_roles_its_drawing_needs(
    string furnace
  ) {
    (ExBlockDef def, CellRole[] expected) = furnace switch {
      // Sorted by key (ordinal), matching the order MultiblockLayoutBuilder emits them in.
      "puddling" => (
        PuddlingDef(),
        new[]
        {
          FurnaceCellRoles.Firebox,
          FurnaceCellRoles.Flue,
          FurnaceCellRoles.SlagTap,
          CellRoles.NoSnow,
        }
      ),
      "heating" => (
        HeatingDef(),
        new[]
        {
          FurnaceCellRoles.Firebox,
          FurnaceCellRoles.Flue,
          CellRoles.NoSnow,
        }
      ),
      // A sealed retort: no flue.
      "cokeoven" => (CokeOvenDef(), new[] { FurnaceCellRoles.Chargeable }),
      // The only drawing that marks a damper; fire and work share one cell.
      "crucible" => (
        CrucibleDef(),
        new[]
        {
          FurnaceCellRoles.Damper,
          FurnaceCellRoles.Firebox,
          FurnaceCellRoles.Flue,
          CellRoles.NoSnow,
        }
      ),
      _ => throw new KeyNotFoundException(furnace),
    };

    List<string> names = RoleNamesOf(def);

    Assert.Equal(expected.Select(r => r.ToString()), names);
    // The puddling furnace's cinder tap is the one shaft role a firebox machine declares.
    foreach (CellRole role in Migrated)
      if (furnace != "puddling" || role != FurnaceCellRoles.SlagTap)
        Assert.DoesNotContain(role.ToString(), names);

    foreach (CellRole role in expected)
      Assert.NotEmpty(RoleCellsOf(def, role));
  }

  [Fact]
  public void A_hearth_draws_no_blast_and_vents_through_nothing_plumbed() {
    // The branch invariant, stated against the fields the lit tick walks, not the accessor.
    // ScanForOutlets must be called explicitly: it does not run for a raised-but-incomplete hearth.
    foreach (BlockEntityFireboxFurnace hearth in Hearths()) {
      ReflectionHelpers.Invoke(hearth, "ScanForOutlets");

      Assert.Empty(
        (IReadOnlyList<BlockPos>)ReflectionHelpers.GetField(hearth, "_tuyeres")!
      );
      Assert.Empty(
        (IReadOnlyList<BlockPos>)
          ReflectionHelpers.GetField(hearth, "_gasOutlets")!
      );
    }

    // Control: the same call fills the field on a furnace that marks tuyeres.
    BlockEntityFurnaceCore shaft = ColdHearth("north");
    ReflectionHelpers.SetField(
      shaft,
      "_tuyeres",
      (IReadOnlyList<BlockPos>)new List<BlockPos>()
    );
    ReflectionHelpers.Invoke(shaft, "ScanForOutlets");
    Assert.NotEmpty(
      (IReadOnlyList<BlockPos>)ReflectionHelpers.GetField(shaft, "_tuyeres")!
    );
  }

  #endregion

  #region Rotation

  private static readonly string[] Sides = ["north", "east", "south", "west"];

  [Fact]
  public void The_four_facings_are_four_different_tuyere_and_tap_footprints() {
    // The guard a per-facing theory cannot state: a mapping that ignores the angle agrees with itself
    // everywhere.

    // The cupola's two tuyeres are a half-turn pair: two footprints, not four.
    Assert.Equal(
      2,
      Sides
        .Select(s => Render(Cupola(s).CellsWithRole(FurnaceCellRoles.Tuyere)))
        .Distinct()
        .Count()
    );
    Assert.Equal(
      4,
      Sides.Select(s => Cupola(s).MetalTapPos!.ToString()).Distinct().Count()
    );
    // Two, not four: the cold furnace's crucible spans the full hearth width, symmetric under a half turn.
    Assert.Equal(
      2,
      Sides.Select(s => Render(ColdHearth(s).PoolCells)).Distinct().Count()
    );
    Assert.NotEqual(
      Render(ColdHearth("north").PoolCells),
      Render(ColdHearth("east").PoolCells)
    );
    // The taps are the only four-way case: each is a single off-axis cell.
    // A reversed rotation still passes at 0 and 180, not here.
    Assert.Equal(
      4,
      Sides
        .Select(s => ColdHearth(s).MetalTapPos!.ToString())
        .Distinct()
        .Count()
    );
    Assert.Equal(
      4,
      Sides.Select(s => ColdHearth(s).SlagTapPos!.ToString()).Distinct().Count()
    );
  }

  [Fact]
  public void The_cupolas_one_cell_crucible_is_its_own_image_at_every_facing() {
    // The degenerate case: (0,1,0) is on the axis of rotation.
    foreach (string side in Sides)
      Assert.Equal(
        Render([Anchor.AddCopy(0, 1, 0)]),
        Render(Cupola(side).PoolCells)
      );
  }

  #endregion
  #region The shaft box, derived from the fuel roles

  // The shaft box is the bounding box of cells marked Chargeable (a shaft) or Firebox (a hearth);
  // nothing declares it directly.

  /// <summary>The structure-local box corners each furnace is expected to have.</summary>
  private static (Vec3i Min, Vec3i Max) BoxBefore(string furnace) =>
    furnace switch {
      "cupola" => (new Vec3i(0, 1, 0), new Vec3i(0, 5, 0)),
      "coldhearth" => (new Vec3i(-1, 1, -1), new Vec3i(1, 8, 1)),
      "puddling" => (new Vec3i(-2, 1, -1), new Vec3i(-2, 1, 0)),
      "heating" => (new Vec3i(-5, 1, -1), new Vec3i(-5, 1, 0)),
      _ => throw new KeyNotFoundException(furnace),
    };

  private static BlockEntityFurnaceCore AnyFurnace(
    string furnace,
    string side
  ) =>
    furnace switch {
      "cupola" => Cupola(side),
      "coldhearth" => ColdHearth(side),
      "puddling" or "heating" => Hearth(furnace, side),
      _ => throw new KeyNotFoundException(furnace),
    };

  /// <summary>One hearth at a chosen facing - <see cref="Hearths"/> raises both at north only.</summary>
  private static BlockEntityFireboxFurnace Hearth(string furnace, string side) {
    if (furnace == "puddling") {
      var puddling = new BlockEntityPuddlingFurnace();
      Stand(
        puddling,
        PuddlingDef(),
        Anchor,
        "iiex:furnace-puddlinghearth",
        side,
        complete: false
      );
      return puddling;
    }

    var heating = new BlockEntityHeatingFurnace();
    Stand(
      heating,
      HeatingDef(),
      Anchor,
      "iiex:furnace-heatingcore-tier1",
      side,
      complete: false
    );
    return heating;
  }

  [Theory]
  [InlineData("cupola", "north")]
  [InlineData("cupola", "south")]
  [InlineData("cupola", "east")]
  [InlineData("cupola", "west")]
  [InlineData("coldhearth", "north")]
  [InlineData("coldhearth", "south")]
  [InlineData("coldhearth", "east")]
  [InlineData("coldhearth", "west")]
  [InlineData("puddling", "north")]
  [InlineData("puddling", "south")]
  [InlineData("puddling", "east")]
  [InlineData("puddling", "west")]
  [InlineData("heating", "north")]
  [InlineData("heating", "south")]
  [InlineData("heating", "east")]
  [InlineData("heating", "west")]
  public void The_shaft_box_is_exactly_the_corners_the_deleted_members_held(
    string furnace,
    string side
  ) {
    // Structure-local corners: the same answer at all four facings.
    BlockEntityFurnaceCore core = AnyFurnace(furnace, side);
    var (min, max) = BoxBefore(furnace);

    Assert.Equal(
      $"{furnace}: ({min}, {max})",
      $"{furnace}: {ShaftBoxOf(core)}"
    );
  }

  [Theory]
  [InlineData("cupola")]
  [InlineData("coldhearth")]
  [InlineData("puddling")]
  [InlineData("heating")]
  public void The_world_box_is_the_local_corners_rotated_and_re_sorted_per_axis(
    string furnace
  ) {
    // Rotating a corner pair can swap either horizontal axis; ShaftBounds() re-sorts min/max after
    // rotation.
    var (localMin, localMax) = BoxBefore(furnace);

    foreach (string side in Sides) {
      int angle = AngleFromSide(side);
      Vec3i a = ExOrientation.RotateOffset(localMin, angle);
      Vec3i b = ExOrientation.RotateOffset(localMax, angle);

      var (min, max) = WorldBoxOf(AnyFurnace(furnace, side))!.Value;

      Assert.Equal(
        $"{side}: ({Anchor.X + Math.Min(a.X, b.X)},{Anchor.Y + Math.Min(a.Y, b.Y)},"
          + $"{Anchor.Z + Math.Min(a.Z, b.Z)})..({Anchor.X + Math.Max(a.X, b.X)},"
          + $"{Anchor.Y + Math.Max(a.Y, b.Y)},{Anchor.Z + Math.Max(a.Z, b.Z)})",
        $"{side}: ({min.X},{min.Y},{min.Z})..({max.X},{max.Y},{max.Z})"
      );

      // The box is never inverted on any axis.
      Assert.True(
        min.X <= max.X && min.Y <= max.Y && min.Z <= max.Z,
        $"{furnace} at {side}: the world box is inverted - ({min.X},{min.Y},{min.Z}) is not below "
          + $"({max.X},{max.Y},{max.Z})"
      );
    }
  }

  [Fact]
  public void The_box_is_the_fuel_roles_own_bounds_and_not_a_role_beside_them() {
    // The derivation, not only its result: bounds of Chargeable/Firebox, not any other role on the
    // same drawing.
    BlockEntityBlastFurnaceCold cold = ColdHearth("north");
    Assert.Equal(AuthoredFuelBox(ColdHearthDef()), ShaftBoxOf(cold));

    foreach (CellRole other in Migrated)
      Assert.NotEqual(
        $"{other}: {ShaftBoxOf(cold)}",
        $"{other}: {LocalBoundsOf(ColdHearthDef(), other)}"
      );

    // Hearths mark no Chargeable cell; the box comes from Firebox alone.
    foreach (BlockEntityFireboxFurnace hearth in Hearths()) {
      Assert.Empty(hearth.CellsWithRole(FurnaceCellRoles.Chargeable));
      Assert.NotEmpty(hearth.CellsWithRole(FurnaceCellRoles.Firebox));
      Assert.NotNull(ShaftBoxOf(hearth));
    }
  }

  /// <summary>The bounding box of one role's authored cells, read off the emitted attribute, or null
  /// when the drawing marks none.</summary>
  private static (Vec3i, Vec3i)? LocalBoundsOf(ExBlockDef def, CellRole role) {
    List<Vec3i> cells = RoleCellsOf(def, role);
    return cells.Count == 0
      ? null
      : (
        new Vec3i(
          cells.Min(c => c.X),
          cells.Min(c => c.Y),
          cells.Min(c => c.Z)
        ),
        new Vec3i(cells.Max(c => c.X), cells.Max(c => c.Y), cells.Max(c => c.Z))
      );
  }

  /// <summary>A shaft furnace whose real shaft glyph carries no fuel role.</summary>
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

  [Fact]
  public void A_drawing_that_marks_no_fuel_cell_has_no_box_and_nothing_throws() {
    // No corner pair means empty: re-sorting normalises an impossible pair into a real box at the origin.
    var core = new BlockEntityBlastFurnaceCold();
    Stand(
      core,
      NoFuelRoleDef(),
      Anchor,
      "iiex:furnace-coldblasthearth",
      "north"
    );

    Assert.Null(ShaftBoxOf(core));
    Assert.Null(WorldBoxOf(core));
    Assert.Empty(core.ShaftColumns);
    Assert.Equal(0, core.ShaftChargeUnits);
    Assert.Null(core.ChargeColumnAt(0, 0));
    Assert.Null(core.ChargeColumnAt(Anchor.AddCopy(0, 1, 0), out int index));
    Assert.Equal(-1, index);

    // FromTreeAttributes runs before Initialize; the shaft must tolerate building no columns here.
    var tree = new TreeAttribute();
    core.ToTreeAttributes(tree);
    Assert.DoesNotContain(tree.Keys, k => k.StartsWith("chargeCol"));
    core.FromTreeAttributes(tree, core.Api.World);
    Assert.Empty(core.ShaftColumns);
  }

  [Fact]
  public void A_box_derived_before_the_layout_arrives_is_never_memoised() {
    // The cache must not depend on Block being assigned before FromTreeAttributes runs.
    var core = new BlockEntityBlastFurnaceCold();
    Orient(core, "iiex:furnace-coldblasthearth-n", "north"); // a block with no attributes at all
    Assert.Null(ShaftBoxOf(core));
    Assert.Empty(core.ShaftColumns);

    // The layout arrives late; the furnace recovers.
    Stand(
      core,
      ColdHearthDef(),
      Anchor,
      "iiex:furnace-coldblasthearth",
      "north"
    );
    Assert.Equal(BoxBefore("coldhearth"), ShaftBoxOf(core)!.Value);
    Assert.Equal(9, core.ShaftColumns.Count);
  }

  #endregion
}
