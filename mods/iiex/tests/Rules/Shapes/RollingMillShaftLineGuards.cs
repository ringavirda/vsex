using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Along each drive line of the rolling mill's runtime shape (named element by element, west to east) one
/// element ends where the next begins and both stand on one axis, so no finished shaft is drawn apart from its
/// neighbour.</summary>
public class RollingMillShaftLineGuards {
  private const double Tolerance = 0.01;

  private static readonly string[] LowerLine =
  [
    "CouplingWStub",
    "NeckDownW",
    "Shaft9Out",
    "Shaft9Bare",
    "Shaft9",
    "CoreDownW",
    "Shaft13",
    "NeckDown",
    "NeckDownBare",
    "SpindleDown",
    "Shaft03Seat",
    "Shaft03",
    "CouplingEStub",
  ];

  private static readonly string[] UpperLine =
  [
    "Shaft7Bare",
    "Shaft7",
    "CoreUpW",
    "Shaft5",
    "Shaft4",
    "SpindleBarUp",
    "PinionShaftUpOut",
    "PinionShaftUpSeat",
    "PinionShaftUp",
  ];

  /// <summary>World box of every faced element of <paramref name="shape"/>, keyed by element name, in voxels: x
  /// range, then y and z centre.</summary>
  public static Dictionary<
    string,
    (double X0, double X1, double Y, double Z)
  > Boxes(JObject shape) {
    var boxes = new Dictionary<string, (double, double, double, double)>();
    Walk(shape["elements"] as JArray, Identity(), boxes);
    return boxes;
  }

  /// <summary>One message per consecutive pair of <paramref name="line"/> whose axial gap or axis offset passes
  /// the tolerance, and one per name the shape does not hold.</summary>
  public static List<string> Findings(JObject shape, string[] line) {
    var boxes = Boxes(shape);
    var found = new List<string>();
    foreach (string name in line.Where(n => !boxes.ContainsKey(n))) {
      found.Add($"{name}: no such element");
    }
    string[] held = [.. line.Where(boxes.ContainsKey)];
    for (int i = 1; i < held.Length; i++) {
      var a = boxes[held[i - 1]];
      var b = boxes[held[i]];
      double gap = b.X0 - a.X1;
      double off = Math.Max(Math.Abs(a.Y - b.Y), Math.Abs(a.Z - b.Z));
      if (gap > Tolerance || off > Tolerance) {
        found.Add(
          $"{held[i - 1]} to {held[i]}: gap {gap:0.###}, offset {off:0.###}"
        );
      }
    }
    return found;
  }

  private static JObject Shape() =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "forming",
          "rollingmill.json"
        )
      )
    );

  // Fails when an element of the lower drive line (coupling, necks, roll shafts, spindle, standard) is shortened
  // or moved off the line so it no longer meets its neighbour.
  [Fact]
  public void The_lower_drive_line_is_continuous() {
    Premise.NotEmpty(Boxes(Shape()), "faced elements");
    Assert.Empty(Findings(Shape(), LowerLine));
  }

  // Fails when an element of the upper drive line (roll shafts, neck, spindle bar, pinion shaft) is shortened or
  // moved off the line so it no longer meets its neighbour.
  [Fact]
  public void The_upper_drive_line_is_continuous() {
    Premise.NotEmpty(Boxes(Shape()), "faced elements");
    Assert.Empty(Findings(Shape(), UpperLine));
  }

  // Fails when Findings passes a pair with an axial gap, or an axis offset, or one beneath a rotated parent, or
  // names a pair that overlaps or a name the shape lacks.
  [Fact]
  [PlantedDefect(typeof(RollingMillShaftLineGuards), nameof(Findings))]
  public void A_gap_or_an_offset_in_a_line_is_named() {
    var shape = JObject.Parse(
      """
      {"elements":[{"name":"Root","from":[10,0,0],"to":[10,0,0],"children":[
        {"name":"A","from":[0,0,0],"to":[4,2,2],"faces":{}},
        {"name":"B","from":[3.5,0,0],"to":[8,2,2],"faces":{}},
        {"name":"C","from":[8.5,0,0],"to":[12,2,2],"faces":{}},
        {"name":"D","from":[12,0.5,0],"to":[14,2.5,2],"faces":{}},
        {"name":"Turn","from":[0,0,0],"to":[0,0,0],"rotationOrigin":[0,0,0],"rotationY":90,"children":[
          {"name":"E","from":[0,0,-16],"to":[2,2,-14],"faces":{}},
          {"name":"F","from":[0,0,-14],"to":[2,2,-12],"faces":{}}]}]}]}
      """
    );

    Assert.Equal(
      [
        "Ghost: no such element",
        "B to C: gap 0.5, offset 0",
        "C to D: gap 0, offset 0.5",
      ],
      Findings(shape, ["A", "B", "Ghost", "C", "D"])
    );
    Assert.Empty(Findings(shape, ["E", "F"]));
  }

  private static double[][] Identity() =>
    [
      [1, 0, 0, 0],
      [0, 1, 0, 0],
      [0, 0, 1, 0],
    ];

  private static double[][] Compose(double[][] p, double[][] c) {
    var m = new double[3][];
    for (int i = 0; i < 3; i++) {
      m[i] = new double[4];
      for (int j = 0; j < 4; j++) {
        for (int k = 0; k < 3; k++) {
          m[i][j] += p[i][k] * c[k][j];
        }
        if (j == 3) {
          m[i][j] += p[i][3];
        }
      }
    }
    return m;
  }

  private static double[] Vec(JToken? t, double d = 0) =>
    t is JArray a ? [.. a.Select(v => (double)v)] : [d, d, d];

  private static double[][] Local(JObject e) {
    double[] from = Vec(e["from"]);
    double[] org = Vec(e["rotationOrigin"]);
    double rx = Math.PI / 180 * ((double?)e["rotationX"] ?? 0);
    double ry = Math.PI / 180 * ((double?)e["rotationY"] ?? 0);
    double rz = Math.PI / 180 * ((double?)e["rotationZ"] ?? 0);
    double sx = Math.Sin(rx),
      cx = Math.Cos(rx);
    double sy = Math.Sin(ry),
      cy = Math.Cos(ry);
    double sz = Math.Sin(rz),
      cz = Math.Cos(rz);
    double[][] r =
    [
      [cy * cz, -cy * sz, sy],
      [sx * sy * cz + cx * sz, cx * cz - sx * sy * sz, -sx * cy],
      [-cx * sy * cz + sx * sz, sx * cz + cx * sy * sz, cx * cy],
    ];
    var m = new double[3][];
    for (int i = 0; i < 3; i++) {
      double shift = 0;
      for (int k = 0; k < 3; k++) {
        shift += r[i][k] * (from[k] - org[k]);
      }
      m[i] = [r[i][0], r[i][1], r[i][2], org[i] + shift];
    }
    return m;
  }

  private static void Walk(
    JArray? elements,
    double[][] parent,
    Dictionary<string, (double, double, double, double)> boxes
  ) {
    foreach (JObject e in elements?.OfType<JObject>() ?? []) {
      double[][] m = Compose(parent, Local(e));
      if (e["faces"] != null && e["from"] != null && e["to"] != null) {
        double[] size = Vec(e["to"])
          .Zip(Vec(e["from"]), (t, f) => t - f)
          .ToArray();
        var xs = new List<double>();
        var ys = new List<double>();
        var zs = new List<double>();
        for (int c = 0; c < 8; c++) {
          double[] p =
          [
            (c & 1) * size[0],
            (c >> 1 & 1) * size[1],
            (c >> 2 & 1) * size[2],
          ];
          xs.Add(m[0][0] * p[0] + m[0][1] * p[1] + m[0][2] * p[2] + m[0][3]);
          ys.Add(m[1][0] * p[0] + m[1][1] * p[1] + m[1][2] * p[2] + m[1][3]);
          zs.Add(m[2][0] * p[0] + m[2][1] * p[1] + m[2][2] * p[2] + m[2][3]);
        }
        boxes[(string)e["name"]!] = (
          xs.Min(),
          xs.Max(),
          (ys.Min() + ys.Max()) / 2,
          (zs.Min() + zs.Max()) / 2
        );
      }
      Walk(e["children"] as JArray, m, boxes);
    }
  }
}
