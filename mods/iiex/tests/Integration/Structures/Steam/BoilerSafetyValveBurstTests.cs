using System;
using Xunit;
using BoilerState = IronIndustryExpanded.Structures.Steam.Boilers.BlockEntityBoiler.BoilerState;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins what a fitted safety valve does to the boiler's burst: it holds a closed run under its setting, and a fire that outruns it still bursts the vessel.</summary>
[Collection(BoilerConfigCollection.Name)]
public class BoilerSafetyValveBurstTests {
  private const float TickSeconds = 0.5f;

  private static BoilerRig Boiling(bool fitted) =>
    new BoilerRig()
      .SetState(BoilerState.Boiling)
      .SetWater(900f)
      .SetSafetyValve(fitted, 0);

  private static bool BurstWithin(BoilerRig rig, float seconds) {
    for (float t = 0f; t < seconds && !rig.Burst; t += TickSeconds)
      rig.Tick(TickSeconds);
    return rig.Burst;
  }

  private static T WithVentRate<T>(float rate, Func<T> run) {
    float original = IiexValues.SafetyValveVentRate;
    try {
      IiexValues.Edit(c => c.SafetyValveVentRate = rate);
      return run();
    } finally {
      IiexValues.Edit(c => c.SafetyValveVentRate = original);
    }
  }

  // Fails when the valve lets the closed run climb past its setting plus 0.1 atm, or never lifts.
  [Fact]
  public void A_fitted_valve_holds_a_closed_run_under_its_setting() {
    var rig = Boiling(fitted: true).WithClosedRun();
    float peak = 0f;
    bool blew = false;

    for (int i = 0; i < 200; i++) {
      rig.Tick(TickSeconds);
      peak = Math.Max(peak, rig.Be.InternalPressure);
      blew |= rig.SafetyValveRate > 0f;
    }

    Assert.True(blew, "the valve never lifted");
    Assert.True(peak <= 3.1f, $"climbed past setting + 0.1 atm: {peak}");
    Assert.Equal(BoilerState.Boiling, rig.State);
  }

  // Fails when the burst timer stops running on a port that holds its steam (unfitted bursts).
  [Fact]
  public void An_unfitted_boiler_on_a_sealed_port_bursts() {
    var rig = Boiling(fitted: false).WithSealedPort();

    Assert.True(BurstWithin(rig, 400f), "no burst in 400 s");
  }

  // Fails when a fitted valve that keeps up with the fire arms the burst timer.
  [Fact]
  public void A_fitted_valve_that_keeps_up_never_bursts_a_sealed_port() {
    var rig = Boiling(fitted: true).WithSealedPort();

    Assert.False(BurstWithin(rig, 400f));
    Assert.True(rig.Be.InternalPressure < 3.2f);
  }

  // Fails when a fire that outruns the valve is not burst by it, or the timer arms before the steam reaches the ceiling.
  [Fact]
  public void A_fire_that_outruns_the_valve_still_bursts() {
    var rig = Boiling(fitted: true).WithSealedPort();

    bool burst = WithVentRate(10f, () => BurstWithin(rig, 400f));

    Assert.True(burst, "no burst in 400 s");
    Assert.True(rig.Be.InternalPressure > 4.9f, "burst below the ceiling");
  }
}
