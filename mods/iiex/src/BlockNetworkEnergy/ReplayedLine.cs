using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ExpandedLib.FastForwarding;
using ExpandedLib.Helpers;
using Vintagestory.GameContent.Mechanics;

namespace IronIndustryExpanded.BlockNetworkEnergy;

/// <summary>The turning of a vanilla line through the steps of a fast-forward replay: a step turns the line one second, however many
/// machines on it read that step and in whatever groups they replay.</summary>
internal sealed class ReplayedLine {
  // Server ticks a second of the vanilla mechanical network's own listener (20 ms).
  private const int TicksPerSecond = 50;

  private const double StepHours = 1.0 / GameTime.MachineSecondsPerHour;

  private static readonly ConditionalWeakTable<
    MechanicalNetwork,
    ReplayedLine
  > Lines = new();

  // The replay steps the line has turned through one after another, the oldest first.
  private readonly List<(double Hours, float AngleRad)> _steps = [];

  /// <summary>The line's angle at the end of the running replay step. The first call for a step runs a second of
  /// <paramref name="network"/>'s own ticks; a later one, of a machine in the same group or in one that replays the span after it, reads
  /// the angle that second left. Call inside a replay step only.</summary>
  /// <param name="network">The vanilla network.</param>
  /// <param name="startMs">Milliseconds on the caller's clock at the start of the step, which number the ticks.</param>
  /// <returns>The unwrapped angle in radians.</returns>
  public static float AngleAfterStep(MechanicalNetwork network, long startMs) =>
    Lines.GetOrCreateValue(network).Turn(network, startMs);

  private float Turn(MechanicalNetwork network, long startMs) {
    double now = FastForward.CursorHours;
    // Two groups' cursors stand a part of a step apart.
    int turned = _steps.FindLastIndex(step =>
      Math.Abs(step.Hours - now) < 0.5 * StepHours
    );
    if (turned >= 0)
      return _steps[turned].AngleRad;
    if (
      _steps.Count > 0
      && Math.Abs(now - _steps[^1].Hours - StepHours) >= 0.5 * StepHours
    )
      _steps.Clear();
    for (int tick = 1; tick <= TicksPerSecond; tick++)
      network.ServerTick(
        1f / TicksPerSecond,
        startMs * TicksPerSecond / 1000 + tick
      );
    _steps.Add((now, network.AngleRad));
    return network.AngleRad;
  }
}
