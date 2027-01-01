using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>
/// Every committed trace of smex replayed on this build. A trace is <c>same</c>, or
/// <c>expected-different</c> with the change of the port that is meant to move it. A row asserts the
/// first tick that differs and the fields that differ (<see cref="TraceDiff"/>), so a trace that starts
/// or stops differing fails its row.
/// </summary>
public class MachineTraceReplayTests {
  private const string Same = TraceReplay.Same;
  private const string Expected = "expected-different";

  /// <summary>Industry's passive gas cooling, 2 deg C/s toward 20 deg C. ppex has it since 0.7.0; the committed
  /// trace was recorded before.</summary>
  private const string Cooling = "cooling";

  private static readonly MachinePinTests Machine = new();
  private static readonly MoltenPinTests Molten = new();

  private static readonly Dictionary<string, Action> Scenes = new() {
    ["machine-cowper-exhaust"] = () =>
      Machine.Exhaust_at_900_through_five_pipes_heats_a_cowper_core_to_80_in_a_minute(),
    ["machine-boiler-watt"] = () =>
      Machine.A_boiling_boiler_runs_a_watt_engine_49_seconds_of_a_minute_through_a_ten_pipe_main(),
    ["machine-blower-load"] = () =>
      Machine.The_blower_port_carries_the_shaft_load_of_the_main_pressure(),
    ["molten-rate"] = () =>
      Molten.A_full_start_hands_its_neighbour_a_hundred_units_in_one_tick(),
    ["molten-reach-10"] = () =>
      Molten.A_fed_ten_cell_run_reaches_its_far_cell_on_the_ninth_tick_and_fills_it(),
    ["molten-minimum-canal"] = () =>
      Molten.A_raised_minimum_holds_a_nine_unit_gap_between_canal_cells(),
    ["molten-minimum-pedestal"] = () =>
      Molten.A_raised_minimum_still_lets_a_pedestal_take_a_nine_unit_remainder(),
    ["molten-pedestal-fill"] = () =>
      Molten.A_fed_pedestal_fills_its_mold_on_the_fifth_tick(),
    ["molten-cooling"] = () =>
      Molten.A_canal_cell_of_iron_at_1700_cools_as_the_game_version_decays_it(),
    ["sequence-canal-seed1"] = () =>
      new CanalSequence(1).Run("sequence-canal-seed1"),
    ["sequence-canal-seed2"] = () =>
      new CanalSequence(2).Run("sequence-canal-seed2"),
    ["sequence-canal-seed3"] = () =>
      new CanalSequence(3).Run("sequence-canal-seed3"),
  };

  /// <summary>Trace, verdict, cause, first tick that differs, fields that differ.</summary>
  public static TheoryData<string, string, string, int, string> Verdicts() =>
    new()
    {
      { "machine-cowper-exhaust", Expected, Cooling, 1, "core,temp" },
      { "machine-boiler-watt", Same, "", 0, "" },
      { "machine-blower-load", Same, "", 0, "" },
      { "molten-rate", Same, "", 0, "" },
      { "molten-reach-10", Same, "", 0, "" },
      { "molten-minimum-canal", Same, "", 0, "" },
      { "molten-minimum-pedestal", Same, "", 0, "" },
      { "molten-pedestal-fill", Same, "", 0, "" },
      { "molten-cooling", Same, "", 0, "" },
      { "sequence-canal-seed1", Same, "", 0, "" },
      { "sequence-canal-seed2", Same, "", 0, "" },
      { "sequence-canal-seed3", Same, "", 0, "" },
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
      "smex",
      Verdicts().Select(row => (string)row[0]),
      Scenes.Keys
    );
}
