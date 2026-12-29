using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The hoop, the thin hoop, the band and the small band are smithed at an anvil from one iron ingot and have no
/// grid recipe.</summary>
public class HoopPlanTests {
  private static readonly ExRecipeDef[] Definitions =
  [
    .. DefinitionGoldens
      .Collect(
        "iiex",
        typeof(Recipes.Grid.Furnaces.FurnaceRecipeDefinitions).Assembly
      )
      .OfType<ExRecipeDef>(),
  ];

  private static JToken Plan(string output) =>
    Definitions
      .Where(d => d.Category == "smithing")
      .SelectMany(d => d.ToJson() is JArray a ? a : [d.ToJson()])
      .Single(j => (string)j["output"]!["code"]! == output);

  private static int Voxels(JToken plan) =>
    plan["pattern"]!.Sum(layer =>
      layer.Sum(row => ((string)row!).Count(c => c == '#'))
    );

  // Fails when a plan leaves 40 voxels, takes other than one iron ingot, or stops making its part.
  [Theory]
  [InlineData("iiex:hoop")]
  [InlineData("iiex:hoop-thin")]
  [InlineData("iiex:band")]
  [InlineData("iiex:band-thin")]
  public void The_part_is_forged_from_one_ingot_in_40_voxels(string output) {
    JToken plan = Plan(output);

    Assert.Equal(40, Voxels(plan));
    Assert.Equal("game:ingot-iron", (string)plan["ingredient"]!["code"]!);
  }

  // Fails when the small band's plan is that of another ring, so the anvil offers two parts for one outline.
  [Theory]
  [InlineData("iiex:hoop")]
  [InlineData("iiex:hoop-thin")]
  [InlineData("iiex:band")]
  public void The_small_band_has_a_plan_of_its_own(string other) =>
    Assert.False(
      JToken.DeepEquals(
        Plan(other)["pattern"],
        Plan("iiex:band-thin")["pattern"]
      )
    );

  // Fails when a grid recipe is left that makes a hoop, a thin hoop or a band of either width.
  [Fact]
  public void No_grid_recipe_makes_them() {
    string[] grid = Definitions
      .Where(d => d.Category == "grid")
      .SelectMany(d => d.ToJson() is JArray a ? a : [d.ToJson()])
      .Select(r => (string)r["output"]!["code"]!)
      .Where(c =>
        c is "iiex:hoop" or "iiex:hoop-thin" or "iiex:band" or "iiex:band-thin"
      )
      .ToArray();

    Assert.Empty(grid);
  }
}
