using System;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The game hands a server's stall whole to the next tick. A fitting that ticks by itself moves no more in a tick of
/// 40 s than in one of 2 s.
/// </summary>
public sealed class StalledTickTests {
  private const float Stall = 40f;
  private const float Longest = 2f;

  /// <summary>Litres the hand pump lifts, or the condenser draws, in one tick of <paramref name="dt"/> s.</summary>
  private static float Moved(string fitting, float dt) {
    var scene = new Scene().Network("pipe", s => new PipeNetwork(s));
    var at = new BlockPos(0, 8, 0);
    Func<float> litres;
    if (fitting == "manualfluidpump") {
      var plant = new ManualPumpPlant(scene, at);
      scene.Build();
      plant.FillPond(20f);
      plant.Pump.OnPumpStart();
      litres = () => plant.OutputVolume;
    } else {
      var plant = new CondenserPlant(scene, at);
      scene.Build();
      plant.ChargeSteam(300f).ChargeFeedWater(20f);
      litres = () => -plant.SteamVolume;
    }
    float before = litres();
    scene.World.FireBlockEntityTicks(dt);
    return litres() - before;
  }

  // Fails when BEBehaviorFastForward hands the live tick its whole dt.
  [Theory]
  [InlineData("manualfluidpump")]
  [InlineData("steamcondenser")]
  public void A_stalled_tick_moves_what_two_seconds_do(string fitting) {
    float second = Moved(fitting, 1f);
    Assert.True(second > 0f);
    Assert.Equal(2 * second, Moved(fitting, Longest), 2);
    Assert.Equal(2 * second, Moved(fitting, Stall), 2);
  }
}
