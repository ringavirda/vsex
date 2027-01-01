using System;
using System.Linq;
using ExpandedLib.Checks;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using Xunit;

namespace BaggeBlower.Tests;

/// <summary>No grid recipe of the blower takes the input of another recipe of its own, of iiex or of the game, in
/// the hand grid or iiex's workbench.</summary>
[GuardOf(
  typeof(GridRecipeCollisionCheck),
  nameof(GridRecipeCollisionCheck.Run)
)]
[GuardOf(
  typeof(VanillaGridCollisionCheck),
  nameof(VanillaGridCollisionCheck.Run)
)]
public class GridRecipeGuards : LoadedTest {
  private AssetCheckSource Loaded() {
    ExlibChecks.CraftingGrid(
      "iiex",
      BlockEntityWorkbench.GridWidth,
      "the workbench"
    );
    var game = new AssetCheckSource(World.Api);
    foreach (string domain in new[] { "bbm", "iiex", "game" })
      Premise.NotEmpty(
        game.Recipes(domain)
          .Where(r =>
            r.File.Path.StartsWith("recipes/grid/", StringComparison.Ordinal)
          ),
        $"{domain}'s grid recipes"
      );
    return game;
  }

  // Fails when a core box takes the six planks of iiex's storage rack.
  [Fact]
  public void No_grid_recipe_takes_the_input_of_another_of_ours() {
    AssetCheckSource game = Loaded();

    Assert.Contains("iiex", game.Domains.ToArray());
    Assert.Empty(GridRecipeCollisionCheck.Run(game, "bbm").Errors);
  }

  // Fails when a core box takes P_P,PPP of planks, vanilla's large trough.
  [Fact]
  public void No_grid_recipe_takes_a_vanilla_recipes_input() =>
    Assert.Empty(VanillaGridCollisionCheck.Run(Loaded(), "bbm").Errors);
}
