using System;
using ExpandedLib.Industry.Heat;
using IronIndustryExpanded.BlockStructures.Furnaces;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins Rankine's head, the mass it moves and the air factor it gives.</summary>
public class StackDraughtTests {
  #region Rankine's rule

  private const float PuddlingFlueM2 = 0.372f;

  private static StackDraughtRates Rates => BlockEntityFurnaceCore.DraughtRates;

  [Fact]
  public void Head_is_linear_in_height() {
    float one = StackDraught.HeadPa(1, 1470.8f, 20f, Rates);

    Assert.Equal(107.2f, StackDraught.HeadPa(11, 1470.8f, 20f, Rates), 0.2f);
    Assert.Equal(11 * one, StackDraught.HeadPa(11, 1470.8f, 20f, Rates), 0.01f);
  }

  [Fact]
  public void A_stack_at_the_airs_heat_draws_nothing() {
    Assert.Equal(0f, StackDraught.HeadPa(11, 20f, 20f, Rates));
    Assert.Equal(
      0f,
      StackDraught.FuelKgPerHour(11, 20f, 20f, PuddlingFlueM2, 15f, 12f, Rates)
    );
  }

  [Fact]
  public void The_digests_puddling_row() {
    Assert.Equal(67.3f, StackDraught.HeadPa(10.97f, 317.8f, 10f, Rates), 0.3f);
    Assert.Equal(
      128f,
      StackDraught.FuelKgPerHour(
        10.97f,
        317.8f,
        10f,
        0.3716f,
        17.07f,
        12f,
        Rates
      ),
      1f
    );
  }

  [Fact]
  public void Mass_through_the_stack_peaks_near_25_over_12() {
    float At(float gasC) =>
      StackDraught.FuelKgPerHour(
        11,
        gasC,
        20f,
        PuddlingFlueM2,
        15f,
        12f,
        Rates
      );

    Assert.True(At(338f) > At(200f), $"338 C {At(338f)}, 200 C {At(200f)}");
    Assert.True(At(338f) > At(600f), $"338 C {At(338f)}, 600 C {At(600f)}");
  }

  [Fact]
  public void A_deep_bed_burns_less() {
    float flueLength = 15f;
    float fl =
      IiexValues.FlueFriction
      * flueLength
      / ((float)Math.Sqrt(PuddlingFlueM2) / 4f);
    float shallow = StackDraught.FuelKgPerHour(
      11,
      1470.8f,
      20f,
      PuddlingFlueM2,
      flueLength,
      12f,
      Rates
    );
    float deep = StackDraught.FuelKgPerHour(
      11,
      1470.8f,
      20f,
      PuddlingFlueM2,
      flueLength,
      60f,
      Rates
    );

    float expected = (float)Math.Sqrt((13f + fl) / (61f + fl));
    Assert.Equal(expected, deep / shallow, expected * 0.005f);
  }

  [Fact]
  public void The_puddling_stack_draws_over_its_need() {
    float w = StackDraught.FuelKgPerHour(
      11,
      1470.8f,
      20f,
      PuddlingFlueM2,
      15f,
      12f,
      Rates
    );

    Assert.Equal(94.7f, w, 0.5f);
    Assert.True(w > IiexValues.PuddlingFiringKgPerHour);
  }

  [Fact]
  public void Air_factor_caps_at_the_top() {
    Assert.Equal(0.74738f, StackDraught.AirFactor(1.5f, Rates), 5);
    Assert.Equal(0.37369f, StackDraught.AirFactor(0.5f, Rates), 5);
    Assert.Equal(0f, StackDraught.AirFactor(-1f, Rates), 5);
  }

  #endregion
}
