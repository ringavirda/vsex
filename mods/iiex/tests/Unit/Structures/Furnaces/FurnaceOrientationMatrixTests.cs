using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Kilns;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the cold blast furnace's and the cupola's functional cells across all four facings.</summary>
public class FurnaceOrientationMatrixTests {
  // No [Theory] argument or generic constraint may name a game type: xUnit's discovery reflection runs
  // before VsAssemblyResolver registers.
  #region Cold blast furnace

  [Theory]
  [InlineData("north")]
  [InlineData("south")]
  [InlineData("east")]
  [InlineData("west")]
  public void Cold_furnace_functional_cells_track_its_orientation(string side) {
    var be = new BlockEntityBlastFurnaceCold { Pos = new BlockPos(0, 16, 0) };
    OrientWithLayout(
      be,
      BlockColdBlastHearth.Definitions("iiex").Single(),
      $"iiex:furnace-coldblasthearth-{side}",
      side
    );
    AssertFurnaceMatrix(
      be,
      BlockColdBlastHearth.Definitions("iiex").Single(),
      IiexBlocks.FurnaceColdblasthearth.WithSide(BlockFacing.NORTH),
      side,
      TapGlyphs.ColdBlast
    );
  }

  #endregion

  #region Cupola

  [Theory]
  [InlineData("north")]
  [InlineData("south")]
  [InlineData("east")]
  [InlineData("west")]
  public void Cupola_functional_cells_track_its_orientation(string side) {
    var be = new BlockEntityCupolaFurnace { Pos = new BlockPos(0, 16, 0) };
    OrientWithLayout(
      be,
      BlockCupolaHearth.Definitions("iiex").Single(),
      $"iiex:furnace-cupolahearth-{side}",
      side
    );
    AssertFurnaceMatrix(
      be,
      BlockCupolaHearth.Definitions("iiex").Single(),
      IiexBlocks.FurnaceCupolahearth.WithSide(BlockFacing.NORTH),
      side,
      TapGlyphs.Cupola
    );
  }

  #endregion

  #region Shaft columns

  /// <summary>A cold furnace with a lopsided, asymmetric shaft: 3 cells on x, 4 on z, off-centre on both.</summary>
  private static ExBlockDef LopsidedDef() =>
    ShaftBoxDef(new Vec3i(-2, 1, -1), new Vec3i(0, 5, 2));

  /// <summary>A furnace's charge columns stand over the world cells its facing puts them on.</summary>
  [Theory]
  [InlineData("north")]
  [InlineData("south")]
  [InlineData("east")]
  [InlineData("west")]
  public void Shaft_columns_stand_over_the_world_cells_the_facing_puts_them_on(
    string side
  ) {
    var be = new BlockEntityBlastFurnaceCold { Pos = new BlockPos(0, 16, 0) };
    OrientWithLayout(
      be,
      LopsidedDef(),
      $"iiex:furnace-coldblasthearth-{side}",
      side
    );
    int angle = AngleFromSide(side);
    const int floor = 1;

    var expected = new List<(int X, int Z)>();
    for (int x = -2; x <= 0; x++)
      for (int z = -1; z <= 2; z++) {
        Vec3i r = ExOrientation.RotateOffset(new Vec3i(x, floor, z), angle);
        expected.Add((be.Pos.X + r.X, be.Pos.Z + r.Z));
      }

    var actual = be.ShaftColumns.Keys.Select(k => {
      BlockPos world = Global(be, new Vec3i(k.X, floor, k.Z));
      return (X: world.X, Z: world.Z);
    });

    Assert.Equal(12, expected.Count);
    Assert.Equal(
      expected.OrderBy(c => c.X).ThenBy(c => c.Z),
      actual.OrderBy(c => c.X).ThenBy(c => c.Z)
    );
  }

  #endregion

  #region Calcining kiln

  [Theory]
  [InlineData("north")]
  [InlineData("south")]
  [InlineData("east")]
  [InlineData("west")]
  public void Kiln_columns_stand_over_the_ring_the_facing_puts_them_on(
    string side
  ) {
    var kiln = new BlockEntityCalciningKiln { Pos = new BlockPos(0, 16, 0) };
    OrientWithLayout(
      kiln,
      BlockKilnCore.Definitions("iiex").First(),
      $"iiex:furnace-kilncore-fire-{side}",
      side
    );

    var expected = new List<(int X, int Z)>();
    foreach (int x in new[] { -1, 0, 1 })
      foreach (int z in new[] { -1, 0, 1 }) {
        if (x == 0 && z == 0)
          continue;
        Vec3i r = ExOrientation.RotateOffset(
          new Vec3i(x, 1, z),
          AngleFromSide(side)
        );
        expected.Add((kiln.Pos.X + r.X, kiln.Pos.Z + r.Z));
      }

    var actual = kiln
      .ChargeableCells.Where(c => c.Y == 17)
      .Select(c => (c.X, c.Z));

    Assert.Equal(8, expected.Count);
    Assert.Equal(
      expected.OrderBy(c => c.X).ThenBy(c => c.Z),
      actual.OrderBy(c => c.X).ThenBy(c => c.Z)
    );
  }

  #endregion
}
