using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Tests;
using Newtonsoft.Json.Linq;
using Xunit;

namespace BaggeBlower.Tests;

/// <summary>The hollow each filling leaves in its sand against the casting's drawn metal.</summary>
public class CavityTests {
  // Fails when the air within the pieces' bounds, less the feeds, leaves the pieces times the item shape's volume
  // by more than 5 percent: sand missing from an opening, or sand standing where the casting has metal.
  [Theory]
  [InlineData("cast-blower-soleplate", "longflask", 2)]
  [InlineData("cast-blower-crosssole", "longflask", 4)]
  [InlineData("cast-blower-guide", "longflask", 3)]
  [InlineData("cast-blower-rod", "longflask", 3)]
  [InlineData("cast-blower-crankwheel", "floorflask", 1)]
  [InlineData("cast-blower-crosshead", "floorflask", 3)]
  [InlineData("cast-blower-piston", "floorflask", 1)]
  [InlineData("cast-blower-deck", "floorflask", 1)]
  [InlineData("cast-blower-cover", "floorflask", 1)]
  [InlineData("cast-blower-toprail", "floorflask", 3)]
  [InlineData("cast-blower-framehalf", "longflask", 2)]
  [InlineData("cast-blower-throw", "longflask", 3)]
  [InlineData("cast-blower-barrel", "pitflask", 1, 0.1f)]
  public void The_cavity_holds_the_pieces_and_no_more(
    string code,
    string flask,
    int pieces,
    float step = 0.025f
  ) {
    double drawn =
      pieces
      * DrawnFootprint.UnionVolume(
        Path.Combine(RepoPaths.Assets("bbm"), "shapes", "item", code + ".json"),
        step
      );

    Assert.All(
      new[] { "", "-right" },
      side =>
        Assert.InRange(Cavity(flask, code + side), drawn * 0.95, drawn * 1.05)
    );
  }

  private static double Cavity(string flask, string code) {
    var solid = new List<double[]>();
    var bounds = new Dictionary<string, double[]>();
    bool closed = false;
    foreach (string half in new[] { "", "cope-" }) {
      string path = Path.Combine(
        RepoPaths.Assets("bbm"),
        "shapes",
        "casting",
        $"{flask}-{half}filling-{code}.json"
      );
      if (!File.Exists(path))
        continue;
      closed |= half.Length > 0;
      foreach (JObject e in JObject.Parse(File.ReadAllText(path))["elements"]!)
        Read(e, "", solid, bounds);
    }
    // A closed mould's hollow runs into the cope, over what the drag's boxes list.
    if (closed)
      foreach (double[] b in bounds.Values)
        (b[1], b[4]) = (solid.Min(s => s[1]), solid.Max(s => s[4]));
    return bounds.Values.Sum(b => Air(b, solid));
  }

  // Sand, runner and feeds go to solid; a piece's boxes grow its bounds. The flat sand of a Level group is the bed
  // before the pattern is pressed.
  private static void Read(
    JObject element,
    string group,
    List<double[]> solid,
    Dictionary<string, double[]> bounds
  ) {
    string name = (string)element["name"]!;
    if (name == "Level")
      return;
    if (element["children"] is JArray children) {
      foreach (JObject child in children)
        Read(child, name == "Metal" ? name : group, solid, bounds);
      return;
    }
    double[] box =
    [
      .. element["from"]!.Select(v => (double)v),
      .. element["to"]!.Select(v => (double)v),
    ];
    Match piece = Regex.Match(name, @"^Piece\d+");
    if (group != "Metal" || !piece.Success) {
      solid.Add(box);
      return;
    }
    if (!bounds.TryGetValue(piece.Value, out double[]? b))
      bounds[piece.Value] = b = [.. box];
    for (int a = 0; a < 3; a++) {
      b[a] = Math.Min(b[a], box[a]);
      b[a + 3] = Math.Max(b[a + 3], box[a + 3]);
    }
  }

  // The volume of bounds that no solid box holds.
  private static double Air(double[] bounds, List<double[]> solid) {
    solid =
    [
      .. solid.Where(s =>
        Enumerable
          .Range(0, 3)
          .All(a => s[a] < bounds[a + 3] && s[a + 3] > bounds[a])
      ),
    ];
    var lines = new double[3][];
    for (int a = 0; a < 3; a++)
      lines[a] =
      [
        .. solid
          .SelectMany(s => new[] { s[a], s[a + 3] })
          .Append(bounds[a])
          .Append(bounds[a + 3])
          .Where(v => v >= bounds[a] && v <= bounds[a + 3])
          .Distinct()
          .Order(),
      ];
    int nx = lines[0].Length - 1,
      ny = lines[1].Length - 1,
      nz = lines[2].Length - 1;
    var held = new bool[nx, ny, nz];
    foreach (double[] s in solid) {
      int[] at = new int[6];
      for (int a = 0; a < 3; a++) {
        at[a] = Index(lines[a], Math.Max(s[a], bounds[a]));
        at[a + 3] = Index(lines[a], Math.Min(s[a + 3], bounds[a + 3]));
      }
      for (int i = at[0]; i < at[3]; i++)
        for (int j = at[1]; j < at[4]; j++)
          for (int k = at[2]; k < at[5]; k++)
            held[i, j, k] = true;
    }
    double air = 0;
    for (int i = 0; i < nx; i++)
      for (int j = 0; j < ny; j++)
        for (int k = 0; k < nz; k++)
          if (!held[i, j, k])
            air +=
              (lines[0][i + 1] - lines[0][i])
              * (lines[1][j + 1] - lines[1][j])
              * (lines[2][k + 1] - lines[2][k]);
    return air;
  }

  // The line at or nearest to v; a box wholly outside the bounds gives an empty range.
  private static int Index(double[] lines, double v) {
    int at = Array.BinarySearch(lines, v);
    return at >= 0 ? at : Math.Clamp(~at, 0, lines.Length - 1);
  }
}
