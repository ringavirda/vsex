using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A shaft element drawn in the turned cast iron stands inside what it turns in: each end of it lies within a
/// bearing, hub, coupling box or roll that its cross-section meets, so no turned length sticks out bare. A shaft
/// element is a faced element named Shaft or Neck that runs along its local z; its children are checked on their own. A
/// bearing, hub, box or roll is an element named Chock, Hub, Box, Core or Rollers, taken with everything beneath
/// it. A turned rod, named by shape and path, is bright over its whole length and is not checked.</summary>
public class TurnedShaftFitGuards {
  private const float Tolerance = 0.05f;
  private const string Turned = "iiex:block/metal/castiron-turned";

  private static readonly Regex Shaft = new(@"^(Shaft|Neck)");
  private static readonly Regex Support = new(@"^(Chock|Hub|Box|Core|Rollers)");
  private static readonly Regex Lip = new(
    @"^(Coupling|End|Port)[NSEW](Lip[NS]|Lap)$"
  );

  private static readonly string[] TurnedRods =
  [
    "forming/drillingpress.json: /DrillHousing/Shaft5",
  ];

  private sealed record Span(float[] Lo, float[] Hi);

  private static void Grow(
    JToken element,
    float[] parent,
    Span into,
    bool subtree
  ) {
    float[] m = Mat4f.Mul(
      Mat4f.Create(),
      parent,
      ShaftLipTextureGuards.Local(element)
    );
    float[] size = ShaftLipTextureGuards.Size(element);
    if (element["faces"] is JObject && size.Any(s => s > 1e-6f))
      for (int c = 0; c < 8; c++) {
        float[] p = Mat4f.MulWithVec4(
          m,
          (c & 1) * size[0],
          (c >> 1 & 1) * size[1],
          (c >> 2 & 1) * size[2],
          1f
        );
        for (int a = 0; a < 3; a++) {
          into.Lo[a] = Math.Min(into.Lo[a], p[a]);
          into.Hi[a] = Math.Max(into.Hi[a], p[a]);
        }
      }
    if (subtree)
      foreach (var child in element["children"] ?? new JArray())
        Grow(child, m, into, true);
  }

  private static Span? Box(JToken element, float[] parent, bool subtree) {
    var span = new Span(
      [float.MaxValue, float.MaxValue, float.MaxValue],
      [float.MinValue, float.MinValue, float.MinValue]
    );
    Grow(element, parent, span, subtree);
    return span.Lo[0] > span.Hi[0] ? null : span;
  }

  /// <summary>One line per end of a turned shaft element of <paramref name="shape"/> that lies in no bearing, hub, box
  /// or roll, and the number of turned shaft elements found. Lip and lap groups are not entered.</summary>
  public static (List<string> Ends, int Shafts) Findings(JObject shape) {
    var textures = shape["textures"] as JObject;
    var supports = new List<Span>();
    var shafts = new List<(string Path, float[] Axis, Span Box)>();

    bool IsTurned(JToken element) =>
      element["faces"] is JObject faces
      && faces
        .Properties()
        .Any(f => {
          string? key = ((string?)f.Value["texture"])?.TrimStart('#');
          return key != null && (string?)textures?[key] == Turned;
        });

    void Walk(JToken? elements, float[] parent, string path) {
      foreach (var element in elements ?? new JArray()) {
        string name = (string?)element["name"] ?? "";
        string at = $"{path}/{name}";
        if (Lip.IsMatch(name))
          continue;
        if (Support.IsMatch(name) && Box(element, parent, true) is { } support)
          supports.Add(support);
        float[] m = Mat4f.Mul(
          Mat4f.Create(),
          parent,
          ShaftLipTextureGuards.Local(element)
        );
        if (
          Shaft.IsMatch(name)
          && IsTurned(element)
          && Box(element, parent, false) is { } box
        )
          shafts.Add((at, Mat4f.MulWithVec4(m, 0f, 0f, 1f, 0f), box));
        Walk(element["children"], m, at);
      }
    }

    Walk(shape["elements"], Mat4f.Create(), "");

    var ends = new List<string>();
    foreach (var (path, direction, box) in shafts) {
      int axis = Array.IndexOf(
        direction,
        direction.OrderByDescending(Math.Abs).First()
      );
      foreach (float end in new[] { box.Lo[axis], box.Hi[axis] }) {
        bool held = supports.Any(s =>
          Enumerable
            .Range(0, 3)
            .All(a =>
              s.Lo[a] - Tolerance <= box.Hi[a]
              && s.Hi[a] + Tolerance >= box.Lo[a]
            )
          && s.Lo[axis] - Tolerance <= end
          && end <= s.Hi[axis] + Tolerance
        );
        if (!held)
          ends.Add(
            $"{path}: turned end at {Math.Round(end, 2)} on axis {axis} is in no bearing, hub or roll"
          );
      }
    }
    return (ends, shafts.Count);
  }

  [Fact]
  public void No_turned_shaft_sticks_out_of_its_bearing_hub_or_roll() {
    string root = Path.Combine(RepoPaths.Assets("iiex"), "shapes");
    var found = new List<string>();
    int shafts = 0;
    foreach (
      string rel in Premise.NotEmpty(
        ShaftLipTextureGuards.Lipped,
        "lipped shapes"
      )
    ) {
      var (ends, count) = Findings(
        JObject.Parse(File.ReadAllText(Path.Combine(root, rel)))
      );
      found.AddRange(ends.Select(e => $"{rel}: {e}"));
      if (rel == "forming/rollingmill.json")
        shafts = count;
    }
    Assert.True(
      shafts > 0,
      "no turned shaft element found in the rolling mill"
    );
    foreach (string rod in TurnedRods)
      Assert.True(
        found.RemoveAll(line => line.StartsWith(rod + ":")) > 0,
        $"{rod} has no bare turned end left to allow"
      );
    Assert.True(found.Count == 0, string.Join("\n", found.Take(40)));
  }

  // Fails when Findings passes a turned end outside every support, names an end inside one or a plain shaft, or reads a
  // rotated shaft along its unrotated axis.
  [Fact]
  [PlantedDefect(typeof(TurnedShaftFitGuards), nameof(Findings))]
  public void A_turned_end_outside_every_support_is_named() {
    var shape = JObject.Parse(
      """
      {"textures":{"t":"iiex:block/metal/castiron-turned","c":"iiex:block/metal/castiron"},
       "elements":[
        {"name":"Chock","from":[0,0,4],"to":[2,2,7],"faces":{"up":{"texture":"#c"}}},
        {"name":"Core","from":[0,0,12],"to":[2,2,20],"faces":{"up":{"texture":"#c"}}},
        {"name":"Shaft1","from":[0,0,5],"to":[2,2,14],"faces":{"up":{"texture":"#t"}}},
        {"name":"Shaft2","from":[0,0,5],"to":[2,2,9],"faces":{"up":{"texture":"#c"}}},
        {"name":"Shaft3","from":[0,0,5],"to":[2,2,9],"faces":{"up":{"texture":"#t"}}},
        {"name":"Turn","from":[10,0,0],"to":[10,0,0],"rotationOrigin":[10,0,0],"rotationY":90,"children":[
          {"name":"Neck1","from":[0,0,5],"to":[2,2,10],"faces":{"up":{"texture":"#t"}}}]}]}
      """
    );

    var (ends, shafts) = Findings(shape);

    Assert.Equal(3, shafts);
    Assert.Equal(
      [
        "/Shaft3: turned end at 9 on axis 2 is in no bearing, hub or roll",
        "/Turn/Neck1: turned end at 15 on axis 0 is in no bearing, hub or roll",
        "/Turn/Neck1: turned end at 20 on axis 0 is in no bearing, hub or roll",
      ],
      ends
    );
  }
}
