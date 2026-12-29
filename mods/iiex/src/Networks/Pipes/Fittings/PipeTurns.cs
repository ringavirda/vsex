using System;
using System.Linq;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Networks.Pipes.Fittings;

/// <summary>The quarter turn of a fitting's part about its pipe axis, as the tessellator and the boxes compose it:
/// a point turns about Z first, then Y, then X.</summary>
internal static class PipeTurns {
  private static readonly string[] Faces = ["u", "d", "n", "s", "e", "w"];

  private static readonly Vec3i[] FaceVectors =
  [
    new(0, 1, 0),
    new(0, -1, 0),
    new(0, 0, -1),
    new(0, 0, 1),
    new(1, 0, 0),
    new(-1, 0, 0),
  ];

  /// <summary>The faces across the axis of <paramref name="orientation"/>, in the declared turn order
  /// <c>u, d, n, s, e, w</c>.</summary>
  /// <param name="orientation">An orientation token: <c>ns</c>, <c>sn</c>, <c>we</c>, <c>ew</c>, <c>ud</c> or
  /// <c>du</c>.</param>
  /// <returns>Four turn letters; the two faces along the token's axis are left out.</returns>
  /// <exception cref="ArgumentException"><paramref name="orientation"/> is not one of the six tokens.</exception>
  public static string[] Across(string orientation) {
    string along = orientation switch {
      "ns" or "sn" => "ns",
      "we" or "ew" => "we",
      "ud" or "du" => "ud",
      _ => throw new ArgumentException(
        $"'{orientation}' is not a fitting orientation.",
        nameof(orientation)
      ),
    };
    return Faces.Where(face => !along.Contains(face)).ToArray();
  }

  /// <summary>The turns the pressure valve takes: on a horizontal run the two horizontal faces across it, on a
  /// riser the four around it.</summary>
  /// <param name="orientation">An orientation token: <c>ns</c>, <c>sn</c>, <c>we</c>, <c>ew</c>, <c>ud</c> or
  /// <c>du</c>.</param>
  /// <returns>The turn letters in the declared turn order.</returns>
  /// <exception cref="ArgumentException"><paramref name="orientation"/> is not one of the six tokens.</exception>
  public static string[] PressureValve(string orientation) =>
    Across(orientation)
      .Where(face => !IsHorizontalRun(orientation) || face is not ("u" or "d"))
      .ToArray();

  /// <summary>The turns the indicator takes: on a horizontal run up and down, on a riser the four around it.</summary>
  /// <param name="orientation">An orientation token: <c>ns</c>, <c>sn</c>, <c>we</c>, <c>ew</c>, <c>ud</c> or
  /// <c>du</c>.</param>
  /// <returns>The turn letters in the declared turn order.</returns>
  /// <exception cref="ArgumentException"><paramref name="orientation"/> is not one of the six tokens.</exception>
  public static string[] Indicator(string orientation) =>
    Across(orientation)
      .Where(face => !IsHorizontalRun(orientation) || face is "u" or "d")
      .ToArray();

  /// <summary>The variant wildcards of the turns a fitting does not take, for <c>skipVariants</c>.</summary>
  /// <param name="orientations">The orientation tokens the fitting declares.</param>
  /// <param name="takes">The turns the fitting takes at an orientation.</param>
  /// <returns>One <c>*-{orientation}-{turn}</c> wildcard per declared face that <paramref name="takes"/> leaves out.</returns>
  public static string[] Skipped(
    string[] orientations,
    Func<string, string[]> takes
  ) =>
    orientations
      .SelectMany(orientation =>
        Faces
          .Except(takes(orientation))
          .Select(face => $"*-{orientation}-{face}")
      )
      .ToArray();

  private static bool IsHorizontalRun(string orientation) =>
    orientation is not ("ud" or "du");

  /// <summary>The rotation about Z that, after the orientation's rotation about X and Y, takes the part drawn
  /// toward <paramref name="drawn"/> to the face <paramref name="turn"/>.</summary>
  /// <param name="rotX">The orientation's rotation about X in degrees, a multiple of 90.</param>
  /// <param name="rotY">The orientation's rotation about Y in degrees, a multiple of 90; negative values count.</param>
  /// <param name="drawn">The unit vector the part points along in the shape as drawn.</param>
  /// <param name="turn">A face letter: <c>u</c>, <c>d</c>, <c>n</c>, <c>s</c>, <c>e</c> or <c>w</c>.</param>
  /// <returns>0, 90, 180 or 270 degrees; -1 when no turn about Z reaches the face, which is a face along the
  /// pipe's axis.</returns>
  /// <exception cref="ArgumentException"><paramref name="turn"/> is not a face letter.</exception>
  public static int Angle(int rotX, int rotY, Vec3i drawn, string turn) {
    Vec3i face = FaceVector(turn);
    for (int angle = 0; angle < 360; angle += 90) {
      Vec3i at = Apply(
        Apply(Apply(drawn, Axis.Z, angle), Axis.Y, rotY),
        Axis.X,
        rotX
      );
      if (Same(at, face))
        return angle;
    }
    return -1;
  }

  /// <summary>The rotation about Y alone that takes the part drawn toward <paramref name="drawn"/> to the face
  /// <paramref name="turn"/>.</summary>
  /// <param name="drawn">The unit vector the part points along in the shape as drawn.</param>
  /// <param name="turn">A face letter: <c>u</c>, <c>d</c>, <c>n</c>, <c>s</c>, <c>e</c> or <c>w</c>.</param>
  /// <returns>0, 90, 180 or 270 degrees; -1 when no turn about Y reaches the face.</returns>
  /// <exception cref="ArgumentException"><paramref name="turn"/> is not a face letter.</exception>
  public static int AngleY(Vec3i drawn, string turn) {
    Vec3i face = FaceVector(turn);
    for (int angle = 0; angle < 360; angle += 90)
      if (Same(Apply(drawn, Axis.Y, angle), face))
        return angle;
    return -1;
  }

  private enum Axis {
    X,
    Y,
    Z,
  }

  private static bool Same(Vec3i a, Vec3i b) =>
    a.X == b.X && a.Y == b.Y && a.Z == b.Z;

  private static Vec3i FaceVector(string turn) {
    int index = Array.IndexOf(Faces, turn);
    return index >= 0
      ? FaceVectors[index]
      : throw new ArgumentException(
        $"'{turn}' is not a face letter.",
        nameof(turn)
      );
  }

  private static Vec3i Apply(Vec3i v, Axis axis, int degrees) {
    int quarter = (((degrees / 90) % 4) + 4) % 4;
    int cos = new[] { 1, 0, -1, 0 }[quarter];
    int sin = new[] { 0, 1, 0, -1 }[quarter];
    return axis switch {
      Axis.X => new Vec3i(v.X, cos * v.Y - sin * v.Z, sin * v.Y + cos * v.Z),
      Axis.Y => new Vec3i(cos * v.X + sin * v.Z, v.Y, -sin * v.X + cos * v.Z),
      _ => new Vec3i(cos * v.X - sin * v.Y, sin * v.X + cos * v.Y, v.Z),
    };
  }
}
