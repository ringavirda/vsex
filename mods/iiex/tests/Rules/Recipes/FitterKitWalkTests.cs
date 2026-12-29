using System.IO;
using System.Linq;
using System.Text.Json;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The fitter's kit as the craft walk reaches it: each kind from the recipes that make it, with
/// no row in <c>craft-walk.json</c> to excuse it.</summary>
[Collection(ItemViewsCollection.Name)]
public class FitterKitWalkTests {
  // Fails when a recipe that makes a kind is dropped (the walk then reports the kind unreached) or when
  // craft-walk.json holds a row for the kind or one of its variants.
  [Theory]
  [InlineData("iiex:file")]
  [InlineData("iiex:scraper")]
  [InlineData("iiex:calipers")]
  public void The_walk_reaches_the_kind_from_its_recipes(string kind) {
    string[] findings =
    [
      .. CraftWalkGuards.WalkedResult.Findings.Where(f => f.Contains(kind)),
    ];

    Assert.Empty(findings);
    string[] rows =
    [
      .. JsonDocument
        .Parse(
          File.ReadAllText(
            Path.Combine(
              RepoPaths.Mod("iiex"),
              "tests",
              "Rules",
              "Lists",
              "craft-walk.json"
            )
          )
        )
        .RootElement.EnumerateObject()
        .Select(p => p.Name)
        .Where(k => k == kind || k.StartsWith(kind + "|")),
    ];
    Assert.Empty(rows);
  }
}
