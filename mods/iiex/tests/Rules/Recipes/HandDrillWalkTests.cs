using System.IO;
using System.Linq;
using System.Text.Json;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The ratchet brace as the craft walk reaches it: the four parts from their smithing recipes and the
/// drill from the bench, with no row in <c>craft-walk.json</c> to excuse any.</summary>
[Collection(ItemViewsCollection.Name)]
public class HandDrillWalkTests {
  // Fails when a part's smithing recipe or the assembly is dropped (the walk then reports the kind, or for the
  // drill any code of its chain, unreached) or when craft-walk.json holds a row for the kind.
  [Theory]
  [InlineData("iiex:bracelever")]
  [InlineData("iiex:bracespindle")]
  [InlineData("iiex:bracefeedscrew")]
  [InlineData("iiex:bracebit")]
  [InlineData("iiex:handdrill")]
  public void The_walk_reaches_the_kind_from_its_recipe(string kind) {
    string[] named =
      kind == "iiex:handdrill"
        ?
        [
          "iiex:handdrill",
          "iiex:bracelever",
          "iiex:bracespindle",
          "iiex:bracefeedscrew",
          "iiex:bracebit",
          "iiex:file",
        ]
        : [kind];
    string[] findings =
    [
      .. CraftWalkGuards.WalkedResult.Findings.Where(f =>
        named.Any(f.Contains)
      ),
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
