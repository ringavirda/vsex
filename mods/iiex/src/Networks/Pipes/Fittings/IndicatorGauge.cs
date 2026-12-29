using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Networks.Pipes.Fittings;

/// <summary>Maps an indicator's readings onto the frames of its <c>pressure</c> and <c>temperature</c> clips.</summary>
public static class IndicatorGauge {
  /// <summary>Frames in each reading clip; the last frame is <c>FrameCount - 1</c>.</summary>
  public const int FrameCount = 30;

  /// <summary>Gauge reading (atm) at the last frame of the <c>pressure</c> clip.</summary>
  public const float PressureFullScale = 1.5f;

  /// <summary>Temperature (deg C) at the last frame of the <c>temperature</c> clip; frame 0 is 0 deg C.</summary>
  public const float TemperatureFullScale = 300f;

  /// <summary>The frame of the <c>pressure</c> clip for a gauge reading.</summary>
  /// <param name="pressure">Reading in atm of gauge.</param>
  /// <param name="cockShut">Whether the gauge cock is shut, which vents the gauge to zero.</param>
  /// <returns>A whole frame in <c>[0, FrameCount - 1]</c>; readings outside 0 to <see cref="PressureFullScale"/> clamp to the ends.</returns>
  public static int PressureFrame(float pressure, bool cockShut) =>
    Frame(cockShut ? 0f : pressure, PressureFullScale);

  /// <summary>The frame of the <c>temperature</c> clip for a node temperature.</summary>
  /// <param name="temperature">Temperature in deg C.</param>
  /// <returns>A whole frame in <c>[0, FrameCount - 1]</c>; temperatures outside 0 to <see cref="TemperatureFullScale"/> clamp to the ends.</returns>
  public static int TemperatureFrame(float temperature) =>
    Frame(temperature, TemperatureFullScale);

  private static int Frame(float value, float fullScale) =>
    (int)
      System.MathF.Round(
        GameMath.Clamp(value / fullScale, 0f, 1f) * (FrameCount - 1),
        System.MidpointRounding.AwayFromZero
      );
}
