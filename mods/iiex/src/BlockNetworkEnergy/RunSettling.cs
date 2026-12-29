using System;

namespace IronIndustryExpanded.BlockNetworkEnergy;

/// <summary>Whether block info shows the speed a run is settling to.</summary>
internal static class RunSettling {
  /// <summary>Least gap (rad/s) between the present and settling speeds that shows a line: 2 rpm.</summary>
  public const float ShownGapRadS = 2f * MathF.Tau / 60f;

  /// <summary>True when <paramref name="settleRadS"/> is finite and its magnitude differs from that of
  /// <paramref name="speedRadS"/> by more than <see cref="ShownGapRadS"/>; both in rad/s at the same node.</summary>
  public static bool Shows(float speedRadS, float settleRadS) =>
    float.IsFinite(settleRadS)
    && MathF.Abs(MathF.Abs(settleRadS) - MathF.Abs(speedRadS)) > ShownGapRadS;
}
