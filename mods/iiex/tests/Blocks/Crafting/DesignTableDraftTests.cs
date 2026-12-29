using IronIndustryExpanded.BlockStructures.Crafting.BlockEntities;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The design table's draft-input predicates over vanilla's own codes: vanilla charcoal and the three
/// mined coals are drawing media, and vanilla parchment (<c>game:paper-parchment</c>) is parchment.
/// The inventory-mutating <c>TryDraft</c> is covered by <see cref="DesignTableBeTests"/>.
/// </summary>
public class DesignTableDraftTests {
  private static ItemStack Stack(string code) =>
    new(new Item { Code = new AssetLocation(code) });

  #region Drawing medium

  // Fails when a vanilla coal ore or charcoal is refused, or anything else is taken.
  [Theory]
  [InlineData("game:charcoal", true)]
  [InlineData("game:ore-lignite", true)]
  [InlineData("game:ore-bituminouscoal", true)]
  [InlineData("game:ore-anthracite", true)]
  [InlineData("game:ore-limonite", false)]
  [InlineData("game:coal-contaminated", false)]
  [InlineData("game:paper-parchment", false)]
  [InlineData("game:stick", false)]
  [InlineData("iiex:charcoal", false)]
  public void Charcoal_and_mined_coal_are_drawing_media(
    string code,
    bool expected
  ) =>
    Assert.Equal(expected, BlockEntityDesignTable.IsDrawingMedium(Stack(code)));

  #endregion

  #region Parchment

  // Fails when vanilla parchment is refused, or another paper or domain is taken.
  [Theory]
  [InlineData("game:paper-parchment", true)]
  [InlineData("game:paper", false)]
  [InlineData("game:charcoal", false)]
  [InlineData("game:papyrus", false)]
  [InlineData("iiex:paper-parchment", false)]
  public void Only_vanilla_parchment_counts_as_parchment(
    string code,
    bool expected
  ) => Assert.Equal(expected, BlockEntityDesignTable.IsParchment(Stack(code)));

  #endregion

  [Fact]
  public void A_missing_stack_is_neither_medium_nor_parchment() {
    Assert.False(BlockEntityDesignTable.IsDrawingMedium(null));
    Assert.False(BlockEntityDesignTable.IsParchment(null));
  }
}
