using ExpandedLib.Industry.Pipes;

namespace PipesAndPowerExpanded.Helpers;

/// <summary>
/// The pressure machines read from a gas run: the figure the run's last network tick settled at,
/// standing for the whole second until the next, so every machine reading it in that second reads
/// the same figure whichever order the game ticks them in. The run's own
/// <see cref="PipeNetworkState.Pressure"/> is a live figure instead, moving with every machine that
/// feeds or draws the run.
/// </summary>
public static class GasLine {
  /// <summary>
  /// The pressure (atm) <paramref name="run"/> settled at in its last network tick
  /// (<see cref="PipeNetworkState.SettledPressure"/>). 0 for no run, a run holding nothing and a
  /// water run; 0 also for a run first charged since the last network tick.
  /// </summary>
  public static float Pressure(PipeNetwork? run) =>
    run?.State is { IsLiquid: false } state ? state.SettledPressure : 0f;

  /// <summary>
  /// The pressure (atm) a machine's working pressure is judged on, the same in every order of ticks: what
  /// <paramref name="run"/> is fed to (<see cref="PipeNetworkState.SupplyPressure"/>) with
  /// <paramref name="own"/> added as a pressure over the run's capacity, so a machine that runs goes on
  /// until its supply is under its working pressure by its own draw. While a run's supply is not yet known,
  /// its <see cref="Pressure"/> stands in for it. 0 for no run and a water run.
  /// </summary>
  /// <param name="own">Litres the reading machine drew in its last tick; 0 for one that stood.</param>
  public static float Supply(PipeNetwork? run, float own) =>
    run?.State is not { IsLiquid: false } state
      ? 0f
      : (state.SupplyPressure ?? state.SettledPressure)
        + (state.MaxVolume > 0f ? own / state.MaxVolume : 0f);
}
