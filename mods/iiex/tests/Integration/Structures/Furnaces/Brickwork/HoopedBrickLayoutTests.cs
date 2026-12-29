using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>The hooped brick in the cupola's layout: which glyphs take which hooped blocks, and the cupola forming in them.</summary>
public class HoopedBrickLayoutTests {
  private static ExBlockDef CupolaDef() =>
    BlockCupolaHearth.Definitions("iiex").Single();

  private static bool Accepts(string wanted, string code) =>
    WildcardUtil.Match(new AssetLocation(wanted), new AssetLocation(code));

  private static Dictionary<(int X, int Y, int Z), string> Cells() =>
    LayoutOf(CupolaDef())
      .ToDictionary(e => (e.Key.X, e.Key.Y, e.Key.Z), e => e.Value);

  private static string SideCell() => Cells()[(0, 3, -1)];

  private static string CornerCell() => Cells()[(-1, 3, -1)];

  [Fact]
  // Fails when the cupola's layout is not 74 cells with the hearth principal at its origin and the top part's principal at (1, 5, 0), the laid courses are not 8 cells to be lined and 8 corners, or a ring cell of y8 is in it.
  public void The_cupola_is_ten_layers_on_its_hearth() {
    var cells = Cells();

    Assert.Equal(74, cells.Count);
    Assert.StartsWith("iiex:furnace-cupolahearth", cells[(0, 0, 0)]);
    Assert.StartsWith("iiex:furnace-cupolatop-", cells[(1, 5, 0)]);
    Assert.Equal(8, cells.Values.Count(c => c == IiexCodes.CupolaLining));
    Assert.Equal(8, cells.Values.Count(c => c == IiexCodes.Hooped));
    Assert.Equal(IiexCodes.CupolaLining, SideCell());
    Assert.Equal(IiexCodes.Hooped, CornerCell());
    Assert.DoesNotContain((1, 8, 0), cells.Keys);
  }

  [Theory]
  [InlineData("iiex:hoopedbrick-face-tier1-n")]
  [InlineData("iiex:hoopedbrick-corner-tier3-w")]
  [InlineData("iiex:hoopedbrick-plain-tier2-n")]
  [InlineData("iiex:bandedbrick-face-tier1-e")]
  [InlineData("iiex:bandedbrick-corner-tier2-s")]
  [InlineData("iiex:bandedbrick-plain-tier3")]
  [InlineData("iiex:hoopedbrick-linedface-red-n")]
  [InlineData("iiex:bandedbrick-linedface-fire-w")]
  // Fails when a middle cell refuses a bound refractory brick of some tier, or a lined brick of either family.
  public void The_side_cell_takes_a_lined_or_refractory_bound_brick(
    string code
  ) => Assert.True(Accepts(SideCell(), code));

  [Theory]
  [InlineData("iiex:bandedbrick-lined-red-n")]
  [InlineData("iiex:bandedbrick-face-red-n")]
  [InlineData("iiex:bandedbrick-plain-fire")]
  [InlineData("iiex:hoopedbrick-face-red-n")]
  [InlineData("iiex:hoopedbrick-plain-fire-n")]
  [InlineData("iiex:hoopedbrick-thin-tier2-n")]
  [InlineData("game:refractorybricks-good-tier2")]
  // Fails when a middle cell takes a common brick still to line, a lined one without its iron, a thin hoop or a brick without iron.
  public void The_side_cell_refuses_other_bricks(string code) =>
    Assert.False(Accepts(SideCell(), code));

  [Theory]
  [InlineData("iiex:hoopedbrick-face-tier1-n")]
  [InlineData("iiex:hoopedbrick-corner-black-w")]
  [InlineData("iiex:hoopedbrick-plain-clinker-n")]
  [InlineData("iiex:hoopedbrick-face-fire-e")]
  [InlineData("iiex:bandedbrick-face-brown-s")]
  [InlineData("iiex:bandedbrick-corner-clinkerrough-n")]
  [InlineData("iiex:bandedbrick-plain-tan")]
  [InlineData("iiex:bandedbrick-plain-tier2")]
  // Fails when a corner refuses a brick of some colour or tier with either iron.
  public void The_corner_cell_takes_any_bound_brick(string code) =>
    Assert.True(Accepts(CornerCell(), code));

  [Theory]
  [InlineData("iiex:hoopedbrick-thin-tier2-n")]
  [InlineData("iiex:hoopedbrick-thinplain-red-n")]
  [InlineData("iiex:bandedbrick-thincorner-red-n")]
  [InlineData("game:brickcourse-four-running-red")]
  [InlineData("game:claybricks-good-fire")]
  [InlineData("game:refractorybricks-good-tier2")]
  // Fails when a corner takes a thin iron or a brick without iron.
  public void The_corner_cell_refuses_other_bricks(string code) =>
    Assert.False(Accepts(CornerCell(), code));

  /// <summary>Raises the cupola with every brick cell filled in hooped brick of <paramref name="brickTier"/>, and the top part's principal when <paramref name="withTop"/>, plain refractory brick in its cell otherwise; returns the cells the layout does not take, a cell that only waits for its irons not counted.</summary>
  private static int MissingWhenRaised(
    string brickTier = "tier1",
    bool withTop = false
  ) {
    var world = new TestWorld();
    var core = new BlockEntityCupolaFurnace {
      Pos = new BlockPos(0, 16, 0),
      Block = TestBlocks.Configure(
        new Block(),
        "iiex:furnace-cupolahearth-n",
        1,
        ("side", "n")
      ),
    };
    world.Place(core.Pos, core.Block, core);
    world.Attach(core);
    StructureRig rig = StructureRig.Around(world, core, CupolaDef(), angle: 0);

    int id = 200;
    foreach ((BlockPos pos, string wanted) in rig.Cells) {
      string? code =
        wanted is IiexCodes.CupolaLining or IiexCodes.Hooped
          ? $"iiex:hoopedbrick-corner-{brickTier}-w"
        : wanted.StartsWith("iiex:furnace-cupolatop-")
          ? (withTop ? wanted : "game:refractorybricks-good-tier2")
        : null;
      if (code != null)
        rig.Occupy(pos, TestBlocks.Configure(new Block(), code, id++));
    }
    rig.Raise();
    var missing = new List<BlockEntityMultiblockStructure.MissingCell>();
    core.IncompleteBlockCount(missing.Add);
    return missing.Count(c => !c.Unfinished);
  }

  [Fact]
  // Fails when the cupola's layout does not take the top part in its cell, or the tier1 courses leave a cell unsatisfied.
  public void The_cupola_forms_with_tier1_courses_and_its_top() =>
    Assert.Equal(0, MissingWhenRaised("tier1", withTop: true));

  [Fact]
  // Fails when the cupola forms with plain brick in the top's cell, so the charging cell stays open.
  public void The_cupola_does_not_form_without_its_top() =>
    Assert.Equal(1, MissingWhenRaised());

  [Fact]
  // Fails when a cell of the cold furnace's layout takes a hooped glyph.
  public void The_cold_furnace_takes_no_hooped_brick() =>
    Assert.DoesNotContain(
      IiexCodes.Hooped,
      LayoutOf(BlockColdBlastHearth.Definitions("iiex").Single()).Values
    );
}
