using System;
using System.Collections.Generic;
using System.Linq;

namespace ExpandedLib.Industry.Forming;

/// <summary>Dimensions of a piece of rolling stock as it enters the mill, and how it spreads; lengths in
/// voxels.</summary>
/// <param name="Name">The form's code, as a roll set's <c>accepts</c> lists it; bare lowercase.</param>
/// <param name="BaseWidth">Width of the authored base shape.</param>
/// <param name="BaseThickness">Thickness of the authored base shape.</param>
/// <param name="MaxWidth">Width the piece never exceeds however far it is rolled.</param>
/// <param name="BaseLength">Length of the authored base shape.</param>
/// <param name="SpreadExponent">Share of the reduction that goes sideways, <c>w = w0 * (t0/t)^e</c>; 0 or more.</param>
/// <param name="Shape">Shape file of this form's drawn states; null for none.</param>
/// <param name="BaseElement">The element that is the piece as it arrives, scaled for every undrawn gauge.</param>
/// <param name="FormerNames">Other names this form resolves by, for a piece already in a world.</param>
/// <param name="SetSpread">Spread exponent by roll set family where it differs; -1 narrows with the thickness.</param>
/// <param name="IsPile">Whether it is a pile of bars that the first pass welds into one piece.</param>
/// <param name="BroadsideOn">Families that take the form across the barrel, length as width, no spread.</param>
/// <param name="Item">Full code of the form's stock item. Null when a C# declaration names none; a form from a
/// file that names none has <c>&lt;file's domain&gt;:stock-&lt;name&gt;</c>.</param>
public sealed record StockForm(
  string Name,
  float BaseWidth,
  float BaseThickness,
  float MaxWidth,
  float BaseLength,
  float SpreadExponent,
  string? Shape = null,
  string? BaseElement = null,
  string[]? FormerNames = null,
  IReadOnlyDictionary<string, float>? SetSpread = null,
  bool IsPile = false,
  string[]? BroadsideOn = null,
  string? Item = null
) {
  /// <summary>Alternate names this form resolves by. Empty, never null.</summary>
  public string[] FormerNames { get; init; } = FormerNames ?? [];

  /// <summary>Spread exponent by roll set family. Empty, never null.</summary>
  public IReadOnlyDictionary<string, float> SetSpread { get; init; } =
    SetSpread ?? new Dictionary<string, float>();

  /// <summary>Roll set families that take the form across the barrel. Empty, never null.</summary>
  public string[] BroadsideOn { get; init; } = BroadsideOn ?? [];

  /// <summary>Whether a set of <paramref name="family"/> takes the form across the barrel; false for a
  /// null family.</summary>
  public bool IsBroadsideOn(string? family) =>
    family != null && Array.IndexOf(BroadsideOn, family) >= 0;

  /// <summary>Width of the form, in voxels, as it enters a set of <paramref name="family"/>:
  /// <see cref="BaseLength"/> across the barrel, <see cref="BaseWidth"/> otherwise.</summary>
  public float EntryWidthOn(string? family) =>
    IsBroadsideOn(family) ? BaseLength : BaseWidth;

  /// <summary>Length of the form, in voxels, as it enters a set of <paramref name="family"/>:
  /// <see cref="BaseWidth"/> across the barrel, <see cref="BaseLength"/> otherwise.</summary>
  public float EntryLengthOn(string? family) =>
    IsBroadsideOn(family) ? BaseWidth : BaseLength;

  /// <summary>The spread exponent on a set of <paramref name="family"/>: the set's own when
  /// <see cref="SetSpread"/> names it, otherwise <see cref="SpreadExponent"/>.</summary>
  public float ExponentOn(string? family) =>
    family != null && SetSpread.TryGetValue(family, out float exponent)
      ? exponent
      : SpreadExponent;

  /// <summary>Width this form reaches once rolled to <paramref name="thickness"/> on a set of
  /// <paramref name="family"/>, capped at <see cref="MaxWidth"/>. Across the barrel it keeps the entry
  /// width. A null family takes <see cref="SpreadExponent"/>.</summary>
  public float WidthAt(float thickness, string? family = null) =>
    SpreadWidth(
      EntryWidthOn(family),
      BaseThickness,
      thickness,
      IsBroadsideOn(family) ? 0f : ExponentOn(family),
      IsBroadsideOn(family) ? EntryWidthOn(family) : MaxWidth
    );

  /// <summary>How wide a piece becomes once rolled from <paramref name="startThickness"/> down to
  /// <paramref name="thickness"/>: <c>w = w0 * (t0/t)^e</c>.</summary>
  /// <param name="startWidth">Width before rolling; zero or less yields 0.</param>
  /// <param name="startThickness">Thickness before rolling; zero or less leaves the width alone.</param>
  /// <param name="thickness">Thickness after rolling; zero or less leaves the width alone.</param>
  /// <param name="exponent">Share of the reduction that goes sideways.</param>
  /// <param name="maxWidth">Cap on the result when above 0; 0 means uncapped.</param>
  public static float SpreadWidth(
    float startWidth,
    float startThickness,
    float thickness,
    float exponent = 0.5f,
    float maxWidth = 0f
  ) {
    if (startWidth <= 0f)
      return 0f;
    if (startThickness <= 0f || thickness <= 0f)
      return startWidth;
    float width = startWidth * MathF.Pow(startThickness / thickness, exponent);
    return maxWidth > 0f ? MathF.Min(width, maxWidth) : width;
  }

  /// <summary>Whether <paramref name="other"/> declares the same form, former names, set spreads and
  /// broadside families compared by content.</summary>
  public bool SameAs(StockForm other) =>
    Name == other.Name
    && BaseWidth == other.BaseWidth
    && BaseThickness == other.BaseThickness
    && MaxWidth == other.MaxWidth
    && BaseLength == other.BaseLength
    && SpreadExponent == other.SpreadExponent
    && Shape == other.Shape
    && BaseElement == other.BaseElement
    && FormerNames.SequenceEqual(other.FormerNames)
    && SetSpread.Count == other.SetSpread.Count
    && SetSpread.All(pair =>
      other.SetSpread.TryGetValue(pair.Key, out float exponent)
      && exponent == pair.Value
    )
    && IsPile == other.IsPile
    && BroadsideOn.SequenceEqual(other.BroadsideOn)
    && Item == other.Item;
}
