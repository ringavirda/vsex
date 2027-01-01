using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Testing;

/// <summary>The separate pieces of a drawn shape.</summary>
internal static class ViewKit {
  // In voxels: the widest gap at which two boxes still touch, and the widest difference between two alike edges.
  private const double Slack = 0.05;

  /// <summary>Whether a shape is a kit: several pieces that do not touch, at least one of them with no like piece
  /// among the others. Pieces are alike when their boxes have the same edge lengths, however they are turned, so a
  /// pile or a set of one ware is no kit.</summary>
  /// <param name="box">The box of a collectible.</param>
  /// <param name="coreBox">Whether the shape is a core box, which is a kit whenever it has two or more pieces,
  /// alike or not.</param>
  internal static bool IsKit(CollectibleViews.ViewBox box, bool coreBox = false) {
    List<double[][]> pieces = [.. Pieces(box).Select(Sizes)];
    return pieces.Count > 1
      && (
        coreBox || pieces.Any(p => pieces.Count(other => Alike(p, other)) == 1)
      );
  }

  /// <summary>The drawn elements of a box, split into the pieces that touch: two elements within 0.05 voxel of one
  /// another, turned ones included, are of one piece, and so is every element either of them touches.</summary>
  /// <param name="box">The box of a collectible.</param>
  /// <returns>One list of element corners a piece.</returns>
  internal static IReadOnlyList<IReadOnlyList<Vec3d[]>> Pieces(
    CollectibleViews.ViewBox box
  ) {
    var pieces = new List<List<Vec3d[]>>();
    foreach (Vec3d[] element in box.Drawn) {
      List<List<Vec3d[]>> joined =
      [
        .. pieces.Where(p => p.Any(other => Touching(element, other))),
      ];
      List<Vec3d[]> piece = [element, .. joined.SelectMany(p => p)];
      pieces.RemoveAll(joined.Contains);
      pieces.Add(piece);
    }
    return pieces;
  }

  // The edge lengths of each element, each triple and the list sorted.
  private static double[][] Sizes(IReadOnlyList<Vec3d[]> piece) =>
    [
      .. piece
        .Select(c => Edges(c).Select(e => e.Length()).Order().ToArray())
        .OrderBy(e => Math.Round(e[0], 1))
        .ThenBy(e => Math.Round(e[1], 1))
        .ThenBy(e => Math.Round(e[2], 1)),
    ];

  private static bool Alike(double[][] a, double[][] b) =>
    a.Length == b.Length
    && a.Zip(b)
      .All(pair =>
        pair.First.Zip(pair.Second)
          .All(e => Math.Abs(e.First - e.Second) <= Slack)
      );

  // Separating axes: the three edges of each box and their nine cross products.
  private static bool Touching(Vec3d[] a, Vec3d[] b) {
    Vec3d[] ea = Edges(a),
      eb = Edges(b);
    return ea.Concat(eb)
      .Concat(ea.SelectMany(u => eb.Select(v => Cross(u, v))))
      .Where(axis => axis.Length() > 1e-6)
      .All(axis => Gap(a, b, axis) <= Slack * axis.Length());
  }

  private static Vec3d[] Edges(Vec3d[] c) =>
    [c[1] - c[0], c[2] - c[0], c[4] - c[0]];

  private static Vec3d Cross(Vec3d a, Vec3d b) =>
    new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

  private static double Gap(Vec3d[] a, Vec3d[] b, Vec3d axis) {
    double[] pa = [.. a.Select(p => Dot(p, axis))],
      pb = [.. b.Select(p => Dot(p, axis))];
    return Math.Max(pa.Min() - pb.Max(), pb.Min() - pa.Max());
  }

  private static double Dot(Vec3d a, Vec3d b) =>
    a.X * b.X + a.Y * b.Y + a.Z * b.Z;
}
