using System;
using System.Linq;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Recipes keyed to a diagram: the key names a loaded diagram, and no two recipes of one diagram share a bill.</summary>
[Collection(SharedIiex.Name)]
public class DiagramRecipeTests(SharedIiex shared) {
  private static bool TakesDiagram(GridRecipe recipe) =>
    recipe.ResolvedIngredients?.Any(i =>
      i?.Code?.Path.StartsWith("diagram-", StringComparison.Ordinal) ?? false
    )
    ?? false;

  // Fails when a recipe keeps its D cell: it then takes the diagram as a grid ingredient and is listed.
  [Fact]
  public void No_grid_recipe_takes_a_diagram_ingredient() {
    string[] takers =
    [
      .. shared
        .World.World.GridRecipes.Where(TakesDiagram)
        .Select(r => r.Name.ToString())
        .Distinct()
        .Order(StringComparer.Ordinal),
    ];

    Assert.Empty(takers);
  }

  // Fails when a recipe's key is misspelt: the code then names no loaded item.
  [Fact]
  public void Every_recipe_diagram_is_a_loaded_diagram() {
    GridRecipe[] keyed =
    [
      .. shared.World.World.GridRecipes.Where(r => RecipeDiagram.Of(r) != null),
    ];

    Assert.NotEmpty(keyed);
    foreach (GridRecipe recipe in keyed)
      Assert.True(
        RecipeDiagram.IsDiagram(
          shared.World.World.GetItem(
            new AssetLocation(RecipeDiagram.Of(recipe)!)
          )
        ),
        $"{recipe.Name}: {RecipeDiagram.Of(recipe)}"
      );
  }

  // Fails when two members of one diagram are given one pattern: their bills are then the same cells.
  [Fact]
  public void No_two_recipes_of_one_diagram_share_a_bill() {
    string[] twins =
    [
      .. shared
        .World.World.GridRecipes.Where(r => RecipeDiagram.Of(r) != null)
        .GroupBy(r =>
          RecipeDiagram.Of(r)
          + "|"
          + r.Width
          + "x"
          + r.Height
          + "|"
          + string.Join(
            ",",
            r.ResolvedIngredients.Select(i =>
              i == null ? "_" : $"{i.Type}:{i.Code}x{i.Quantity}"
            )
          )
        )
        .Where(g => g.Count() > 1)
        .Select(g => g.Key),
    ];

    Assert.Empty(twins);
  }
}
