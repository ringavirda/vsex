using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every element of every shipped iiex shape, a group included, carries a <c>from</c> and a <c>to</c>: the
/// game's tessellator reads <c>From</c> of each element it places, so a group without one fails the whole shape and
/// the item draws nothing.</summary>
public class ShapeElementBoundsGuards {
  /// <summary>The path of each element of <paramref name="shape"/> that lacks a three-number <c>from</c> or
  /// <c>to</c>, as <c>/Name/Child</c>.</summary>
  public static List<string> Findings(JObject shape) {
    var found = new List<string>();
    Walk(shape["elements"] as JArray, "", found);
    return found;
  }

  private static void Walk(JArray? elements, string path, List<string> found) {
    foreach (JObject element in elements?.OfType<JObject>() ?? []) {
      string here = $"{path}/{(string?)element["name"]}";
      if (!Triple(element["from"]) || !Triple(element["to"]))
        found.Add(here);
      Walk(element["children"] as JArray, here, found);
    }
  }

  private static bool Triple(JToken? token) =>
    token is JArray { Count: 3 } array
    && array.All(n => n.Type is JTokenType.Integer or JTokenType.Float);

  [Fact]
  public void Every_shipped_shape_element_has_from_and_to() {
    string root = Path.Combine(RepoPaths.Assets("iiex"), "shapes");
    string[] files = Directory
      .GetFiles(root, "*.json", SearchOption.AllDirectories)
      .Where(f => !f.EndsWith("-proposed.json"))
      .ToArray();
    Premise.NotEmpty(files, "shipped shapes");

    var found = new List<string>();
    foreach (string file in files) {
      string rel = Path.GetRelativePath(root, file).Replace('\\', '/');
      if (JToken.Parse(File.ReadAllText(file)) is JObject shape)
        found.AddRange(Findings(shape).Select(f => $"{rel}: {f}"));
    }

    Assert.True(found.Count == 0, string.Join("\n", found.Take(40)));
  }

  // Fails when Findings passes a group with no from or to, or one with a short from, or misses a nested one.
  [Fact]
  [PlantedDefect(typeof(ShapeElementBoundsGuards), nameof(Findings))]
  public void A_group_without_from_or_to_is_named() {
    var shape = JObject.Parse(
      """
      {"elements":[
        {"name":"Group","children":[{"name":"Cube","from":[0,0,0],"to":[1,1,1]}]},
        {"name":"Whole","from":[0,0,0],"to":[1,1,1],"children":[
          {"name":"Short","from":[0,0],"to":[1,1,1]}]}
      ]}
      """
    );

    Assert.Equal(["/Group", "/Whole/Short"], Findings(shape));
  }
}
