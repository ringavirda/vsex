using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A pattern drawn from its casting is the casting's elements in the casting's frame: the workbench's
/// patterns/from_casting.py writes it, so a redraw of the casting is carried over by running that script. A pattern
/// with a feeding head draws it as Head elements the casting does not have.</summary>
public class PatternShapeGuards {
  /// <summary>Pattern type to the casting shape it is drawn from, under the shapes folder.</summary>
  private static readonly Dictionary<string, string> Drawn = new() {
    ["castshankladle"] = "item/cast-shankladle",
    ["castbreastwheellargestays"] = "item/cast-breastwheellarge-stays",
    ["castshearsoleplates"] = "item/cast-shear-soleplates",
    ["castshearbladestandard"] = "item/cast-shear-bladestandard",
    ["castshearsideframes"] = "item/cast-shear-sideframes",
    ["castshearlever"] = "item/cast-shear-lever",
  };

  private static IEnumerable<JObject> Leaves(JToken? elements) =>
    (elements as JArray ?? [])
      .OfType<JObject>()
      .SelectMany(e =>
        (e["faces"] is null ? [] : new[] { e }).Concat(Leaves(e["children"]))
      );

  private static string[] Boxes(string file, bool withoutHead = false) =>
    [
      .. Leaves(JObject.Parse(File.ReadAllText(file))["elements"])
        .Where(e => !withoutHead || !((string)e["name"]!).StartsWith("Head"))
        .Select(e =>
          string.Join(
            "|",
            new[] { "from", "to", "rotationOrigin", "origin" }.Select(k =>
              e[k]?.ToString(Newtonsoft.Json.Formatting.None) ?? ""
            )
          )
          + $"|{(double?)e["rotationX"] ?? 0}|{(double?)e["rotationY"] ?? 0}|{(double?)e["rotationZ"] ?? 0}"
        )
        .Order(),
    ];

  /// <summary>The faults of a pattern's boxes against its casting's.</summary>
  /// <param name="type">The pattern type the line names.</param>
  /// <param name="pattern">The pattern's boxes without the feeding head.</param>
  /// <param name="cast">The casting's boxes.</param>
  /// <returns>One line when the sequences differ; empty when they match.</returns>
  public static IReadOnlyList<string> Faults(
    string type,
    string[] pattern,
    string[] cast
  ) =>
    pattern.SequenceEqual(cast)
      ? []
      : [$"{type}: {pattern.Length} boxes, its casting {cast.Length}"];

  /// <summary>Fails when a pattern's boxes, its feeding head aside, differ from its casting's, as when a pattern is restored to a block-out drawn apart from the casting.</summary>
  [Fact]
  public void A_drawn_pattern_has_the_boxes_of_its_casting() {
    string shapes = Path.Combine(RepoPaths.Assets("iiex"), "shapes");
    var wrong = new List<string>();

    foreach ((string type, string casting) in Drawn) {
      string[] pattern = Boxes(
        Path.Combine(shapes, "item", $"pattern-{type}.json"),
        withoutHead: true
      );
      string[] cast = Boxes(Path.Combine(shapes, casting + ".json"));
      Premise.NotEmpty(cast, $"boxes of {casting}");
      wrong.AddRange(Faults(type, pattern, cast));
    }

    Assert.True(wrong.Count == 0, string.Join("\n", wrong));
  }

  // Fails when a pattern with a box the casting lacks, or one box short of it, passes (mutant: Faults returns an
  // empty list).
  [Fact]
  [PlantedDefect(typeof(PatternShapeGuards), nameof(Faults))]
  public void A_pattern_that_differs_from_its_casting_is_named() {
    Assert.Empty(Faults("t", ["a|b", "c|d"], ["a|b", "c|d"]));
    Assert.Equal(
      ["t: 1 boxes, its casting 2"],
      Faults("t", ["a|b"], ["a|b", "c|d"])
    );
    Assert.Equal(
      ["t: 2 boxes, its casting 2"],
      Faults("t", ["a|b", "c|e"], ["a|b", "c|d"])
    );
  }
}
