using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every tool a construction stage of an iiex block names has its kind's
/// <c>construction-toolkind-</c> key in the tool's own domain (exlib for game tools), in every locale.</summary>
public class ConstructionToolKindLangTests {
  private static IEnumerable<JToken> BehaviorLists(JObject json) {
    if (json["entityBehaviors"] is JToken plain)
      yield return plain;
    else if (json["entityBehaviorsByType"] is JObject byType)
      foreach (JProperty entry in byType.Properties())
        yield return entry.Value;
  }

  private static string[] ToolPatterns() =>
    [
      .. DefinitionGoldens
        .Collect("iiex", typeof(IronIndustryExpandedModSystem).Assembly)
        .OfType<ExBlockDef>()
        .SelectMany(def => BehaviorLists(def.ToJson()))
        .Select(list =>
          list.SingleOrDefault(b =>
            (string?)b["name"] == "ExRightClickConstructable"
          )?["properties"]?["stages"]
        )
        .OfType<JArray>()
        .SelectMany(stages => stages)
        .SelectMany(stage =>
          new[] { (string?)stage["tool"] }.Concat(
            ((stage["steps"] as JArray) ?? []).Select(s => (string?)s["tool"])
          )
        )
        .OfType<string>()
        .Distinct()
        .Order(),
    ];

  // Fails when a tool pattern's kind has no key in some locale of the domain the game reads it from.
  [Fact]
  public void Every_stage_tool_kind_has_a_name_in_every_locale() {
    string[] patterns = ToolPatterns();
    Assert.Contains("iiex:trowel-*", patterns);
    Assert.DoesNotContain("iiex:rivetingset-*", patterns);
    string[] locales =
    [
      .. Directory
        .EnumerateFiles(
          Path.Combine(RepoPaths.Assets("iiex"), "lang"),
          "*.json"
        )
        .Select(Path.GetFileNameWithoutExtension)
        .OfType<string>(),
    ];
    Assert.Contains("ru", locales);
    Assert.Contains("uk", locales);

    var missing = new List<string>();
    foreach (string pattern in patterns) {
      int colon = pattern.IndexOf(':');
      string domain = colon < 0 ? "game" : pattern[..colon];
      string path = pattern[(colon + 1)..];
      int dash = path.IndexOf('-');
      string kind = dash < 0 ? path : path[..dash];
      string langDomain = domain == "game" ? "exlib" : domain;
      foreach (string locale in locales) {
        var lang = JObject.Parse(
          File.ReadAllText(
            Path.Combine(RepoPaths.Assets(langDomain), "lang", $"{locale}.json")
          )
        );
        if (lang[$"construction-toolkind-{kind}"] is null)
          missing.Add($"{locale}: {langDomain}:construction-toolkind-{kind}");
      }
    }

    Assert.True(
      missing.Count == 0,
      "tool kinds with no name:\n  " + string.Join("\n  ", missing)
    );
  }
}
