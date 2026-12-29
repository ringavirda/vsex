using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The piece lies in each groove of the rolling mill's roll sets on the groove's own bottom: the bed height and the
/// gap above it are checked against the radii of the rolls as the shape file draws them.</summary>
public class MillPieceBiteTests {
  private const float TopAxisY = 16f;
  private const float Tolerance = 0.01f;

  private static readonly JObject Shape = JObject.Parse(
    File.ReadAllText(
      Path.Combine(
        RepoPaths.Assets("iiex"),
        "shapes",
        "forming",
        "rollingmill.json"
      )
    )
  );

  private readonly record struct Affine(double[,] R, double[] T) {
    public static Affine Identity =>
      new(
        new double[,]
        {
          { 1, 0, 0 },
          { 0, 1, 0 },
          { 0, 0, 1 },
        },
        [0, 0, 0]
      );

    public Affine Then(Affine inner) {
      var r = new double[3, 3];
      var t = new double[3];
      for (int i = 0; i < 3; i++) {
        t[i] = T[i];
        for (int j = 0; j < 3; j++) {
          t[i] += R[i, j] * inner.T[j];
          for (int k = 0; k < 3; k++)
            r[i, j] += R[i, k] * inner.R[k, j];
        }
      }
      return new Affine(r, t);
    }

    public double[] Apply(double x, double y, double z) {
      double[] p = [x, y, z];
      var o = new double[3];
      for (int i = 0; i < 3; i++) {
        o[i] = T[i];
        for (int j = 0; j < 3; j++)
          o[i] += R[i, j] * p[j];
      }
      return o;
    }
  }

  private static double[] Vec(JToken? token) =>
    token is JArray a ? [.. a.Select(v => (double)v)] : [0, 0, 0];

  private static double[,] Rotation(JObject e) {
    double rx = (double)(e["rotationX"] ?? 0) * Math.PI / 180;
    double ry = (double)(e["rotationY"] ?? 0) * Math.PI / 180;
    double rz = (double)(e["rotationZ"] ?? 0) * Math.PI / 180;
    double[,] x =
    {
      { 1, 0, 0 },
      { 0, Math.Cos(rx), -Math.Sin(rx) },
      { 0, Math.Sin(rx), Math.Cos(rx) },
    };
    double[,] y =
    {
      { Math.Cos(ry), 0, Math.Sin(ry) },
      { 0, 1, 0 },
      { -Math.Sin(ry), 0, Math.Cos(ry) },
    };
    double[,] z =
    {
      { Math.Cos(rz), -Math.Sin(rz), 0 },
      { Math.Sin(rz), Math.Cos(rz), 0 },
      { 0, 0, 1 },
    };
    var xy = new Affine(x, [0, 0, 0]).Then(new Affine(y, [0, 0, 0]));
    return xy.Then(new Affine(z, [0, 0, 0])).R;
  }

  private static Affine Local(JObject e) {
    double[,] r = Rotation(e);
    double[] o = Vec(e["rotationOrigin"]);
    double[] ro = new Affine(r, [0, 0, 0]).Apply(o[0], o[1], o[2]);
    return new Affine(r, [o[0] - ro[0], o[1] - ro[1], o[2] - ro[2]]);
  }

  private static void Collect(
    JObject e,
    Affine parent,
    string sub,
    bool inside,
    List<double[][]> boxes
  ) {
    Affine m = parent.Then(Local(e));
    inside |= (string?)e["name"] == sub;
    double[] from = Vec(e["from"]);
    double[] to = Vec(e["to"]);
    if (
      inside
      && Enumerable.Range(0, 3).All(i => Math.Abs(to[i] - from[i]) > 1e-6)
    ) {
      boxes.Add([
        .. new[] { from[0], to[0] }.SelectMany(x =>
          new[] { from[1], to[1] }.SelectMany(y =>
            new[] { from[2], to[2] }.Select(z => m.Apply(x, y, z))
          )
        ),
      ]);
    }
    var shift = new Affine(Identity3, from);
    foreach (
      JObject child in (e["children"] as JArray)?.OfType<JObject>() ?? []
    )
      Collect(child, m.Then(shift), sub, inside, boxes);
  }

  private static readonly double[,] Identity3 =
  {
    { 1, 0, 0 },
    { 0, 1, 0 },
    { 0, 0, 1 },
  };

  /// <summary>The roll surface's height from <paramref name="axisY"/> at mill-frame <paramref name="x"/>, the tallest of the
  /// roll's boxes spanning x, measured toward <paramref name="side"/> (+1 up, -1 down).</summary>
  private static double Radius(
    string group,
    string sub,
    double axisY,
    int side,
    double x
  ) {
    JObject g = Shape["elements"]!
      .OfType<JObject>()
      .First(e => (string?)e["name"] == group);
    var boxes = new List<double[][]>();
    Collect(g, Affine.Identity, sub, false, boxes);
    double? best = null;
    foreach (double[][] corners in boxes) {
      if (
        x < corners.Min(c => c[0]) - 1e-4
        || x > corners.Max(c => c[0]) + 1e-4
      )
        continue;
      double v = corners.Max(c => (c[1] - axisY) * side);
      best = best is { } b ? Math.Max(b, v) : v;
    }
    return best
      ?? throw new InvalidOperationException($"No {sub} box spans x {x}.");
  }

  private static float Bed(string family, float grooveX) =>
    MillPieceLayout
      .Place(
        new SegmentSpan(MillPieceLayout.RollLineZ, 2f),
        2f,
        grooveX,
        RollingMillLayout.PieceBedY(family, grooveX)
      )
      .GetValueOrDefault()
      .Y;

  public static IEnumerable<object[]> Passes() {
    foreach (
      (string family, string group, string down, string up) in new[]
      {
        ("flat", "RollersFlat", "FlatDown", "FlatUp"),
        ("grooved", "RollersGrooved", "GroovedDown", "GroovedUp"),
      }
    )
      for (int i = 0; i < RollingMillLayout.PassesFor(family).Length; i++)
        yield return [family, group, down, up, i];
  }

  // Fails when a pass's BottomRadius departs from the drawn bottom roll's groove bottom, or when PieceBedY ignores the pass
  // the groove is in.
  [Theory]
  [MemberData(nameof(Passes))]
  public void The_piece_lies_on_the_groove_bottom_and_the_gap_closes_on_its_top(
    string family,
    string group,
    string down,
    string up,
    int index
  ) {
    RollPass pass = RollingMillLayout.PassesFor(family)[index];
    float middle = (pass.X0 + pass.X1) / 2f;
    double bottom = Radius(
      group,
      down,
      RollingMillLayout.BottomRollAxisY,
      1,
      middle
    );
    double top = Radius(group, up, TopAxisY, -1, middle);
    float y = Bed(family, middle);

    Assert.Equal(8d + bottom, y, Tolerance);
    Assert.Equal(
      TopAxisY + (RollingMillLayout.WorkGap - RollingMillLayout.DrawnGap) - top,
      y + pass.Gap,
      Tolerance
    );
  }

  // Fails when the wide set's bed is not its barrel radius above the axis, or its top roll's lift is dropped from the gap.
  [Theory]
  [InlineData(2.0f)]
  [InlineData(0.5f)]
  public void The_wide_set_lies_on_its_barrel(float gap) {
    float y = Bed("flatwide", MillPieceLayout.BarrelCentreX);

    Assert.Equal(11f, y, Tolerance);
    Assert.Equal(
      TopAxisY + RollingMillLayout.TopRollLift(gap) - 3f,
      y + gap,
      Tolerance
    );
  }

  public static IEnumerable<object[]> BedPasses() {
    foreach (string family in new[] { "flat", "grooved" })
      foreach (RollPass pass in RollingMillLayout.PassesFor(family))
        yield return [family, (pass.X0 + pass.X1) / 2f];
    yield return ["flatwide", MillPieceLayout.BarrelCentreX];
  }

  // Fails when a rest bar of either apron stands above the bed the piece lies on in a pass, so the bar would meet the piece.
  [Theory]
  [MemberData(nameof(BedPasses))]
  public void The_rest_bars_stand_no_higher_than_the_bed_of_every_pass(
    string family,
    float grooveX
  ) {
    var boxes = new List<double[][]>();
    foreach (JObject e in Shape["elements"]!.OfType<JObject>())
      foreach (string sub in new[] { "N1", "N2", "N3", "S1", "S2", "S3" })
        Collect(e, Affine.Identity, $"RestBar{sub}", false, boxes);
    Assert.Equal(6, boxes.Count);
    double top = boxes.Max(corners => corners.Max(c => c[1]));

    Assert.True(
      top <= RollingMillLayout.PieceBedY(family, grooveX) + Tolerance,
      $"rest bar top {top} is above the {family} bed {RollingMillLayout.PieceBedY(family, grooveX)} at x {grooveX}"
    );
  }
}
