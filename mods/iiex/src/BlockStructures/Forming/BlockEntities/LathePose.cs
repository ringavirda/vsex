using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.MechanicalPower;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Forming.BlockEntities;

/// <summary>
/// Which clip the lathe's animator shows besides the turning train: the wanted feed clip or <c>idle</c>. A
/// pure function of the station's state, so it is read without a client.
/// </summary>
/// <param name="Rest">The one clip that is active besides <see cref="Cycle"/>: a feed clip while the tailstock is set or a
/// piece with one is mounted, <see cref="Idle"/> otherwise.</param>
internal readonly record struct LathePose(string Rest) {
  /// <summary>The rest pose: the turret at 0, the tailstock at rest, the carrier hidden.</summary>
  public const string Idle = "idle";

  /// <summary>The turning train: Shaft2, Shaft3, Shaft4, Rail and StudPin.</summary>
  public const string Cycle = "cycle";

  /// <summary>Last frame of a feed clip (120 frames).</summary>
  public const float FeedLastFrame = 119f;

  /// <summary>Frames in <see cref="Cycle"/>.</summary>
  public const float CycleFrames = 60f;

  /// <summary>Frames of <see cref="Cycle"/> per turn of the drive shaft: Shaft2 is keyed 12 deg a frame.</summary>
  public const float FramesPerNodeTurn = 30f;

  /// <summary>Seconds the turret takes to run its whole travel home.</summary>
  public const float GlideSeconds = 2f;

  /// <summary>Frames of a feed clip's wind-in: the tailstock or the dogs from idle to their seat, the turret at rest.
  /// The cut runs on the frames after it.</summary>
  public const float WindInFrames = 20f;

  /// <summary>Voxels a second the handwheel moves the tailstock.</summary>
  public const float HandVoxelsPerSecond = 3f;

  /// <summary>Shortest wind-in in seconds, for a clip whose tailstock travels less than a second's worth or not at all.</summary>
  public const float MinWindInSeconds = 1f;

  /// <summary>Frames a second the carriage runs home.</summary>
  public const float CutRate = FeedLastFrame / GlideSeconds;

  /// <summary>The pose of a station whose mounted piece plays <paramref name="feedClip"/>.</summary>
  /// <param name="feedClip">The wanted feed clip, or null when the tailstock is home and nothing is mounted.</param>
  public static LathePose Of(string? feedClip) => new(feedClip ?? Idle);

  /// <summary>The frame of a feed clip at <paramref name="progress"/> of a pass.</summary>
  /// <param name="progress">Progress of the cut, 0 to 1; values outside are clamped.</param>
  /// <param name="back">True for a pass that runs from the far end back to the start end.</param>
  public static float PassFrame(float progress, bool back) {
    float p = System.Math.Clamp(progress, 0f, 1f);
    float span = FeedLastFrame - WindInFrames;
    return back ? FeedLastFrame - p * span : WindInFrames + p * span;
  }

  /// <summary>Frames a second a feed clip winds in at: its tailstock travel at <see cref="HandVoxelsPerSecond"/>, never
  /// in less than <see cref="MinWindInSeconds"/>.</summary>
  /// <param name="clip">The feed clip; its StaticSpindle offsetX at <see cref="WindInFrames"/> is the travel in voxels,
  /// none if it keys no such frame.</param>
  public static float WindInRate(Animation clip) {
    double travel = System.Math.Abs(
      clip.KeyFrames.FirstOrDefault(k => k.Frame == (int)WindInFrames)
        ?.Elements.GetValueOrDefault("StaticSpindle")
        ?.OffsetX
        ?? 0d
    );
    return WindInFrames
      / System.Math.Max((float)travel / HandVoxelsPerSecond, MinWindInSeconds);
  }

  /// <summary>The frame a feed clip has reached moving toward <paramref name="target"/> over <paramref name="dt"/> seconds:
  /// at <paramref name="windInRate"/> on the wind-in frames, at <see cref="CutRate"/> past them, in either direction.</summary>
  /// <param name="frame">The frame now.</param>
  /// <param name="target">The frame to reach, 0 to <see cref="FeedLastFrame"/>.</param>
  /// <param name="dt">Seconds elapsed, 0 or more.</param>
  /// <param name="windInRate">Frames a second on the wind-in frames, above 0.</param>
  public static float Glide(
    float frame,
    float target,
    float dt,
    float windInRate
  ) {
    float left = dt;
    while (left > 0f && frame != target) {
      bool up = target > frame;
      bool winding = up ? frame < WindInFrames : frame <= WindInFrames;
      float rate = winding ? windInRate : CutRate;
      float limit = target;
      if (up && winding && target > WindInFrames)
        limit = WindInFrames;
      else if (!up && !winding && target < WindInFrames)
        limit = WindInFrames;
      float needed = System.Math.Abs(limit - frame) / rate;
      if (needed > left)
        return frame + (up ? 1f : -1f) * rate * left;
      frame = limit;
      left -= needed;
    }
    return frame;
  }

  /// <summary>The frame of <see cref="Cycle"/> for the drive node's absolute angle; frame 0 is the node at angle 0,
  /// where the drive shaft's drawn lip meets its neighbour's.</summary>
  /// <param name="nodeAngleRad">The node's signed, unwrapped angle, radians.</param>
  /// <param name="sign">+1 or -1 from <see cref="TrainSign"/>.</param>
  /// <returns>0 inclusive to <see cref="CycleFrames"/> exclusive.</returns>
  public static float TrainFrame(double nodeAngleRad, float sign) =>
    DrivePose.Frame(nodeAngleRad, (int)sign, Train);

  /// <summary><see cref="Cycle"/> as the drive node plays it: <see cref="FramesPerNodeTurn"/> of its frames a turn.</summary>
  public static readonly DriveClip Train = DriveClip.ByFramesPerTurn(
    (int)CycleFrames,
    FramesPerNodeTurn
  );

  /// <summary>The sense in which the drive node's turn plays <see cref="Cycle"/>, so the drive shaft turns with the line
  /// it couples to.</summary>
  /// <param name="rotateYDeg">The block's shape rotation about Y, a multiple of 90 degrees.</param>
  /// <returns>-1 at 0 and 270 degrees, +1 at 90 and 180.</returns>
  public static float TrainSign(float rotateYDeg) =>
    // The drive shaft is drawn along x and keyed turning against a vanilla axle on the face its +x points to.
    DrivePose.Sense(DrawnAxis.X, rotateYDeg, keyedAgainst: true);
}
