using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The bar piles as the craft walk joins them in the hand grid.</summary>
[Collection(ItemViewsCollection.Name)]
public class PileWalkTests {
  // Fails when the walk lays square bars with no grade, or a pile recipe refuses bars of No. 2.
  [Theory]
  [InlineData("iiex:four-bar pile, merchant bar")]
  [InlineData("iiex:four-bar pile, square bar")]
  [InlineData("iiex:rod pile, merchant bar halves")]
  [InlineData("iiex:rod pile, square bar halves")]
  public void The_walk_joins_the_pile(string recipe) {
    Assert.DoesNotContain(
      CraftWalkGuards.WalkedResult.Findings,
      f => f.Contains(recipe)
    );
    Assert.Contains(
      CraftWalkGuards.WalkedResult.Crafted,
      c => c.Recipe == recipe
    );
  }
}
