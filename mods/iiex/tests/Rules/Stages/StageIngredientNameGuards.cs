using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every wildcard ingredient of a construction stage declares a name that each locale translates, so the
/// block info reads "Sand (any rock)" and not the wildcard code.</summary>
public class StageIngredientNameGuards {
  private static readonly string[] Locales = ["en", "ru", "uk"];

  /// <summary>One line for each wildcard <c>requireStacks</c> ingredient in <paramref name="node"/> that has no
  /// <c>name</c>, or whose name a locale in <paramref name="lang"/> leaves untranslated.</summary>
  public static List<string> Findings(
    JToken node,
    IReadOnlyDictionary<string, HashSet<string>> lang
  ) {
    var found = new List<string>();
    foreach (JToken ingredient in node.SelectTokens("$..requireStacks[*]")) {
      string code = (string?)ingredient["code"] ?? "";
      if (!code.Contains('*'))
        continue;
      string? name = (string?)ingredient["name"];
      if (name == null) {
        found.Add($"{code} has no name");
        continue;
      }
      foreach ((string locale, HashSet<string> keys) in lang)
        if (!keys.Contains(name))
          found.Add($"{code}: {name} is not in {locale}");
    }
    return found;
  }

  private static Dictionary<string, HashSet<string>> Lang() =>
    Locales.ToDictionary(
      locale => locale,
      locale =>
        JsonSerializer
          .Deserialize<Dictionary<string, string>>(
            File.ReadAllText(
              Path.Combine(RepoPaths.Assets("iiex"), "lang", locale + ".json")
            )
          )!
          .Keys.ToHashSet()
    );

  [Fact]
  public void Every_wildcard_stage_ingredient_declares_a_translated_name() {
    var files = SelectorCoverage.GoldenBlocktypes("iiex");
    Premise.NotEmpty(files, "golden blocktypes");
    var lang = Lang();

    var found = new List<string>();
    int wildcards = 0;
    foreach (string path in files) {
      JObject blocktype = JObject.Parse(
        File.ReadAllText(Path.Combine(RepoPaths.Root, path))
      );
      wildcards += blocktype
        .SelectTokens("$..requireStacks[*].code")
        .Count(c => ((string?)c)!.Contains('*'));
      found.AddRange(Findings(blocktype, lang).Select(f => $"{path}: {f}"));
    }

    Assert.True(wildcards > 0, "no wildcard stage ingredient in the goldens");
    Assert.True(found.Count == 0, string.Join("\n", found));
  }

  // Fails when Findings lets a nameless wildcard, or a name a locale lacks, pass, or flags an exact ingredient.
  [Fact]
  [PlantedDefect(typeof(StageIngredientNameGuards), nameof(Findings))]
  public void A_wildcard_without_a_translated_name_is_refused() {
    var lang = new Dictionary<string, HashSet<string>> {
      ["en"] = ["iiex:rcc-ingredient-sand"],
      ["ru"] = [],
    };
    JObject stages = JObject.Parse(
      """
      { "stages": [ { "requireStacks": [
        { "code": "game:stone-*" },
        { "code": "game:sand-*", "name": "iiex:rcc-ingredient-sand" },
        { "code": "game:resin" }
      ] } ] }
      """
    );

    List<string> found = Findings(stages, lang);

    Assert.Equal(
      [
        "game:stone-* has no name",
        "game:sand-*: iiex:rcc-ingredient-sand is not in ru",
      ],
      found
    );
  }
}
