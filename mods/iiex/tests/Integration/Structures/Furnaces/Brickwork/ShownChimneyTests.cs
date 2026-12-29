using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shown structure of the mod's megablocks, read from the footprints and shapes they ship with.</summary>
[Collection(IiexWorldCollection.Name)]
public class ShownChimneyTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private static readonly BlockPos At = new(16, 100, 16);

  private List<(BlockPos At, int Color, bool Principal)> Shown(
    BlockFilledMegastructure top
  ) =>
    StructureFillers.PartOutline(
      shared.World.ClientApi,
      top,
      At,
      top.StructureAngle,
      7
    );

  // The chimney stands over the middle of the top, one cell from the principal, and its courses are the part's own
  // cells. Mutation: PartOutline leaves out the footprint's cells three courses up.
  [Theory]
  [InlineData("coldblasttop", 1, "n")]
  [InlineData("coldblasttop", 1, "e")]
  [InlineData("coldblasttop", 1, "s")]
  [InlineData("coldblasttop", 1, "w")]
  [InlineData("cupolatop", -1, "n")]
  [InlineData("cupolatop", -1, "e")]
  [InlineData("cupolatop", -1, "s")]
  [InlineData("cupolatop", -1, "w")]
  public void The_two_chimney_courses_are_shown_as_wide_as_their_brick(
    string part,
    int chimney,
    string side
  ) {
    var top = (BlockFilledMegastructure)
      shared.World.World.GetBlock(
        new AssetLocation($"iiex:furnace-{part}-{side}")
      );
    var expected =
      from y in new[] { 3, 4 }
      from x in new[] { -1, 0, 1 }
      from z in new[] { -1, 0, 1 }
      let turned = ExOrientation.RotateOffset(
        chimney + x,
        y,
        z,
        top.StructureAngle
      )
      select At.AddCopy(turned.X, turned.Y, turned.Z).ToString();

    var shown = Shown(top);

    Assert.Equal(
      expected.Order(),
      shown
        .Where(c => c.At.Y - At.Y is 3 or 4)
        .Select(c => c.At.ToString())
        .Order()
    );
    Assert.All(
      shown,
      c => Assert.Equal((7, c.At.Equals(At)), (c.Color, c.Principal))
    );
  }

  // Mutation: a cell is taken as buried without looking at its side faces.
  [Fact]
  public void Every_megablock_is_shown_in_its_own_cells() {
    List<Block> hosts =
    [
      .. shared.World.World.Blocks.Where(b =>
        b?.Code != null && b is IFillerHost
      ),
    ];
    Premise.NotEmpty(hosts, "megablocks");

    Assert.Empty(
      hosts
        .Where(b =>
          BuriedCells.Round(shared.World.ClientApi, (IFillerHost)b).Count > 0
        )
        .Select(b => b.Code.ToString())
    );
  }
}
