using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The large breast wheel's and the slag path stairs' grid recipes as the loaded world holds them with the normal
/// cost level applied: the totals their bills pay, each ingredient in one slot.</summary>
[Collection(SharedIiex.Name)]
public class CostedGridRecipeTests(SharedIiex shared) {
  private IEnumerable<GridRecipe> Recipes(string outputPrefix) =>
    shared.World.World.GridRecipes.Where(r =>
      r.Output?.Code?.ToString().StartsWith(outputPrefix) == true
    );

  private static Dictionary<string, int[]> Slots(GridRecipe recipe) =>
    recipe
      .ResolvedIngredients.Where(i => i?.Code != null)
      .GroupBy(i => i.Code.Path.Split('-')[0])
      .ToDictionary(g => g.Key, g => g.Select(i => i.Quantity).ToArray());

  // Fails when the large wheel's bricks lie in two slots again, or its bill is not the bed's 21 bricks and 5 mortar
  // (mutants: the pattern is BMC with the bricks split 11 and 10; the brick quantity is 8).
  [Fact]
  public void The_large_breast_wheel_takes_the_beds_bricks_and_mortar_in_one_slot_each() {
    List<GridRecipe> recipes = [.. Recipes("iiex:mpenergy-breastwheel-large-")];
    Assert.NotEmpty(recipes);
    foreach (GridRecipe recipe in recipes) {
      Dictionary<string, int[]> slots = Slots(recipe);
      Assert.Equal([21], slots["burnedbrick"]);
      Assert.Equal([5], slots["mortar"]);
    }
  }

  // Fails when the stairs' slag lies in two slots again, or its bill is not four slag and one gravel (mutants: the pattern is
  // LM,S_ with slag 3 and 1; the slag quantity is 3).
  [Fact]
  public void The_slag_path_stairs_take_four_slag_in_one_slot_and_one_gravel() {
    List<GridRecipe> recipes = [.. Recipes("iiex:slag-pathstairs-")];
    Assert.NotEmpty(recipes);
    foreach (GridRecipe recipe in recipes) {
      Dictionary<string, int[]> slots = Slots(recipe);
      Assert.Equal([4], slots["slag"]);
      Assert.Equal([1], slots["gravel"]);
    }
  }
}
