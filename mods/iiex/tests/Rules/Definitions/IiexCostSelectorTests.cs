using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Checks that no two cost-catalogue selectors match the same block, and that every craftable block has a row.</summary>
public class IiexCostSelectorTests {
  private static readonly Assembly Mod =
    typeof(Recipes.Grid.Furnaces.FurnaceRecipeDefinitions).Assembly;

  [Fact]
  public void No_two_cost_selectors_match_the_same_block() {
    var overlaps = CostSelectorOverlap.Overlaps(
      IiexRecipeConfig.DefaultCatalogue(),
      CostSelectorOverlap.CodesOf("iiex", Mod)
    );

    Assert.True(
      overlaps.Count == 0,
      $"{overlaps.Count} overlapping cost selector pair(s):\n  "
        + string.Join("\n  ", overlaps)
    );
  }

  [Fact]
  public void Every_block_a_grid_recipe_outputs_has_a_cost_catalogue_row() {
    // Coverage is matched on the Match selectors, not the dictionary keys.
    IReadOnlyList<string> selectors =
    [
      .. IiexRecipeConfig.DefaultCatalogue().Values.Select(e => e.Match),
    ];

    var uncovered = RecipeCodes
      .OutputBlockCodes("iiex", Mod)
      .Where(code =>
        !selectors.Any(s =>
          WildcardUtil.Match(new AssetLocation(s), new AssetLocation(code))
        )
      )
      .Distinct()
      .OrderBy(c => c)
      .ToList();

    Assert.True(
      uncovered.Count == 0,
      $"{uncovered.Count} craftable block(s) with no cost-catalogue row:\n  "
        + string.Join("\n  ", uncovered)
    );
  }
}
