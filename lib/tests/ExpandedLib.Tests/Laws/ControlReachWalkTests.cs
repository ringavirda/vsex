using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The reach check's culled walk against a plain one that asks every eye for every point and every box for
/// every ray.</summary>
public class ControlReachWalkTests {
  private static ControlReach.Placed Box(
    string? id,
    double x1,
    double y1,
    double z1,
    double x2,
    double y2,
    double z2,
    Vec3i? walk = null
  ) =>
    new(
      "cell",
      id,
      new Cuboidf(
        (float)x1,
        (float)y1,
        (float)z1,
        (float)x2,
        (float)y2,
        (float)z2
      ),
      walk
        ?? new Vec3i(
          (int)Math.Floor(x1),
          (int)Math.Floor(y1),
          (int)Math.Floor(z1)
        )
    );

  private static List<Vec3d> Around(int far) {
    var eyes = new List<Vec3d>();
    foreach (double height in new[] { 1.7, 1.36, -0.4 })
      for (int x = -far; x <= far; x++)
        for (int z = -far; z <= far; z++)
          eyes.Add(new Vec3d(x + 0.5, height, z + 0.5));
    return eyes;
  }

  // Both walks over every box with an id; returns how many of them were reached.
  private static int AssertSame(
    List<ControlReach.Placed> boxes,
    List<Vec3d> eyes
  ) {
    var scene = new ControlReach.Scene(boxes, eyes);
    int reached = 0;
    foreach (ControlReach.Placed target in boxes.Where(b => b.Id != null)) {
      bool plain = Plain.Reached(boxes, eyes, target, out var expected);
      bool culled = ControlReach.Reached(scene, target, out var found);

      Assert.Equal(plain, culled);
      Assert.Equal(expected.Count, found.Count);
      for (int i = 0; i < found.Count; i++)
        Assert.Same(expected[i], found[i]);
      if (culled)
        reached++;
    }
    return reached;
  }

  // Fails when a box between the eye and the control is left out of the walk.
  [Fact]
  public void A_blocked_control_names_the_same_boxes() =>
    Assert.Equal(
      0,
      AssertSame(
        [
          Box("knob", 0.4, 0.4, 0.4, 0.6, 0.6, 0.6),
          Box("lid", 0, 0.5, 0, 1, 1, 1),
          Box(null, 0, 0, 0, 1, 0.5, 1),
          Box(null, 0, 0.4, 0, 0.4, 0.6, 1),
          Box(null, 0.6, 0.4, 0, 1, 0.6, 1),
          Box(null, 0.4, 0.4, 0, 0.6, 0.6, 0.4),
          Box(null, 0.4, 0.4, 0.6, 0.6, 0.6, 1),
        ],
        Around(4)
      ) - 1
    );

  // Fails when the looks beside a point are not cast.
  [Theory]
  [InlineData(0.01)]
  [InlineData(0.03)]
  [InlineData(0.05)]
  public void A_control_seen_through_a_slit_gives_the_same_answer(
    double slit
  ) =>
    AssertSame(
      [
        Box("knob", 0.3, 0.3, 0.5, 0.7, 0.7, 0.6),
        Box(null, 0, 0, 0.2, 0.5 - slit, 1, 0.3),
        Box(null, 0.5 + slit, 0, 0.2, 1, 1, 0.3),
        Box(null, 0, 0, 0.6, 1, 1, 1),
        Box(null, 0, 0, 0.3, 0.2, 1, 0.6),
        Box(null, 0.8, 0, 0.3, 1, 1, 0.6),
        Box(null, 0, 0, 0.3, 1, 0.2, 0.6),
        Box(null, 0, 0.8, 0.3, 1, 1, 0.6),
      ],
      Around(3)
    );

  // Fails when the walk takes the box first along the ray and not the one in the first cell.
  [Fact]
  public void A_box_hanging_toward_the_eye_from_a_farther_cell_gives_the_same_answer() =>
    AssertSame(
      [
        Box("knob", 0.2, 0.2, 0.2, 0.8, 0.8, 0.8),
        Box("arm", -2.5, 0, 0, -1.5, 1, 1, new Vec3i(0, 0, 0)),
        Box("stub", -1, 0, 0, -0.5, 1, 1, new Vec3i(-4, 0, 0)),
      ],
      Around(6)
    );

  // Fails when boxes met at the same distance are asked out of their order.
  [Fact]
  public void Boxes_that_tie_are_named_in_the_same_order() {
    AssertSame(
      [
        Box("first", 0, 0, 0, 1, 1, 1),
        Box("second", 0, 0, 0, 1, 1, 1),
        Box(null, 0, 0, 0, 1, 1, 1),
      ],
      Around(3)
    );
    AssertSame(
      [
        Box(null, 0, 0, 0, 1, 1, 1),
        Box("second", 0, 0, 0, 1, 1, 1),
        Box("first", 0, 0, 0, 1, 1, 1),
      ],
      Around(3)
    );
  }

  // Fails when an eye or a box at the edge of the picking range is dropped.
  [Theory]
  [InlineData(4.4, 1)]
  [InlineData(4.499, 1)]
  [InlineData(4.6, 0)]
  [InlineData(9, 0)]
  public void A_target_at_the_edge_of_the_range_gives_the_same_answer(
    double away,
    int reached
  ) =>
    Assert.Equal(
      reached,
      AssertSame(
        [Box("knob", away, 1.6, 0.4, away + 0.2, 1.8, 0.6)],
        [new Vec3d(0, 1.7, 0.5)]
      )
    );

  // Fails when any cut drops a box or an eye that a look of the plain walk meets.
  [Fact]
  public void Random_scenes_give_the_same_answers() {
    var random = new Random(39);
    double Step(double low, double high) =>
      low + random.Next((int)((high - low) * 16) + 1) / 16.0;
    int reached = 0,
      boxes = 0;
    for (int scene = 0; scene < 60; scene++) {
      var placed = new List<ControlReach.Placed>();
      int count = 8 + random.Next(40);
      for (int i = 0; i < count; i++) {
        double x = Step(-1.5, 1),
          y = Step(0, 2),
          z = Step(-1.5, 1);
        Vec3i? walk =
          random.Next(5) == 0
            ? new Vec3i(
              (int)Math.Floor(x) + random.Next(3) - 1,
              (int)Math.Floor(y),
              (int)Math.Floor(z) + random.Next(3) - 1
            )
            : null;
        placed.Add(
          Box(
            random.Next(3) == 0 ? null : $"c{random.Next(6)}",
            x,
            y,
            z,
            x + Step(0.0625, 2),
            y + Step(0.0625, 1.5),
            z + Step(0.0625, 2),
            walk
          )
        );
      }
      // A shell of body with controls inside it, so that some controls of every scene are blocked.
      // Cut at the cell borders, so that each piece is walked in its own cell.
      foreach ((double x1, double x2) in new[] { (-0.5, 0.0), (0.0, 0.75) })
        foreach ((double y1, double y2) in new[] { (0.25, 1.0), (1.0, 1.25) })
          foreach ((double z1, double z2) in new[] { (-0.5, 0.0), (0.0, 0.75) })
            placed.Add(Box(null, x1, y1, z1, x2, y2, z2));
      for (int i = 0; i < 3; i++) {
        double x = Step(-0.25, 0.25),
          y = Step(0.5, 0.75),
          z = Step(-0.25, 0.25);
        placed.Add(Box($"in{i}", x, y, z, x + 0.25, y + 0.25, z + 0.25));
      }
      reached += AssertSame(placed, Around(4));
      boxes += placed.Count(p => p.Id != null);
    }
    Assert.InRange(reached, 100, boxes - 100);
  }

  private static class Plain {
    internal static bool Reached(
      List<ControlReach.Placed> boxes,
      List<Vec3d> eyes,
      ControlReach.Placed target,
      out List<ControlReach.Placed> blockers
    ) {
      var met = new Dictionary<ControlReach.Placed, int>(
        ReferenceEqualityComparer.Instance
      );
      Cuboidf t = target.Box;
      var middle = new Vec3d(
        (t.X1 + t.X2) / 2,
        (t.Y1 + t.Y2) / 2,
        (t.Z1 + t.Z2) / 2
      );
      double[] low = [t.X1, t.Y1, t.Z1];
      double[] high = [t.X2, t.Y2, t.Z2];
      foreach (Vec3d eye in eyes.OrderBy(e => e.SquareDistanceTo(middle)))
        for (int axis = 0; axis < 3; axis++)
          foreach (int sign in new[] { 1, -1 })
            for (int i = 0; i < 4; i++)
              for (int j = 0; j < 4; j++) {
                double[] on = new double[3];
                on[axis] = sign > 0 ? high[axis] : low[axis];
                int u = (axis + 1) % 3,
                  v = (axis + 2) % 3;
                on[u] = low[u] + (high[u] - low[u]) * (i + 0.5) / 4;
                on[v] = low[v] + (high[v] - low[v]) * (j + 0.5) / 4;
                var at = new Vec3d(on[0], on[1], on[2]);
                if ((eye[axis] - at[axis]) * sign <= 0)
                  continue;
                Vec3d look = at.SubCopy(eye);
                if (look.Length() > GlobalConstants.DefaultPickingRange)
                  continue;
                look.Normalize();
                ControlReach.Placed? first = FirstHit(boxes, eye, look);
                if (first != null && first.Id != target.Id)
                  met[first] = met.GetValueOrDefault(first) + 1;
                else if (first != null && Beside(boxes, eye, at, look, target)) {
                  blockers = [];
                  return true;
                }
              }
      blockers =
      [
        .. met.OrderByDescending(m => m.Value).Take(4).Select(m => m.Key),
      ];
      return false;
    }

    private static bool Beside(
      List<ControlReach.Placed> boxes,
      Vec3d eye,
      Vec3d at,
      Vec3d look,
      ControlReach.Placed target
    ) {
      Vec3d side =
        Math.Abs(look.Y) > 0.99
          ? new Vec3d(1, 0, 0)
          : new Vec3d(look.Z, 0, -look.X).Normalize();
      Vec3d up = side.Cross(look).Normalize();
      return new[]
      {
        side.Clone().Mul(0.02),
        side.Clone().Mul(-0.02),
        up.Clone().Mul(0.02),
        up.Clone().Mul(-0.02),
      }.All(o =>
        FirstHit(boxes, eye, at.AddCopy(o).Sub(eye).Normalize())?.Id
        == target.Id
      );
    }

    private static ControlReach.Placed? FirstHit(
      List<ControlReach.Placed> boxes,
      Vec3d eye,
      Vec3d look
    ) {
      ControlReach.Placed? best = null;
      double bestCell = 0,
        bestAt = 0;
      foreach (ControlReach.Placed other in boxes) {
        Cuboidf b = other.Box;
        double? at = Entry(eye, look, [b.X1, b.Y1, b.Z1], [b.X2, b.Y2, b.Z2]);
        if (
          at is not { } hit
          || hit < 0
          || hit > GlobalConstants.DefaultPickingRange
        )
          continue;
        Vec3i w = other.Walk;
        double? cell = Entry(
          eye,
          look,
          [w.X, w.Y, w.Z],
          [w.X + 1, w.Y + 1, w.Z + 1]
        );
        if (
          cell is not { } entered
          || entered > GlobalConstants.DefaultPickingRange
        )
          continue;
        if (
          best == null
          || entered < bestCell - 1e-5
          || (entered < bestCell + 1e-5 && hit < bestAt)
        ) {
          best = other;
          bestCell = entered;
          bestAt = hit;
        }
      }
      return best;
    }

    private static double? Entry(
      Vec3d eye,
      Vec3d look,
      double[] low,
      double[] high
    ) {
      double near = double.NegativeInfinity,
        far = double.PositiveInfinity;
      for (int axis = 0; axis < 3; axis++) {
        if (Math.Abs(look[axis]) < 1e-5) {
          if (eye[axis] <= low[axis] || eye[axis] >= high[axis])
            return null;
          continue;
        }
        double a = (low[axis] - eye[axis]) / look[axis],
          b = (high[axis] - eye[axis]) / look[axis];
        near = Math.Max(near, Math.Min(a, b));
        far = Math.Min(far, Math.Max(a, b));
        if (near > far)
          return null;
      }
      return far < 0 ? null : near;
    }
  }
}
