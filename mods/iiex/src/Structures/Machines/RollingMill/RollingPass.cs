using System;
using ExpandedLib.Industry.Heat;

namespace IronIndustryExpanded.Structures.Machines.RollingMill;

/// <summary>
/// Physics of one pass through a two-high rolling stand. Pure static math with no world state; the mill
/// block is only a readout of it.
/// </summary>
public static class RollingPass {
  /// <summary>Friction coefficient of iron against a cast roll, hot or cold.</summary>
  public const float Friction = 0.3f;

  /// <summary>Width (voxels) of the reference pass the hot flow stress is calibrated on.</summary>
  public const float ReferenceWidth = 3f;

  /// <summary>Draft (voxels) of the reference pass the hot flow stress is calibrated on.</summary>
  public const float ReferenceDraft = 0.25f;

  /// <summary>Largest draft (thickness reduction) a stand of roll radius <paramref name="rollRadius"/> can
  /// pull in by friction alone: <c>d_max = mu^2 * R</c>.</summary>
  public static float MaxDraft(float rollRadius, float friction) =>
    rollRadius <= 0f || friction <= 0f ? 0f : friction * friction * rollRadius;

  /// <summary>Whether the rolls can bite for the requested <paramref name="draft"/>, at any stock
  /// temperature.</summary>
  public static bool CanBite(float draft, float rollRadius) =>
    draft > 0f && draft <= MaxDraft(rollRadius, Friction);

  /// <summary>Average flow stress of the stock at <paramref name="tempC"/>, relative to its hot value: <c>1</c>
  /// at or above rolling heat, climbing linearly to <paramref name="coldMultiplier"/> over
  /// <paramref name="coldSpanC"/> degrees.</summary>
  public static float FlowStress(
    float tempC,
    float rollingTempC,
    float coldMultiplier,
    float coldSpanC
  ) {
    if (tempC >= rollingTempC)
      return 1f;
    if (coldSpanC <= 0f)
      return coldMultiplier;
    float coldness = Math.Clamp((rollingTempC - tempC) / coldSpanC, 0f, 1f);
    return 1f + (MathF.Max(1f, coldMultiplier) - 1f) * coldness;
  }

  /// <summary>Resisting torque (N.m) a pass imposes on the run: <c>T = Y0 * Y(theta) * w * delta * R</c>,
  /// the hot flow stress <paramref name="hotFlowStress"/> (N.m per voxel^3 of metal displaced per radian)
  /// times the metal displaced per radian of roll. Zero for a non-positive <paramref name="width"/> or
  /// <paramref name="draft"/> (voxels).</summary>
  public static float LoadTorque(
    float hotFlowStress,
    float width,
    float draft,
    float rollRadius,
    float tempC,
    float rollingTempC,
    float coldMultiplier,
    float coldSpanC
  ) =>
    width <= 0f || draft <= 0f || rollRadius <= 0f || hotFlowStress <= 0f
      ? 0f
      : hotFlowStress
        * FlowStress(tempC, rollingTempC, coldMultiplier, coldSpanC)
        * width
        * draft
        * rollRadius;

  /// <summary>Torque (N.m) of the reference pass at hot heat, the figure the drive pages and the shear's
  /// crop table were tuned against.</summary>
  /// <param name="hotFlowStress">Hot flow stress in J/vx^3.</param>
  /// <param name="rollRadius">Roll radius in voxels.</param>
  public static float ReferenceTorque(float hotFlowStress, float rollRadius) =>
    hotFlowStress * ReferenceWidth * ReferenceDraft * rollRadius;

  /// <summary>How much longer the piece gets, as a multiple of its starting length. Derived from the actual
  /// (possibly capped) width.</summary>
  public static float LengthMultiplier(
    float startWidth,
    float startThickness,
    float thickness,
    float width
  ) =>
    startThickness <= 0f || thickness <= 0f || width <= 0f || startWidth <= 0f
      ? 1f
      : startThickness / thickness / (width / startWidth);

  /// <summary>Stock temperature after <paramref name="dt"/> seconds, cooling exponentially toward
  /// <paramref name="ambientC"/> at <paramref name="ratePerSecond"/>.</summary>
  public static float Cool(
    float tempC,
    float ambientC,
    float ratePerSecond,
    float dt
  ) {
    if (dt <= 0f || ratePerSecond <= 0f || tempC <= ambientC)
      return tempC;
    return (float)HeatFlow.Approach(tempC, ambientC, 1.0, ratePerSecond, dt);
  }

  /// <summary>Surface area per unit volume of a piece <paramref name="width"/> wide and
  /// <paramref name="thickness"/> thick, ignoring its two ends: <c>2/t + 2/w</c>.</summary>
  public static float AreaOverVolume(float width, float thickness) =>
    width <= 0f || thickness <= 0f ? 0f : 2f / thickness + 2f / width;
}
