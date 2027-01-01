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

/// <summary>One way gas or air enters a run of flue that leads to a chimney.</summary>
/// <param name="GasC">Heat of what enters, in degrees C; not read where <paramref name="HeatKw"/> is over 0.</param>
/// <param name="GasDensityRatio">Density of air at the heat of what enters over its own density, above 0; 1 for air.</param>
/// <param name="Resistance">What stands in the way in, in velocity heads of the flue, above 0; not read with a fixed flow.</param>
/// <param name="OwnM">Length of flue in m only this inlet uses.</param>
/// <param name="SharedM">Length of flue in m from where it joins the run to the chimney.</param>
/// <param name="HeatKw">Heat in kW given to outside air as it enters, so that less air enters hotter; 0 for gas of a stated heat.</param>
/// <param name="MostKgPerSecond">The most that enters, in kg/s, whatever the draught.</param>
/// <param name="FixedKgPerSecond">A flow in kg/s that enters whatever the draught; 0 lets the draught set it.</param>
public readonly record struct StackInlet(
  float GasC,
  float GasDensityRatio,
  float Resistance,
  float OwnM,
  float SharedM,
  float HeatKw = 0f,
  float MostKgPerSecond = float.PositiveInfinity,
  float FixedKgPerSecond = 0f
);

/// <summary>A run of flue that joins a chimney at one opening.</summary>
/// <param name="Inlets">How many inlets are on it.</param>
/// <param name="TurnResistance">Its turn into the bore, in velocity heads of the flue, 0 or more.</param>
public readonly record struct StackRun(int Inlets, float TurnResistance);

/// <summary>A chimney several runs of flue join at its foot. Bore and flues are square.</summary>
/// <param name="HeightM">Height in m from the fires to the top.</param>
/// <param name="SideM">Side of the bore in m, above 0.</param>
/// <param name="FlueSideM">Side of each flue in m, above 0.</param>
public readonly record struct StackBore(
  float HeightM,
  float SideM,
  float FlueSideM
);

/// <summary>
/// What a chimney pulls, by Rankine's rule: the head of the hot column against the outside air, the
/// mass of gas it moves through the grate and flue, and the air that mass is against the furnace's need.
/// </summary>
public static class StackDraught {
  private const float Gravity = 9.81f;
  private const float AirDensity0C = 1.293f;
  private const float ZeroCelsiusK = 273.15f;
  private const double AirHeatKj = 1.005;
  private const int Halvings = 40;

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

  /// <summary>The gas a fire sends up the flue.</summary>
  /// <param name="fuelKgPerHour">Fuel burned, in kg a game hour, 0 or more.</param>
  /// <param name="rates">The furnace's rates; the air a kilogram of fuel burns is read.</param>
  /// <returns>The mass of its air in kg/s; the fuel's own mass is left out.</returns>
  public static float GasKgPerSecond(
    float fuelKgPerHour,
    StackDraughtRates rates
  ) => fuelKgPerHour * rates.AirPerFuelKg * AirDensity0C / 3600f;

  /// <summary>What every inlet of a chimney with several flues takes, when the pull of the mixed gas is spent on bore,
  /// flues and inlets. Allocates nothing; some thousands of square roots an inlet, so not for every tick.</summary>
  /// <param name="bore">The chimney.</param>
  /// <param name="airC">Heat of the outside air, in degrees C.</param>
  /// <param name="flueFriction">Friction coefficient of bore and flues, dimensionless, 0 or more.</param>
  /// <param name="runs">The runs that join the bore.</param>
  /// <param name="inlets">The inlets of the first run, then those of the next; within a run the one that joins farthest from
  /// the chimney first.</param>
  /// <param name="kgPerSecond">Set to the flow of each inlet in kg/s, in the order of <paramref name="inlets"/>; at least as long.</param>
  /// <returns>Heat of the mixed gas in the bore, in degrees C; <paramref name="airC"/> when nothing enters.</returns>
  /// <exception cref="ArgumentException">An inlet joins its run farther from the chimney than the one before it.</exception>
  public static float MixedGasC(
    StackBore bore,
    float airC,
    float flueFriction,
    ReadOnlySpan<StackRun> runs,
    ReadOnlySpan<StackInlet> inlets,
    Span<float> kgPerSecond
  ) {
    int first = 0;
    foreach (StackRun run in runs) {
      for (int i = first + 1; i < first + run.Inlets; i++)
        if (inlets[i].SharedM > inlets[i - 1].SharedM)
          throw new ArgumentException(
            "The farthest inlet of a run comes first.",
            nameof(inlets)
          );
      first += run.Inlets;
    }

    double airK = airC + ZeroCelsiusK;
    double column = Gravity * bore.HeightM * AirDensity0C * ZeroCelsiusK;
    double boreArea = bore.SideM * bore.SideM;
    double boreHeads = 1 + flueFriction * bore.HeightM / (bore.SideM / 4);
    double low = 0,
      high = Math.Max(0, column / airK);
    Flow mixed = default;
    for (int n = 0; n <= Halvings; n++) {
      // The last pass leaves the flows of the suction found.
      double suction = n < Halvings ? (low + high) / 2 : low;
      mixed = default;
      first = 0;
      foreach (StackRun run in runs) {
        mixed = mixed.With(
          Drawn(
            suction,
            airK,
            flueFriction,
            bore.FlueSideM,
            run,
            inlets.Slice(first, run.Inlets),
            kgPerSecond.Slice(first, run.Inlets)
          )
        );
        first += run.Inlets;
      }
      if (mixed.Kg <= 0)
        return airC;
      double head = column * (1 / airK - mixed.Kg / mixed.Volume);
      if (suction + mixed.Loss(boreHeads, boreArea) < head)
        low = suction;
      else
        high = suction;
    }
    return (float)(mixed.KgKelvin / mixed.Kg - ZeroCelsiusK);
  }

  private static Flow Drawn(
    double suction,
    double airK,
    double friction,
    double side,
    StackRun run,
    ReadOnlySpan<StackInlet> inlets,
    Span<float> kgPerSecond
  ) {
    double low = 0,
      high = suction;
    Flow flow = default;
    for (int n = 0; n <= Halvings; n++) {
      double farthest = n < Halvings ? (low + high) / 2 : low;
      double here = farthest;
      flow = default;
      for (int i = 0; i < inlets.Length; i++) {
        StackInlet inlet = inlets[i];
        if (i > 0)
          here += flow.Loss(
            friction * (inlets[i - 1].SharedM - inlet.SharedM) / (side / 4),
            side * side
          );
        Flow entering = Entering(inlet, here, airK, friction, side);
        kgPerSecond[i] = (float)entering.Kg;
        flow = flow.With(entering);
      }
      if (inlets.Length > 0)
        here += flow.Loss(
          friction * inlets[^1].SharedM / (side / 4) + run.TurnResistance,
          side * side
        );
      if (here < suction)
        low = farthest;
      else
        high = farthest;
    }
    return flow;
  }

  private static Flow Entering(
    StackInlet inlet,
    double suction,
    double airK,
    double friction,
    double side
  ) {
    double ratio = inlet.GasDensityRatio;
    double gasK = inlet.GasC + ZeroCelsiusK;
    if (inlet.FixedKgPerSecond > 0)
      return Flow.Of(inlet.FixedKgPerSecond, gasK, ratio);

    // Heads k and a gas at T0 + q/m: k ratio (T0 m2 + q m) = 2 rho0 273 area2 suction, solved for m.
    double warming = Math.Max(0, inlet.HeatKw) / AirHeatKj;
    double entersK = warming > 0 ? airK : gasK;
    double heads = inlet.Resistance + friction * inlet.OwnM / (side / 4);
    double drive =
      2
      * AirDensity0C
      * ZeroCelsiusK
      * Math.Pow(side, 4)
      * suction
      / (heads * ratio);
    double kg = Math.Min(
      (Math.Sqrt(warming * warming + 4 * entersK * drive) - warming)
        / (2 * entersK),
      inlet.MostKgPerSecond
    );
    return kg > 0 ? Flow.Of(kg, entersK + warming / kg, ratio) : default;
  }

  // Volume is in m3/s times rho0 273, so that density is Kg over it, times rho0 273.
  private readonly record struct Flow(
    double Kg,
    double KgKelvin,
    double KgRatio
  ) {
    public double Volume => Kg > 0 ? KgKelvin * KgRatio / Kg : 0;

    public static Flow Of(double kg, double kelvin, double ratio) =>
      new(kg, kg * kelvin, kg * ratio);

    public Flow With(Flow other) =>
      new(Kg + other.Kg, KgKelvin + other.KgKelvin, KgRatio + other.KgRatio);

    // Velocity heads in Pa lost in a section of `area` m2.
    public double Loss(double heads, double area) =>
      heads * Kg * Volume / (2 * AirDensity0C * ZeroCelsiusK * area * area);
  }
}
