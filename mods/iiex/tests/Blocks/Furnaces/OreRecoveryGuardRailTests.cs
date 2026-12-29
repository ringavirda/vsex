using IronIndustryExpanded;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The recovery floor: the blast furnace must never yield less iron per ore than a vanilla
/// bloomery.</summary>
public class OreRecoveryGuardRailTests {
  /// <summary>Vanilla's anchor: a bloomery recovers about 50 % of an iron nugget, 5 u.</summary>
  private const float BloomeryUnitsPerNugget = 5f;

  // Fails when the raw ore recovery is set below the bloomery's.
  [Fact]
  public void The_iwex_chain_never_yields_less_iron_per_ore_than_a_vanilla_bloomery() =>
    Assert.True(
      IiexValues.BfIronPerOreUnit >= BloomeryUnitsPerNugget,
      $"the blast furnace recovers {IiexValues.BfIronPerOreUnit:0.###} u/nugget against the bloomery's "
        + $"{BloomeryUnitsPerNugget:0.###} - the iiex chain has become a DOWNGRADE."
    );

  // Fails when roasting the ore recovers no more than charging it raw.
  [Fact]
  public void Roasted_ore_recovers_more_than_raw() =>
    Assert.True(
      IiexValues.BfIronPerRoastedOreUnit > IiexValues.BfIronPerOreUnit
    );
}
