using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using IronIndustryExpanded.Recipes.Grid.Furnaces;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.HollowFire;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The puddling firebox has a recipe for each kind of part brick; the hollow fire's platform takes fired
/// refractory brick of tier 1, 2 or 3.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class PuddlingBrickTierRecipeTests {
  private static IEnumerable<JToken> Recipes(string recipeName) =>
    FurnaceRecipeDefinitions
      .Definitions("iiex")
      .SelectMany(d => d.ToJson() is JArray a ? a : [d.ToJson()])
      .Where(r => (string?)r["name"] == recipeName);

  private static bool Accepts(JObject ingredient, string itemCode) {
    string pattern =
      "^"
      + Regex.Escape((string)ingredient["code"]!).Replace("\\*", "(.*)")
      + "$";
    Match m = Regex.Match(itemCode, pattern);
    return m.Success
      && ((JArray)ingredient["allowedVariants"]!).Any(v =>
        (string?)v == m.Groups[1].Value
      );
  }

  // Fails when a kind loses its recipe, a recipe takes another brick than it writes on the part, or the count moves.
  [Fact]
  public void The_firebox_takes_six_of_one_kind_and_names_it_on_the_part() {
    var taken = Recipes("Puddling Firebox")
      .Select(r =>
        (
          Code: (string?)r["ingredients"]!["B"]!["code"],
          Count: (int?)r["ingredients"]!["B"]!["quantity"],
          Named: (string?)r["output"]!["attributes"]![PartBrick.Key]
        )
      );

    Assert.Equal(
      PartBrick.Codes.Select(c => ((string?)c, (int?)6, (string?)c)),
      taken
    );
  }

  // Fails when the platform's brick goes back to the exact tier1 code or loses its allowed variants.
  [Fact]
  public void The_platform_brick_takes_tier1_tier2_and_tier3_fired() {
    var brick = (JObject)
      Assert.Single(Recipes("Hollow Fire"))["ingredients"]!["B"]!;

    Assert.Equal(HollowFireBuild.PlatformBricks, (int)brick["quantity"]!);
    Assert.True(Accepts(brick, "game:refractorybrick-fired-tier1"));
    Assert.True(Accepts(brick, "game:refractorybrick-fired-tier2"));
    Assert.True(Accepts(brick, "game:refractorybrick-fired-tier3"));
    Assert.False(Accepts(brick, "game:refractorybrick-raw-tier2"));
    Assert.False(Accepts(brick, "game:burnedbrick-fire"));
  }
}
