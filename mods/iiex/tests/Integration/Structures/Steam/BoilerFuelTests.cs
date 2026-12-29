using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Boiler.BlockEntities;
using Xunit;
using BoilerState = IronIndustryExpanded.BlockStructures.Boiler.BlockEntityBoiler.BoilerState;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins <see cref="BlockEntityBoiler.FuelRateMultiplier"/> against the charged bed's burn temperature.</summary>
public class BoilerFuelTests {
  /// <summary>A fired boiler with a bed charged to capacity with <paramref name="fuelCode"/>, at 0 atm gauge.</summary>
  private static BlockEntityBoilerCornish BoilerWith(string fuelCode) =>
    new BoilerRig(fuelCode).Be;

  #region Multiplier follows burn temperature

  [Theory]
  [InlineData("game:ore-anthracite", 1.00f)]
  [InlineData("game:ore-bituminouscoal", 1.00f)]
  [InlineData("game:coke", 1.00f)]
  [InlineData("game:charcoal", 1.00f)]
  [InlineData("game:ore-lignite", 0.91f)]
  public void FuelMultiplierFollowsBurnTemperature(string code, float expected) {
    Assert.Equal(expected, BoilerWith(code).FuelRateMultiplier, 2);
  }

  [Fact]
  public void LigniteStillRunsOneWattEngine() {
    float rate =
      IiexValues.CornishBoilerSteamPerSecond
      * BoilerWith("game:ore-lignite").FuelRateMultiplier;
    Assert.True(
      rate > IiexValues.WattEngineSteamRate,
      $"lignite raises {rate} L/s against a Watt engine's {IiexValues.WattEngineSteamRate} L/s"
    );
  }

  #endregion

  #region An empty or unlit bed does not collapse the arithmetic

  [Fact]
  public void A_boiler_with_no_bed_reads_the_rated_multiplier() {
    // A bare entity: no Bed hosted, BedBurnTemperature has nothing to read.
    var be = new BlockEntityBoilerCornish();
    Assert.Equal(1f, be.FuelRateMultiplier);
  }

  [Fact]
  public void An_unlit_charged_bed_also_reads_the_rated_multiplier() {
    var rig = new BoilerRig().ExtinguishFire();
    Assert.Equal(1f, rig.Be.FuelRateMultiplier);
  }

  #endregion

  #region The choke-pressure timing survives the capacity rebalance

  [Fact]
  public void Unloaded_boiler_reaches_choke_pressure_in_the_predicted_seconds() {
    // Locks the choke-pressure timing at tick 47 against a capacity rebalance.
    var be = new BlockEntityBoilerCornish();
    ReflectionHelpers.SetField(
      be,
      "_waterVolume",
      IiexValues.CornishBoilerMaxBoilWater
    );

    int ticks = 0;
    while (be.InternalPressure < IiexValues.CornishBoilerMaxOutputPressure) {
      ReflectionHelpers.Invoke(be, "BoilStep", 1f);
      ReflectionHelpers.SetField(
        be,
        "_waterVolume",
        IiexValues.CornishBoilerMaxBoilWater
      );
      ticks++;
      Assert.True(ticks <= 200, "the pressure never reached the choke ceiling");
    }

    Assert.Equal(47, ticks);
  }

  #endregion

  #region HeatProgress agrees with the fuel-adjusted heat-up gate

  [Fact]
  public void HeatProgress_does_not_read_complete_before_the_lignite_gate_does() {
    // HeatProgress and the Heating->Boiling gate both read EffectiveHeatUpSeconds.
    var rig = new BoilerRig("game:ore-lignite")
      .SetState(BoilerState.Heating)
      .SetWater(400f)
      .SetHeatingSeconds(IiexValues.BoilerHeatUpSeconds);

    Assert.True(
      rig.Be.HeatProgress < 1f,
      $"HeatProgress read {rig.Be.HeatProgress} at the raw heat-up time on a lignite bed, but the "
        + "fuel-adjusted gate needs more"
    );
    rig.Tick();
    Assert.Equal(BoilerState.Heating, rig.State);

    rig.SetHeatingSeconds(210f);
    Assert.Equal(1f, rig.Be.HeatProgress);
    rig.Tick();
    Assert.Equal(BoilerState.Boiling, rig.State);
  }

  #endregion
}
