using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A belt drawn into the shape of a machine that turns stands still while the drive runs; a belt is a strap
/// the renderer draws, or an element an animation clip keys.</summary>
public class RunningBeltGuards {
  // Placement-only machines: no process turns them yet.
  private static readonly string[] PlacementOnly =
  [
    "iiex:forming/planer",
    "iiex:forming/bendingmachine",
  ];

  // Fails when a registered shape carries a Belt element that no clip keys (mutant: the drilling machine's
  // drawn Belt group restored).
  [Fact]
  public void No_drawn_belt_of_a_registered_shape_stands_still() {
    var offenders = new List<string>();
    int animated = 0;
    foreach (
      ExBlockDef def in Premise.NotEmpty(
        DefinitionGoldens
          .Collect("iiex", typeof(IronIndustryExpandedModSystem).Assembly)
          .OfType<ExBlockDef>(),
        "iiex block defs"
      )
    ) {
      if (
        (string?)def.ToJson()["shape"]?["base"] is not { } shapeBase
        || PlacementOnly.Contains(shapeBase)
      )
        continue;
      string file = MegablockFrames.ShapeFile(shapeBase);
      if (!File.Exists(file))
        continue;
      JObject shape = JObject.Parse(File.ReadAllText(file));
      if (shape["animations"] is not JArray clips || clips.Count == 0)
        continue;
      animated++;
      offenders.AddRange(Unkeyed(shape).Select(e => $"{shapeBase} {e}"));
    }
    Assert.True(animated > 0, "no animated shape was judged");
    Assert.True(offenders.Count == 0, string.Join("\n", offenders));
  }

  /// <summary>The Belt elements of a shape that no animation clip keys, nor a keyed element holds.</summary>
  /// <param name="shape">A shape file's root; it must carry an <c>animations</c> array whose keyframes name their
  /// <c>elements</c>.</param>
  /// <returns>The names of the still belts, in drawing order; empty when every belt moves.</returns>
  public static IReadOnlyList<string> Unkeyed(JObject shape) {
    var keyed = new HashSet<string>(
      shape["animations"]!
        .SelectMany(a => a["keyframes"] ?? new JArray())
        .SelectMany(k => ((JObject)k["elements"]!).Properties())
        .Select(p => p.Name)
    );
    var found = new List<string>();
    void Walk(JToken elements, bool inside) {
      foreach (JToken e in elements) {
        string name = (string)e["name"]!;
        bool here = inside || keyed.Contains(name);
        if (name.StartsWith("Belt", System.StringComparison.Ordinal) && !here)
          found.Add(name);
        Walk(e["children"] ?? new JArray(), here);
      }
    }
    Walk(shape["elements"]!, false);
    return found;
  }

  // Fails when a belt no clip keys passes, or one inside a keyed element is named (mutant: Unkeyed returns an empty
  // list).
  [Fact]
  [PlantedDefect(typeof(RunningBeltGuards), nameof(Unkeyed))]
  public void A_belt_no_clip_keys_is_named() {
    JObject shape = JObject.Parse(
      """
      {"animations":[{"keyframes":[{"elements":{"Pulley":{}}}]}],
       "elements":[
         {"name":"Pulley","children":[{"name":"BeltOn"}]},
         {"name":"BeltStill"}]}
      """
    );

    Assert.Equal(["BeltStill"], Unkeyed(shape));
  }
}
