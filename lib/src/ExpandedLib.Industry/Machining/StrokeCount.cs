using System;

namespace ExpandedLib.Industry.Machining;

/// <summary>
/// The count of a stroke job: whole strokes, and the part of the running one. A stroke is counted as the clip passes
/// its index point, and only when a whole stroke was run since the count last stood at a whole number. A pure function,
/// so the server and every client count alike.
/// </summary>
internal static class StrokeCount {
  // Part of a stroke that rounding may lose; an open stroke is held this far short of a whole one.
  private const double Slack = 1e-9;

  /// <summary>The count after the drive moved between two places.</summary>
  /// <param name="done">The count before, 0 or more.</param>
  /// <param name="from">The drive's place before, in strokes: signed and unwrapped, whole at the clip's start.</param>
  /// <param name="to">The drive's place now, in the same measure; below <paramref name="from"/> on a reversed drive.</param>
  /// <param name="index">The part of the clip a stroke is counted at, 0 inclusive to 1 exclusive.</param>
  /// <returns><paramref name="done"/> or more.</returns>
  public static double Advance(
    double done,
    double from,
    double to,
    double index
  ) {
    if (from == to)
      return done;
    int way = to > from ? 1 : -1;
    double start = way * (from - index) + Slack;
    double end = way * (to - index) + Slack;
    double whole = Math.Floor(done);
    double passed = Math.Floor(end) - Math.Floor(start);
    if (passed < 1d)
      return Math.Max(done, Math.Min(done + end - start, whole + 1d - Slack));
    double first = done - whole + Math.Floor(start) + 1d - start;
    if (first < 1d - 3d * Slack)
      passed--;
    return whole + passed + end - Math.Floor(end);
  }

  /// <summary>The whole strokes at a place the drive passed before the one <paramref name="done"/> was counted at.</summary>
  /// <param name="done">The count, 0 or more.</param>
  /// <param name="back">How far back the place lies, strokes, 0 to 1.</param>
  public static int Before(double done, double back) =>
    (int)
      Math.Max(Math.Floor(done) - (back > done - Math.Floor(done) ? 1 : 0), 0d);
}
