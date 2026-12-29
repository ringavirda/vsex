using System.IO;
using System.Linq;
using System.Text.Json;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The trowel as the craft walk reaches them: its blade from the smithing recipe and
/// the tool from the bench, with no row in <c>craft-walk.json</c> to excuse any.</summary>
[Collection(ItemViewsCollection.Name)]
public class ConstructionToolWalkTests {
  // Fails when a head's smithing recipe or a tool's assembly is dropped (the walk then reports the kind unreached)
  // or when craft-walk.json holds a row for the kind.
  [Theory]
  [InlineData("iiex:trowelblade")]
  [InlineData("iiex:trowel")]
  public void The_walk_reaches_the_kind_from_its_recipe(string kind) {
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
