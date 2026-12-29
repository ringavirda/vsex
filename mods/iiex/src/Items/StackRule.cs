using System;

namespace IronIndustryExpanded.Items;

/// <summary>
/// The stack size of an item made of metal: its vanilla analogue's stack times the analogue's units over its own,
/// rounded to the nearest size on a doubling scale.
/// </summary>
internal static class StackRule {
  private const int MaxExponent = 7;

  /// <summary>The stack size an item of <paramref name="units"/> gets from an analogue.</summary>
  /// <param name="analogueStack">The analogue's stack size, at least 1.</param>
  /// <param name="analogueUnits">The metal units one analogue item holds, above 0.</param>
  /// <param name="units">The metal units one item holds, above 0.</param>
  /// <returns>
  /// The power of two nearest the ratio on a log2 scale, from 1 up to 128; a ratio below 0.71 gives 1.
  /// </returns>
  public static int Of(int analogueStack, double analogueUnits, double units) {
    int exponent = (int)
      Math.Round(Math.Log2(analogueStack * analogueUnits / units));
    return 1 << Math.Clamp(exponent, 0, MaxExponent);
  }

  /// <summary>The stack size for a casting, machined part or other shaped iron, by vanilla's metal budget of 1600
  /// units a slot (<c>game:ingot</c>, 16 of 100).</summary>
  /// <param name="units">The metal units one item holds, above 0.</param>
  /// <returns>The stack size, from 1 to 128.</returns>
  public static int Metal(double units) => Of(16, 100, units);
}
