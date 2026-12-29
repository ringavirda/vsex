using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Recipes.Grid.Networks;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Checks that the shank ladles and the riveted pipes are paid in rivets and never in nails.</summary>
public class RivetSiteTests {
  private const string Domain = "iiex";
  private const string Nails = "game:metalnailsandstrips-*";

  private static string Rivet =>
    $"{Domain}:{FastenerItemDefinitions.RivetCode}";

  /// <summary>The output codes of the rivet-only sites.</summary>
  public static TheoryData<string> Sites =>
    [
      "iiex:pipe-riveted-straight-ns",
      "iiex:pipe-riveted-bend-nw",
      "iiex:pipe-riveted-tjunction-uns",
      "iiex:pipe-riveted-xjunction-nswe",
      "iiex:pipe-riveted-junction-nsweud",
      "iiex:pipe-riveted-corner-unw",
      "iiex:molten-shankladle-riveted-wet-n",
      "iiex:molten-shankladle-cast-wet-n",
    ];

  /// <summary>Every grid recipe emitted by the providers that author the sites, flattened to one JObject each.</summary>
  private static IEnumerable<JObject> Recipes() =>
    new[]
    {
      RivetedPipeRecipeDefinitions.Definitions(Domain),
      MoltenRecipeDefinitions.Definitions(Domain),
    }
      .SelectMany(defs => defs)
      .SelectMany(def =>
        def.ToJson() is JArray many
          ? many.Cast<JObject>()
          : [(JObject)def.ToJson()]
      );

  private static IEnumerable<string> IngredientCodes(JObject recipe) =>
    recipe["ingredients"] is JObject ingredients
      ? ingredients
        .Properties()
        .Select(p => p.Value["code"]?.ToString())
        .Where(c => c != null)
        .Select(c => c!)
      : [];

  private static List<JObject> Making(string output) =>
    [.. Recipes().Where(r => r["output"]?["code"]?.ToString() == output)];

  /// <summary>Fails when a site gains a second recipe or loses its rivets, or one of its recipes takes nails.</summary>
  [Theory]
  [MemberData(nameof(Sites))]
  public void A_site_is_made_once_and_with_rivets_alone(string output) {
    JObject recipe = Making(output).Single();

    Assert.Contains(Rivet, IngredientCodes(recipe));
    Assert.DoesNotContain(Nails, IngredientCodes(recipe));
  }

  /// <summary>Fails when any recipe of the two providers takes nails.</summary>
  [Fact]
  public void No_shank_ladle_or_riveted_pipe_recipe_takes_nails() {
    Assert.DoesNotContain(
      Recipes(),
      r => IngredientCodes(r).Any(c => c.StartsWith("game:metalnailsandstrips"))
    );
  }
}
