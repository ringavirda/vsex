using System;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Industry.Heat;

/// <summary>The rates <see cref="StackDraught"/> reckons a chimney by.</summary>
/// <param name="GasDensityRatio">Density of air at the flue gas's heat over the flue gas's density, above 0.</param>
/// <param name="FlueFriction">Friction coefficient of the flue, dimensionless, 0 or more.</param>
/// <param name="AirPerFuelKg">Cubic metres of air at 0 C a kilogram of fuel burns, above 0.</param>
/// <param name="TopAirFactor">Air factor of a stack drawing at least its furnace's need.</param>
public readonly record struct StackDraughtRates(
  float GasDensityRatio,
  float FlueFriction,
  float AirPerFuelKg,
  float TopAirFactor
);

/// <summary>
/// What a chimney pulls, by Rankine's rule: the head of the hot column against the outside air, the
/// mass of gas it moves through the grate and flue, and the air that mass is against the furnace's need.
/// </summary>
public static class StackDraught {
  private const float Gravity = 9.81f;
  private const float AirDensity0C = 1.293f;
  private const float ZeroCelsiusK = 273.15f;

  /// <summary>The pressure a stack draws with: the weight of a column of outside air over the
  /// hot gas's, <c>g H rho0 T0 (1/T_air - 1/(ratio T_gas))</c>.</summary>
  /// <param name="heightM">Stack height in m above the grate. Zero or less draws nothing.</param>
  /// <param name="gasC">Heat of the gas in the stack, in degrees C.</param>
  /// <param name="airC">Heat of the outside air, in degrees C.</param>
  /// <param name="rates">The furnace's rates; the gas density ratio is read.</param>
  /// <returns>The head in Pa, 0 or more: a gas at or under the air's heat over
  /// <see cref="StackDraughtRates.GasDensityRatio"/> draws nothing.</returns>
  public static float HeadPa(
    float heightM,
    float gasC,
    float airC,
    StackDraughtRates rates
  ) {
    if (heightM <= 0f)
      return 0f;

    float tAir = airC + ZeroCelsiusK;
    float tGas = gasC + ZeroCelsiusK;
    float head =
      Gravity
      * heightM
      * AirDensity0C
      * ZeroCelsiusK
      * (1f / tAir - 1f / (rates.GasDensityRatio * tGas));
    return Math.Max(0f, head);
  }

  /// <summary>The fuel a stack draws air for: gas speed in the flue from the head over the grate,
  /// bed and flue friction, taken to a mass of gas and to the fuel that mass burns.</summary>
  /// <param name="heightM">Stack height in m above the grate.</param>
  /// <param name="gasC">Heat of the gas in the stack, in degrees C.</param>
  /// <param name="airC">Heat of the outside air, in degrees C.</param>
  /// <param name="flueAreaM2">Least section of the gas path, in m2.</param>
  /// <param name="flueLengthM">The whole flue in m, the horizontal run plus the height.</param>
  /// <param name="bedResistance">Grate and fuel-bed resistance in velocity heads.</param>
  /// <param name="rates">The furnace's rates; all but the top air factor are read.</param>
  /// <returns>Kilograms of fuel a game hour, 0 when the head is 0.</returns>
  public static float FuelKgPerHour(
    float heightM,
    float gasC,
    float airC,
    float flueAreaM2,
    float flueLengthM,
    float bedResistance,
    StackDraughtRates rates
  ) {
    float head = HeadPa(heightM, gasC, airC, rates);
    if (head <= 0f)
      return 0f;

    float tGas = gasC + ZeroCelsiusK;
    float gasDensity =
      AirDensity0C * ZeroCelsiusK / (rates.GasDensityRatio * tGas);
    float hydraulicM = (float)Math.Sqrt(flueAreaM2) / 4f;
    float resistance =
      1f + bedResistance + rates.FlueFriction * flueLengthM / hydraulicM;
    float speed = (float)Math.Sqrt(2f * head / (gasDensity * resistance));
    return 3600f
      * speed
      * flueAreaM2
      * (ZeroCelsiusK / tGas)
      / rates.AirPerFuelKg;
  }

  /// <summary>The air factor a stack drawing <paramref name="r"/> of its furnace's need gives.</summary>
  /// <param name="r">Air drawn over the air the furnace needs. Clamped to 0..1: a stack above its
  /// need gives no more heat.</param>
  /// <param name="rates">The furnace's rates; the top air factor is read.</param>
  /// <returns><see cref="StackDraughtRates.TopAirFactor"/> times the clamped share.</returns>
  public static float AirFactor(float r, StackDraughtRates rates) =>
    rates.TopAirFactor * GameMath.Clamp(r, 0f, 1f);
}
