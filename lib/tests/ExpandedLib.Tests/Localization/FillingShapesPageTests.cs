using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The examples and the flask table of the Filling-Shapes page against the files they quote.</summary>
public class FillingShapesPageTests {
  private static readonly string Page = File.ReadAllText(
    Path.Combine(RepoPaths.Wiki("exlib"), "Filling-Shapes.md")
  );

  private static readonly string Sample = Path.Combine(
    RepoPaths.Mod("sashweights"),
    "assets",
    "sashweights"
  );

  private static JObject Json(params string[] path) =>
    JObject.Parse(File.ReadAllText(Path.Combine(path)));

  [Fact]
  public void Each_json_example_is_a_file_or_a_part_of_one() {
    JObject[] files =
    [
      Json(Sample, "shapes", "block", "boxflask", "impression-sashweight.json"),
      Json(Sample, "config", "jobmachines", "boxflask.json"),
      Json(
        RepoPaths.Root,
        "lib",
        "src",
        "ExpandedLib",
        "assets",
        "exlib",
        "surfaces",
        "casting",
        "filling.json"
      ),
    ];
    JObject[] examples =
    [
      .. Regex
        .Matches(
          Page,
          "^```json\r?\n(.*?)^```",
          RegexOptions.Multiline | RegexOptions.Singleline
        )
        .Select(m => JObject.Parse(m.Groups[1].Value)),
    ];

    Assert.Equal(3, examples.Length);
    Assert.All(
      examples,
      example =>
        Assert.Contains(
          files.SelectMany(f => f.DescendantsAndSelf()),
          part => Same(example, part)
        )
    );
  }

  // Numbers compare by value: a shape writes 2.0 where the page writes 2.
  private static bool Same(JToken a, JToken b) =>
    (a, b) switch {
      (JObject x, JObject y) => x.Count == y.Count
        && x.Properties().All(p => y[p.Name] is { } v && Same(p.Value, v)),
      (JArray x, JArray y) => x.Count == y.Count
        && x.Zip(y).All(p => Same(p.First, p.Second)),
      (
        JValue { Type: JTokenType.Integer or JTokenType.Float } x,
        JValue { Type: JTokenType.Integer or JTokenType.Float } y
      ) => (double)x == (double)y,
      _ => JToken.DeepEquals(a, b),
    };

  [Theory]
  [InlineData("smallflask")]
  [InlineData("floorflask")]
  [InlineData("pitflask")]
  [InlineData("longflask")]
  public void The_flask_table_gives_the_sand_its_shapes_draw(string station) {
    string[] row = Page.Split('\n')
      .Single(l => l.StartsWith($"| `{station}` |", StringComparison.Ordinal))
      .Split('|', StringSplitOptions.TrimEntries);
    var (from, to) = Extent(station, "base");

    Assert.Equal(Numbers(row[3]), from);
    Assert.Equal(Numbers(row[4]), to);
    Assert.Equal(
      to.Zip(from, (t, f) => Math.Round(t - f, 3)),
      row[5].Split(" x ").Select(Number)
    );
    Assert.Equal(Number(row[6]), Extent(station, "half").To[1]);
  }

  private static double Number(string text) =>
    double.Parse(text, CultureInfo.InvariantCulture);

  private static IEnumerable<double> Numbers(string text) =>
    text.Split(", ").Select(Number);

  /// <summary>The corners of every drawn box of a station's sand shape.</summary>
  private static (double[] From, double[] To) Extent(
    string station,
    string sand
  ) {
    var from = new[] { double.MaxValue, double.MaxValue, double.MaxValue };
    var to = new[] { double.MinValue, double.MinValue, double.MinValue };
    Grow(
      Json(
        RepoPaths.Mod("iiex"),
        "assets",
        "iiex",
        "shapes",
        "casting",
        $"{station}-filling-{sand}.json"
      )["elements"]!,
      new double[3]
    );
    return (from, to);

    void Grow(JToken elements, double[] origin) {
      foreach (JToken element in elements) {
        double[] low =
        [
          .. origin.Select((o, i) => o + (double)element["from"]![i]!),
        ];
        if (element["faces"] is JObject { Count: > 0 })
          for (int i = 0; i < 3; i++) {
            from[i] = Math.Round(Math.Min(from[i], low[i]), 3);
            to[i] = Math.Round(
              Math.Max(to[i], origin[i] + (double)element["to"]![i]!),
              3
            );
          }
        if (element["children"] is JArray children)
          Grow(children, low);
      }
    }
  }
}
