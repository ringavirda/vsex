using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Recipes.Grid.Items;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The grid fits that join the file's and the scraper's forged bit to a stick.</summary>
public class FitterKitAssemblyTests {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(FitterKitAssemblyRecipeDefinitions).Assembly;

  // Fails when a bit's grid recipe gives another tool or another metal than its bit's, or takes a handle other than one stick.
  [Theory]
  [InlineData("file", "iron")]
  [InlineData("file", "steel")]
  [InlineData("scraper", "iron")]
  [InlineData("scraper", "steel")]
  public void A_bit_and_a_stick_give_the_tool_of_the_bits_metal(
    string tool,
    string metal
  ) {
    JToken recipe = DefinitionGoldens
      .Collect("iiex", Iiex)
      .Single(d => d.Location.Path == $"recipes/grid/{tool}{metal}.json")
      .ToJson()
      .Single();

    Assert.Equal($"iiex:{tool}-{metal}", (string)recipe["output"]!["code"]!);
    Assert.Equal(1, (int)recipe["output"]!["quantity"]!);
    Assert.Equal(
      $"iiex:{tool}bit-{metal}",
      (string)recipe["ingredients"]!["B"]!["code"]!
    );
    Assert.Equal(1, (int)recipe["ingredients"]!["B"]!["quantity"]!);
    Assert.Equal("game:stick", (string)recipe["ingredients"]!["H"]!["code"]!);
    Assert.Equal(1, (int)recipe["ingredients"]!["H"]!["quantity"]!);
    Assert.Equal(2, recipe["ingredients"]!.Count());
  }

  // Fails when a smithing recipe turns out the finished tool again, or a bit of another metal than its ingot's.
  [Fact]
  public void The_anvil_forges_only_the_bits() {
    var smithing = DefinitionGoldens
      .Collect("iiex", Iiex)
      .Where(d =>
        d.Location.Path.StartsWith("recipes/smithing/file")
        || d.Location.Path.StartsWith("recipes/smithing/scraper")
      )
      .ToList();

    Assert.Equal(6, smithing.Count);
    foreach (var def in smithing) {
      var json = def.ToJson();
      var output = (string)json["output"]!["code"]!;
      Assert.Contains("bit-", output);
      Assert.Equal(IngotMetal(json["ingredient"]!), BitMetal(output, json));
    }
  }

  private static string IngotMetal(JToken ingredient) {
    if (ingredient["allowedVariants"] is JArray allowed)
      return (string)allowed.Single()!;
    var code = (string)ingredient["code"]!;
    var metal = code[(code.IndexOf("ingot-") + "ingot-".Length)..];
    return metal == "cruciblesteel" ? "steel" : metal;
  }

  private static string BitMetal(string output, JToken recipe) {
    var metal = output[(output.IndexOf("bit-") + "bit-".Length)..];
    return metal == "{metal}" ? IngotMetal(recipe["ingredient"]!) : metal;
  }
}
