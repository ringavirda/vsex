using System.Collections.Generic;
using System.Linq;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.Recipes.Grid;
using Vintagestory.API.Common;
using Vintagestory.API.Util;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>The puddling furnace's foot, each cell naming the brick its duty wants.</summary>
public class PuddlingFootTests {
  private static readonly (int X, int Y, int Z)[] Floor =
  [
    (2, 0, -1),
    (3, 0, -1),
  ];

  private static readonly (int X, int Y, int Z)[] Wall =
  [
    (2, 1, -2),
    (2, 1, 0),
    (3, 1, -2),
    (3, 2, -2),
    (3, 1, 0),
    (3, 2, 0),
    (4, 1, -1),
    (4, 2, -1),
  ];

  private static bool Accepts(string wanted, string code) =>
    WildcardUtil.Match(new AssetLocation(wanted), new AssetLocation(code));

  private static Dictionary<(int X, int Y, int Z), string> Legends() =>
    LayoutOf(BlockPuddlingHearth.Definitions("iiex").Single())
      .ToDictionary(e => (e.Key.X, e.Key.Y, e.Key.Z), e => e.Value);

  [Fact]
  // Fails when a cell refuses a brick, or a wall or floor cell the brick lined for it, or another cell takes one
  // (mutants: legend t or l given StackFootBrick, legend b given StackFootWall).
  public void PuddlingFoot_BrickByDuty() {
    var cells = Legends();

    Assert.Equal(23, StackFoot.Rows.Length);
    foreach (StackFoot.Row row in StackFoot.Rows) {
      var at = (row.Cell.X, row.Cell.Y, row.Cell.Z);
      string glyph = cells[at];
      Assert.Equal(Floor.Contains(at), row.Floor);
      Assert.Equal(Wall.Contains(at), row.Wall);
      Assert.True(Accepts(glyph, "game:brickcourse-eight-header-red"));
      Assert.True(Accepts(glyph, "game:claybricks-good-fire"));
      Assert.True(Accepts(glyph, "game:refractorybricks-good-tier1"));
      Assert.False(Accepts(glyph, "game:claybricks-clinkerrough"));
      Assert.Equal(
        Wall.Contains(at),
        Accepts(glyph, "iiex:bandedbrick-lined-red-n")
      );
      Assert.Equal(
        Floor.Contains(at),
        Accepts(glyph, "iiex:bandedbrick-linedtop-red-n")
      );
    }
  }

  [Fact]
  // Fails when a legend refuses a foot block of a brick its row takes, a lined one included.
  public void PuddlingFoot_StaysFormedWhateverIsFitted() {
    var cells = Legends();

    foreach (StackFoot.Row row in StackFoot.Rows) {
      string glyph = cells[(row.Cell.X, row.Cell.Y, row.Cell.Z)];
      foreach (string brick in StackFoot.Bricks) {
        Assert.True(
          Accepts(glyph, BandedBrick.PlacedCode(brick)),
          $"laid {brick} at {row.Cell} breaks the layout"
        );
        if (
          !StackFoot.Turns(row.Kind, brick)
          || row.Floor && StackFoot.CommonBricks.Contains(brick)
        )
          continue;
        foreach (string fit in StackFoot.KindOf(row.Kind).ReachableFits) {
          string turned = StackFoot.CodeFor(row.Kind, row.Side, fit, brick);
          Assert.True(
            Accepts(glyph, turned),
            $"{turned} at {row.Cell} breaks the layout"
          );
          if (row.Wall)
            Assert.True(
              Accepts(
                glyph,
                StackFoot.CodeFor(
                  row.Kind + StackFoot.LinedSuffix,
                  row.Side,
                  fit,
                  brick
                )
              )
            );
        }
      }
    }
  }
}
