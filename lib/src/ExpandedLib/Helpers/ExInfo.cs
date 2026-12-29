using System;
using System.Text;

namespace ExpandedLib.Helpers;

/// <summary>
/// The <c>GetBlockInfo</c> boilerplate: a line through <c>Lang.Get</c>, the same line guarded by a
/// condition, a measured value formatted through <see cref="ExMeasure"/> so metric and imperial
/// readers both get their unit, and a line indented by its own leading spaces.
/// </summary>
public static class ExInfo {
  // An empty font element starts a new text component and keeps the font and colour around it. The game
  // counts leading spaces into a line's width only at the start of a component.
  private const string IndentMark = "<font></font>";

  /// <summary>Appends <c>Lang.Get(key, args)</c> as one line.</summary>
  public static StringBuilder Lang(
    this StringBuilder dsc,
    string key,
    params object[] args
  ) => dsc.AppendLine(Vintagestory.API.Config.Lang.Get(key, args));

  /// <summary>Appends the line only when <paramref name="condition"/> holds; otherwise
  /// <paramref name="dsc"/> is returned unchanged.</summary>
  public static StringBuilder LangIf(
    this StringBuilder dsc,
    bool condition,
    string key,
    params object[] args
  ) => condition ? dsc.Lang(key, args) : dsc;

  /// <summary>Appends <c>Lang.Get(key, args)</c> as one line whose text begins with spaces, behind an
  /// empty <c>font</c> element: the game's block info box then counts the spaces into its width and the
  /// line's end is not cut off. For text the game reads as VTML; <see cref="Plain"/> takes the element
  /// out.</summary>
  public static StringBuilder Indented(
    this StringBuilder dsc,
    string key,
    params object[] args
  ) => dsc.Append(IndentMark).Lang(key, args);

  /// <summary><paramref name="info"/> without the elements <see cref="Indented"/> puts before its lines;
  /// other markup stays.</summary>
  public static string Plain(string info) =>
    info.Replace(IndentMark, "", StringComparison.Ordinal);

  /// <summary>Appends <paramref name="key"/>'s text with <paramref name="value"/> formatted through
  /// <see cref="ExMeasure"/> in <paramref name="unit"/> (<c>volume</c>, <c>pressure</c>,
  /// <c>temperature</c>, <c>power</c>, <c>speed</c>, <c>flowrate</c> or <c>energy</c>, case-insensitive). A <c>pressure</c> value is gauge atm; <see cref="ExMeasure.GaugeAtm"/> converts a
  /// model pressure.</summary>
  /// <exception cref="ArgumentException"><paramref name="unit"/> is not recognised.</exception>
  public static StringBuilder Measure(
    this StringBuilder dsc,
    string key,
    float value,
    string unit
  ) {
    string formatted = unit.ToLowerInvariant() switch {
      "volume" => ExMeasure.Volume(value),
      "pressure" => ExMeasure.Pressure(value),
      "temperature" => ExMeasure.Temperature(value),
      "power" => ExMeasure.Power(value),
      "speed" => ExMeasure.Speed(value),
      "flowrate" => ExMeasure.FlowRate(value),
      "energy" => ExMeasure.Energy(value),
      _ => throw new ArgumentException(
        $"'{unit}' is not a unit ExInfo.Measure knows.",
        nameof(unit)
      ),
    };
    return dsc.Lang(key, formatted);
  }
}
