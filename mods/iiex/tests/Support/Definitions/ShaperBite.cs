using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Motion;
using ExpandedLib.Testing;
using Newtonsoft.Json;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>How deep the shaper's cutter stands in a job's piece at the start of the job's clip, voxels.</summary>
internal static class ShaperBite {
  internal const float Least = 0.1f;
  internal const float Most = 0.5f;

  // Voxels over the tip within which metal is what a keyseating bar cuts, not the far side of its bore.
  private const float Bore = 1f;

  /// <summary>The metal over the tool's lowest edge, a depth for each surface it passes under as the ram goes out;
  /// below 0 where the edge passes over the metal, empty where it meets none.</summary>
  /// <param name="job">A job of the shaper whose <c>show</c> names a clip.</param>
  /// <param name="seat">The seat the piece is held in.</param>
  /// <param name="pieceFile">The shape file of the piece.</param>
  internal static float[] Depths(Job job, MachineAnchor seat, string pieceFile) {
    bool bar = job.Show.Tooling?.Any(t => t.Tool == "KeyBar") == true;
    float[] mount = MachineAnchors.Compose(seat, new Vec3f());
    Vector3 Seated(Vector3 c) {
      float[] at = Mat4f.MulWithVec4(
        mount,
        [c.X / 16f, c.Y / 16f, c.Z / 16f, 1f]
      );
      return new Vector3(at[0], at[1], at[2]) * 16f;
    }
    Vector3 origin = Seated(Vector3.Zero);
    Vector3 x = Seated(Vector3.UnitX) - origin;
    Vector3 y = Seated(Vector3.UnitY) - origin;
    Vector3 z = Seated(Vector3.UnitZ) - origin;
    var seated = new Matrix4x4(
      x.X,
      x.Y,
      x.Z,
      0f,
      y.X,
      y.Y,
      y.Z,
      0f,
      z.X,
      z.Y,
      z.Z,
      0f,
      origin.X,
      origin.Y,
      origin.Z,
      1f
    );
    List<(Vector3, Matrix4x4)> piece =
    [
      .. Boxes(Read(pieceFile))
        .Select(b =>
        {
          Assert.True(Matrix4x4.Invert(b.Rest * seated, out Matrix4x4 into));
          return (b.Size, into);
        }),
    ];

    return
    [
      .. Pass(job, bar)
        .SelectMany(tip =>
          Tops(piece, tip)
            .Where(top => !bar || top < tip.Y + Bore)
            .Select(top => top - tip.Y)
        ),
    ];
  }

  private static Shape Read(string path) {
    Shape shape = JsonConvert.DeserializeObject<Shape>(File.ReadAllText(path))!;
    shape.ResolveReferences(null, path);
    return shape;
  }

  // Rest takes a point from the box's own corner to its place in the shape, voxels.
  private sealed record Box(Vector3 Size, Matrix4x4 Rest);

  // The drawn boxes of a shape, or of the one group named.
  private static List<Box> Boxes(Shape shape, string? group = null) {
    var found = new List<Box>();
    Walk(shape.Elements, Matrix4x4.Identity, group is null);
    return found;

    void Walk(ShapeElement[]? elements, Matrix4x4 parent, bool taken) {
      foreach (ShapeElement e in elements ?? []) {
        Vector3 from = V(e.From);
        Vector3 origin = V(e.RotationOrigin);
        Matrix4x4 own =
          Matrix4x4.CreateTranslation(from - origin)
          * Matrix4x4.CreateRotationZ((float)e.RotationZ * GameMath.DEG2RAD)
          * Matrix4x4.CreateRotationY((float)e.RotationY * GameMath.DEG2RAD)
          * Matrix4x4.CreateRotationX((float)e.RotationX * GameMath.DEG2RAD)
          * Matrix4x4.CreateTranslation(origin)
          * parent;
        Vector3 size = V(e.To) - from;
        bool named = taken || e.Name == group;
        if (named && e.HasFaces() && size.X > 0 && size.Y > 0 && size.Z > 0)
          found.Add(new Box(size, own));
        Walk(e.Children, own, named);
      }
    }

    static Vector3 V(double[]? a) =>
      a is null ? Vector3.Zero : new((float)a[0], (float)a[1], (float)a[2]);
  }

  private static IEnumerable<Vector3> Corners(Box box) =>
    Enumerable
      .Range(0, 8)
      .Select(i =>
        Vector3.Transform(
          box.Size * new Vector3(i & 1, (i >> 1) & 1, (i >> 2) & 1),
          box.Rest
        )
      );

  // Where the tool's lowest edge passes at the start of the job's clip: a point a frame of the stroke going out.
  private static List<Vector3> Pass(Job job, bool bar) {
    Shape shaper = Read(
      Path.Combine(RepoPaths.Assets("iiex"), "shapes/forming/shaper.json")
    );
    string tool = bar ? "KeyBar" : "CutterNose";
    ShapeMotion motion = ShapeMotion.From(shaper);
    string stroke = job.Show.Stroke ?? "cycle";
    Vector3[] corners = [.. Boxes(shaper, tool).SelectMany(Corners)];
    float low = corners.Min(c => c.Y);
    Vector3[] edge = [.. corners.Where(c => c.Y < low + 0.01f)];
    Vector3 tip = edge.Aggregate(Vector3.Add) / edge.Length;
    return
    [
      .. Enumerable
        .Range(
          0,
          shaper.Animations.Single(a => a.Code == stroke).QuantityFrames / 2
        )
        .Select(frame =>
          Vector3.Transform(
            tip,
            motion.Pose(
              new MotionState([
                new MotionClip(stroke, frame),
                new MotionClip(job.Show.Clip!, 0f),
              ]),
              tool
            )
          )
        ),
    ];
  }

  // The heights at which a plumb line through a point leaves the metal upwards.
  private static IEnumerable<float> Tops(
    List<(Vector3 Size, Matrix4x4 Into)> boxes,
    Vector3 point
  ) {
    var spans = new List<(float Low, float High)>();
    foreach (var (size, into) in boxes) {
      Vector3 at = Vector3.Transform(point with { Y = 0f }, into);
      Vector3 way = Vector3.TransformNormal(Vector3.UnitY, into);
      float low = float.MinValue;
      float high = float.MaxValue;
      for (int i = 0; i < 3; i++) {
        if (MathF.Abs(way[i]) < 1e-6f) {
          if (at[i] < 0f || at[i] > size[i])
            high = float.MinValue;
          continue;
        }
        float a = -at[i] / way[i];
        float b = (size[i] - at[i]) / way[i];
        low = MathF.Max(low, MathF.Min(a, b));
        high = MathF.Min(high, MathF.Max(a, b));
      }
      if (high > low)
        spans.Add((low, high));
    }
    return spans
      .Select(s => s.High)
      .Where(h => !spans.Any(s => s.Low < h + 0.01f && s.High > h + 0.01f));
  }
}
