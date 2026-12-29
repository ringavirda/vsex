using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Recipes.Grid.Casting;
using IronIndustryExpanded.Structures.Casting.Beds;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The small flask: a plank box made at the bench from planks, nails, sand and fire clay, with no brick.</summary>
public class SmallFlaskBillTests {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(CastingRecipeDefinitions).Assembly;

  private static JToken[] Recipes() =>
    [
      .. DefinitionGoldens
        .Collect("iiex", Iiex)
        .Single(d =>
          d.Location.Path == "recipes/grid/sandcastingsmallflask.json"
        )
        .ToJson(),
    ];

  // Fails when a brick, its mortar or a second recipe comes back, or a plank, nail, sand or clay count changes.
  [Fact]
  public void The_recipe_takes_planks_and_nails_and_no_brick() {
    JToken recipe = Assert.Single(Recipes());

    Assert.Equal(
      "iiex:casting-smallflask-n",
      (string)recipe["output"]!["code"]!
    );
    JObject[] ingredients =
    [
      .. ((JObject)recipe["ingredients"]!).PropertyValues().Cast<JObject>(),
    ];
    Assert.DoesNotContain(
      ingredients,
      i =>
        ((string)i["code"]!).Contains("brick")
        || ((string)i["code"]!).Contains("mortar")
    );
    string pattern = (string)recipe["ingredientPattern"]!;
    int PlankCells() =>
      ingredients
        .Where(i => (string)i["code"]! == "game:plank-*")
        .Sum(i =>
          (int)i["quantity"]!
          * pattern.Count(c =>
            c.ToString() == (string)((JProperty)i.Parent!).Name
          )
        );
    Assert.Equal(4, PlankCells());
    Assert.Equal(
      1,
      (int)
        Assert.Single(
          ingredients,
          i => ((string)i["code"]!).StartsWith("game:metalnailsandstrips")
        )["quantity"]!
    );
    Assert.Single(ingredients, i => (string)i["code"]! == "game:sand-*");
    Assert.Single(ingredients, i => (string)i["code"]! == "game:clay-fire");
  }

  // Fails when the brick variant group comes back on the block.
  [Fact]
  public void The_block_has_no_brick_variant() {
    ExBlockDef def = BlockSandCastingSmallFlask.Definitions("iiex").Single();

    Assert.DoesNotContain(def.VariantGroups, g => g.Name == "brick");
  }
}
