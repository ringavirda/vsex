using ExpandedLib.Industry.MechanicalPower;
using IronIndustryExpanded.Structures.Machines.Lathe;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Machines;

/// <summary>
/// The clips a held-feed machine's animator shows: <see cref="Cycle"/> turning with the drive, and the mounted job's
/// clip held at the cut's progress or <see cref="Idle"/>. A pure function of the station's state, so it is read without
/// a client.
/// </summary>
/// <param name="Rest">The clip held besides <see cref="Cycle"/>: the mounted job's clip, <see cref="Idle"/> with nothing
/// mounted.</param>
/// <param name="Frame">The frame <paramref name="Rest"/> is held at; 0 for <see cref="Idle"/>.</param>
internal readonly record struct HeldToolPose(string Rest, float Frame) {
  /// <summary>The rest pose: the ram or the quill home, no piece shown.</summary>
  public const string Idle = "idle";

  /// <summary>The turning clip: the drive's train, the spindle and the belt.</summary>
  public const string Cycle = "cycle";

  /// <summary>Seconds a clip takes to run back from its last frame to its first when the machine is raised.</summary>
  public const float RaiseSeconds = 1.5f;

  /// <summary>The pose of a station with <paramref name="jobClip"/> wanted for its mounted piece.</summary>
  /// <param name="jobClip">The mounted piece's job clip, or null when nothing is mounted or its job draws no clip.</param>
  /// <param name="progress">Progress of the cut, 0 to 1; values outside are clamped.</param>
  /// <param name="clipFrames">Frames in the job clip, 1 or more.</param>
  public static HeldToolPose Of(
    string? jobClip,
    double progress,
    int clipFrames
  ) =>
    jobClip is null
      ? new(Idle, 0f)
      : new(jobClip, JobFrame(progress, clipFrames));

  /// <summary>The frame a job clip stands at for <paramref name="progress"/> of the cut: the first at 0, the last at 1.</summary>
  /// <param name="progress">Progress of the cut, 0 to 1; values outside are clamped.</param>
  /// <param name="clipFrames">Frames in the clip, 1 or more.</param>
  public static float JobFrame(double progress, int clipFrames) =>
    DrivePose.ProgressFrame(progress, clipFrames);

  /// <summary>The sense the placed machine's cycle runs for its facing. A port on the drawing's x axis takes the lathe's
  /// <see cref="LathePose.TrainSign"/>: -1 at 0 and 270 degrees, +1 at 90 and 180. A port on its z axis runs +1 at 0 and
  /// 90 degrees, -1 at 180 and 270.</summary>
  /// <param name="structureAngleDeg">The block's structure angle, a multiple of 90 degrees.</param>
  /// <param name="port">The axis the drive port lies on in the drawing, x or z.</param>
  public static int SideSign(float structureAngleDeg, EnumAxis port) =>
    port == EnumAxis.Z
      ? DrivePose.Sense(DrawnAxis.Z, structureAngleDeg)
      : DrivePose.Sense(DrawnAxis.X, structureAngleDeg, keyedAgainst: true);

  /// <summary>The frame of <see cref="Cycle"/> for the drive's run angle when the clip plays
  /// <paramref name="framesPerTurn"/> frames to one turn of the drive and repeats every <paramref name="clipFrames"/>.</summary>
  /// <param name="runAngleRad">The drive node's signed, unwrapped angle, radians.</param>
  /// <param name="sense">+1 when the line turns the way the clip is keyed, -1 when it runs reversed.</param>
  /// <param name="structureAngleDeg">The block's structure angle, a multiple of 90 degrees.</param>
  /// <param name="port">The axis the drive port lies on in the drawing, x or z.</param>
  /// <param name="framesPerTurn">Frames the clip advances for one turn of the drive, above 0.</param>
  /// <param name="clipFrames">Frames in <see cref="Cycle"/>.</param>
  /// <returns>0 inclusive to <paramref name="clipFrames"/> exclusive.</returns>
  public static float CycleFrame(
    float runAngleRad,
    int sense,
    float structureAngleDeg,
    EnumAxis port,
    float framesPerTurn,
    int clipFrames
  ) =>
    DrivePose.Frame(
      runAngleRad,
      sense * SideSign(structureAngleDeg, port),
      DriveClip.ByFramesPerTurn(clipFrames, framesPerTurn)
    );
}
