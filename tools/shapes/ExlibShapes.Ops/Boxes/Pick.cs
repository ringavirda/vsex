using System;
using System.Collections.Generic;
using System.Linq;

namespace ExpandedLib.Shapes.Ops.Boxes;

/// <summary>The box a ray hits first.</summary>
/// <param name="Uid">The nearest box's uid; null when the ray hits none.</param>
/// <param name="Distance">The ray parameter of the hit, in the units of the direction; 0 when none.</param>
/// <param name="Tie">The uids of other boxes hit at the same distance, in compose order; empty when none.</param>
public sealed record PickResult(
  string? Uid,
  double Distance,
  IReadOnlyList<string> Tie
);

/// <summary>Finds the box under a ray across all cells.</summary>
public static class Pick {
  private const double TieEpsilon = 1e-9;

  /// <summary>The nearest box a ray hits. Per cell the boxes are tried in compose order: the door leaves the door's
  /// state shows, control boxes of controls not Hidden, then the other boxes; a Particle box, a door's opening and the
  /// leaves of a door set in a door that is not shut are not tried. Ties go to the earlier box.</summary>
  /// <param name="doc">The document.</param>
  /// <param name="state">The state of each control.</param>
  /// <param name="origin">The ray origin in blocks, structure space: the principal cell's min corner is 0,0,0.</param>
  /// <param name="direction">The ray direction; need not be unit, not zero.</param>
  /// <param name="stage">The stages built, as for <see cref="Compose.Of"/>.</param>
  public static PickResult At(
    BoxDoc doc,
    Func<string, ControlState> state,
    double[] origin,
    double[] direction,
    Built? stage = null
  ) {
    var hits = new List<(string Uid, double T)>();
    IReadOnlyDictionary<string, string> within = Compose.Within(doc);
    foreach (
      Cell cell in doc.Cells.Select(c =>
        Compose.AtStage(c, stage ?? int.MaxValue)
      )
    )
      foreach (DocBox b in Candidates(cell, state, within))
        if (Hit(cell, b, origin, direction) is { } t)
          hits.Add((b.Uid, t));
    if (hits.Count == 0)
      return new PickResult(null, 0, []);
    double best = hits.Min(h => h.T);
    List<string> near =
    [
      .. hits.Where(h => h.T - best <= TieEpsilon).Select(h => h.Uid),
    ];
    return new PickResult(near[0], best, near[1..]);
  }

  private static IEnumerable<DocBox> Candidates(
    Cell cell,
    Func<string, ControlState> state,
    IReadOnlyDictionary<string, string> within
  ) {
    foreach (
      DocBox b in cell.Boxes.Where(b =>
        b.Kind == BoxKind.Door && b.Leaf != "opening"
      )
    ) {
      ControlState s = state(b.Control!);
      if (
        within.GetValueOrDefault(b.Control!) is { } outer
        && state(outer) != ControlState.Shown
      )
        continue;
      if (
        s != ControlState.Hidden
        && b.Leaf == (s == ControlState.Open ? "open" : "shut")
      )
        yield return b;
    }
    foreach (DocBox b in cell.Boxes.Where(Compose.IsControl))
      if (state(b.Control!) != ControlState.Hidden)
        yield return b;
    foreach (
      DocBox b in cell.Boxes.Where(b =>
        b.Kind is BoxKind.Body or BoxKind.Selection or BoxKind.Collision
      )
    )
      if (!Compose.IsControl(b))
        yield return b;
  }

  private static double? Hit(Cell cell, DocBox b, double[] o, double[] d) {
    double near = 0;
    double far = double.PositiveInfinity;
    int[] at = [cell.X, cell.Y, cell.Z];
    for (int i = 0; i < 3; i++) {
      double lo = at[i] + b.Box[i] / 16;
      double hi = at[i] + b.Box[i + 3] / 16;
      if (Math.Abs(d[i]) < 1e-12) {
        if (o[i] < lo || o[i] > hi)
          return null;
        continue;
      }
      double t1 = (lo - o[i]) / d[i];
      double t2 = (hi - o[i]) / d[i];
      near = Math.Max(near, Math.Min(t1, t2));
      far = Math.Min(far, Math.Max(t1, t2));
    }
    return near <= far ? near : null;
  }
}
