using System;

namespace PipesAndPowerExpanded.Helpers;

/// <summary>
/// The length of a machine's tick. The game hands a server's stall whole to the next tick, and a machine that took
/// it whole would work, wear and heat for all of it on what one second feeds and lets out.
/// </summary>
public static class StalledTick {
  /// <summary>Seconds one tick covers at most: as long as a pipe run steps at once.</summary>
  public const float MaxSeconds = 2f;

  /// <summary>The seconds of work in a tick of <paramref name="dt"/> s, <see cref="MaxSeconds"/> at most.</summary>
  public static float Cap(float dt) => Math.Min(dt, MaxSeconds);
}
