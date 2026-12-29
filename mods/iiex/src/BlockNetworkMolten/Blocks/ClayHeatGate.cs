using System.Collections.Generic;
using ExpandedLib.Industry.Casting;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.BlockNetworkMolten.Blocks;

/// <summary>Heat ceiling of the ceramic mold tier: a fired-clay tool mold takes no pour above <see cref="IiexValues.ClayMoldHeatCeiling"/>.
/// Only small molds are gated; large and cast-iron molds are exempt. Iiex iron shatters clay at any temperature.</summary>
public static class ClayHeatGate {
  /// <summary>Molten-item codes of the iron the iron works pours: pig iron and cast iron.</summary>
  public static readonly HashSet<string> IronCodes =
  [
    "iiex:ingot-pigiron",
    "iiex:ingot-castiron",
  ];

  /// <summary>True when metal at <paramref name="pourTemp"/> shatters <paramref name="mold"/>: a small clay mold
  /// above the ceiling, or at any temperature when <paramref name="metalCode"/> is one of <see cref="IronCodes"/>.</summary>
  public static bool WouldShatter(
    Block? mold,
    float pourTemp,
    string? metalCode = null
  ) =>
    MoldFits.IsSmall(mold)
    && (
      pourTemp > IiexValues.ClayMoldHeatCeiling
      || (metalCode != null && IronCodes.Contains(metalCode))
    );
}
