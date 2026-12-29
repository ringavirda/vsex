using System;
using System.Diagnostics.CodeAnalysis;
using ExpandedLib.Industry.Heat;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Structures.BeddingFloor;

/// <summary>Read/write helpers and the config-tunable grade classifier for burden.</summary>
public static class Burden {
  private const string IronKey = "iron";
  private const string FluxKey = "flux";
  private const string FuelKey = "fuel";

  private const string OreCode = "iiex:burden";

  /// <summary>True when <paramref name="stack"/> is the burden item (<c>iiex:burden</c>).</summary>
  public static bool Is([NotNullWhen(true)] ItemStack? stack) =>
    stack?.Collectible?.Code is { Domain: "iiex", Path: "burden" };

  /// <summary>The code-string form of <see cref="Is"/>, for a charge column's
  /// <c>ChargeSegment.Material</c>. A segment that is not burden is coke or charcoal.</summary>
  public static bool IsCode(string? material) => material == OreCode;

  /// <summary>Stamps the mix parts onto a burden stack (any non-negative parts; read back as fractions).</summary>
  public static void Write(ItemStack stack, BurdenMix mix) {
    var a = stack.Attributes;
    a.SetFloat(IronKey, Math.Max(0f, mix.Iron));
    a.SetFloat(FluxKey, Math.Max(0f, mix.Flux));
    a.SetFloat(FuelKey, Math.Max(0f, mix.Fuel));
  }

  /// <summary>Reads the mix parts off a burden stack; an unstamped stack reads as empty.</summary>
  public static BurdenMix Read(ItemStack? stack) {
    var a = stack?.Attributes;
    if (a == null)
      return default;
    return new BurdenMix(
      a.GetFloat(IronKey),
      a.GetFloat(FluxKey),
      a.GetFloat(FuelKey)
    );
  }

  /// <summary>Lang key of the named grade for a mix, graded on flux over iron and flux together; a mix with neither is unmixed.</summary>
  /// <param name="mix">Parts of ore and flux; its fuel part is not read.</param>
  /// <param name="cokeShare">Coke share of the fuel's carbon the band edges are blended by, 0 charcoal to 1 coke.</param>
  public static string ProfileLangKey(BurdenMix mix, float cokeShare = 0f) {
    if (!mix.HasBurden)
      return "iiex:burden-profile-empty";

    foreach (BurdenProfile p in IiexValues.BurdenProfiles)
      if (
        InBand(
          mix.FluxShare,
          BurdenFlux.Blend(p.MinFlux, p.MinFluxCoke, cokeShare),
          BurdenFlux.Blend(p.MaxFlux, p.MaxFluxCoke, cokeShare)
        )
      )
        return "iiex:burden-profile-" + p.Key;

    // Reached only when the config's bands leave a gap.
    return "iiex:burden-profile-offspec";
  }

  /// <summary>The lang key of the bare grade word for a mix: <c>iiex:burden-grade-{key}</c>, <c>-empty</c> or
  /// <c>-offspec</c>, the profile key's name without its advice.</summary>
  public static string GradeLangKey(BurdenMix mix) =>
    "iiex:burden-grade-" + ProfileLangKey(mix)["iiex:burden-profile-".Length..];

  /// <summary>Whether two stacks share a grade: equal stamps, or burden stamps in the same
  /// <see cref="IiexConfig.BurdenProfiles"/> band carrying the same fuel part (bed-made burden carries none).
  /// Stamps on anything but <c>iiex:burden</c> share a grade only when equal.</summary>
  public static bool SameGrade(ItemStack? a, ItemStack? b) {
    BurdenMix mixA = Read(a);
    BurdenMix mixB = Read(b);
    if (mixA.Equals(mixB))
      return true;
    return Is(a)
      && Is(b)
      && mixA.HasContent
      && mixB.HasContent
      && ProfileLangKey(mixA) == ProfileLangKey(mixB)
      && mixA.FuelFrac == mixB.FuelFrac;
  }

  /// <summary>Stamps <paramref name="sink"/> with the mix of its <paramref name="sinkCount"/> items and
  /// <paramref name="sourceCount"/> items of <paramref name="source"/>, weighted by item count. The stack
  /// size is not changed.</summary>
  public static void Blend(
    ItemStack sink,
    int sinkCount,
    ItemStack source,
    int sourceCount
  ) {
    BurdenMix a = Read(sink);
    BurdenMix b = Read(source);
    if (a.Equals(b))
      return;
    float total = Math.Max(1, sinkCount + sourceCount);
    Write(
      sink,
      new BurdenMix(
        (a.IronFrac * sinkCount + b.IronFrac * sourceCount) / total,
        (a.FluxFrac * sinkCount + b.FluxFrac * sourceCount) / total,
        (a.FuelFrac * sinkCount + b.FuelFrac * sourceCount) / total
      )
    );
  }

  private static bool InBand(float value, float min, float max) =>
    value >= min && value <= max;
}
