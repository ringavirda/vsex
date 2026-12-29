using System;

namespace IronIndustryExpanded.Items.Fasteners;

/// <summary>A bolt item is a bundle of four: a stage pays one bundle for each eight bolts its drawing shows.</summary>
internal static class BoltBundles {
  /// <summary>Bolts in one <c>iiex:bolt</c> item.</summary>
  public const int PerBundle = 4;

  /// <summary>The bundles a stage pays for the bolts it draws.</summary>
  /// <param name="drawn">Bolts drawn in the stage, 0 or more.</param>
  /// <returns>Whole bundles, rounded up; 0 for no bolts.</returns>
  public static int Of(int drawn) =>
    (drawn + 2 * PerBundle - 1) / (2 * PerBundle);

  /// <summary>Rivets in one <c>iiex:rivet</c> pile.</summary>
  public const int RivetsPerPile = Items
    .Fasteners
    .FastenerItemDefinitions
    .RivetsPerPile;

  /// <summary>The rivet piles a stage pays for the rivet heads its drawing shows.</summary>
  /// <param name="drawn">Rivet heads drawn in the stage, 0 or more.</param>
  /// <returns>Whole piles, rounded up; 0 for no heads.</returns>
  public static int RivetPiles(int drawn) =>
    (drawn + RivetsPerPile - 1) / RivetsPerPile;
}
