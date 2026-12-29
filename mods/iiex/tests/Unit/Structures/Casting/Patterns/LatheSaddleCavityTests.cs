using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The lathe saddle's pattern and fillings against the drawn metal of its cast item.</summary>
public class LatheSaddleCavityTests {
  private const double Tolerance = 0.001;

  // The heights in a filling that the runner and gates may open beside the casting, under the parting at -8.
  private const double FeedFloor = -9,
    Parting = -8;

  private record struct Box(double[] From, double[] To);

  // Fails when a half of the pattern lacks a part of the cast item, carries one it lacks, or places it elsewhere.
  [Fact]
  public void The_pattern_is_the_cast_item() {
    List<Box> pattern = Read("item/pattern-castlathesaddle", _ => true);
    List<Box> item = Item(Low(pattern));

    Assert.Equal(
      0,
      Volume(
        Low(pattern),
        High(pattern, item),
        [.. pattern, .. item],
        p => In(pattern, p) != In(item, p)
      ),
      Tolerance
    );
  }

  // Fails when sand stands where the casting has metal, or the sand is open beside the casting above or below the
  // feeds' heights.
  [Theory]
  [InlineData("")]
  [InlineData("-right")]
  public void The_fillings_hollow_is_the_cast_item(string side) {
    var sand = new List<Box>();
    var metal = new List<Box>();
    foreach (string half in new[] { "filling", "cope-filling" }) {
      string shape = $"casting/longflask-{half}-castlathesaddle{side}";
      sand.AddRange(Read(shape, group => group != "Metal"));
      metal.AddRange(Read(shape, group => group == "Metal"));
    }
    double[] low = Low(metal),
      high = High(metal);
    List<Box> item = Item(low);

    double[] size = High(item);
    for (int a = 0; a < 3; a++)
      Assert.Equal(size[a], high[a], Tolerance);
    Assert.Equal(
      0,
      Volume(low, high, [.. sand, .. item], p => In(item, p) && In(sand, p)),
      Tolerance
    );
    Assert.Equal(
      0,
      Volume(
        low,
        high,
        [.. sand, .. item],
        p =>
          !In(item, p) && !In(sand, p) && (p[1] < FeedFloor || p[1] > Parting),
        FeedFloor,
        Parting
      ),
      Tolerance
    );
  }

  // The item's boxes turned a quarter about z, as it lies in the sand, their low corner at the given point.
  private static List<Box> Item(double[] at) {
    List<Box> turned =
    [
      .. Read("item/cast-lathe-saddle", _ => true)
        .Select(b => new Box(
          [-b.To[1], b.From[0], b.From[2]],
          [-b.From[1], b.To[0], b.To[2]]
        )),
    ];
    double[] low = Low(turned);
    return
    [
      .. turned.Select(b => new Box(
        [.. b.From.Select((v, a) => v - low[a] + at[a])],
        [.. b.To.Select((v, a) => v - low[a] + at[a])]
      )),
    ];
  }

  // The drawn boxes under the top elements that pass, in model space; a quarter turn about z is applied.
  private static List<Box> Read(string shape, Func<string, bool> top) {
    var boxes = new List<Box>();
    JObject root = JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "shapes", shape + ".json")
      )
    );
    foreach (JObject element in root["elements"]!)
      if (top((string)element["name"]!))
        Walk(element, [0, 0, 0], boxes);
    return boxes;
  }

  private static void Walk(JObject element, double[] origin, List<Box> boxes) {
    double[] from = At(element["from"]!, origin),
      to = At(element["to"]!, origin);
    if (element["children"] is JArray children) {
      foreach (JObject child in children)
        Walk(child, from, boxes);
      return;
    }
    Assert.Null(element["rotationX"]);
    Assert.Null(element["rotationY"]);
    double turn = (double?)element["rotationZ"] ?? 0;
    if (turn != 0) {
      Assert.Equal(90, turn);
      double[] pivot = At(element["rotationOrigin"]!, origin);
      (from, to) = (
        [
          pivot[0] - (to[1] - pivot[1]),
          pivot[1] + (from[0] - pivot[0]),
          from[2],
        ],
        [pivot[0] - (from[1] - pivot[1]), pivot[1] + (to[0] - pivot[0]), to[2]]
      );
    }
    boxes.Add(new Box(from, to));
  }

  private static double[] At(JToken point, double[] origin) =>
    [.. point.Select((v, a) => origin[a] + (double)v)];

  private static double[] Low(List<Box> boxes) =>
    [.. Enumerable.Range(0, 3).Select(a => boxes.Min(b => b.From[a]))];

  private static double[] High(params List<Box>[] sets) =>
    [.. Enumerable.Range(0, 3).Select(a => sets.Max(s => s.Max(b => b.To[a])))];

  private static bool In(List<Box> boxes, double[] p) =>
    boxes.Any(b =>
      p[0] > b.From[0]
      && p[0] < b.To[0]
      && p[1] > b.From[1]
      && p[1] < b.To[1]
      && p[2] > b.From[2]
      && p[2] < b.To[2]
    );

  // The volume between low and high where the test holds, cut at every face of the boxes and at cutsY.
  private static double Volume(
    double[] low,
    double[] high,
    IEnumerable<Box> boxes,
    Func<double[], bool> holds,
    params double[] cutsY
  ) {
    var cuts = new double[3][];
    for (int a = 0; a < 3; a++)
      cuts[a] =
      [
        .. boxes
          .SelectMany(b => new[] { b.From[a], b.To[a] })
          .Concat(a == 1 ? cutsY : [])
          .Append(low[a])
          .Append(high[a])
          .Where(v => v >= low[a] && v <= high[a])
          .Distinct()
          .Order(),
      ];

    double volume = 0;
    for (int i = 1; i < cuts[0].Length; i++)
      for (int j = 1; j < cuts[1].Length; j++)
        for (int k = 1; k < cuts[2].Length; k++)
          if (
            holds([
              (cuts[0][i - 1] + cuts[0][i]) / 2,
          (cuts[1][j - 1] + cuts[1][j]) / 2,
          (cuts[2][k - 1] + cuts[2][k]) / 2,
            ])
          )
            volume +=
              (cuts[0][i] - cuts[0][i - 1])
              * (cuts[1][j] - cuts[1][j - 1])
              * (cuts[2][k] - cuts[2][k - 1]);
    return volume;
  }
}
