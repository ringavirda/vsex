using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockNetworkEnergy;

/// <summary>
/// The motion half of the cast-iron mpenergy shafting: how a run's shaft speed becomes an animation
/// playback rate, and which way a bevel branch turns.
/// </summary>
public static class EnergyAnim {
  /// <summary>Fraction of <c>omega_max</c> below which a shaft reads as stopped.</summary>
  private const float StoppedFraction = 0.01f;

  /// <summary>Animation playback multiplier for a shaft turning at <paramref name="omega"/> rad/s, for a
  /// clip authored as one revolution. Never negative.</summary>
  public static float SpinSpeed(float omega) =>
    omega > 0f ? omega / GameMath.TWOPI : 0f;

  /// <summary>Whether a shaft at <paramref name="omega"/> is turning fast enough to animate, given the run's
  /// ceiling <paramref name="maxSpeed"/>. See <see cref="StoppedFraction"/>.</summary>
  public static bool IsTurning(float omega, float maxSpeed) =>
    omega > maxSpeed * StoppedFraction;

  /// <summary>Which way a bevel branch onto <paramref name="branchFace"/> turns relative to the driving
  /// shaft: <c>+1</c> same sense, <c>-1</c> reversed.</summary>
  public static int BranchSpinSign(BlockFacing branchFace) =>
    branchFace.Normali.X + branchFace.Normali.Y + branchFace.Normali.Z > 0
      ? -1
      : 1;
}
