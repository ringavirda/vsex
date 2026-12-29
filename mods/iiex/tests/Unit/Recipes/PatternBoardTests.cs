using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Recipes.Grid.Casting;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The pattern board: made from planks and a seal in two recipes, and the only wood a pattern recipe takes.</summary>
public class PatternBoardTests {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(PatternRecipeDefinitions).Assembly;

  private static JToken[] Recipes(string path) =>
    [
      .. DefinitionGoldens
        .Collect("iiex", Iiex)
        .Single(d => d.Location.Path == path)
        .ToJson(),
    ];

  // Fails when a seal's recipe is removed, its planks, seal or counts change, or it turns shapeless.
  [Theory]
  [InlineData("resin")]
  [InlineData("beeswax")]
  public void A_board_recipe_turns_four_planks_and_a_seal_into_four_boards(
    string seal
  ) {
    JToken recipe = Assert.Single(
      Recipes("recipes/grid/patternboard.json"),
      r => ((string)r["name"]!).Contains(seal)
    );

    Assert.False((bool?)recipe["shapeless"] ?? false);
    Assert.Equal("PS", (string)recipe["ingredientPattern"]!);
    Assert.Equal("iiex:patternboard", (string)recipe["output"]!["code"]!);
    Assert.Equal(4, (int)recipe["output"]!["quantity"]!);
    JObject[] ingredients =
    [
      .. ((JObject)recipe["ingredients"]!).PropertyValues().Cast<JObject>(),
    ];
    JObject planks = Assert.Single(
      ingredients,
      i => (string)i["code"]! == "game:plank-*"
    );
    Assert.Equal(4, (int)planks["quantity"]!);
    JObject sealing = Assert.Single(
      ingredients,
      i => (string)i["code"]! == $"game:{seal}"
    );
    Assert.Equal(1, (int)sealing["quantity"]!);
  }

  // Fails when a pattern recipe takes planks again, or the two boards a pattern takes change.
  [Fact]
  public void Every_pattern_recipe_takes_boards_and_no_planks() {
    JToken[] patterns = Recipes("recipes/grid/pattern.json");

    Assert.NotEmpty(patterns);
    foreach (JToken recipe in patterns) {
      JObject board = Assert.Single(
        ((JObject)recipe["ingredients"]!).PropertyValues().Cast<JObject>(),
        i => (string)i["code"]! == "iiex:patternboard"
      );
      Assert.DoesNotContain(
        ((JObject)recipe["ingredients"]!).PropertyValues().Cast<JObject>(),
        i => ((string)i["code"]!).StartsWith("game:plank")
      );
      Assert.Equal(
        2,
        (int)board["quantity"]!
          * ((string)recipe["ingredientPattern"]!).Count(c => c == 'P')
      );
    }
  }
}
