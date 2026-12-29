using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>Cross-checks the cold blast furnace and the cupola against their shipped multiblock layouts, facing north.</summary>
public class FurnaceGeometryTests {
  #region Furnace standup

  /// <summary>The cupola's block entity, oriented north.</summary>
  private static BlockEntityCupolaFurnace CupolaFurnace() {
    var be = new BlockEntityCupolaFurnace { Pos = new BlockPos(0, 16, 0) };
    OrientWithLayout(be, CupolaDef(), "iiex:furnace-cupolahearth-n", "north");
    return be;
  }

  private static ExBlockDef CupolaDef() =>
    BlockCupolaHearth.Definitions("iiex").Single();

  private static ExBlockDef ColdDef() =>
    BlockColdBlastHearth.Definitions("iiex").Single();

  /// <summary>The cold furnace on its hearth part, oriented north.</summary>
  private static BlockEntityBlastFurnaceCold ColdFurnace() {
    var be = new BlockEntityBlastFurnaceCold { Pos = new BlockPos(0, 16, 0) };
    OrientWithLayout(be, ColdDef(), "iiex:furnace-coldblasthearth-n", "north");
    return be;
  }

  #endregion

  #region Cold blast furnace

  private static bool Accepts(string wanted, string code) =>
    WildcardUtil.Match(new AssetLocation(wanted), new AssetLocation(code));

  [Fact]
  public void Core_sits_in_the_centre_of_the_first_layer() {
    Dictionary<Vec3i, string> layout = LayoutOf(ColdDef());
    List<Vec3i> first = layout.Keys.Where(c => c.Y == 0).ToList();

    Assert.StartsWith(
      "iiex:furnace-coldblasthearth",
      layout[new Vec3i(0, 0, 0)]
    );
    Assert.Equal((-3, 3), (first.Min(c => c.X), first.Max(c => c.X)));
    Assert.Equal((-3, 3), (first.Min(c => c.Z), first.Max(c => c.Z)));
    foreach (
      Vec3i side in new[]
      {
        new Vec3i(1, 0, 0),
        new Vec3i(-1, 0, 0),
        new Vec3i(0, 0, 1),
        new Vec3i(0, 0, -1),
      }
    )
      Assert.Contains(side, first);
  }

  [Fact]
  public void Lining_cell_refuses_common_brick() {
    // A bosh cell beside the charge column is lining: refractory only.
    string wanted = LayoutOf(ColdDef())[new Vec3i(-2, 3, 0)];

    Assert.True(Accepts(wanted, "game:refractorybricks-good-tier2"));
    Assert.False(Accepts(wanted, "game:brickcourse-four-running-black"));
  }

  // Fails when y9 keeps a lining cell (mutant: '#' left on y9).
  [Fact]
  public void The_cold_blast_wall_is_56_lining_cells_under_a_y9_of_any_brick() {
    Dictionary<Vec3i, string> layout = LayoutOf(ColdDef());

    Assert.Equal(409, layout.Count);
    Assert.Equal(56, layout.Values.Count(w => w == IiexCodes.Lining));
    foreach ((int x, int z) in new[] { (0, -1), (-1, 0), (1, 0), (0, 1) }) {
      string wanted = layout[new Vec3i(x, 9, z)];
      Assert.True(Accepts(wanted, "game:brickcourse-four-running-black"));
      Assert.True(Accepts(wanted, "game:refractorybricks-good-tier1"));
    }
  }

  #endregion

  #region Cupola

  /// <summary>The cupola's tuyere, taps and shaft column must land on their matching layout glyph.</summary>
  [Fact]
  public void Cupola_offsets_line_up_with_its_layout() =>
    AssertFurnaceGeometry(
      CupolaFurnace(),
      CupolaDef(),
      IiexBlocks.FurnaceCupolahearth.WithSide(BlockFacing.NORTH),
      "cupola",
      TapGlyphs.Cupola,
      [ShaftGlyph, HearthGlyph]
    );

  [Fact]
  public void Cupola_declares_two_tuyeres_and_no_exhaust_outlets() {
    Assert.Equal(2, RoleCellsOf(CupolaDef(), FurnaceCellRoles.Tuyere).Count);
    AssertNoExhaustOutlets(CupolaDef());
  }

  [Fact]
  public void Cupola_core_is_centred_in_a_3x3_first_layer() {
    Dictionary<Vec3i, string> layout = LayoutOf(CupolaDef());
    List<Vec3i> first = layout.Keys.Where(c => c.Y == 0).ToList();

    Assert.StartsWith("iiex:furnace-cupolahearth", layout[new Vec3i(0, 0, 0)]);
    Assert.Equal((-1, 1), (first.Min(c => c.X), first.Max(c => c.X)));
    Assert.Equal((-1, 1), (first.Min(c => c.Z), first.Max(c => c.Z)));
    Assert.Equal(9, first.Count);
  }

  [Fact]
  public void Cupola_hearth_cells_carry_its_taps_and_tuyeres() {
    Assert.Equal(
      [new Vec3i(-1, 1, 0)],
      RoleCellsOf(CupolaDef(), FurnaceCellRoles.MetalTap)
    );
    Assert.Empty(RoleCellsOf(CupolaDef(), FurnaceCellRoles.SlagTap));
  }

  [Fact]
  public void Cupola_has_tuyeres_north_and_south() {
    List<Vec3i> tuyeres = RoleCellsOf(CupolaDef(), FurnaceCellRoles.Tuyere)
      .OrderBy(c => c.Z)
      .ToList();

    Assert.Equal([new Vec3i(0, 2, -1), new Vec3i(0, 2, 1)], tuyeres);
  }

  #endregion

  #region Cold blast furnace on its hearth part

  [Fact]
  public void Coldhearth_offsets_line_up_with_its_layout() =>
    AssertFurnaceGeometry(
      ColdFurnace(),
      ColdDef(),
      IiexBlocks.FurnaceColdblasthearth.WithSide(BlockFacing.NORTH),
      "cold furnace on hearth",
      TapGlyphs.ColdBlast,
      [ShaftGlyph, HearthGlyph]
    );

  [Fact]
  public void Coldhearth_declares_no_exhaust_outlets() =>
    AssertNoExhaustOutlets(ColdDef());

  [Fact]
  public void Coldhearth_cells_carry_its_taps_and_tuyeres() {
    Assert.Equal(
      [new Vec3i(2, 1, 0)],
      RoleCellsOf(ColdDef(), FurnaceCellRoles.MetalTap)
    );
    Assert.Equal(
      [new Vec3i(-2, 1, 0)],
      RoleCellsOf(ColdDef(), FurnaceCellRoles.SlagTap)
    );
    Assert.Equal(
      [new Vec3i(0, 2, -2), new Vec3i(0, 2, 2)],
      RoleCellsOf(ColdDef(), FurnaceCellRoles.Tuyere).OrderBy(c => c.Z).ToList()
    );
  }

  #endregion

  #region Structure fillers

  [Theory]
  [InlineData("cold")]
  [InlineData("cupola")]
  public void Filler_cells_name_the_real_filler_block(string furnace) {
    var layout = LayoutOf(
      furnace switch {
        "cold" => ColdDef(),
        _ => CupolaDef(),
      }
    );

    Assert.DoesNotContain(layout.Values, code => code.Contains("filler-block"));
    Assert.Contains("exlib:structurefiller", layout.Values);
  }

  #endregion
}
