using IronIndustryExpanded.BlockStructures.Construction;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The bundles a stage pays for the bolts it draws.</summary>
public class BoltBundlesTests {
  // Fails when the count divides by four, or rounds down, so a stage drawing nine bolts pays one bundle and leaves one bolt unpaid.
  [Theory]
  [InlineData(0, 0)]
  [InlineData(1, 1)]
  [InlineData(4, 1)]
  [InlineData(8, 1)]
  [InlineData(9, 2)]
  [InlineData(16, 2)]
  [InlineData(24, 3)]
  public void A_stage_pays_the_bundles_that_cover_its_drawn_bolts(
    int drawn,
    int bundles
  ) {
    Assert.Equal(bundles, BoltBundles.Of(drawn));
  }

  // Fails when the piles divide by eight, or round down, so 52 heads pay 7 and 5 heads pay one pile with a head unpaid.
  [Theory]
  [InlineData(0, 0)]
  [InlineData(1, 1)]
  [InlineData(4, 1)]
  [InlineData(5, 2)]
  [InlineData(52, 13)]
  [InlineData(80, 20)]
  public void A_stage_pays_the_piles_that_cover_its_drawn_rivets(
    int drawn,
    int piles
  ) {
    Assert.Equal(piles, BoltBundles.RivetPiles(drawn));
  }
}
