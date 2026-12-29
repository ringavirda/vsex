using ExpandedLib.Industry.MechanicalPower;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Forming.BlockEntities;

/// <summary>
/// The drive clip of a fastener bench: the groups the run node turns through the bench's gearing, keyed over one
/// stroke and set by frame from the node's angle.
/// </summary>
internal static class BenchDrive {
  /// <summary>The clip of the drive groups: nail cutter Shaft; riveter Shaft1 and Shaft3; bolt cutter PortShaft,
  /// DieSpindle and TapSpindle.</summary>
  public const string Clip = "drive";

  /// <summary>Frames in <see cref="Clip"/>, one stroke of the bench.</summary>
  public const float ClipFrames = 60f;

  /// <summary>The frame of <see cref="Clip"/> for the run node's absolute angle; frame 0 is the node at angle 0,
  /// where each port's drawn lip meets its neighbour shaft's.</summary>
  /// <param name="nodeAngleRad">The node's signed, unwrapped angle, radians.</param>
  /// <param name="sign">+1 or -1 from <see cref="Sign"/>.</param>
  /// <param name="strokeRad">Radians of the node's turn in one stroke, above 0.</param>
  /// <returns>0 inclusive to <see cref="ClipFrames"/> exclusive.</returns>
  public static float Frame(double nodeAngleRad, float sign, float strokeRad) =>
    DrivePose.Frame(nodeAngleRad, (int)sign, Stroke(strokeRad));

  /// <summary><see cref="Clip"/> as the run node plays it: one pass a stroke.</summary>
  public static DriveClip Stroke(float strokeRad) =>
    new((int)ClipFrames, strokeRad);

  /// <summary>The frame of <see cref="Clip"/> at which the bench's tooling strikes its work: the nail cutter's
  /// cutter's lower face passing the bed knife top on the way down, the riveter's top die bottomed.</summary>
  /// <param name="machine">The bench's <c>type</c> variant.</param>
  /// <returns>The frame, or null for the bolt cutter, whose spindles only spin.</returns>
  public static float? StrikeFrame(string machine) =>
    machine == BlockFastenerBench.NailCutter ? 44f
    : machine == BlockFastenerBench.Riveter ? 17f
    : null;

  /// <summary>The radians the run node still turns before <see cref="Clip"/> reaches <paramref name="strikeFrame"/>.</summary>
  /// <param name="nodeAngleRad">The node's signed, unwrapped angle, radians.</param>
  /// <param name="sign">+1 or -1 from <see cref="Sign"/>.</param>
  /// <param name="senseSign">+1 when the node's angle rises, -1 when it falls.</param>
  /// <param name="strokeRad">Radians of the node's turn in one stroke, above 0.</param>
  /// <param name="strikeFrame">The frame to reach, 0 inclusive to <see cref="ClipFrames"/> exclusive.</param>
  /// <returns>Above 0 and at most <paramref name="strokeRad"/>; a node standing on the strike has a whole stroke
  /// to go.</returns>
  public static float StrikeDistance(
    double nodeAngleRad,
    float sign,
    float senseSign,
    float strokeRad,
    float strikeFrame
  ) {
    DriveClip stroke = Stroke(strokeRad);
    return (float)
      DrivePose.DriveToReach(
        DrivePose.Phase(nodeAngleRad, (int)sign, stroke),
        stroke.PhaseOf(strikeFrame),
        sign * senseSign > 0,
        stroke,
        onWithinDriveRad: 1e-4
      );
  }

  /// <summary>The frame of the bench's <c>cycle</c> clip for how far the work is through its stroke.</summary>
  /// <param name="progress">0 to 1, from the stroke's progress.</param>
  /// <returns>0 to the clip's last key, <see cref="ClipFrames"/> less one.</returns>
  public static float CycleFrame(float progress) =>
    DrivePose.ProgressFrame(progress, (int)ClipFrames);

  /// <summary>The sense in which the run node's turn plays <see cref="Clip"/>, so the drive groups turn with the
  /// line the port couples to. The nail cutter's shaft is drawn along x and turns about the shape's +x for a rising
  /// frame; the riveter's and the bolt cutter's lie along z and turn about +z.</summary>
  /// <param name="machine">The bench's <c>type</c> variant.</param>
  /// <param name="rotateYDeg">The block's shape rotation about Y, a multiple of 90 degrees.</param>
  /// <returns>For the nail cutter +1 at 0 and 270 degrees, -1 at 90 and 180; for the riveter and the bolt cutter +1
  /// at 0 and 90, -1 at 180 and 270.</returns>
  public static float Sign(string machine, float rotateYDeg) =>
    DrivePose.Sense(
      machine == BlockFastenerBench.NailCutter ? DrawnAxis.X : DrawnAxis.Z,
      rotateYDeg
    );
}
