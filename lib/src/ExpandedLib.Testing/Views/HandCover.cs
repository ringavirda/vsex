using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Testing;

/// <summary>What a held collectible hides of the first-person view at a level gaze: its drawn faces posed as the client
/// poses them and projected at the hands' default field of view on a 16:9 screen.</summary>
/// <param name="Screen">The share of the screen covered, 0 to 100; the hotbar's strip counts as clear.</param>
/// <param name="Centre">The share of the field round the crosshair covered, 0 to 100.</param>
internal readonly record struct HandCover(double Screen, double Centre) {
  /// <summary>The most of the screen a visible item covers, in percent.</summary>
  internal const double ScreenLimit = 8.5;

  /// <summary>The most of the field round the crosshair a visible item covers, in percent.</summary>
  internal const double CentreLimit = 8;

  private const string RestClip = "idle";
  private const double FovDegrees = 75;
  private const double NearPlane = 0.05;

  // Samples of a 960 x 540 screen, one to every 5 px.
  private const int Pitch = 5,
    Columns = 192,
    Rows = 108,
    HotbarRow = 500 / Pitch;

  // The field round the crosshair, in samples: 300 x 200 px.
  private const int Left = 330 / Pitch,
    Right = 630 / Pitch,
    Top = 170 / Pitch,
    Bottom = 370 / Pitch;

  /// <summary>Whether the item covers more than either limit.</summary>
  internal bool Over => Screen > ScreenLimit || Centre > CentreLimit;

  /// <summary>Measures an item as the hand carries it at rest, a hidden one as it would be were it drawn. The client
  /// plays the ready clip only for a while after a click, so an item with no idle clip hangs in the player's own idle
  /// pose.</summary>
  /// <param name="world">The world the group comes from.</param>
  /// <param name="group">A group of items; a block is not measured.</param>
  internal static HandCover Of(TestWorld world, ViewGroup group) {
    var item = (Item)group.Representative;
    ModelTransform tf = group.Hand;
    string? idle = item.HeldRightTpIdleAnimation;
    if (group.Hidden) {
      ItemViewSet shown = ItemViews.Compute(
        world.Api,
        item.Shape,
        group.Kind,
        item.Attributes?["itemViews"]?["tip"].AsString()
      );
      tf = shown.TpHand;
      idle = shown.IdleClip;
    }
    Mat4 hand = ViewMatrices.HandFp(
      tf,
      SeraphPose.At(
        world.Api,
        ViewGates.HeldClip(
          world,
          string.IsNullOrEmpty(idle) ? RestClip : idle,
          true
        )
      )
    );
    var covered = new bool[Columns, Rows];
    for (int e = 0; e < group.Box.Drawn.Count; e++)
      for (int f = 0; f < 6; f++)
        if (group.Box.Faces[e][f])
          Fill(
            covered,
            Clip([
              .. ViewGates
              .FaceCorners[f]
              .Select(i => Eye(hand.Apply(group.Box.Drawn[e][i] / 16))),
            ])
          );
    int all = 0,
      centre = 0;
    for (int x = 0; x < Columns; x++)
      for (int y = 0; y < HotbarRow; y++)
        if (covered[x, y]) {
          all++;
          if (x is >= Left and < Right && y is >= Top and < Bottom)
            centre++;
        }
    return new HandCover(
      100.0 * all / (Columns * Rows),
      100.0 * centre / ((Right - Left) * (Bottom - Top))
    );
  }

  // The eye's frame: x to the player's right, y up, z ahead. The player faces -x.
  private static Vec3d Eye(Vec3d p) =>
    new(-p.Z, p.Y - ViewMatrices.EyeHeight, -p.X);

  private static List<Vec3d> Clip(Vec3d[] face) {
    var kept = new List<Vec3d>();
    for (int i = 0; i < face.Length; i++) {
      Vec3d a = face[i],
        b = face[(i + 1) % face.Length];
      if (a.Z >= NearPlane)
        kept.Add(a);
      if (a.Z >= NearPlane != b.Z >= NearPlane)
        kept.Add(a + (b - a) * ((NearPlane - a.Z) / (b.Z - a.Z)));
    }
    return kept;
  }

  // A sample is inside the convex outline when it lies on one side of every edge.
  private static void Fill(bool[,] covered, List<Vec3d> face) {
    if (face.Count < 3)
      return;
    double focal = Rows / 2.0 / Math.Tan(FovDegrees * Math.PI / 360);
    (double X, double Y)[] q =
    [
      .. face.Select(p =>
        (Columns / 2.0 + focal * p.X / p.Z, Rows / 2.0 - focal * p.Y / p.Z)
      ),
    ];
    int x0 = (int)Math.Clamp(q.Min(p => p.X), 0, Columns),
      x1 = (int)Math.Clamp(q.Max(p => p.X) + 1, 0, Columns),
      y0 = (int)Math.Clamp(q.Min(p => p.Y), 0, Rows),
      y1 = (int)Math.Clamp(q.Max(p => p.Y) + 1, 0, Rows);
    for (int x = x0; x < x1; x++)
      for (int y = y0; y < y1; y++) {
        bool left = false,
          right = false;
        for (int i = 0; i < q.Length; i++) {
          (double X, double Y) a = q[i],
            b = q[(i + 1) % q.Length];
          double side =
            (b.X - a.X) * (y + 0.5 - a.Y) - (b.Y - a.Y) * (x + 0.5 - a.X);
          left |= side > 0;
          right |= side < 0;
        }
        if (left != right)
          covered[x, y] = true;
      }
  }
}
