using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items.Materials;
using IronIndustryExpanded.Recipes.Smithing;
using Vintagestory.API.Common;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The pig laid on the anvil against the smithing/pig target: the target is the middle 5 x 2 of the 15 x 2
/// fill with 5 voxels either side, in each of the four turns of the anvil's 16 x 16 grid.
/// </summary>
public class PigFillTests {
  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  [InlineData(2)]
  [InlineData(3)]
  public void The_target_is_the_middle_five_by_two_of_the_fill_in_every_orientation(
    int quarterTurns
  ) {
    var fill = Turn(Occupied(PigFill()), quarterTurns);
    var target = Turn(Occupied(Target()), quarterTurns);

    Assert.Equal(30, fill.Count);
    Assert.Equal(10, target.Count);
    Assert.All(target, cell => Assert.Contains(cell, fill));

    // Along the long axis the target sits 5 voxels in from each end of the fill; across it, the same rows.
    foreach (int axis in new[] { 0, 2 }) {
      var f = fill.Select(c => Axis(c, axis)).ToList();
      var t = target.Select(c => Axis(c, axis)).ToList();
      int fillSpan = f.Max() - f.Min() + 1;
      if (fillSpan == 15) {
        Assert.Equal(5, t.Min() - f.Min());
        Assert.Equal(5, f.Max() - t.Max());
      } else {
        Assert.Equal(f.Min(), t.Min());
        Assert.Equal(f.Max(), t.Max());
      }
    }
  }

  private static int Axis((int X, int Y, int Z) c, int axis) =>
    axis == 0 ? c.X : c.Z;

  // A quarter turn about the middle of the 16 x 16 grid.
  private static List<(int X, int Y, int Z)> Turn(
    List<(int X, int Y, int Z)> cells,
    int quarterTurns
  ) {
    for (int i = 0; i < quarterTurns; i++)
      cells = cells.Select(c => (15 - c.Z, c.Y, c.X)).ToList();
    return cells;
  }

  private static List<(int X, int Y, int Z)> Occupied(bool[,,] voxels) =>
    Cells(voxels.GetLength(0), voxels.GetLength(1), voxels.GetLength(2))
      .Where(c => voxels[c.X, c.Y, c.Z])
      .ToList();

  private static List<(int X, int Y, int Z)> Occupied(byte[,,] voxels) =>
    Cells(voxels.GetLength(0), voxels.GetLength(1), voxels.GetLength(2))
      .Where(c => voxels[c.X, c.Y, c.Z] != 0)
      .ToList();

  private static IEnumerable<(int X, int Y, int Z)> Cells(
    int nx,
    int ny,
    int nz
  ) {
    for (int x = 0; x < nx; x++)
      for (int y = 0; y < ny; y++)
        for (int z = 0; z < nz; z++)
          yield return (x, y, z);
  }

  // Vanilla's own layout pass on the shipped pattern: centring and the smithing recipe's rotation included.
  private static bool[,,] Target() {
    var recipe = new SmithingRecipe {
      Pattern = PigRecipeDefinitions.Definitions("iiex").Single().ToJson()[
        "pattern"
      ]!.ToObject<string[][]>()!,
    };
    recipe.GenVoxels();
    return recipe.Voxels;
  }

  private static byte[,,] PigFill() {
    MethodInfo mi = typeof(ItemPig).GetMethod(
      "CreatePigVoxels",
      BindingFlags.NonPublic | BindingFlags.Static
    )!;
    object?[] args = [null];
    mi.Invoke(null, args);
    return (byte[,,])args[0]!;
  }
}
