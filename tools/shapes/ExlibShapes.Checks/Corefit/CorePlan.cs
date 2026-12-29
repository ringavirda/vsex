using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Shapes.Core;

namespace ExpandedLib.Shapes.Checks;

/// <summary>
/// A core split for its box: the plan on its longest and middle axes cut at every leaf face, and for each cell the
/// extent of the leaves over it on the thinnest axis, whose middle is the parting plane.
/// </summary>
internal sealed class CorePlan {
  private const double Eps = 1e-9;

  private readonly (double Lo, double Hi, bool Gap)?[,] extents;

  /// <summary>The bounds of every leaf.</summary>
  public Box Bounds { get; }

  /// <summary>The axes of the longest, the middle and the thinnest side of <see cref="Bounds"/>, ties going to
  /// the lower axis.</summary>
  public int Long { get; }

  /// <inheritdoc cref="Long" />
  public int Mid { get; }

  /// <inheritdoc cref="Long" />
  public int Thin { get; }

  /// <summary>The middle of the bounds on <see cref="Thin"/>.</summary>
  public double Parting { get; }

  /// <summary>The cuts of the plan on <see cref="Long"/>, ascending, the bounds included.</summary>
  public double[] LongCuts { get; }

  /// <summary>The cuts of the plan on <see cref="Mid"/>, ascending, the bounds included.</summary>
  public double[] MidCuts { get; }

  private CorePlan(
    Box bounds,
    int[] axes,
    double[] longCuts,
    double[] midCuts,
    (double, double, bool)?[,] extents
  ) {
    Bounds = bounds;
    (Long, Mid, Thin) = (axes[0], axes[1], axes[2]);
    Parting = (bounds.Lo[Thin] + bounds.Hi[Thin]) / 2;
    LongCuts = longCuts;
    MidCuts = midCuts;
    this.extents = extents;
  }

  /// <summary>The plan of <paramref name="leaves"/>, which must not be empty.</summary>
  public static CorePlan Of(IReadOnlyList<Box> leaves) {
    var bounds = new Box(
      new Vec3(
        leaves.Min(b => b.Lo.X),
        leaves.Min(b => b.Lo.Y),
        leaves.Min(b => b.Lo.Z)
      ),
      new Vec3(
        leaves.Max(b => b.Hi.X),
        leaves.Max(b => b.Hi.Y),
        leaves.Max(b => b.Hi.Z)
      )
    );
    int[] axes =
    [
      .. Enumerable
        .Range(0, 3)
        .OrderByDescending(k => bounds.Hi[k] - bounds.Lo[k]),
    ];
    double[] ls = Cuts(bounds, axes[0], leaves),
      ms = Cuts(bounds, axes[1], leaves);
    var extents = new (double, double, bool)?[ls.Length - 1, ms.Length - 1];
    for (int i = 0; i + 1 < ls.Length; i++)
      for (int j = 0; j + 1 < ms.Length; j++) {
        List<(double Lo, double Hi)> over =
        [
          .. leaves
          .Where(b =>
            b.Lo[axes[0]] < ls[i + 1] - Eps
            && b.Hi[axes[0]] > ls[i] + Eps
            && b.Lo[axes[1]] < ms[j + 1] - Eps
            && b.Hi[axes[1]] > ms[j] + Eps
          )
          .Select(b => (b.Lo[axes[2]], b.Hi[axes[2]]))
          .OrderBy(t => t.Item1),
      ];
        if (over.Count == 0)
          continue;
        double reach = over[0].Hi;
        bool gap = false;
        foreach ((double lo, double hi) in over) {
          gap |= lo > reach + Eps;
          reach = Math.Max(reach, hi);
        }
        extents[i, j] = (over[0].Lo, reach, gap);
      }
    return new CorePlan(bounds, axes, ls, ms, extents);
  }

  /// <summary>Whether a leaf stands over the cell (<paramref name="i" />, <paramref name="j" />).</summary>
  public bool Covered(int i, int j) => extents[i, j] != null;

  /// <summary>Whether the extent of the cell is whole and reaches the parting plane, so two trays can ram it.</summary>
  public bool Rammable(int i, int j) =>
    extents[i, j] is not { } e
    || (!e.Gap && e.Lo <= Parting + Eps && e.Hi >= Parting - Eps);

  /// <summary>How far the core reaches from the parting plane over the cell, below it or above it; 0 where no leaf
  /// stands over the cell or the core does not reach that side.</summary>
  public double Depth(int i, int j, bool high) =>
    extents[i, j] is not { } e
      ? 0
      : Math.Max(0, high ? e.Hi - Parting : Parting - e.Lo);

  private static double[] Cuts(Box bounds, int k, IReadOnlyList<Box> leaves) =>
    [
      .. leaves
        .SelectMany(b => new[] { b.Lo[k], b.Hi[k] })
        .Append(bounds.Lo[k])
        .Append(bounds.Hi[k])
        .Order()
        .Aggregate(
          new List<double>(),
          (kept, v) =>
          {
            if (kept.Count == 0 || v - kept[^1] > Eps)
              kept.Add(v);
            return kept;
          }
        ),
    ];
}
