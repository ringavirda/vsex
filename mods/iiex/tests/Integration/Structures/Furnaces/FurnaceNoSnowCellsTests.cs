using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>A formed or reloaded furnace marks its <see cref="CellRoles.NoSnow"/> cells in
/// <see cref="NoSnowCells"/>; which cells a layout marks is <c>OpenLayoutCellGuards</c>'.</summary>
public class FurnaceNoSnowCellsTests {
  private static ExBlockDef Def(string furnace) =>
    furnace switch {
      "cupola" => BlockCupolaHearth.Definitions("iiex").Single(),
      _ => BlockColdBlastHearth.Definitions("iiex").Single(),
    };

  // Fails when the hearth part's layout stops marking its core and pool cells.
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void A_formed_cold_blast_hearth_keeps_snow_off_its_core_and_pool(
    string side
  ) {
    var anchor = new BlockPos(9500 + 100 * AngleFromSide(side), 16, 0);
    var core = new BlockEntityBlastFurnaceCold();
    Stand(
      core,
      Def("coldhearth"),
      anchor,
      "iiex:furnace-coldblasthearth",
      side
    );

    BlockPos At(int x, int y, int z) {
      Vec3i r = ExOrientation.RotateOffset(
        new Vec3i(x, y, z),
        AngleFromSide(side)
      );
      return anchor.AddCopy(r.X, r.Y, r.Z);
    }

    Assert.True(NoSnowCells.IsMarked(At(0, 0, 0)));
    Assert.True(NoSnowCells.IsMarked(At(-1, 1, 0)));
    Assert.True(NoSnowCells.IsMarked(At(0, 1, 0)));
    Assert.True(NoSnowCells.IsMarked(At(1, 1, 0)));
    Assert.False(NoSnowCells.IsMarked(At(0, 2, 0)));
  }

  // Fails when the hearth part's ledges replace its layout's cells or are left out.
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void A_formed_cold_blast_hearth_keeps_snow_off_its_ledges(string side) {
    var anchor = new BlockPos(10500 + 100 * AngleFromSide(side), 16, 0);
    Stand(
      new BlockEntityBlastFurnaceCold(),
      Def("coldhearth"),
      anchor,
      "iiex:furnace-coldblasthearth",
      side
    );
    List<(int X, int Z)> ring =
    [
      .. from x in Enumerable.Range(-3, 7)
      from z in Enumerable.Range(-3, 7)
      where Math.Abs(x) == 3 || Math.Abs(z) == 3
      select (x, z),
    ];

    BlockPos At(int x, int y, int z) {
      Vec3i r = ExOrientation.RotateOffset(
        new Vec3i(x, y, z),
        AngleFromSide(side)
      );
      return anchor.AddCopy(r.X, r.Y, r.Z);
    }

    Assert.Equal(24, ring.Count);
    Assert.All(ring, c => Assert.True(NoSnowCells.IsMarked(At(c.X, 6, c.Z))));
    Assert.All(ring, c => Assert.False(NoSnowCells.IsMarked(At(c.X, 5, c.Z))));
    Assert.False(NoSnowCells.IsMarked(At(2, 6, 0)));
    Assert.True(NoSnowCells.IsMarked(At(0, 0, 0)));
    Assert.True(NoSnowCells.IsMarked(At(1, 1, 0)));
  }

  // Fails when Initialize stops marking a structure FromTreeAttributes loaded while Api was null.
  [Theory]
  [InlineData("cupola", "iiex:furnace-cupolahearth", 9800)]
  [InlineData("coldhearth", "iiex:furnace-coldblasthearth", 10000)]
  public void A_reloaded_furnace_marks_its_cells_again(
    string furnace,
    string blockCode,
    int x
  ) {
    var anchor = new BlockPos(x, 16, 0);
    BlockEntityMultiblockStructure core =
      furnace == "cupola"
        ? new BlockEntityCupolaFurnace()
        : new BlockEntityBlastFurnaceCold();
    StructureRig rig = Stand(core, Def(furnace), anchor, blockCode, "north");

    rig.World.Reload(anchor);

    Assert.True(NoSnowCells.IsMarked(anchor));
    Assert.True(NoSnowCells.IsMarked(anchor.UpCopy()));
  }
}
