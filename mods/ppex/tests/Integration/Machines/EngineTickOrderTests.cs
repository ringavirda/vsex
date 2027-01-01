using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using BoilerState = PipesAndPowerExpanded.BlockStructures.Boiler.BlockEntityBoiler.BoilerState;

namespace PipesAndPowerExpanded.Tests;

/// <summary>
/// A Watt engine starts on a main fed to 2 atm and runs on until the main is fed to less than that by the
/// engine's own draw, wherever its own tick, the boiler's
/// and the network's fall in the second. Orders spell one second: N the network tick, B the boiler, E and
/// F the engines. On the drifting clock the machines tick every <see cref="MachineSeconds"/> and the
/// network every second, so the order goes round and about once in thirty seconds the boiler has no
/// tick between two of the network's.
/// </summary>
public class EngineTickOrderTests {
  #region Fixtures

  /// <summary>Seconds between two ticks of a machine on a live server: the first server tick past its
  /// 1000 ms.</summary>
  private const float MachineSeconds = 1.033f;

  /// <summary>Seconds the supply of a main looks back, plus the tick an engine reads it in.</summary>
  private const int StopSeconds = 3;

  /// <summary>Seconds a main at 2.5 atm takes to sink through an open end to where the engine stops, and be read.</summary>
  private const int OpenSeconds = 4;

  public static TheoryData<string> Orders() => [.. Permutations("NBE")];

  public static TheoryData<string> OrdersOfTwo() => [.. Permutations("NBEF")];

  /// <summary>Where in the machines' second the first network tick falls, in tenths.</summary>
  public static TheoryData<int> Phases() => [.. Enumerable.Range(0, 10)];

  private static IEnumerable<string> Permutations(string letters) =>
    letters.Length <= 1
      ? [letters]
      : letters.SelectMany(
        (c, i) => Permutations(letters.Remove(i, 1)).Select(rest => c + rest)
      );

  /// <summary>
  /// A Cornish boiler too low on water to make steam, with the pressure a test gives it, on an iron main
  /// that runs east over a sealed end, with one or two Watt engines with a fluid pump each on its north side.
  /// </summary>
  private sealed class Plant {
    private const float Water = 100f;

    public readonly Scene Scene = new Scene().Network(
      "pipe",
      s => new PipeNetwork(s)
    );
    public readonly BoilerFixture Boiler;
    public readonly List<EngineFixture> Engines = [];

    /// <summary>Whether each engine ran, and the boiler's pressure (atm), after every tick of the first
    /// engine.</summary>
    public readonly List<(bool[] Running, float Boiler)> Seen = [];

    private readonly BlockPos _main;
    private readonly BlockPos _end;
    private float? _held;

    /// <param name="cells">Pipes from the boiler to the sealed end; the last carries the first engine,
    /// the third the second one.</param>
    public Plant(int engines = 1, int cells = 6) {
      Scene.World.BreakRunsBlockHooks = false;
      Boiler = new BoilerFixture(Scene, new BlockPos(0, 8, 0));
      _main = Boiler.SteamPipeAttachPos;
      _end = _main.AddCopy(cells, 0, 0);
      int[] tees = [.. new[] { cells - 1, 2 }.Take(engines)];
      foreach (int x in tees)
        Engines.Add(new EngineFixture(Scene, _main.AddCopy(x, 0, -2)));
      Scene.Block(_main.DownCopy(), PpexScenes.Cap());
      for (int x = 0; x < cells; x++)
        EnginePlant.Pipe(
          Scene,
          _main.AddCopy(x, 0, 0),
          x == 0 ? "de"
            : tees.Contains(x) ? "nwe"
            : "we",
          200 + x
        );
      Scene.Block(_end, PpexScenes.Cap());
      Scene.Build();
    }

    public PipeNetwork Run => Scene.NetworkAt<PipeNetwork>(_main)!;

    private float RunLitres => Run.Nodes.Count * IndustryValues.LitresPerPipe;

    /// <summary>The pressure (atm) of the supply a running engine stops under: 2 atm less its own draw of a
    /// tick of <paramref name="dt"/> seconds as a pressure over the main.</summary>
    public float StopsUnder(float dt = 1f) =>
      PpexValues.WattEngineEngagePressure
      - PpexValues.WattEngineSteamRate * dt / RunLitres;

    /// <summary>Litres of steam space in the boiler.</summary>
    private static float Space => PpexValues.CornishBoilerCapacity - Water;

    /// <summary>Has every tick of the boiler leave it and the main at <paramref name="atm"/>, or, with
    /// null, at what is left in them.</summary>
    public Plant Hold(float? atm) {
      _held = atm;
      if (atm is { } first)
        Boiler.Prime(BoilerState.Boiling, Water, first * Space);
      return this;
    }

    /// <summary>Opens the main's sealed end to air.</summary>
    public void Open() => Scene.World.Place(_end, Scene.World.Air);

    /// <summary>Runs <paramref name="seconds"/> seconds in <paramref name="order"/>.</summary>
    public Plant InOrder(string order, int seconds) {
      for (int s = 0; s < seconds; s++)
        foreach (char slot in order)
          Fire(slot, 1f);
      return this;
    }

    /// <summary>Runs <paramref name="seconds"/> seconds on the drifting clock, the first network tick
    /// <paramref name="phase"/> tenths into the machines' second.</summary>
    /// <param name="apart">Seconds between the ticks of two machines next to each other in
    /// <paramref name="order"/>; null spreads them evenly over the second.</param>
    public Plant Drifting(
      string order,
      int phase,
      int seconds,
      float? apart = null
    ) {
      var next = order
        .Select((_, i) => i * (apart ?? 1f / order.Length))
        .ToArray();
      float network = phase / 10f + 0.01f;
      while (network < seconds || next.Min() < seconds) {
        int due = Array.IndexOf(next, next.Min());
        if (network < next[due]) {
          Fire('N', 1f);
          network += 1f;
        } else {
          Fire(order[due], MachineSeconds);
          next[due] += MachineSeconds;
        }
      }
      return this;
    }

    private void Fire(char slot, float dt) {
      switch (slot) {
        case 'N':
          Scene.World.Tick(1);
          break;
        case 'B':
          ReflectionHelpers.SetField(Boiler.Be, "_shutdownSeconds", 0f);
          if (_held is { } atm)
            Boiler.Prime(
              BoilerState.Boiling,
              Water,
              atm * (Space + RunLitres) - (Run.State?.Volume ?? 0f)
            );
          TickSlots.Fire(Scene.World, Boiler.Be, dt);
          break;
        default:
          EngineFixture engine = Engines[slot - 'E'];
          TickSlots.Fire(Scene.World, engine.Engine, dt);
          TickSlots.Fire(Scene.World, engine.Pump, dt);
          if (slot == 'E')
            Seen.Add(
              (
                [.. Engines.Select(e => e.Engine.IsRunning)],
                Boiler.Be.InternalPressure
              )
            );
          break;
      }
    }
  }

  /// <summary>Fails unless every engine runs in each of <paramref name="seen"/>, or stands in each.</summary>
  private static void Always(
    bool running,
    IEnumerable<(bool[] Running, float Boiler)> seen
  ) =>
    Assert.All(
      seen,
      s => Assert.All(s.Running, now => Assert.Equal(running, now))
    );

  private static Plant Started(int engines = 1, int cells = 6) =>
    new Plant(engines, cells).Hold(2.5f);

  /// <summary>
  /// Fails unless the engine of <paramref name="plant"/>, its boiler sinking from over 2 atm, ran until the
  /// boiler was under <paramref name="under"/> atm, stopped within <see cref="StopSeconds"/> of its own ticks and never
  /// ran again.
  /// </summary>
  private static void StopsOnce(Plant plant, float under) {
    int ran = plant.Seen.FindIndex(s => s.Running[0]);
    int sunk = plant.Seen.FindIndex(s => s.Boiler < under);
    int stopped = plant.Seen.FindIndex(ran + 1, s => !s.Running[0]);
    Assert.InRange(ran, 0, 5);
    Assert.True(sunk > ran + 5, $"under {under} atm at {sunk}, ran from {ran}");
    Assert.InRange(stopped, sunk, sunk + StopSeconds);
    Always(false, plant.Seen.Skip(stopped));
  }

  #endregion

  #region A boiler that keeps its pressure

  // Fails when the engine adds its own draw back to a reading that already lacks it, or loses it twice.
  [Theory]
  [MemberData(nameof(Orders))]
  public void An_engine_runs_on_to_its_margin_and_stops_under_it_in_every_order(
    string order
  ) {
    var plant = Started().InOrder(order, 6);
    Always(true, plant.Seen.TakeLast(1));

    int over = plant.Seen.Count;
    plant.Hold(plant.StopsUnder() + 0.01f).InOrder(order, 20);
    Always(true, plant.Seen.Skip(over));

    int under = plant.Seen.Count;
    plant.Hold(plant.StopsUnder() - 0.01f).InOrder(order, 20);
    Always(false, plant.Seen.Skip(under + StopSeconds));
  }

  // Fails when a running engine adds its own draw to a reading that already lacks it (settled + own).
  [Theory]
  [MemberData(nameof(Phases))]
  public void An_engine_runs_on_to_its_margin_and_stops_under_it_as_the_order_drifts(
    int phase
  ) {
    var plant = Started().InOrder("BNE", 6);
    int over = plant.Seen.Count;
    plant
      .Hold(plant.StopsUnder(MachineSeconds) + 0.01f)
      .Drifting("BE", phase, 90);
    Always(true, plant.Seen.Skip(over));

    int under = plant.Seen.Count;
    plant
      .Hold(plant.StopsUnder(MachineSeconds) - 0.01f)
      .Drifting("BE", phase, 90);
    Always(false, plant.Seen.Skip(under + StopSeconds));
  }

  // Fails when an engine that stands is given the margin of a running one.
  [Theory]
  [MemberData(nameof(Orders))]
  public void An_engine_does_not_start_under_two_atm_in_any_order(string order) {
    var plant = new Plant().Hold(1.99f).InOrder(order, 20);

    Always(false, plant.Seen);
  }

  // Fails when a network second that opens on the engine's draw and ends without a boiler tick is judged on
  // itself alone.
  [Fact]
  public void An_engine_that_ticks_right_after_its_boiler_runs_on_as_the_order_drifts() {
    var plant = Started().InOrder("BNE", 6);
    int over = plant.Seen.Count;
    plant
      .Hold(plant.StopsUnder(MachineSeconds) + 0.01f)
      .Drifting("BE", phase: 0, seconds: 90, apart: 0.015f);

    Always(true, plant.Seen.Skip(over));
  }

  // Fails when an engine is judged without its own draw but with the other's.
  [Theory]
  [MemberData(nameof(OrdersOfTwo))]
  public void Two_engines_on_one_main_run_and_stop_together_in_every_order(
    string order
  ) {
    var plant = Started(engines: 2).InOrder(order, 6);

    int over = plant.Seen.Count;
    plant.Hold(plant.StopsUnder() + 0.01f).InOrder(order, 20);
    Always(true, plant.Seen.Skip(over));

    int under = plant.Seen.Count;
    plant.Hold(plant.StopsUnder() - 0.01f).InOrder(order, 20);
    Always(false, plant.Seen.Skip(under + StopSeconds + 1));
  }

  // Fails when an engine is judged without its own draw but with the other's.
  [Theory]
  [MemberData(nameof(Phases))]
  public void Two_engines_on_one_main_run_on_as_the_order_drifts(int phase) {
    var plant = Started(engines: 2).InOrder("BNEF", 6);
    int over = plant.Seen.Count;
    plant
      .Hold(plant.StopsUnder(MachineSeconds) + 0.01f)
      .Drifting("EBF", phase, 90);

    Always(true, plant.Seen.Skip(over));
  }

  // Fails when the length of the main moves the pressure an engine stops at.
  [Theory]
  [MemberData(nameof(Orders))]
  public void An_engine_far_from_its_boiler_runs_and_stops_at_the_same_pressure(
    string order
  ) {
    var plant = Started(cells: 40).InOrder(order, 20);
    plant.Hold(plant.StopsUnder() + 0.01f).InOrder(order, 30);
    Always(true, plant.Seen.Skip(10));

    int under = plant.Seen.Count;
    plant.Hold(plant.StopsUnder() - 0.01f).InOrder(order, 20);
    Always(false, plant.Seen.Skip(under + StopSeconds));
  }

  #endregion

  #region A main just loaded

  // Fails when a running engine whose main's supply is not yet known does not add its own draw back.
  [Theory]
  [MemberData(nameof(Orders))]
  public void An_engine_runs_on_through_the_seconds_after_a_load(string order) {
    var plant = Started().Hold(2.01f).InOrder(order, 6);
    plant.Run.RestoreState(plant.Run.State);

    int loaded = plant.Seen.Count;
    plant.InOrder(order, 6);

    Always(true, plant.Seen.Skip(loaded));
  }

  #endregion

  #region A boiler that sinks

  // Fails when the engine stops early, runs on far under its margin, or starts again on the way down.
  [Theory]
  [MemberData(nameof(Orders))]
  public void An_engine_on_a_sinking_boiler_stops_once_in_every_order(
    string order
  ) {
    var plant = Started().InOrder(order, 1);
    plant.Hold(null).InOrder(order, 40);
    StopsOnce(plant, plant.StopsUnder());
  }

  // Fails when the engine stops early, runs on far under its margin, or starts again on the way down.
  [Theory]
  [MemberData(nameof(Phases))]
  public void An_engine_on_a_sinking_boiler_stops_once_as_the_order_drifts(
    int phase
  ) {
    var plant = Started().InOrder("BNE", 1);
    plant.Hold(null).Drifting("BE", phase, 40);
    StopsOnce(plant, plant.StopsUnder(MachineSeconds));
  }

  #endregion

  #region A main of another gas

  // Fails when the engine takes the supply of any gas for steam.
  [Fact]
  public void An_engine_stands_on_a_main_of_air() {
    var plant = new Plant();

    for (int s = 0; s < 6; s++) {
      plant.Run.TryProduceGas(
        600f,
        20f,
        "Air",
        plant.Scene.World.Accessor,
        maxOutputPressure: 3f
      );
      plant.InOrder("NE", 1);
    }

    Assert.Equal(3f, plant.Run.State!.SupplyPressure!.Value, 3);
    Always(false, plant.Seen);
  }

  #endregion

  #region A main opened to air

  // Fails when an open main is judged on the pressure it was fed to before (the IsLeaking arm of
  // PipeNetworkState.CloseTick).
  [Theory]
  [MemberData(nameof(Orders))]
  public void An_engine_stops_when_its_main_is_opened_to_air(string order) {
    var plant = Started().InOrder(order, 6);
    Always(true, plant.Seen.TakeLast(1));

    int open = plant.Seen.Count;
    plant.Hold(null).Open();
    plant.InOrder(order, 20);

    Always(false, plant.Seen.Skip(open + OpenSeconds));
  }

  #endregion
}
