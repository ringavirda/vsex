using System;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Machines;
using IronIndustryExpanded.BlockStructures.Crafting.BlockEntities;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The charging box is a member of the bedding floor's diagram set, made at the bench, and has no hand-grid recipe.</summary>
[Collection(SharedIiex.Name)]
public class ChargingBoxBenchRecipeTests(SharedIiex shared) {
  private const string Bedding = "iiex:diagram-ore-beddingfloor";

  private GridRecipe[] MadeOf() =>
    [
      .. shared.World.World.GridRecipes.Where(r =>
        r.Output?.Code?.ToString() == "iiex:chargingbox"
      ),
    ];

  // Fails when the box keeps a recipe with no diagram (mutant: the member's Diagram call dropped), which the hand grid then crafts.
  [Fact]
  public void The_box_has_one_recipe_and_it_is_keyed_to_the_bedding_floor_diagram() {
    GridRecipe recipe = Assert.Single(MadeOf());

    Assert.Equal(Bedding, RecipeDiagram.Of(recipe));
  }

  // Fails when the bill moves off two plates and one rod (mutant: plate quantity 1), or the hammer returns to the grid.
  [Fact]
  public void The_box_takes_two_plates_and_one_rod_and_no_hammer_on_the_grid() {
    GridRecipe recipe = Assert.Single(MadeOf());

    var plates = Assert.Single(
      recipe.Ingredients.Values,
      i => i.Code.Path == "metalplate-iron"
    );
    Assert.Equal(2, plates.Quantity);
    var rod = Assert.Single(
      recipe.Ingredients.Values,
      i => i.Code.Path.StartsWith("rod-", StringComparison.Ordinal)
    );
    Assert.Equal(1, rod.Quantity);
    Assert.Equal(2, recipe.Ingredients.Count);
  }

  // Fails when the box's sequence is dropped from workbench.json (mutant: the entry renamed): the bench then crafts it with no hammer work.
  [Fact]
  public void The_box_is_worked_with_two_hammer_hits_at_the_bench() {
    GridRecipe recipe = Assert.Single(MadeOf());

    CraftStep step = Assert.Single(
      CraftSequenceRegistry
        .Shared.Sequence(BlockEntityWorkbench.Machine, recipe.Name.ToString())!
        .Steps
    );
    Assert.Equal("game:hammer-*", step.Tool);
    Assert.Equal(2, step.Hits);
  }
}
