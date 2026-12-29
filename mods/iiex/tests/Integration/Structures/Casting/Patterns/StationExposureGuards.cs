using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Casting.Patterns;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every pattern station declares the surface over volume of the casting its output item or block draws.</summary>
[Collection(ItemViewsCollection.Name)]
public class StationExposureGuards : IDisposable {
  public void Dispose() => ItemViewsCollection.Reseed();

  // Voxels between the sample lines across a turned box; a straight box is cut at its own faces.
  private const double Step = 0.25;

  private static readonly System.Reflection.Assembly Iiex =
    typeof(PatternItemDefinitions).Assembly;

  [Fact]
  // Fails when a station's exposure is read from its cavity boxes, or any station's value leaves 5% of its output's drawn surface over volume.
  public void Every_station_exposure_is_the_surface_over_volume_of_its_drawn_output() =>
    Check(
      PatternItemDefinitions.PatternTypes.SelectMany(type =>
        MoldsOf(type).Select(spec => ($"{type} at {spec.Station}", spec))
      )
    );

  [Fact]
  // Fails when a casting job's exposure leaves 5% of its output's drawn surface over volume, on either side.
  public void Every_job_exposure_is_the_surface_over_volume_of_its_drawn_output() {
    using var world = new TestWorld();
    world.LoadAsGame([RepoPaths.Mod("iiex")]);
    Check(
      Premise.NotEmpty(
        CastingDump
          .Jobs(world, "iiex")
          .SelectMany(j =>
            j.Spec.Right is { } right
              ? new[] { (j.Job.Id, j.Spec), ($"{j.Job.Id} right", right) }
              : [(j.Job.Id, j.Spec)]
          ),
        "casting jobs"
      )
    );
  }

  private static void Check(IEnumerable<(string Where, MoldSpec Spec)> specs) {
    var wrong = new List<string>();
    var drawn = new Dictionary<string, double>();

    foreach ((string where, MoldSpec spec) in specs) {
      string? shape = ShapeBaseOf(spec.Output.Code);
      if (shape is null) {
        wrong.Add($"{where}: {spec.Output.Code} draws no shape");
        continue;
      }

      if (!drawn.TryGetValue(shape, out double measured))
        drawn[shape] = measured = SurfaceOverVolume(
          (JArray)
            JObject.Parse(
              System.IO.File.ReadAllText(MegablockFrames.ShapeFile(shape))
            )["elements"]!
        );

      if (Math.Abs(spec.Exposure - measured) > 0.05 * measured)
        wrong.Add(
          $"{where}: declares {spec.Exposure}, {shape} draws {measured:0.###}"
        );
    }

    Assert.True(
      wrong.Count == 0,
      "station exposures leave their drawings:\n  " + string.Join("\n  ", wrong)
    );
  }

  [Fact]
  // Fails when a shared face is counted as surface, or an element's rotation is read as none.
  public void The_measure_counts_the_union_surface_of_posed_boxes() {
    JArray bar = JArray.Parse(
      """
      [{"name":"a","from":[0,0,0],"to":[2,2,2]},
       {"name":"b","from":[2,0,0],"to":[10,2,2]}]
      """
    );
    JArray bent = JArray.Parse(
      """
      [{"name":"a","from":[0,0,0],"to":[2,2,2]},
       {"name":"b","from":[2,0,0],"to":[10,2,2],"rotationOrigin":[2,0,0],"rotationY":90}]
      """
    );

    Assert.Equal(2.2, SurfaceOverVolume(bar), 3);
    Assert.Equal(2.4, SurfaceOverVolume(bent), 3);
  }

  [Fact]
  // Fails when a straight box's faces are moved to a raster's lines: 0.7 thick is surfaces 0.7 apart, 2 / 0.7 + 2 / 8 + 2 / 8.
  public void The_measure_keeps_a_straight_faces_place() {
    JArray plate = JArray.Parse(
      """[{"name":"a","from":[0,0.1,0],"to":[8,0.8,8]}]"""
    );

    Assert.Equal(3.357, SurfaceOverVolume(plate), 3);
  }

  private static double SurfaceOverVolume(JArray elements) {
    var boxes = new List<Box>();
    foreach (JToken el in elements)
      Collect(el, Affine.Identity, boxes);

    double[][] lines = [.. Enumerable.Range(0, 3).Select(a => Lines(boxes, a))];
    double[][] mid =
    [
      .. lines.Select(l => l.Zip(l.Skip(1), (p, q) => (p + q) / 2).ToArray()),
    ];
    double[][] wide =
    [
      .. lines.Select(l => l.Zip(l.Skip(1), (p, q) => q - p).ToArray()),
    ];
    var occ = new bool[mid[0].Length, mid[1].Length, mid[2].Length];

    foreach (Box b in boxes) {
      var from = new int[3];
      var to = new int[3];
      for (int a = 0; a < 3; a++) {
        from[a] = First(mid[a], b.Lo[a]);
        to[a] = First(mid[a], b.Hi[a]);
      }
      for (int x = from[0]; x < to[0]; x++)
        for (int y = from[1]; y < to[1]; y++)
          for (int z = from[2]; z < to[2]; z++)
            if (b.Straight || b.Holds([mid[0][x], mid[1][y], mid[2][z]]))
              occ[x, y, z] = true;
    }

    double volume = 0;
    double area = 0;
    for (int x = 0; x <= mid[0].Length; x++)
      for (int y = 0; y <= mid[1].Length; y++)
        for (int z = 0; z <= mid[2].Length; z++) {
          bool here = At(occ, x, y, z);
          double dx = x < mid[0].Length ? wide[0][x] : 0;
          double dy = y < mid[1].Length ? wide[1][y] : 0;
          double dz = z < mid[2].Length ? wide[2][z] : 0;
          volume += here ? dx * dy * dz : 0;
          area += here != At(occ, x - 1, y, z) ? dy * dz : 0;
          area += here != At(occ, x, y - 1, z) ? dx * dz : 0;
          area += here != At(occ, x, y, z - 1) ? dx * dy : 0;
        }

    return area / volume;
  }

  // Both faces of every box along the axis, and every Step across the turned ones.
  private static double[] Lines(List<Box> boxes, int axis) {
    var at = new SortedSet<double>();
    foreach (Box b in boxes) {
      at.Add(Math.Round(b.Lo[axis], 4));
      at.Add(Math.Round(b.Hi[axis], 4));
      if (b.Straight)
        continue;
      for (
        double v = Math.Ceiling(b.Lo[axis] / Step) * Step;
        v < b.Hi[axis];
        v += Step
      )
        at.Add(v);
    }
    return [.. at];
  }

  private static int First(double[] mid, double from) {
    int i = Array.BinarySearch(mid, from);
    return i < 0 ? ~i : i;
  }

  private static bool At(bool[,,] occ, int x, int y, int z) =>
    x >= 0
    && y >= 0
    && z >= 0
    && x < occ.GetLength(0)
    && y < occ.GetLength(1)
    && z < occ.GetLength(2)
    && occ[x, y, z];

  private static void Collect(JToken el, Affine parent, List<Box> boxes) {
    double[] from = Vec(el["from"], [0, 0, 0]);
    double[] to = Vec(el["to"], [0, 0, 0]);
    Affine pose = parent.Then(
      Affine.Of(
        Vec(el["rotationOrigin"], from),
        from,
        (double?)el["rotationX"] ?? 0,
        (double?)el["rotationY"] ?? 0,
        (double?)el["rotationZ"] ?? 0
      )
    );
    double[] size = [to[0] - from[0], to[1] - from[1], to[2] - from[2]];
    if (size.All(s => s > 1e-6))
      boxes.Add(new Box(size, pose));
    foreach (JToken child in el["children"] ?? new JArray())
      Collect(child, pose, boxes);
  }

  private static double[] Vec(JToken? token, double[] fallback) =>
    token is JArray a ? [.. a.Select(v => (double)v)] : fallback;

  private sealed class Box {
    public double[] Size { get; }
    public Affine Pose { get; }
    public double[] Lo { get; } =
    [double.MaxValue, double.MaxValue, double.MaxValue];
    public double[] Hi { get; } =
    [double.MinValue, double.MinValue, double.MinValue];
    public bool Straight { get; }

    public Box(double[] size, Affine pose) {
      Size = size;
      Pose = pose;
      Straight = pose.Straight;
      for (int c = 0; c < 8; c++) {
        double[] p = pose.Apply([
          (c & 4) != 0 ? size[0] : 0,
          (c & 2) != 0 ? size[1] : 0,
          (c & 1) != 0 ? size[2] : 0,
        ]);
        for (int a = 0; a < 3; a++) {
          Lo[a] = Math.Min(Lo[a], p[a]);
          Hi[a] = Math.Max(Hi[a], p[a]);
        }
      }
    }

    public bool Holds(double[] at) =>
      Pose.Inverse(at)
        .Zip(Size)
        .All(v => v.First >= -1e-9 && v.First <= v.Second + 1e-9);
  }

  /// <summary>A rotation then translation, as the game poses a shape element at rest: T(origin) Rx Ry Rz T(from - origin).</summary>
  private sealed class Affine {
    private readonly double[] r;
    private readonly double[] t;

    private Affine(double[] r, double[] t) {
      this.r = r;
      this.t = t;
    }

    public static readonly Affine Identity = new(
      [1, 0, 0, 0, 1, 0, 0, 0, 1],
      [0, 0, 0]
    );

    public static Affine Of(
      double[] origin,
      double[] from,
      double rx,
      double ry,
      double rz
    ) {
      double sx = Math.Sin(rx * Math.PI / 180),
        cx = Math.Cos(rx * Math.PI / 180);
      double sy = Math.Sin(ry * Math.PI / 180),
        cy = Math.Cos(ry * Math.PI / 180);
      double sz = Math.Sin(rz * Math.PI / 180),
        cz = Math.Cos(rz * Math.PI / 180);
      double[] r =
      [
        cy * cz,
        -cy * sz,
        sy,
        sx * sy * cz + cx * sz,
        cx * cz - sx * sy * sz,
        -sx * cy,
        -cx * sy * cz + sx * sz,
        sx * cz + cx * sy * sz,
        cx * cy,
      ];
      var shift = new[]
      {
        from[0] - origin[0],
        from[1] - origin[1],
        from[2] - origin[2],
      };
      double[] rs = new Affine(r, [0, 0, 0]).Apply(shift);
      return new Affine(
        r,
        [origin[0] + rs[0], origin[1] + rs[1], origin[2] + rs[2]]
      );
    }

    // Whether the rotation takes every axis to an axis.
    public bool Straight =>
      r.All(v => Math.Abs(v) < 1e-9 || Math.Abs(v) > 1 - 1e-9);

    public Affine Then(Affine child) {
      var rr = new double[9];
      for (int i = 0; i < 3; i++)
        for (int j = 0; j < 3; j++)
          for (int k = 0; k < 3; k++)
            rr[i * 3 + j] += r[i * 3 + k] * child.r[k * 3 + j];
      double[] ct = Apply(child.t);
      return new Affine(rr, ct);
    }

    public double[] Apply(double[] p) {
      var o = new double[3];
      for (int i = 0; i < 3; i++)
        o[i] =
          r[i * 3] * p[0] + r[i * 3 + 1] * p[1] + r[i * 3 + 2] * p[2] + t[i];
      return o;
    }

    public double[] Inverse(double[] p) {
      double d0 = p[0] - t[0],
        d1 = p[1] - t[1],
        d2 = p[2] - t[2];
      var o = new double[3];
      for (int j = 0; j < 3; j++)
        o[j] = r[j] * d0 + r[3 + j] * d1 + r[6 + j] * d2;
      return o;
    }
  }

  private static string? ShapeBaseOf(AssetLocation code) {
    string stem = "";
    JObject? json = null;
    foreach (IExDef def in DefinitionGoldens.Collect("iiex", Iiex)) {
      (string defCode, string domain, JToken body) = def switch {
        ExItemDef i => (i.Code, i.Domain, i.ToJson()),
        ExBlockDef b => (b.Code, b.Domain, b.ToJson()),
        _ => ("", "", new JObject()),
      };
      if (body is not JObject o || defCode.Length <= stem.Length)
        continue;
      if (
        domain == code.Domain
        && (code.Path == defCode || code.Path.StartsWith(defCode + "-"))
      ) {
        stem = defCode;
        json = o;
      }
    }
    if (json is null)
      return null;

    JToken? byType = json.Properties()
      .FirstOrDefault(p =>
        p.Name.Equals("shapeByType", StringComparison.OrdinalIgnoreCase)
      )
      ?.Value;
    JToken? shape = null;
    if (byType is JObject map)
      foreach (KeyValuePair<string, JToken?> pair in map)
        if (WildcardUtil.Match(new AssetLocation(code.Domain, pair.Key), code)) {
          shape = pair.Value;
          break;
        }
    shape ??= json["shape"];
    return shape is JObject sh ? (string?)sh["base"] : (string?)shape;
  }

  private static IReadOnlyList<MoldSpec> MoldsOf(string type) =>
    CastingJobSpecs.Of(type);
}
