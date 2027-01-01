using System;
using ExpandedLib.Catalogues;

namespace ExpandedLib.Industry.Pipes;

/// <summary>
/// Live state of a pipe run: exactly one medium, gas (Air, Steam, Exhaust) or liquid (Water). A
/// gas's <see cref="Pressure"/> is the uncapped volume ratio <c>Volume / MaxVolume</c>; a
/// liquid's is set by the pump.
/// </summary>
public class PipeNetworkState {
  /// <summary>Content currently held by the network, in litres (gas or water).</summary>
  public float Volume { get; set; }

  /// <summary>Maximum the network can hold at 1 atm (<see cref="IndustryValues.LitresPerPipe"/> per pipe node).</summary>
  public float MaxVolume { get; set; }

  /// <summary>Temperature (C) of the content, injected by the producing source.</summary>
  public float Temperature { get; set; } = 20f;

  /// <summary>Current medium: "Air", "Steam", "Exhaust", "Water", or "" when empty.</summary>
  public string MediumType { get; set; } = "";

  /// <summary>Pressure in atm: for a gas the uncapped <c>Volume / MaxVolume</c>; for a liquid the
  /// fill ratio until brim-full, then <see cref="FeedPressure"/>.</summary>
  public float Pressure { get; set; }

  /// <summary>
  /// <see cref="Pressure"/> (atm) as the last network tick left it, after leaks and vents; produce
  /// and consume calls leave it until the next tick. Restored, merged and split runs start at their
  /// <see cref="Pressure"/>, a run first charged since the tick at 0. Not saved.
  /// </summary>
  public float SettledPressure { get; set; }

  /// <summary>
  /// The highest <see cref="Pressure"/> (atm) a gas run stood at over its last two network seconds, leaks
  /// and vents taken; <see cref="SettledPressure"/> while it leaks. Set each network tick. Null until the
  /// third tick of a restored, merged, split or first charged run. Not saved.
  /// </summary>
  public float? SupplyPressure { get; private set; }

  // Capacity in litres of the run a restored pool was saved by; 0 once the pool is sized to its run.
  internal float RestoredCapacity { get; set; }

  /// <summary>Pump-commanded feed pressure (atm) for a liquid run; realised as
  /// <see cref="Pressure"/> only once brim-full. Unused for gas.</summary>
  public float FeedPressure { get; set; }

  /// <summary>Number of open-ended connectors (leaks) on the network.</summary>
  public int OpeningsCount { get; set; } = 0;

  /// <summary>Throughput in L/s: the greater of produced and consumed volume over the last
  /// second.</summary>
  public float FlowRate { get; set; } = 0f;

  // The lowest pressure (atm) the last two network ticks left the run at, and the greatest flow (L/s) either passed,
  // unsmoothed. A run ticked once, or read from a save and ticked once, reads 0 atm.
  internal float HeldPressure { get; set; }
  internal float PassedFlow { get; set; }

  // The change of HeldPressure, in atm, that is told to the clients.
  internal const float PressureStepAtm = 0.0005f;

  // Highest pressure (atm) since the last network tick, and between the two before it; null before the first
  // and second tick. A network second can pass with no producer tick in it, never two.
  private float? _highest;
  private float? _highestLast;

  private float _tickPressure;
  private float _tickFlow;

  /// <summary>Starts the run settled at its <see cref="Pressure"/>, its <see cref="SupplyPressure"/> not yet
  /// known.</summary>
  internal void StartSettled() {
    SettledPressure = Pressure;
    SupplyPressure = null;
    _highest = null;
    _highestLast = null;
  }

  /// <summary>Takes the <see cref="Pressure"/> a producer left into the next <see cref="SupplyPressure"/>.</summary>
  internal void NoteFed() {
    if (_highest is { } highest)
      _highest = Math.Max(highest, Pressure);
  }

  /// <summary>Takes one network tick into <see cref="SupplyPressure"/>, <see cref="HeldPressure"/> and
  /// <see cref="PassedFlow"/>.</summary>
  /// <param name="flow">L/s the tick passed; its pressure is <see cref="SettledPressure"/>.</param>
  /// <returns>Whether either figure moved by more than <see cref="PressureStepAtm"/> or 0.01 L/s.</returns>
  internal bool CloseTick(float flow) {
    SupplyPressure =
      _highest is { } now && _highestLast is { } last
        ? (IsLeaking ? SettledPressure : Math.Max(now, last))
        : null;
    _highestLast = _highest;
    _highest = SettledPressure;
    float held = Math.Min(_tickPressure, SettledPressure);
    float passed = Math.Max(_tickFlow, flow);
    _tickPressure = SettledPressure;
    _tickFlow = flow;
    if (
      Math.Abs(HeldPressure - held) <= PressureStepAtm
      && Math.Abs(PassedFlow - passed) <= 0.01f
    )
      return false;
    HeldPressure = held;
    PassedFlow = passed;
    return true;
  }

  /// <summary>Whether the network currently carries a liquid, resolved through
  /// <see cref="ExLiquids.Taxonomy"/>.</summary>
  public bool IsLiquid => ExLiquids.Taxonomy.IsLiquid(MediumType);

  /// <summary>Whether the network has any open-ended connectors.</summary>
  public bool IsLeaking => OpeningsCount > 0;

  /// <summary>Gas pressure (atm) for a given pool state.</summary>
  public static float ComputeGasPressure(
    float currentVolume,
    float maxVolume
  ) => maxVolume > 0f ? currentVolume / maxVolume : 0f;

  /// <summary>Liquid pressure (atm): the fill ratio <c>Volume / MaxVolume</c> while below
  /// capacity, or the pump-set <paramref name="feedPressure"/> once brim-full.</summary>
  public static float ComputeLiquidPressure(
    float currentVolume,
    float maxVolume,
    float feedPressure
  ) =>
    maxVolume <= 0f ? 0f
    : currentVolume >= maxVolume - 0.001f ? feedPressure
    : currentVolume / maxVolume;
}
