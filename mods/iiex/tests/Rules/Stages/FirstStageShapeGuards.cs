using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every shape of a golden blocktype built by <c>ExRightClickConstructable</c> names stage 0's
/// <c>addElements</c> in subtree form as its <c>selectiveElements</c>, so the item draws only stage 0.</summary>
public class FirstStageShapeGuards {
  private const string Subtree = "/" + "*";

  /// <summary>One line per shape of <paramref name="blocktype"/> whose <c>selectiveElements</c> is
  /// not stage 0's <c>addElements</c> each followed by <c>/*</c>; empty when the blocktype declares no
  /// <c>ExRightClickConstructable</c>.</summary>
  public static List<string> Findings(JObject blocktype) {
    JToken? stages = blocktype["entityBehaviors"]
      ?.FirstOrDefault(b => (string?)b["name"] == "ExRightClickConstructable")
      ?["properties"]?["stages"];
    var found = new List<string>();
    if (stages == null)
      return found;

    string[] expected = stages[0]!["addElements"]!
      .Select(e => (string)e! + Subtree)
      .ToArray();
    var shapes = new List<(string Name, JToken Shape)>();
    if (blocktype["shape"] is JToken shape)
      shapes.Add(("shape", shape));
    if (blocktype["shapebytype"] is JObject byType)
      shapes.AddRange(byType.Properties().Select(p => (p.Name, p.Value)));

    foreach (var (name, entry) in shapes) {
      string[]? actual = entry["selectiveElements"]
        ?.Select(e => (string)e!)
        .ToArray();
      if (actual == null || !actual.SequenceEqual(expected))
        found.Add(
          $"{name}: selectiveElements [{string.Join(", ", actual ?? [])}], stage 0 is [{string.Join(", ", expected)}]"
        );
    }
    return found;
  }

  [Fact]
  public void Every_construction_shape_shows_only_its_first_stage() {
    var files = SelectorCoverage.GoldenBlocktypes("iiex");
    Premise.NotEmpty(files, "golden blocktypes");

    var found = new List<string>();
    foreach (string path in files)
      foreach (
        string line in Findings(
          DefinitionLayouts.Resolved(
            JObject.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, path)))
          )
        )
      )
        found.Add($"{path}: {line}");

    Assert.True(found.Count == 0, string.Join("\n", found));
  }

  // Fails when Findings accepts a bare group name, a missing list or a shape that names another
  // stage's elements, or when it stops reading shapebytype.
  [Fact]
  [PlantedDefect(typeof(FirstStageShapeGuards), nameof(Findings))]
  public void A_shape_not_naming_stage_0_in_subtree_form_is_refused() {
    JObject blocktype = JObject.Parse(
      """
      {
        "entityBehaviors": [ { "name": "ExRightClickConstructable", "properties": { "stages": [
          { "addElements": ["Base"] }, { "addElements": ["Beam"] } ] } } ],
        "shapebytype": {
          "*-n": { "selectiveElements": ["Base/*"] },
          "*-e": { "selectiveElements": ["Base"] },
          "*-s": {},
          "*-w": { "selectiveElements": ["Beam/*"] }
        }
      }
      """
    );

    Assert.Equal(
      [
        "*-e: selectiveElements [Base], stage 0 is [Base/*]",
        "*-s: selectiveElements [], stage 0 is [Base/*]",
        "*-w: selectiveElements [Beam/*], stage 0 is [Base/*]",
      ],
      Findings(blocktype)
    );
  }
}
