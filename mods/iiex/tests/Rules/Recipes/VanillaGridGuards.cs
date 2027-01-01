using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Checks;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>No iiex grid recipe, withheld ones included, takes the input of a vanilla grid recipe, read from
/// the provisioned game; the rule is <see cref="VanillaGridCollisionCheck"/>'s.
/// The findings are held here before any exemption of <see cref="IiexChecks.Declare"/>.</summary>
[Collection(ItemViewsCollection.Name)]
[GuardOf(
  typeof(VanillaGridCollisionCheck),
  nameof(VanillaGridCollisionCheck.Run)
)]
public class VanillaGridGuards {
  /// <summary>The two recipes of a finding, and why the game never matches both.</summary>
  private static readonly Dictionary<string, string> Allowed = new() {
    [
      "iiex:recipes/grid/cruciblesteelbits.json#0 + recipes/grid/metalbit.json#5"
    ] =
      "vanilla's work item group skips crucible steel by skipVariants, which the check does not read",
  };

  // Fails when the storage rack takes P_P,PPP of planks again, vanilla's large trough.
  [Fact]
  public void No_grid_recipe_takes_a_vanilla_recipes_input() {
    using TestWorld world = CraftWalkGuards.LoadWithRecipes();
    foreach ((int size, string station) in IiexChecks.Grids)
      ExlibChecks.CraftingGrid("iiex", size, station);
    var game = new AssetCheckSource(world.Api);
    Premise.Covers(
      new[] { "iiex", "game" }
        .SelectMany(game.Recipes)
        .Select(r => r.File.ToString())
        .Distinct(),
      [
        "iiex:recipes/grid/storagerack.json",
        "game:recipes/grid/trough-large.json",
      ],
      "the storage rack and vanilla's large trough"
    );

    CheckResult result = VanillaGridCollisionCheck.Run(game, "iiex");

    FindingLists.Assert(
      result.Errors,
      Allowed,
      new Dictionary<string, string>(),
      line => string.Join(" + ", result.Subjects[line])
    );
  }
}
