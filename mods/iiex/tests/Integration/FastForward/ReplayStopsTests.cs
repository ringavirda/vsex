using ExpandedLib;
using ExpandedLib.Industry;
using ExpandedLib.Testing;
using Xunit;
using BoilerState = IronIndustryExpanded.Structures.Steam.Boilers.BlockEntityBoiler.BoilerState;

namespace IronIndustryExpanded.Tests;

/// <summary>A machine's stops fire inside a replay as they do live: the replay runs the same ticks.</summary>
public class ReplayStopsTests {
  private const int GapSeconds = 120;

  private static BoilerRig Rig() {
    var rig = new BoilerRig();
    rig.ChargeBed(BoilerRig.DefaultFuel, units: 1)
      .SetState(BoilerState.Boiling)
      .SetWater(1000f)
      .SetSteam(500f);
    return rig;
  }

  // Fails when the boiler is declared Off: its tick then runs on GT's capped span and the bed outlives the gap.
  [Fact]
  public void A_boiler_runs_out_inside_a_gap() {
    var live = Rig();
    live.Tick(1f, GapSeconds - 1);
    float beforeLast = live.WaterVolume;
    live.Tick();
    float perTick = beforeLast - live.WaterVolume;

    var replayed = Rig();
    replayed.World.AdvanceHours(1);
    replayed.World.Tick();

    Assert.Equal(0, replayed.Bed.Units);
    Assert.False(replayed.Lit);
    Assert.True(replayed.WaterVolume < 1000f);
    float evaporated = IndustryValues.EvaporationLitresPerDay / 24f;
    Assert.InRange(
      replayed.WaterVolume,
      live.WaterVolume - evaporated - System.Math.Abs(perTick),
      live.WaterVolume + System.Math.Abs(perTick)
    );
  }
}
