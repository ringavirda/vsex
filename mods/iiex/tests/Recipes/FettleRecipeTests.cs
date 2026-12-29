using System;
using System.Linq;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Puddling fettle is made four at a time, a heat's worth, from crushed iron or a recovered oxide.</summary>
[Collection(SharedIiex.Name)]
public class FettleRecipeTests(SharedIiex shared) {
  private TestWorld _world => shared.World;

  private GridRecipe[] FettleRecipes() =>
    _world
      .World.GridRecipes.Where(r =>
        r.Output?.ResolvedItemStack?.Collectible.Code.ToString()
        == "iiex:puddlingfettle"
      )
      .ToArray();

  // Fails when FettlePerBatch goes back to 3 or CrushedIronPerBatch to 5: the batch is 6 crushed iron for 4 fettle.
  [Fact]
  public void Fettle_batch_makes_four_from_six_crushed_iron() {
    GridRecipe recipe = Assert.Single(
      FettleRecipes(),
      r =>
        r.ResolvedIngredients.Any(i =>
          i?.Code.ToString() == "game:crushed-iron"
        )
    );

    Assert.Equal((1, 1), (recipe.Width, recipe.Height));
    Assert.Equal(
      6,
      Assert.Single(recipe.ResolvedIngredients, i => i != null).Quantity
    );
    Assert.Equal(4, recipe.Output.ResolvedItemStack.StackSize);
  }

  // Fails when a recovered oxide's recipe takes more than one, or stops making a heat's four fettle.
  [Theory]
  [InlineData("iiex:tapcinder")]
  [InlineData("iiex:millscale")]
  public void One_recovered_oxide_makes_a_heats_four_fettle(string stock) {
    GridRecipe recipe = Assert.Single(
      FettleRecipes(),
      r => r.ResolvedIngredients.Any(i => i?.Code.ToString() == stock)
    );

    Assert.Equal(
      1,
      Assert.Single(recipe.ResolvedIngredients, i => i != null).Quantity
    );
    Assert.Equal(4, recipe.Output.ResolvedItemStack.StackSize);
  }
}
