using ExpandedLib.Industry.Heat;

namespace IronIndustryExpanded.Tests;

/// <summary>Seeds <see cref="FuelBedRegistry"/> with what <c>assets/iiex/patches/vanilla/fuelbed.json</c> puts on the
/// game's fuels, which a hand-built world has no items for; idempotent.</summary>
public static class FuelBedSeeds {
  public static void SeedIiexFuels() {
    Seed("game:coke", FuelKind.Coke);
    Seed("game:charcoal", FuelKind.Charcoal);
    Seed("game:ore-bituminouscoal", FuelKind.Bituminous);
    Seed("game:ore-anthracite", FuelKind.Anthracite);
    Seed("game:ore-lignite", FuelKind.Lignite);
  }

  private static void Seed(string code, FuelKind kind) =>
    FuelBedRegistry.Register(code, new FuelBedData(kind, null, null));
}
