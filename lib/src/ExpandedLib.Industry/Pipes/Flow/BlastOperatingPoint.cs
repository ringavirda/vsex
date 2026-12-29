using System;

namespace ExpandedLib.Industry.Pipes;

/// <summary>A cold-blast furnace's blast law. Its tuyeres are the only resistance, so the gauge it reads
/// is <c>p = K Q^2</c> with <c>K</c> in kPa per (m3/s)^2 and <c>Q</c> the free air in m3/s. No pressure is
/// a threshold and no furnace turns wind away.</summary>
public static class BlastOperatingPoint {
  /// <summary>Standard atmosphere in kPa; the pipe network reads absolute atm.</summary>
  public const float AtmosphereKPa = 101.325f;

  /// <summary>The gauge in kPa of a line at <paramref name="absoluteAtm"/>; 0 at or under ambient.</summary>
  public static float GaugeKPa(float absoluteAtm) =>
    Math.Max(0f, (absoluteAtm - 1f) * AtmosphereKPa);

  /// <summary>The free air in m3/s a furnace of resistance <paramref name="k"/> takes with a gauge ceiling of
  /// <paramref name="ceilingKPa"/>: <c>sqrt(ceiling / K)</c>. 0 when <paramref name="k"/> is not positive.</summary>
  public static float CapacityM3s(float k, float ceilingKPa) =>
    k > 0f ? MathF.Sqrt(Math.Max(0f, ceilingKPa) / k) : 0f;

  /// <summary>The free air in m3/s a furnace takes: the lesser of what the blower delivers
  /// (<paramref name="blowerM3s"/>) and <see cref="CapacityM3s"/>.</summary>
  public static float FlowM3s(float k, float blowerM3s, float ceilingKPa) =>
    Math.Min(Math.Max(0f, blowerM3s), CapacityM3s(k, ceilingKPa));

  /// <summary>The resistance in kPa per (m3/s)^2 of a main feeding <paramref name="tuyeresOnLine"/> of the
  /// furnace's <paramref name="tuyeresTotal"/> tuyeres: <c>K (n / m)^2</c>, the furnace's <paramref name="k"/>
  /// when it feeds them all. A count under 1 counts as 1.</summary>
  public static float LineK(float k, int tuyeresOnLine, int tuyeresTotal) {
    float ratio = Math.Max(1, tuyeresTotal) / (float)Math.Max(1, tuyeresOnLine);
    return k * ratio * ratio;
  }

  /// <summary>The gauge in kPa the tuyeres read at <paramref name="flowM3s"/> of free air: <c>K Q^2</c>.</summary>
  public static float PressureKPa(float k, float flowM3s) =>
    k * flowM3s * flowM3s;

  /// <summary>The Darcy loss coefficient <c>c</c> of a pipe of tier <paramref name="tier"/>, Pa a metre per (m3/s)^2:
  /// 25.0 riveted, 30.0 cast and any other tier or none.</summary>
  public static float FrictionPaPerM3s2(string? tier) =>
    tier switch {
      BlockPipe.RivetedTier => 25f,
      _ => 30f,
    };

  /// <summary>The resistance in kPa per (m3/s)^2 of every furnace drawing on one run together: <c>1 / S^2</c>
  /// with <c>S</c> the sum of <c>K^(-1/2)</c> over their line resistances, so n equal furnaces read <c>K / n^2</c>.
  /// 0 when <paramref name="invSqrtKSum"/> is not positive.</summary>
  public static float SharedK(float invSqrtKSum) =>
    invSqrtKSum > 0f ? 1f / (invSqrtKSum * invSqrtKSum) : 0f;

  /// <summary>The loss in kPa a main of resistance <paramref name="mainK"/> (kPa per (m3/s)^2) adds at
  /// <paramref name="flowM3s"/> of free air: <c>c L Q^2</c>.</summary>
  public static float MainLossKPa(float mainK, float flowM3s) =>
    mainK * flowM3s * flowM3s;
}
