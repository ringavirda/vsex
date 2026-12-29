using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Shapes.Ops.Boxes;
using ExpandedLib.Shapes.Serve;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ExpandedLib.Shapes.Tests;

/// <summary>The box editor's mesh held to the frame of the box tables, over the tree's box sheets.</summary>
public class BoxMeshFrameTests {
  private static readonly Lazy<MeshSource> Source = new(() =>
    new MeshSource(FixturePath.TreeRoot)
  );

  private static IReadOnlyList<string> SheetFiles() {
    List<string> files =
    [
      .. Directory
        .EnumerateDirectories(FixturePath.Tree("mods"))
        .Select(d => Path.Combine(d, "tests", "Data", "boxsheets"))
        .Where(Directory.Exists)
        .SelectMany(d => Directory.EnumerateFiles(d, "*.json"))
        .Order(StringComparer.Ordinal),
    ];
    Assert.NotEmpty(files);
    return files;
  }

  private static Sheet SheetOf(string code) =>
    Sheet.Read(
      SheetFiles().Single(f => Path.GetFileNameWithoutExtension(f) == code)
    );

  // Fails when the mesh ignores the sheet's frame: the bolt cutter, the watt engine and the casting blocks then draw
  // their north or first variant, which the game turns away from the boxes.
  [Fact]
  public void Every_sheet_draws_the_variant_its_frame_names() {
    var wrong = new List<string>();
    foreach (string file in SheetFiles()) {
      Sheet sheet = Sheet.Read(file);
      if (sheet.Frame == null) {
        wrong.Add($"{sheet.Code}: the sheet names no frame");
        continue;
      }
      string drawn = (string)
        Source.Value.Mesh(sheet, sheet.FinishedStage)["variant"]!;
      if (drawn != sheet.Frame)
        wrong.Add($"{sheet.Code}: drew {drawn}, the frame is {sheet.Frame}");
    }
    Assert.Empty(wrong);
  }

  // Fails when the mesh ignores the sheet's frame: each of these then draws its north or first variant, whose rotateY
  // stands the given degrees past the frame's; the rolling mill's and the cupola top's north variant is their frame.
  [Theory]
  [InlineData("boltcutter", 180)]
  [InlineData("watt", 180)]
  [InlineData("sandbed", 180)]
  [InlineData("rollingmill", 0)]
  [InlineData("cupolatop", 0)]
  public void The_unframed_mesh_stands_turned_past_the_frame_by(
    string code,
    int angle
  ) {
    Sheet sheet = SheetOf(code);
    List<double[]> framed = Points(
      Source.Value.Mesh(sheet, sheet.FinishedStage),
      0
    );
    JObject unframed = Source.Value.Mesh(
      sheet with {
        Frame = null,
      },
      sheet.FinishedStage
    );

    Assert.Equal(
      [angle],
      new[] { 0, 90, 180, 270 }.Where(a => Same(framed, Points(unframed, a)))
    );
  }

  private const double Tolerance = 1e-3;

  // Every quad corner of a mesh in blocks, its rotateY of angle degrees undone about the principal cell's vertical
  // axis.
  private static List<double[]> Points(JObject mesh, int angle) {
    double rad = -angle * Math.PI / 180;
    double cos = Math.Round(Math.Cos(rad)),
      sin = Math.Round(Math.Sin(rad));
    var points = new List<double[]>();
    foreach (JToken quad in mesh["quads"]!)
      foreach (JToken p in quad["points"]!) {
        double x = (double)p[0]! - 0.5,
          z = (double)p[2]! - 0.5;
        points.Add([
          x * cos + z * sin + 0.5,
        (double)p[1]!,
        -x * sin + z * cos + 0.5,
      ]);
      }
    return points;
  }

  // Each point of either list lies within Tolerance of a point of the other.
  private static bool Same(List<double[]> a, List<double[]> b) =>
    Covers(a, b) && Covers(b, a);

  private static bool Covers(List<double[]> points, List<double[]> by) {
    var grid = new HashSet<(long, long, long)>(by.Select(Key));
    foreach (double[] p in points) {
      (long x, long y, long z) = Key(p);
      bool near = false;
      for (long dx = -1; dx <= 1 && !near; dx++)
        for (long dy = -1; dy <= 1 && !near; dy++)
          for (long dz = -1; dz <= 1 && !near; dz++)
            near = grid.Contains((x + dx, y + dy, z + dz));
      if (!near)
        return false;
    }
    return true;
  }

  private static (long, long, long) Key(double[] p) =>
    (
      (long)Math.Round(p[0] / Tolerance),
      (long)Math.Round(p[1] / Tolerance),
      (long)Math.Round(p[2] / Tolerance)
    );
}
