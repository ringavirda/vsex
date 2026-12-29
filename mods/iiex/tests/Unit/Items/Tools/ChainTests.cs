using System.Linq;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items.Forgings;
using IronIndustryExpanded.Recipes.Smithing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The forged link chain: its anvil plan and the vanilla mail it is not.</summary>
public class ChainTests {
  private const string Domain = "iiex";

  private static JObject Smithing() =>
    (JObject)
      ChainRecipeDefinitions
        .Definitions(Domain)
        .Single(d => d.Code == ChainItemDefinitions.ChainCode)
        .ToJson();

  // Fails when the plan's ingredient is not exactly one game:ingot-iron or its voxels exceed one ingot's 42.
  [Fact]
  public void Chain_smiths_from_one_iron_ingot() {
    JObject recipe = Smithing();
    int voxels = recipe["pattern"]!
      .SelectMany(layer => layer)
      .Sum(row => ((string)row!).Count(c => c == '#'));

    Assert.Equal("game:ingot-iron", (string)recipe["ingredient"]!["code"]!);
    Assert.Null(recipe["ingredient"]!["quantity"]);
    Assert.Equal($"{Domain}:chain-iron", (string)recipe["output"]!["code"]!);
    Assert.InRange(voxels, 1, 42);
    Assert.Equal(100, ChainItemDefinitions.Units);
  }

  // Fails when any iiex recipe takes or makes game:metalchain-iron.
  [Fact]
  public void Chain_is_not_vanilla_mail() {
    string[] json = ChainRecipeDefinitions
      .Definitions(Domain)
      .Select(d => d.ToJson().ToString())
      .Concat(ExDefinitions.Recipes.Select(d => d.ToJson().ToString()))
      .ToArray();

    Assert.DoesNotContain(json, j => j.Contains("metalchain"));
    Assert.Contains("chain-iron", Smithing()["output"]!["code"]!.ToString());
  }
}
