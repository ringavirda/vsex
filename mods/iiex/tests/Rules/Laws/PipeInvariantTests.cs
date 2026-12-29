using System;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// Property tests over the pipe simulation: many randomized sequences of produce/consume/tick,
/// each asserting the laws that hold for all of them - finite, non-negative state; pressure never
/// past the burst ceiling; no gas created from nothing.
/// </summary>
public class PipeInvariantTests {
  private static bool Finite(float f) =>
    !float.IsNaN(f) && !float.IsInfinity(f);

  /// <summary>What breaks a sealed run's laws: a non-finite volume, pressure or temperature, a
  /// volume below zero, or a pressure over <paramref name="burstCeiling"/> in atm; null when none
  /// does.</summary>
  public static string? StateFault(
    float volume,
    float pressure,
    float temperature,
    float burstCeiling
  ) {
    if (!(Finite(volume) && Finite(pressure) && Finite(temperature)))
      return "state went non-finite";
    if (volume < -0.001f)
      return $"negative volume {volume}";
    if (pressure > burstCeiling + 0.01f)
      return $"pressure {pressure} exceeded burst ceiling {burstCeiling}";
    return null;
  }

  [Theory]
  [InlineData(1)]
  [InlineData(7)]
  [InlineData(13)]
  [InlineData(99)]
  [InlineData(1234)]
  public void Sealed_gas_run_never_goes_NaN_or_past_the_burst_ceiling(int seed) {
    var rng = new Random(seed);
    int length = rng.Next(1, 9);
    var (w, net) = PipeTestWorld.LiveRun(length, "iron", capEnds: true);
    // The rating of the tier the run is built of, in atm; the choke may hold pressure there.
    var pipe = (BlockPipe)w.Accessor.GetBlock(new BlockPos(0, 0, 0));
    float ceiling = pipe.BurstPressure;

    for (int op = 0; op < 40; op++) {
      switch (rng.Next(3)) {
        case 0:
          net.TryProduceGas(
            (float)rng.NextDouble() * 400f,
            20f + (float)rng.NextDouble() * 300f,
            "Steam",
            w.Accessor,
            maxOutputPressure: 1f + (float)rng.NextDouble() * 12f
          );
          break;
        case 1:
          net.TryConsumeGas((float)rng.NextDouble() * 400f, w.Accessor);
          break;
        default:
          w.Tick(rng.Next(1, 4));
          break;
      }

      var s = net.State;
      if (s == null)
        continue;

      string? fault = StateFault(s.Volume, s.Pressure, s.Temperature, ceiling);
      Assert.True(fault == null, $"{fault} (seed {seed}, op {op})");
    }
  }

  // An empty run must never permanently reject a fresh medium.
  [Theory]
  [InlineData(3)]
  [InlineData(64)]
  [InlineData(512)]
  [InlineData(4096)]
  public void An_empty_run_can_always_be_re_claimed_by_either_medium(int seed) {
    var rng = new Random(seed);
    var w = new TestWorld();
    var net = PipeTestWorld.LooseNet(w.Networks, rng.Next(1, 6));

    for (int op = 0; op < 60; op++) {
      switch (rng.Next(4)) {
        case 0:
          net.TryProduceGas(
            (float)rng.NextDouble() * 200f,
            20f + (float)rng.NextDouble() * 200f,
            rng.Next(2) == 0 ? "Steam" : "Air",
            w.Accessor,
            maxOutputPressure: 1f + (float)rng.NextDouble() * 3f
          );
          break;
        case 1:
          net.TryProduceLiquid(
            (float)rng.NextDouble() * 200f,
            20f,
            1f,
            w.Accessor
          );
          break;
        case 2:
          net.TryConsumeGas((float)rng.NextDouble() * 300f, w.Accessor);
          net.TryConsumeLiquid((float)rng.NextDouble() * 300f, w.Accessor);
          break;
        default:
          w.Tick(rng.Next(1, 3));
          break;
      }

      var s = net.State;
      Assert.True(
        s == null || (Finite(s.Volume) && s.Volume >= -0.001f),
        $"state went bad (seed {seed}, op {op})"
      );

      // Drained, the run keeps its last medium's label; the empty pipes must take the other one.
      bool wasLiquid = net.State?.IsLiquid ?? false;
      net.TryConsumeGas(float.MaxValue, w.Accessor);
      net.TryConsumeLiquid(float.MaxValue, w.Accessor);
      if ((net.State?.Volume ?? 0f) <= 0.001f) {
        bool claimed = wasLiquid
          ? net.TryProduceGas(10f, 100f, "Air", w.Accessor)
          : net.TryProduceLiquid(10f, 20f, 1f, w.Accessor);
        string held = wasLiquid ? "water" : "gas";
        Assert.True(
          claimed,
          $"an empty {held} run refused the other medium (seed {seed}, op {op})"
        );
        // Resets to empty before the next iteration.
        net.TryConsumeGas(float.MaxValue, w.Accessor);
        net.TryConsumeLiquid(float.MaxValue, w.Accessor);
      }
    }
  }

  // Fails when StateFault misses a NaN, a negative volume or a run over the ceiling, or names a
  // run held at it.
  [Fact]
  [PlantedDefect(typeof(PipeInvariantTests), nameof(StateFault))]
  public void A_bad_sealed_run_state_is_named() {
    Assert.Null(StateFault(10f, 2.5f, 100f, 2.5f));
    Assert.Equal("state went non-finite", StateFault(10f, 1f, float.NaN, 2.5f));
    Assert.Equal("negative volume -1", StateFault(-1f, 1f, 100f, 2.5f));
    Assert.Equal(
      "pressure 2.6 exceeded burst ceiling 2.5",
      StateFault(10f, 2.6f, 100f, 2.5f)
    );
  }

  [Theory]
  [InlineData(2)]
  [InlineData(42)]
  [InlineData(777)]
  public void Consume_never_returns_more_than_was_present(int seed) {
    var rng = new Random(seed);
    var (w, net) = PipeTestWorld.LiveRun(rng.Next(1, 6), "iron", capEnds: true);
    net.TryProduceGas(200f, 150f, "Steam", w.Accessor, maxOutputPressure: 10f);

    float beforeVol = net.State?.Volume ?? 0f;
    float drawn = net.TryConsumeGas(1_000_000f, w.Accessor); // ask for far more than exists

    Assert.True(
      drawn <= beforeVol + 0.001f,
      $"drew {drawn} from {beforeVol} (seed {seed})"
    );
    Assert.True(drawn >= 0f);
    Assert.True((net.State?.Volume ?? 0f) >= -0.001f);
  }
}
