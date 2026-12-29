namespace IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;

/// <summary>The bricks of a puddling chimney's ring and flue, as alternation lists for a block code wildcard.</summary>
internal static class ChimneyBricks {
  /// <summary>The colours of common brick.</summary>
  internal const string RingCommon =
    "black|brown|cream|gray|orange|red|tan|clinker";

  /// <summary>Fire brick and the refractory tiers.</summary>
  internal const string RingOpen = "fire|tier1|tier2|tier3";

  /// <summary>The refractory tiers, the bricks of a flue block that counts.</summary>
  internal const string Flue = "tier1|tier2|tier3";
}
