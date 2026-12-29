using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkPipe;
using IronIndustryExpanded.Tests;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Network-math regressions driven directly against <see cref="PipeNetwork"/>, without a spatial world.</summary>
public class MediumReclaimRegressionTests {
  /// <summary>Over-pressure survives a node remove-and-readd (split then merge).</summary>
  [Fact]
  public void Over_pressure_survives_a_node_remove_and_readd() {
    // The cast (iiex) tier: LP steam sits at 3-5 atm, above the riveted tier's burst rating.
    var (w, net) = PipeTestWorld.LiveRun(5, "steel", capEnds: true);
    // Charge well above 1 atm (maxVolume = 5 * 30 = 150 L; ~3 atm).
    PipeTestWorld.Saturate(
      net,
      150f,
      "Steam",
      w.Accessor,
      maxOutputPressure: 5f
    );
    Assert.True(net.State!.Pressure > 2.5f);

    // Removes then re-adds a node with no tick between, isolating the merge/split clamp.
    var mid = new BlockPos(0, 0, 2);
    w.RemoveNode(mid);
    w.AddNode(mid, "pipe");

    var rejoined = w.NetworkAt(new BlockPos(0, 0, 0))!;
    Assert.True(
      ((PipeNetworkState)rejoined.State!).Pressure > 1.5f,
      "the re-walked run was dumped back toward 1 atm (over-pressure clamp regression)"
    );
  }

  /// <summary>An empty run (Volume 0) accepts a new medium before its 3-second label-clear delay expires.</summary>
  [Fact]
  public void A_drained_run_accepts_the_other_medium_before_the_label_clears() {
    var w = new TestWorld();
    var net = PipeTestWorld.LooseNet(w.Networks, 3); // MaxVolume 90

    net.TryProduceLiquid(60f, 20f, 1f, w.Accessor);
    Assert.Equal(60f, net.TryConsumeLiquid(999f, w.Accessor), 3);
    Assert.Equal(0f, net.State!.Volume, 3);
    Assert.Equal("Water", net.State.MediumType); // stale display label survives

    bool ok = net.TryProduceGas(45f, 150f, "Steam", w.Accessor);

    Assert.True(ok, "an empty run must let a new medium re-claim it");
    Assert.Equal("Steam", net.State!.MediumType);
    Assert.Equal(45f, net.State.Volume, 3);
  }

  /// <summary>The mirror case: a drained but still-labelled gas run accepts water.</summary>
  [Fact]
  public void A_drained_gas_run_accepts_water_before_the_label_clears() {
    var w = new TestWorld();
    var net = PipeTestWorld.LooseNet(w.Networks, 3);

    net.TryProduceGas(45f, 150f, "Steam", w.Accessor);
    Assert.Equal(45f, net.TryConsumeGas(999f, w.Accessor), 3);
    Assert.Equal(0f, net.State!.Volume, 3);
    Assert.Equal("Steam", net.State.MediumType);

    bool ok = net.TryProduceLiquid(30f, 20f, 1f, w.Accessor);

    Assert.True(ok, "an empty run must let water re-claim it");
    Assert.Equal("Water", net.State!.MediumType);
    Assert.Equal(30f, net.State.Volume, 3);
  }

  /// <summary>A run still holding a medium rejects the other one; the guard relaxes only at Volume 0.</summary>
  [Fact]
  public void A_run_still_holding_a_medium_rejects_the_other() {
    var w = new TestWorld();
    var net = PipeTestWorld.LooseNet(w.Networks, 3);
    net.TryProduceLiquid(30f, 20f, 1f, w.Accessor); // Volume 30, "Water"

    Assert.False(net.TryProduceGas(10f, 120f, "Air", w.Accessor));
    Assert.Equal("Water", net.State!.MediumType);
  }
}
