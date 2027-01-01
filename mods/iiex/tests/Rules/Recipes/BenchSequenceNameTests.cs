using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The workbench's sequences and the bench's recipes name each other, read from the asset files alone, no
/// game loaded.</summary>
public class BenchSequenceNameTests {
  private const string Steps =
    """{ "sequences": [{ "recipe": "iiex:pattern (a, from lathe)" }] }""";

  private static string Recipe(string name, string ingredient) =>
    $$"""
      { "name": "{{name}}", "attributes": { "diagram": "iiex:diagram-lathe" },
        "ingredients": { "P": { "code": "{{ingredient}}" } } }
      """;

  private static bool IsMasonryOrPlanks(JsonNode recipe) =>
    recipe["ingredients"]!
      .AsObject()
      .Select(i => ((string)i.Value!["code"]!).Split(':')[^1])
      .All(path =>
        path.Contains("brick", StringComparison.Ordinal)
        || path == "mortar"
        || path.StartsWith("plank-", StringComparison.Ordinal)
        || path.StartsWith("clay-", StringComparison.Ordinal)
      );

  // The diagram recipes no sequence names, a bill of masonry or planks alone left out, then the sequences that name
  // no recipe.
  public static string[] Faults(
    string domain,
    IReadOnlyCollection<JsonNode> recipes,
    JsonNode sequences
  ) {
    static HashSet<string> Names(IEnumerable<string> names) =>
      new(names, StringComparer.OrdinalIgnoreCase);
    HashSet<string> worked = Names(
      sequences["sequences"]!.AsArray().Select(s => (string)s!["recipe"]!)
    );
    HashSet<string> named = Names(
      recipes.Select(r => domain + ":" + (string?)r["name"])
    );
    return
    [
      .. recipes
        .Where(r =>
          r["attributes"]?["diagram"] != null && !IsMasonryOrPlanks(r)
        )
        .Select(r => domain + ":" + (string?)r["name"])
        .Where(n => !worked.Contains(n))
        .Distinct()
        .Select(n => n + " has no sequence"),
      .. worked
        .Where(n => !named.Contains(n))
        .Select(n => n + " names no recipe"),
    ];
  }

  // Fails when a bench recipe is added, renamed or put on another diagram and workbench.json is not.
  [Theory]
  [InlineData("iiex")]
  [InlineData("bbm")]
  public void Every_bench_recipe_and_sequence_name_each_other(string domain) {
    string assets = RepoPaths.Assets(domain);
    JsonNode[] recipes =
    [
      .. Directory
        .EnumerateFiles(
          Path.Combine(assets, "recipes", "grid"),
          "*.json",
          SearchOption.AllDirectories
        )
        .Select(f => JsonNode.Parse(File.ReadAllText(f))!)
        .SelectMany(n => n is JsonArray a ? a.Select(r => r!) : [n]),
    ];
    JsonNode sequences = JsonNode.Parse(
      File.ReadAllText(
        Path.Combine(assets, "config", "craftsequences", "workbench.json")
      )
    )!;

    Premise.NotEmpty(recipes, "bench recipes");
    Assert.Empty(Faults(domain, recipes, sequences));
  }

  // Fails when either direction is not read, or the masonry bill is asked for a sequence.
  [Fact]
  [PlantedDefect(typeof(BenchSequenceNameTests), nameof(Faults))]
  public void A_recipe_without_a_sequence_and_a_sequence_without_a_recipe_are_told() {
    JsonNode[] recipes =
    [
      JsonNode.Parse(Recipe("Pattern (a, from shaper)", "iiex:patternboard"))!,
      JsonNode.Parse(Recipe("Canal", "game:mortar"))!,
    ];

    Assert.Equal(
      [
        "iiex:Pattern (a, from shaper) has no sequence",
        "iiex:pattern (a, from lathe) names no recipe",
      ],
      Faults("iiex", recipes, JsonNode.Parse(Steps)!)
    );
  }
}
