using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.Stock;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A drawn stage keeps its children: the selection reaches the stage's full authored length.</summary>
public class StockStageSubtreeTests {
  private static IEnumerable<ProcessRoute> Shipped() {
    foreach (
      string file in Directory.EnumerateFiles(
        Path.Combine(RepoPaths.Assets("iiex"), "config", "processroutes"),
        "*.json"
      )
    ) {
      Assert.True(
        ProcessRoute.TryParse(
          new JsonObject(JToken.Parse(File.ReadAllText(file))),
          out ProcessRoute? route,
          out string? error
        ),
        $"shipped route {Path.GetFileName(file)} does not parse: {error}"
      );
      yield return route!;
    }
  }

  private static JArray ElementsOf(string shape) =>
    (JArray)
      JObject.Parse(
        File.ReadAllText(
          Path.Combine(
            RepoPaths.Assets("iiex"),
            "shapes",
            shape.Replace("iiex:", "") + ".json"
          )
        )
      )["elements"]!;

  private static JObject Find(JToken elements, string name) {
    foreach (JToken el in elements) {
      if ((string?)el["name"] == name)
        return (JObject)el;
      if (el["children"] is { } children) {
        JObject? hit = TryFind(children, name);
        if (hit != null)
          return hit;
      }
    }
    throw new InvalidOperationException($"no element '{name}'");
  }

  private static JObject? TryFind(JToken elements, string name) {
    try {
      return Find(elements, name);
    } catch (InvalidOperationException) {
      return null;
    }
  }

  private static float[] Vec(JToken? v) => v!.Select(c => (float)c).ToArray();

  /// <summary>Extent per axis of an element and, when <paramref name="withChildren"/>, all its
  /// descendants. Child coordinates are relative to the parent's <c>from</c>.</summary>
  private static float[] Extent(
    JObject element,
    bool withChildren,
    float[]? origin = null
  ) {
    origin ??= [0f, 0f, 0f];
    float[] from = Vec(element["from"]);
    float[] to = Vec(element["to"]);
    float[] min = new float[3];
    float[] max = new float[3];
    for (int i = 0; i < 3; i++) {
      min[i] = origin[i] + Math.Min(from[i], to[i]);
      max[i] = origin[i] + Math.Max(from[i], to[i]);
    }
    if (withChildren && element["children"] is JArray kids) {
      float[] childOrigin = [.. from.Select((f, i) => origin[i] + f)];
      foreach (JObject kid in kids) {
        float[] box = Extent(kid, true, childOrigin);
        for (int i = 0; i < 3; i++) {
          min[i] = Math.Min(min[i], box[i]);
          max[i] = Math.Max(max[i], box[3 + i]);
        }
      }
    }
    return [.. min, .. max];
  }

  /// <summary>Size per axis of what <paramref name="selector"/> draws from the shape.</summary>
  private static float[] SelectedSize(
    string shape,
    string selector,
    string element
  ) {
    JObject el = Find(ElementsOf(shape), element);
    bool subtree = selector.EndsWith("/*");
    float[] box = Extent(el, subtree);
    return [box[3] - box[0], box[4] - box[1], box[5] - box[2]];
  }

  [Fact]
  public void A_bare_element_gets_its_subtree_pattern() {
    Assert.Equal("CutRivetRod1/*", StockMesh.SubtreeSelector("CutRivetRod1"));
  }

  [Fact]
  public void A_subtree_pattern_is_kept_as_it_is() {
    Assert.Equal("CutRivetRod1/*", StockMesh.SubtreeSelector("CutRivetRod1/*"));
  }

  [Fact]
  public void Every_stage_with_children_draws_its_whole_subtree() {
    var offenders = new List<string>();
    int checkedStages = 0;
    foreach (ProcessRoute route in Shipped()) {
      if (route.Shape == null)
        continue;
      foreach (ProcessStage stage in route.Stages) {
        if (stage.Element == null)
          continue;
        JObject el = Find(ElementsOf(route.Shape), stage.Element);
        if (el["children"] is not JArray { Count: > 0 })
          continue;
        checkedStages++;
        float[] full = Extent(el, true);
        float[] drawn = SelectedSize(
          route.Shape,
          StockMesh.SubtreeSelector(stage.Element),
          stage.Element
        );
        float[] expected =
        [
          full[3] - full[0],
          full[4] - full[1],
          full[5] - full[2],
        ];
        float[] own = Extent(el, false);
        float[] ownSize = [own[3] - own[0], own[4] - own[1], own[5] - own[2]];
        if (!drawn.SequenceEqual(expected) || drawn.SequenceEqual(ownSize))
          offenders.Add(
            $"{route.Family} {stage.Element}: draws {string.Join("x", drawn)}, "
              + $"subtree {string.Join("x", expected)}, element alone {string.Join("x", ownSize)}"
          );
      }
    }

    Assert.True(checkedStages > 0, "no shipped stage has children");
    Assert.True(offenders.Count == 0, string.Join("\n  ", offenders));
  }
}
