using ExpandedLib.Testing;
using Xunit;
using BoilerState = IronIndustryExpanded.Structures.Steam.Boilers.BlockEntityBoiler.BoilerState;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the boiler's full production tick, driven through <see cref="BoilerRig"/>.</summary>
public class BoilerTickTests {
  [Fact]
  public void Rig_reports_a_constructed_boiler_over_a_charged_bed() {
    var rig = new BoilerRig();
    Assert.True(rig.Be.IsConstructed);
    Assert.True(rig.Bed.IsFull);
  }

  [Fact]
  public void Idle_starts_heating_when_fired_with_enough_water() {
    var rig = new BoilerRig().SetState(BoilerState.Idle).SetWater(400f);

    rig.Tick();

    Assert.Equal(BoilerState.Heating, rig.State);
  }

  [Fact]
  public void Idle_stays_idle_without_enough_water() {
    // The Cornish boiler needs 300 L; 100 L is below the floor.
    var rig = new BoilerRig().SetState(BoilerState.Idle).SetWater(100f);

    rig.Tick();

    Assert.Equal(BoilerState.Idle, rig.State);
  }

  [Fact]
  public void Idle_stays_idle_when_the_fire_is_out() {
    var rig = new BoilerRig()
      .SetState(BoilerState.Idle)
      .SetWater(400f)
      .ExtinguishFire();

    rig.Tick();

    Assert.Equal(BoilerState.Idle, rig.State);
  }

  [Fact]
  public void Heating_reaches_boiling_once_the_heat_up_time_elapses() {
    var rig = new BoilerRig()
      .SetState(BoilerState.Heating)
      .SetWater(400f)
      .SetHeatingSeconds(IiexValues.BoilerHeatUpSeconds - 1f);

    rig.Tick(); // crosses the heat-up threshold this tick

    Assert.Equal(BoilerState.Boiling, rig.State);
  }

  [Fact]
  public void Boiling_converts_water_into_steam() {
    var rig = new BoilerRig()
      .SetState(BoilerState.Boiling)
      .SetWater(400f)
      .SetSteam(0f);

    rig.Tick();

    Assert.True(rig.SteamVolume > 0f, "boiling should generate steam");
    // The steam pool is not asserted exactly: the open neck leaks some back out the same tick.
    float expectedWaterUse =
      IiexValues.CornishBoilerSteamPerSecond / IiexValues.SteamExpansionFactor;
    Assert.Equal(400f - expectedWaterUse, rig.WaterVolume, 2);
  }

  [Fact]
  public void A_running_boiler_shuts_down_after_the_grace_period_when_the_fire_dies() {
    var rig = new BoilerRig()
      .SetState(BoilerState.Boiling)
      .SetWater(200f)
      .SetShutdownSeconds(IiexValues.BoilerShutdownDelaySeconds)
      .ExtinguishFire();

    rig.Tick(); // pushes the shutdown timer past the grace period

    Assert.Equal(BoilerState.Idle, rig.State);
  }

  [Fact]
  public void Heating_aborts_back_to_idle_after_grace_when_water_runs_out() {
    var rig = new BoilerRig()
      .SetState(BoilerState.Heating)
      .SetWater(0f) // below the boil floor
      .SetShutdownSeconds(IiexValues.BoilerShutdownDelaySeconds);

    rig.Tick();

    Assert.Equal(BoilerState.Idle, rig.State);
  }

  // Residual steam left over from a shutdown must not block a re-fire.
  [Fact]
  public void A_boiler_re_fires_after_a_shutdown_despite_leftover_steam() {
    var rig = new BoilerRig()
      .SetState(BoilerState.Boiling)
      .SetWater(300f)
      .SetSteam(200f)
      .SetShutdownSeconds(IiexValues.BoilerShutdownDelaySeconds)
      .ExtinguishFire();
    rig.Tick();
    Assert.Equal(BoilerState.Idle, rig.State);
    Assert.True(
      rig.SteamVolume > 0f,
      "precondition: leftover steam remains in the vessel after shutdown"
    );

    rig.RelightFire().SetWater(300f).Tick();

    Assert.Equal(BoilerState.Heating, rig.State);
  }
}
