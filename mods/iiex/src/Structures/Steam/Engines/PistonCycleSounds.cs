using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Steam.Engines;

/// <summary>
/// Keyframe-driven piston sounds shared by the engines and sub-machines. Fires a swoosh at
/// <see cref="UpFrame"/> and a metal impact at <see cref="DownFrame"/> as the cycle frame crosses
/// those thresholds. Client-side.
/// </summary>
public static class PistonCycleSounds {
  /// <summary>Cycle frame where the piston tops out (torch un-equip whoosh).</summary>
  public const int UpFrame = 45;

  /// <summary>Cycle frame where the piston bottoms out (anvil merge clang).</summary>
  public const int DownFrame = 15;

  /// <summary>Plays the stroke sounds for thresholds the cycle crossed between
  /// <paramref name="lastFrame"/> and <paramref name="currentFrame"/> this tick (wrap included),
  /// scaled by <paramref name="volumeMul"/>.</summary>
  public static void Fire(
    IWorldAccessor world,
    BlockPos pos,
    float lastFrame,
    float currentFrame,
    int totalFrames,
    float volumeMul = 1f
  ) {
    if (Crossed(lastFrame, currentFrame, totalFrames, UpFrame))
      ExSounds.PlayLocal(
        world,
        pos,
        ExSounds.TorchUnequip,
        1.5f * volumeMul,
        16f * volumeMul,
        true
      );
    if (Crossed(lastFrame, currentFrame, totalFrames, DownFrame))
      ExSounds.PlayLocal(
        world,
        pos,
        ExSounds.AnvilMergeHit,
        0.2f * volumeMul,
        16f * volumeMul,
        true
      );
  }

  /// <summary>True when the cycle crossed the top-of-stroke frame (<see cref="UpFrame"/>) this tick,
  /// the point at which the cylinder vents its spent steam.</summary>
  public static bool CrossedUpStroke(float last, float cur, int totalFrames) =>
    Crossed(last, cur, totalFrames, UpFrame);

  /// <summary>True when the cycle swept across <paramref name="frame"/> this tick, wrap included; for
  /// sub-machines watching their own keyframes, such as the air blower's intake and compression.</summary>
  public static bool CrossedFrame(
    float last,
    float cur,
    int totalFrames,
    int frame
  ) => Crossed(last, cur, totalFrames, frame);

  /// <summary>True when <paramref name="threshold"/> falls in the interval the frame swept forward
  /// from <paramref name="last"/> to <paramref name="cur"/>, accounting for the loop wrap.</summary>
  private static bool Crossed(
    float last,
    float cur,
    int totalFrames,
    float threshold
  ) {
    if (totalFrames <= 1)
      return false;

    // Distance travelled forward this tick, measured on the loop.
    float delta = cur - last;
    if (delta < 0f)
      delta += totalFrames;

    // A reversed cycle also arrives as cur < last; only deltas up to half the loop count as a wrap.
    if (delta <= 0f || delta > totalFrames / 2f)
      return false;

    // Where the threshold sits ahead of `last`, on the loop.
    float offset = threshold - last;
    if (offset < 0f)
      offset += totalFrames;

    return offset > 0f && offset <= delta;
  }
}
