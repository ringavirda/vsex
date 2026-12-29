using System;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// A crucible steel work item chisels into iiex bits, and vanilla's chisel group over work items stops
/// before it names <c>game:metalbit-cruciblesteel</c>, which does not exist.
/// </summary>
[Collection(SharedIiex.Name)]
public class CrucibleSteelBitRecipeTests(SharedIiex shared) {
  private readonly TestWorld _world = shared.World;

  // Fails when the iiex recipe is deleted or its output, count, input or chisel tool changes.
  [Fact]
  public void A_crucible_steel_work_item_chisels_into_twenty_iiex_bits() {
    GridRecipe recipe = Assert.Single(
      _world.World.GridRecipes,
      r =>
        r.Output?.ResolvedItemStack?.Collectible.Code.ToString()
        == "iiex:metalbit-cruciblesteel"
    );

    Assert.Equal(20, recipe.Output.ResolvedItemStack.StackSize);
    Assert.Equal((1, 2), (recipe.Width, recipe.Height));
    Assert.Equal(
      ["game:workitem-cruciblesteel"],
      recipe
        .ResolvedIngredients.Where(i => i is { IsTool: false })
        .Select(i => i.Code.ToString())
    );
    Assert.Single(recipe.ResolvedIngredients, i => i is { IsTool: true });
  }

  // Fails when the patch is deleted, its index moves off the work item group, or it skips another variant.
  [Fact]
  public void Vanillas_work_item_chisel_group_skips_crucible_steel() {
    JArray recipes = _world
      .Api.Assets.Get(new AssetLocation("game:recipes/grid/metalbit.json"))
      .ToObject<JArray>();
    JToken ingredient = recipes[5]["ingredients"]["I"];

    Assert.Equal("workitem-*", (string)ingredient["code"]);
    Assert.Equal(
      ["cruciblesteel"],
      ingredient["skipVariants"]?.Values<string>()
    );
  }
}
