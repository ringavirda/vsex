namespace IronIndustryExpanded.BlockStructures;

/// <summary>The construction materials a broken iiex machine loses part of.</summary>
internal static class IiexBreakReturns {
  /// <summary>The codes returned at <see cref="IiexConfig.RccBrokenDropsRatio"/> when a machine is taken apart: bricks,
  /// mortar, clay, sand, lime, nails and rivets. Each is a wildcard matched against the paid code; every
  /// other material returns whole.</summary>
  public static readonly string[] Lost =
  [
    "game:burnedbrick-*",
    "game:refractorybrick-*",
    "game:mortar",
    "game:clay-*",
    "game:sand-*",
    "game:lime",
    "game:metalnailsandstrips-*",
    "iiex:rivet",
  ];
}
