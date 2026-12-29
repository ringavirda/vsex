using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Shapes.Core;
using Newtonsoft.Json.Linq;

namespace ExpandedLib.Shapes.Checks;

public sealed partial class Corefit {
  private static Box AlignedBox(
    Mat4d world,
    Vec3 size,
    string path,
    string gate
  ) =>
    Lattice.IsAligned(world)
      ? WorldBox.Of(world, size)
      : throw new CheckUsageException(
        $"{path}: {gate} needs a core box on the axes"
      );

  private static int CoreboxRules(
    CheckInput input,
    JObject slot,
    List<string> lines
  ) {
    Shape box = input.Shape!;
    Shape core = input.Cores is { Count: > 0 } c
      ? c[0]
      : throw new CheckUsageException(
        "corefit reads the box's core in Cores, none given"
      );
    string[] trays =
    [
      .. (slot["trays"] as JArray ?? []).Select(t => (string?)t ?? ""),
    ];
    if (trays.Length == 0)
      throw new CheckUsageException("corefit: corebox.trays is empty");
    var coreFrames = new Frames(core);
    CorePlan plan = CorePlan.Of([
      .. new Tree(core).Leaves.Select(n =>
        WorldBox.Of(coreFrames.Mat(n), n.Size)
      ),
    ]);
    Box coreBounds = plan.Bounds;
    Vec3 cs = coreBounds.Hi - coreBounds.Lo;
    var tree = new Tree(box);
    var frames = new Frames(box);
    var pockets =
      new List<(
        string Tray,
        Box Pocket,
        Box Outer,
        List<Node> Leaves,
        List<Box> Boxes
      )>();
    foreach (string tray in trays) {
      Node group =
        tree.Find(tray)
        ?? throw new CheckUsageException(
          $"corefit: the box has no tray '{tray}'"
        );
      List<Node> leaves = [.. Tree.Subtree(group).Where(n => n.IsLeaf)];
      List<Box> boxes =
      [
        .. leaves.Select(n =>
          AlignedBox(frames.Mat(n), n.Size, n.Path, "corefit")
        ),
      ];
      if (boxes.Count == 0)
        throw new CheckUsageException($"corefit: tray '{tray}' draws nothing");
      Box outer = Bounds(boxes);
      Box? pocket = Pocket(boxes, out string? fault);
      if (pocket is not Box pk) {
        lines.Add($"pocket: {tray} {fault}");
        continue;
      }
      pockets.Add(
        (
          tray,
          Widen(pk, outer, cs[plan.Long], cs[plan.Mid]),
          outer,
          leaves,
          boxes
        )
      );
    }
    int counted = trays.Length;
    if (pockets.Count != trays.Length)
      return counted;
    counted += trays.Length;
    foreach (var t in pockets) {
      Vec3 size = t.Outer.Hi - t.Outer.Lo,
        inner = t.Pocket.Hi - t.Pocket.Lo;
      if (
        Math.Abs(size.X - inner.X - 2 * Wall) > Tol
        || Math.Abs(size.Z - inner.Z - 2 * Wall) > Tol
      )
        lines.Add(
          $"extent: {t.Tray} spans {Fmt.G(size.X)} x {Fmt.G(size.Z)} across, its pocket {Fmt.G(inner.X)} x {Fmt.G(inner.Z)} wants walls of {Fmt.G(Wall)}"
        );
    }
    Vec3 first = pockets[0].Pocket.Hi - pockets[0].Pocket.Lo;
    foreach (var t in pockets.Skip(1)) {
      Vec3 s = t.Pocket.Hi - t.Pocket.Lo;
      if (Math.Abs(s.X - first.X) > Tol || Math.Abs(s.Z - first.Z) > Tol)
        lines.Add(
          $"extent: {t.Tray} pocket is {Fmt.G(s.X)} x {Fmt.G(s.Z)} across, {pockets[0].Tray}'s {Fmt.G(first.X)} x {Fmt.G(first.Z)}"
        );
    }
    counted++;
    double depth = pockets.Sum(t => t.Pocket.Hi.Y - t.Pocket.Lo.Y);
    double[] made = [first.X, depth, first.Z];
    double[] wanted = [cs.X, cs.Y, cs.Z];
    if (
      !Enumerable
        .Zip(made.Order(), wanted.Order())
        .All(z => Math.Abs(z.First - z.Second) <= Tol)
    )
      lines.Add(
        $"pocket: the trays make {Fmt.G(first.X)} x {Fmt.G(depth)} x {Fmt.G(first.Z)}, the core is {Fmt.G(cs.X)} x {Fmt.G(cs.Y)} x {Fmt.G(cs.Z)}"
      );
    else
      for (int t = 0; t < Math.Min(2, pockets.Count); t++)
        PocketCells(plan, t, pockets[t], lines);
    bool alongZ = first.Z >= first.X;
    foreach (var t in pockets)
      foreach (Node n in t.Leaves)
        foreach (string face in new[] { "up", "down" }) {
          if (!n.Faces.Any(f => f.Key == face))
            continue;
          counted++;
          Face spec = n.Faces.First(f => f.Key == face).Value;
          if (spec.Uv is not { Length: 4 } uv) {
            lines.Add($"grain: {n.Path} {face} has no uv");
            continue;
          }
          double along = alongZ ? n.Size.Z : n.Size.X,
            across = alongZ ? n.Size.X : n.Size.Z;
          double rotation = ((spec.Rotation ?? 0) % 360 + 360) % 360;
          bool turned = alongZ ? rotation is 90 or 270 : rotation is 0 or 180;
          if (
            !turned
            || Math.Abs(Math.Abs(uv[2] - uv[0]) - along) > Tol
            || Math.Abs(Math.Abs(uv[3] - uv[1]) - across) > Tol
          )
            lines.Add(
              $"grain: {n.Path} {face} rotation {Fmt.G(rotation)} uv {Fmt.G(Math.Abs(uv[2] - uv[0]))} x {Fmt.G(Math.Abs(uv[3] - uv[1]))}, the boards run along {(alongZ ? "z" : "x")} ({Fmt.G(along)} x {Fmt.G(across)})"
            );
        }
    return counted;
  }

  private static Box Bounds(IReadOnlyList<Box> boxes) =>
    new(
      new Vec3(
        CoreParts.Lo(boxes, 0),
        CoreParts.Lo(boxes, 1),
        CoreParts.Lo(boxes, 2)
      ),
      new Vec3(
        CoreParts.Hi(boxes, 0),
        CoreParts.Hi(boxes, 1),
        CoreParts.Hi(boxes, 2)
      )
    );

  /// <summary>Compares the void of tray number <paramref name="t"/> (0 the low side of the core, 1 the high side,
  /// mirrored on x) with the core's depth on that side over every cell of the plan.</summary>
  private static void PocketCells(
    CorePlan plan,
    int t,
    (
      string Tray,
      Box Pocket,
      Box Outer,
      List<Node> Leaves,
      List<Box> Boxes
    ) tray,
    List<string> lines
  ) {
    var grid = new BoxGrid(tray.Boxes);
    bool[] solid = grid.Mark(tray.Boxes);
    Box pk = tray.Pocket;
    double lo = plan.Bounds.Lo[plan.Long],
      length = plan.Bounds.Hi[plan.Long] - lo,
      mlo = plan.Bounds.Lo[plan.Mid];
    double X(double u) =>
      t == 0 ? pk.Lo.X + u - lo : pk.Lo.X + length - (u - lo);
    double Z(double v) => pk.Lo.Z + v - mlo;
    int At(double[] cuts, double v) {
      int k = Array.BinarySearch(cuts, v);
      return Math.Clamp(k < 0 ? ~k - 1 : k, 0, cuts.Length - 2);
    }
    double Void(double x, double z) {
      int i = At(grid.X, x),
        k = At(grid.Z, z);
      double d = 0;
      for (int j = grid.Y.Length - 2; j >= 0; j--) {
        if (grid.Y[j + 1] > pk.Hi.Y + Tol)
          continue;
        if (solid[grid.Index(i, j, k)])
          break;
        d += grid.Y[j + 1] - grid.Y[j];
      }
      return d;
    }
    static IEnumerable<(double, double)> Spans(
      IEnumerable<double> cuts,
      double a,
      double b
    ) {
      double[] cs =
      [
        .. cuts.Where(v => v > a + Tol && v < b - Tol)
          .Append(a)
          .Append(b)
          .Order(),
      ];
      for (int i = 0; i + 1 < cs.Length; i++)
        yield return (cs[i], cs[i + 1]);
    }
    string ln = "xyz"[plan.Long].ToString(),
      mn = "xyz"[plan.Mid].ToString();
    for (int i = 0; i + 1 < plan.LongCuts.Length; i++)
      for (int j = 0; j + 1 < plan.MidCuts.Length; j++) {
        double want = plan.Depth(i, j, t == 1);
        double ua = plan.LongCuts[i],
          ub = plan.LongCuts[i + 1],
          va = plan.MidCuts[j],
          vb = plan.MidCuts[j + 1];
        double xa = Math.Min(X(ua), X(ub)),
          xb = Math.Max(X(ua), X(ub));
        double got = double.NaN;
        foreach ((double sx0, double sx1) in Spans(grid.X, xa, xb))
          foreach ((double sz0, double sz1) in Spans(grid.Z, Z(va), Z(vb))) {
            double d = Void((sx0 + sx1) / 2, (sz0 + sz1) / 2);
            if (Math.Abs(d - want) > Tol && double.IsNaN(got))
              got = d;
          }
        if (!double.IsNaN(got))
          lines.Add(
            $"pocket: {tray.Tray} is {Fmt.G(got)} deep over {ln} {Fmt.G(ua)} to {Fmt.G(ub)}, {mn} {Fmt.G(va)} to {Fmt.G(vb)}, the core {Fmt.G(want)}"
          );
      }
  }

  /// <summary>The empty space a tray closes in: every cell with a wall beyond it on both x sides and both z sides
  /// and floor below, open above. Null with <paramref name="fault"/> when there is none.</summary>
  private static Box? Pocket(List<Box> boxes, out string? fault) {
    var grid = new BoxGrid(boxes);
    bool[] solid = grid.Mark(boxes);
    int nx = grid.X.Length - 1,
      ny = grid.Y.Length - 1,
      nz = grid.Z.Length - 1;
    bool Any(int i0, int i1, int j0, int j1, int k0, int k1) {
      for (int i = i0; i <= i1; i++)
        for (int j = j0; j <= j1; j++)
          for (int k = k0; k <= k1; k++)
            if (solid[grid.Index(i, j, k)])
              return true;
      return false;
    }
    bool found = false;
    double x0 = double.MaxValue,
      y0 = double.MaxValue,
      z0 = double.MaxValue;
    double x1 = double.MinValue,
      y1 = double.MinValue,
      z1 = double.MinValue;
    for (int i = 0; i < nx; i++)
      for (int j = 0; j < ny; j++)
        for (int k = 0; k < nz; k++) {
          if (solid[grid.Index(i, j, k)])
            continue;
          if (
            Any(0, i, j, j, k, k)
            && Any(i, nx - 1, j, j, k, k)
            && Any(i, i, j, j, 0, k)
            && Any(i, i, j, j, k, nz - 1)
            && Any(i, i, 0, j, k, k)
          ) {
            found = true;
            x0 = Math.Min(x0, grid.X[i]);
            x1 = Math.Max(x1, grid.X[i + 1]);
            y0 = Math.Min(y0, grid.Y[j]);
            y1 = Math.Max(y1, grid.Y[j + 1]);
            z0 = Math.Min(z0, grid.Z[k]);
            z1 = Math.Max(z1, grid.Z[k + 1]);
          }
        }
    fault = found ? null : "closes in no pocket";
    return found ? new Box(new Vec3(x0, y0, z0), new Vec3(x1, y1, z1)) : null;
  }

  /// <summary>The pocket with its plan widened to the walls' inner faces on an axis where the void falls short of
  /// <paramref name="want"/>, the core's side, and the walls' inner faces are exactly that far apart: a fill flush
  /// against a wall leaves no void there.</summary>
  private static Box Widen(Box pocket, Box outer, double wantX, double wantZ) {
    double x0 = pocket.Lo.X,
      x1 = pocket.Hi.X,
      z0 = pocket.Lo.Z,
      z1 = pocket.Hi.Z;
    double inX = outer.Hi.X - outer.Lo.X - 2 * Wall,
      inZ = outer.Hi.Z - outer.Lo.Z - 2 * Wall;
    if (x1 - x0 < wantX - Tol && Math.Abs(inX - wantX) <= Tol)
      (x0, x1) = (outer.Lo.X + Wall, outer.Hi.X - Wall);
    if (z1 - z0 < wantZ - Tol && Math.Abs(inZ - wantZ) <= Tol)
      (z0, z1) = (outer.Lo.Z + Wall, outer.Hi.Z - Wall);
    return new Box(
      new Vec3(x0, pocket.Lo.Y, z0),
      new Vec3(x1, pocket.Hi.Y, z1)
    );
  }
}
