using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace PipesAndPowerExpanded.Tests;

/// <summary>
/// Every committed trace of ppex replayed on this build. A trace is <c>same</c>, or
/// <c>expected-different</c> with the change of the port that is meant to move it. A row asserts the
/// first tick that differs and the fields that differ (<see cref="TraceDiff"/>), so a trace that starts
/// or stops differing fails its row.
/// </summary>
public class PipeTraceReplayTests {
  private const string Same = TraceReplay.Same;
  private const string Expected = "expected-different";

  /// <summary>Industry's passive gas cooling, 2 deg C/s toward 20 deg C. ppex has it since 0.7.0; the committed
  /// traces were recorded before.</summary>
  private const string Cooling = "cooling";

  /// <summary>Industry's passive gas cooling, and gas leaking 8 L/s per open end at 1 atm in
  /// proportion to the run's pressure until an unfed run under 1.005 atm empties, where the
  /// published ppex lost a flat 8 L a tick whatever its open ends.</summary>
  private const string CoolingAndLeak = "cooling-and-leak-per-end";

  private static readonly PipePinTests Pipe = new();
  private static readonly PipeNetworkDiffPinTests Diff = new();

  private static readonly Dictionary<string, Action> Scenes = new() {
    ["pipe-charge-iron"] = () =>
      Pipe.A_sealed_run_charges_to_its_weakest_burst_rating("iron", 5f, 1500f),
    ["pipe-charge-steel"] = () =>
      Pipe.A_sealed_run_charges_to_its_weakest_burst_rating(
        "steel",
        10f,
        3000f
      ),
    ["pipe-charge-mixed"] = () =>
      Pipe.A_sealed_run_charges_to_its_weakest_burst_rating("mixed", 5f, 1500f),
    ["pipe-burst-iron"] = () =>
      Pipe.A_run_held_at_its_rating_loses_one_weakest_pipe_on_the_thirtieth_second(
        "iron"
      ),
    ["pipe-burst-steel"] = () =>
      Pipe.A_run_held_at_its_rating_loses_one_weakest_pipe_on_the_thirtieth_second(
        "steel"
      ),
    ["pipe-burst-mixed"] = () =>
      Pipe.A_run_held_at_its_rating_loses_one_weakest_pipe_on_the_thirtieth_second(
        "mixed"
      ),
    ["pipe-throughput-500"] = () =>
      Pipe.Five_hundred_litres_a_second_cross_a_ten_pipe_run(),
    ["pipe-leak-gas-1"] = () =>
      Pipe.An_open_run_under_one_atmosphere_empties_once_unfed(1),
    ["pipe-leak-gas-2"] = () =>
      Pipe.An_open_run_under_one_atmosphere_empties_once_unfed(2),
    ["pipe-leak-water"] = () =>
      Pipe.An_open_run_leaks_ten_litres_of_water_a_second(),
    ["pipe-chimney"] = () =>
      Pipe.A_chimney_over_a_passthrough_draws_sixteen_litres_a_second(),
    ["pipe-standing-steam"] = () =>
      Pipe.Steam_standing_a_minute_in_a_ten_pipe_run_cools_to_30(),
    ["pipe-throughput-water-250"] = () =>
      Diff.Two_hundred_fifty_litres_of_water_a_second_cross_a_ten_pipe_run(),
    ["pipe-chimney-outlet"] = () =>
      Diff.A_chimney_over_an_outlet_draws_sixteen_litres_a_second(),
    ["sequence-pipe-seed1"] = () =>
      new PipeSequence(1).Run("sequence-pipe-seed1"),
    ["sequence-pipe-seed2"] = () =>
      new PipeSequence(2).Run("sequence-pipe-seed2"),
    ["sequence-pipe-seed3"] = () =>
      new PipeSequence(3).Run("sequence-pipe-seed3"),
  };

  /// <summary>Trace, verdict, cause, first tick that differs, fields that differ.</summary>
  public static TheoryData<string, string, string, int, string> Verdicts() =>
    new()
    {
      { "pipe-charge-iron", Expected, Cooling, 1, "temp" },
      { "pipe-charge-steel", Expected, Cooling, 1, "temp" },
      { "pipe-charge-mixed", Expected, Cooling, 1, "temp" },
      { "pipe-burst-iron", Expected, Cooling, 1, "temp" },
      { "pipe-burst-steel", Expected, Cooling, 1, "temp" },
      { "pipe-burst-mixed", Expected, Cooling, 1, "temp" },
      { "pipe-throughput-500", Same, "", 0, "" },
      { "pipe-leak-gas-1", Expected, CoolingAndLeak, 1, "lines,p,temp,vol" },
      { "pipe-leak-gas-2", Expected, CoolingAndLeak, 1, "lines,p,temp,vol" },
      { "pipe-leak-water", Same, "", 0, "" },
      { "pipe-chimney", Expected, Cooling, 1, "temp" },
      { "pipe-standing-steam", Expected, Cooling, 1, "temp" },
      { "pipe-throughput-water-250", Same, "", 0, "" },
      { "pipe-chimney-outlet", Expected, Cooling, 1, "temp" },
      {
        "sequence-pipe-seed1",
        Expected,
        CoolingAndLeak,
        21,
        "lines,p,temp,vol"
      },
      {
        "sequence-pipe-seed2",
        Expected,
        CoolingAndLeak,
        7,
        "lines,medium,p,temp,vol"
      },
      {
        "sequence-pipe-seed3",
        Expected,
        CoolingAndLeak,
        7,
        "lines,medium,p,temp,vol"
      },
    };

  [Theory]
  [MemberData(nameof(Verdicts))]
  public void A_replayed_trace_differs_only_as_its_verdict_says(
    string trace,
    string verdict,
    string cause,
    int firstTick,
    string moved
  ) =>
    TraceReplay.Holds(trace, Scenes[trace], verdict, cause, firstTick, moved);

  [Fact]
  public void Every_committed_trace_has_a_verdict_and_a_scene() =>
    TraceReplay.Covers(
      "ppex",
      Verdicts().Select(row => (string)row[0]),
      Scenes.Keys
    );
}
