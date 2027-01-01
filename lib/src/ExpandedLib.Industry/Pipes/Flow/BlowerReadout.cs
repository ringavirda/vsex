using System.Text;
using ExpandedLib.Helpers;
using Vintagestory.API.Config;

namespace ExpandedLib.Industry.Pipes;

/// <summary>The line a finished blower shows of its own work, under the readout of its main
/// (<see cref="PipeReadout"/>).</summary>
public static class BlowerReadout {
  // Atm under the ceiling at which a main still counts as full.
  private const float FullWithinAtm = 0.002f;

  // The share of the blower's air under which a main's flow counts as none.
  private const float NoFlowShare = 0.01f;

  /// <summary>Appends one line to <paramref name="dsc"/>: <c>blower-info-idle</c> at no air a second,
  /// <c>blower-info-blocked</c> once two network ticks running left the main at the blower's ceiling and passed under a
  /// hundredth of that air, else <c>blower-info-blowing</c> with the air a second and the whole percent of full speed.</summary>
  /// <param name="dsc">The block info appended to.</param>
  /// <param name="domain">The mod whose lang files hold the three keys.</param>
  /// <param name="main">The main blown into as the block info shows it; null when there is none.</param>
  /// <param name="litresPerSecond">Air the blower moves a second at its speed; 0 or under is a standing one.</param>
  /// <param name="fullSpeedShare">Its speed over full speed; above 1 past full speed.</param>
  /// <param name="ceilingAtm">The absolute pressure in atm the blower can raise the main to.</param>
  public static void Append(
    StringBuilder dsc,
    string domain,
    PipeNetworkState? main,
    float litresPerSecond,
    float fullSpeedShare,
    float ceilingAtm
  ) =>
    dsc.AppendLine(
      litresPerSecond <= 0f ? Lang.Get(domain + ":blower-info-idle")
      : main != null
      && main.PassedFlow <= litresPerSecond * NoFlowShare
      && main.HeldPressure >= ceilingAtm - FullWithinAtm
        ? Lang.Get(domain + ":blower-info-blocked")
      : Lang.Get(
        domain + ":blower-info-blowing",
        ExMeasure.FlowRate(litresPerSecond),
        (int)(fullSpeedShare * 100f)
      )
    );
}
