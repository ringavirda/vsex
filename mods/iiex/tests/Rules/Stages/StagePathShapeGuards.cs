using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every <c>addElements</c> and <c>removeElements</c> path of a golden construction stage, and every
/// <c>selectiveElements</c> path of its shapes, names an element of the shape the block is drawn from.</summary>
public class StagePathShapeGuards {
  private static bool Resolves(JToken? elements, string path) {
    string head = path.Contains('/') ? path[..path.IndexOf('/')] : path;
    string rest = path.Contains('/') ? path[(path.IndexOf('/') + 1)..] : "";
    JToken? element = elements?.FirstOrDefault(e => (string?)e["name"] == head);
    if (element == null)
      return false;
    return rest.Length == 0 || Resolves(element["children"], rest);
  }

  private static string Whole(string path) =>
    path.EndsWith("/*", StringComparison.Ordinal) ? path[..^2] : path;

  /// <summary>One line per stage path or selective path of <paramref name="blocktype"/> that no element of
  /// its shape answers to; empty when it declares no <c>ExRightClickConstructable</c>. A shape entry with no
  /// <c>base</c> is skipped.</summary>
  /// <param name="blocktype">A golden blocktype.</param>
  /// <param name="elementsOf">The element tree of a shape base such as <c>iiex:forming/lathe</c>.</param>
  public static List<string> Findings(
    JObject blocktype,
    Func<string, JToken> elementsOf
  ) {
    var found = new List<string>();
    JToken? stages = blocktype["entityBehaviors"]
      ?.FirstOrDefault(b => (string?)b["name"] == "ExRightClickConstructable")
      ?["properties"]?["stages"];
    if (stages == null)
      return found;

    var shapes = new List<JToken>();
    if (blocktype["shape"] is JToken shape)
      shapes.Add(shape);
    if (blocktype["shapebytype"] is JObject byType)
      shapes.AddRange(byType.Properties().Select(p => p.Value));

    foreach (
      string @base in shapes
        .Select(s => (string?)s["base"])
        .OfType<string>()
        .Distinct()
    ) {
      JToken elements = elementsOf(@base);
      for (int i = 0; i < stages.Count(); i++)
        foreach (string key in new[] { "addElements", "removeElements" })
          foreach (
            string path in (stages[i]![key] ?? new JArray()).Select(p =>
              (string)p!
            )
          )
            if (!Resolves(elements, Whole(path)))
              found.Add($"stage {i} {key} {path} is not an element of {@base}");
      foreach (JToken entry in shapes.Where(s => (string?)s["base"] == @base))
        foreach (
          string path in (entry["selectiveElements"] ?? new JArray()).Select(p =>
            (string)p!
          )
        )
          if (!Resolves(elements, Whole(path)))
            found.Add($"selectiveElements {path} is not an element of {@base}");
    }
    return found.Distinct().ToList();
  }

  [Fact]
  public void Every_construction_path_finds_an_element_in_its_shape() {
    var files = SelectorCoverage.GoldenBlocktypes("iiex");
    Premise.NotEmpty(files, "golden blocktypes");

    var found = new List<string>();
    int constructions = 0;
    foreach (string path in files) {
      JObject blocktype = DefinitionLayouts.Resolved(
        JObject.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, path)))
      );
      if (
        blocktype["entityBehaviors"]
          ?.Any(b => (string?)b["name"] == "ExRightClickConstructable") == true
      )
        constructions++;
      foreach (
        string line in Findings(
          blocktype,
          @base =>
            JObject.Parse(
              File.ReadAllText(
                Path.Combine(
                  RepoPaths.Assets("iiex"),
                  "shapes",
                  @base[(@base.IndexOf(':') + 1)..] + ".json"
                )
              )
            )["elements"]!
        )
      )
        found.Add($"{path}: {line}");
    }

    Premise.NotEmpty(Enumerable.Range(0, constructions), "constructions");
    Assert.True(found.Count == 0, string.Join("\n", found));
  }

  // Fails when Findings accepts a stage path whose group or leaf the shape lacks, skips removeElements or
  // selectiveElements, or stops reading shapebytype.
  [Fact]
  [PlantedDefect(typeof(StagePathShapeGuards), nameof(Findings))]
  public void A_path_no_element_answers_to_is_refused() {
    JObject blocktype = JObject.Parse(
      """
      {
        "entityBehaviors": [ { "name": "ExRightClickConstructable", "properties": { "stages": [
          { "addElements": ["Base/Body", "Base/Gone"] },
          { "addElements": ["Base/Body/*"], "removeElements": ["Base/Body/Missing"] },
          { "addElements": ["Base/Body/Leaf/Deeper"] }
        ] } } ],
        "shapebytype": { "*-n": { "base": "t:s", "selectiveElements": ["Base/Body/*", "Base/Lost/*"] } }
      }
      """
    );
    var elements = JArray.Parse(
      """[ { "name": "Base", "children": [ { "name": "Body", "children": [ { "name": "Leaf" } ] } ] } ]"""
    );

    Assert.Equal(
      [
        "stage 0 addElements Base/Gone is not an element of t:s",
        "stage 1 removeElements Base/Body/Missing is not an element of t:s",
        "stage 2 addElements Base/Body/Leaf/Deeper is not an element of t:s",
        "selectiveElements Base/Lost/* is not an element of t:s",
      ],
      Findings(blocktype, _ => elements)
    );
  }
}
