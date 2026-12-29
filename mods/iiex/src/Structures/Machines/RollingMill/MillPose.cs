using ExpandedLib.Industry.MechanicalPower;

namespace IronIndustryExpanded.Structures.Machines.RollingMill;

/// <summary>
/// The rolling mill's drawn clips: <see cref="Cycle"/> turns the rolls, shafts and pinion with the run, and one gap
/// clip per rung of <see cref="RollingMillLayout.Rungs"/> poses the top roll, its lift, the screws and the spindle.
/// The two sets key no element in common, so they are summed by weight.
/// </summary>
public static class MillPose {
  /// <summary>The clip that turns the rolls, shafts and pinion; one pass of its frames is one turn of the run.</summary>
  public const string Cycle = "cycle";

  /// <summary>Frames in <see cref="Cycle"/>.</summary>
  public const int CycleFrames = 30;

  /// <summary>Whether <see cref="Cycle"/> is keyed turning the opposite way to the run: the bottom roll's surface
  /// carries a piece from the input deck to the output deck only when the frame runs backwards.</summary>
  public const bool CycleReversed = true;

  /// <summary>The gap clips, one to a rung of <see cref="RollingMillLayout.Rungs"/>, in the same order.</summary>
  public static readonly string[] GapClips =
  [
    "gap20",
    "gap15",
    "gap10",
    "gap075",
    "gap05",
    "gap025",
    "gap016",
  ];

  /// <summary>The gap clip that poses the stand at <paramref name="gap"/>.</summary>
  /// <param name="gap">The drawn gap in voxels, as <see cref="RollingMillLayout.DrawGap"/> returns it.</param>
  /// <returns>The clip of the rung nearest <paramref name="gap"/>.</returns>
  public static string GapClip(float gap) =>
    GapClips[RollingMillLayout.NearestRung(gap)];

  /// <summary>The frame of <see cref="Cycle"/> that shows the run at <paramref name="angleRad"/>.</summary>
  /// <param name="angleRad">The run's angle in rad.</param>
  /// <returns>A frame in [0, <see cref="CycleFrames"/>); it depends on the angle alone, so the rolls stand when the
  /// run stands.</returns>
  public static float CycleFrame(float angleRad) =>
    DrivePose.Frame(angleRad, CycleReversed ? -1 : 1, CycleClip);

  /// <summary><see cref="Cycle"/> as the drive plays it: one pass a turn of the run.</summary>
  public static readonly DriveClip CycleClip = DriveClip.OneTurn(CycleFrames);

  /// <summary>How fast the drawn gap travels, in voxels/s: the screws turn five times a second at 1440 deg of turn
  /// per voxel of gap.</summary>
  public const float GapRate = 1.25f;

  /// <summary>The drawn gap after <paramref name="dt"/> seconds of travel towards <paramref name="target"/> at
  /// <see cref="GapRate"/>.</summary>
  /// <param name="drawn">The gap now drawn, in voxels.</param>
  /// <param name="target">The gap the mill stands at, in voxels.</param>
  /// <param name="dt">Seconds since the last frame; a negative value travels nowhere.</param>
  /// <returns>A gap between <paramref name="drawn"/> and <paramref name="target"/>, never past the target.</returns>
  public static float Travel(float drawn, float target, float dt) {
    float step = System.MathF.Max(dt, 0f) * GapRate;
    return System.MathF.Abs(target - drawn) <= step
      ? target
      : drawn + System.MathF.Sign(target - drawn) * step;
  }

  /// <summary>The weight of each gap clip that poses the stand at <paramref name="gap"/>: the two clips of the rungs on
  /// either side share it linearly, since every clip's lift, screw turn and spindle angle is linear in the gap.</summary>
  /// <param name="gap">The drawn gap in voxels; a gap past the widest or narrowest rung weighs that rung alone.</param>
  /// <param name="weights">Receives one weight per entry of <see cref="GapClips"/>, in order; every other entry is
  /// set to 0.</param>
  public static void GapWeights(float gap, float[] weights) {
    System.Array.Clear(weights);
    float[] rungs = RollingMillLayout.Rungs;
    if (gap >= rungs[0]) {
      weights[0] = 1f;
      return;
    }
    for (int i = 1; i < rungs.Length; i++) {
      if (gap > rungs[i]) {
        float t = (rungs[i - 1] - gap) / (rungs[i - 1] - rungs[i]);
        weights[i - 1] = 1f - t;
        weights[i] = t;
        return;
      }
    }
    weights[^1] = 1f;
  }
}
