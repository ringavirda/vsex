using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every construction stage and grid recipe of iiex that names fire brick or a refractory tier takes it as a
/// minimum: it accepts every better brick, in the order fire brick, tier 1, tier 2, tier 3.</summary>
public class BrickMinimumGuards {
  private static readonly string[] Order =
  [
    "game:burnedbrick-fire",
    "game:refractorybrick-fired-tier1",
    "game:refractorybrick-fired-tier2",
    "game:refractorybrick-fired-tier3",
  ];

  // A wildcard over every burned brick names neither fire brick nor a tier, so it is no bill of one.
  private static bool[] Acceptance(JObject ingredient) {
    if (
      (string?)ingredient["code"] is not { } code
      || !(code.Contains("fire") || code.Contains("refractorybrick"))
    )
      return [];
    string[] variants =
      ingredient["allowedVariants"]?.Select(v => (string)v!).ToArray() ?? [];
    return Order.Select(b => Accepts(code, variants, b)).ToArray();
  }

  private static string[] Refused(JObject ingredient) {
    bool[] accepted = Acceptance(ingredient);
    int lowest = System.Array.IndexOf(accepted, true);
    return lowest < 0
      ? []
      : Order.Skip(lowest).Where((_, i) => !accepted[lowest + i]).ToArray();
  }

  /// <summary>One line for each ingredient in <paramref name="node"/> that accepts a brick of <see cref="Order"/>
  /// but refuses a better one.</summary>
  public static List<string> Findings(JToken node) {
    var found = new List<string>();
    foreach (JObject ingredient in node.SelectTokens("$..*").OfType<JObject>())
      if (Refused(ingredient) is { Length: > 0 } refused)
        found.Add($"{ingredient["code"]} refuses {string.Join(", ", refused)}");
    return found;
  }

  /// <summary>One line for each grid recipe in <paramref name="recipes"/> with an ingredient that refuses a better
  /// brick and no recipe of the same pattern and output that takes fired refractory brick of every tier in its place;
  /// the fire brick recipe and its refractory twin are the two forms of one minimum.</summary>
  public static List<string> RecipeFindings(JToken recipes) {
    JObject[] all = (recipes is JArray arr ? arr : [recipes])
      .OfType<JObject>()
      .ToArray();
    var found = new List<string>();
    foreach (JObject recipe in all)
      foreach (
        JProperty key in (recipe["ingredients"] as JObject)?.Properties() ?? []
      )
        if (
          key.Value is JObject ingredient
          && Refused(ingredient) is { Length: > 0 } refused
        ) {
          bool twinned = all.Any(other =>
            other != recipe
            && (string?)other["ingredientPattern"]
              == (string?)recipe["ingredientPattern"]
            && (string?)other["output"]?["code"]
              == (string?)recipe["output"]?["code"]
            && other["ingredients"]?[key.Name] is JObject twin
            && Acceptance(twin).Skip(1).All(a => a)
          );
          if (!twinned)
            found.Add(
              $"{recipe["name"]}: {ingredient["code"]} refuses {string.Join(", ", refused)} and no twin recipe takes them"
            );
        }
    return found;
  }

  private static bool Accepts(string code, string[] variants, string brick) {
    if (code.Contains('{'))
      return false;
    string pattern = code.StartsWith("@(")
      ? "^(" + code[2..^1] + ")$"
      : "^" + Regex.Escape(code).Replace("\\*", ".*") + "$";
    if (!Regex.IsMatch(brick, pattern))
      return false;
    return variants.Length == 0 || variants.Any(v => brick.EndsWith("-" + v));
  }

  [Fact]
  public void No_stage_or_grid_recipe_takes_a_brick_without_every_better_one() {
    IReadOnlyList<IExDef> defs = DefinitionGoldens.Collect(
      "iiex",
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    Premise.NotEmpty(defs, "iiex definitions");

    var found = new List<string>();
    int bricks = 0;
    foreach (ExBlockDef def in defs.OfType<ExBlockDef>()) {
      JObject blocktype = def.ToJson();
      bricks += blocktype
        .SelectTokens("$..requireStacks[*].code")
        .Count(c => ((string?)c)!.Contains("brick"));
      found.AddRange(
        Findings(blocktype).Select(f => $"{def.QualifiedCode}: {f}")
      );
    }
    foreach (ExRecipeDef def in defs.OfType<ExRecipeDef>())
      found.AddRange(
        RecipeFindings(def.ToJson()).Select(f => $"{def.Location}: {f}")
      );

    Assert.True(bricks > 0, "no brick payment in the blocks");
    Assert.True(found.Count == 0, string.Join("\n", found));
  }

  // Fails when Findings lets an exact brick or a narrowed wildcard pass, or flags a top tier or a full range.
  [Fact]
  [PlantedDefect(typeof(BrickMinimumGuards), nameof(Findings))]
  public void A_brick_that_refuses_a_better_one_is_refused() {
    JObject stages = JObject.Parse(
      """
      { "requireStacks": [
        { "code": "game:refractorybrick-fired-tier1" },
        { "code": "game:burnedbrick-fire" },
        { "code": "game:refractorybrick-fired-tier3" },
        { "code": "game:refractorybrick-fired-*", "allowedVariants": ["tier1", "tier3"] },
        { "code": "game:refractorybrick-fired-*", "allowedVariants": ["tier1", "tier2", "tier3"] },
        { "code": "@(game:burnedbrick-fire|game:refractorybrick-fired-tier.*)" },
        { "code": "game:burnedbrick-red" }
      ] }
      """
    );

    List<string> found = Findings(stages);

    Assert.Equal(
      [
        "game:refractorybrick-fired-tier1 refuses game:refractorybrick-fired-tier2, game:refractorybrick-fired-tier3",
        "game:burnedbrick-fire refuses game:refractorybrick-fired-tier1, game:refractorybrick-fired-tier2, game:refractorybrick-fired-tier3",
        "game:refractorybrick-fired-* refuses game:refractorybrick-fired-tier2",
      ],
      found
    );
  }

  // Fails when RecipeFindings lets a fire brick recipe pass without a twin that takes every tier, or flags one with it.
  [Fact]
  [PlantedDefect(typeof(BrickMinimumGuards), nameof(RecipeFindings))]
  public void A_fire_brick_recipe_without_a_refractory_twin_is_refused() {
    JArray recipes = JArray.Parse(
      """
      [
        { "name": "Alone", "ingredientPattern": "B", "output": { "code": "a" },
          "ingredients": { "B": { "code": "game:burnedbrick-fire" } } },
        { "name": "Paired", "ingredientPattern": "B", "output": { "code": "b" },
          "ingredients": { "B": { "code": "game:burnedbrick-fire" } } },
        { "name": "Paired twin", "ingredientPattern": "B", "output": { "code": "b" },
          "ingredients": { "B": { "code": "game:refractorybrick-fired-*",
            "allowedVariants": ["tier1", "tier2", "tier3"] } } },
        { "name": "Half", "ingredientPattern": "B", "output": { "code": "c" },
          "ingredients": { "B": { "code": "game:burnedbrick-fire" } } },
        { "name": "Half twin", "ingredientPattern": "B", "output": { "code": "c" },
          "ingredients": { "B": { "code": "game:refractorybrick-fired-*",
            "allowedVariants": ["tier1", "tier2"] } } }
      ]
      """
    );

    List<string> found = RecipeFindings(recipes);

    Assert.Equal(
      [
        "Alone: game:burnedbrick-fire refuses game:refractorybrick-fired-tier1, game:refractorybrick-fired-tier2, game:refractorybrick-fired-tier3 and no twin recipe takes them",
        "Half: game:burnedbrick-fire refuses game:refractorybrick-fired-tier1, game:refractorybrick-fired-tier2, game:refractorybrick-fired-tier3 and no twin recipe takes them",
        "Half twin: game:refractorybrick-fired-* refuses game:refractorybrick-fired-tier3 and no twin recipe takes them",
      ],
      found
    );
  }
}
