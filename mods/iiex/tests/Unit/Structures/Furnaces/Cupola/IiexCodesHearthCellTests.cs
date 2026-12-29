using ExpandedLib.Definitions;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Checks the shaft furnace's interior cell wildcards in <c>IiexCodes</c>.</summary>
public class IiexCodesHearthCellTests {
  [Theory]
  // Superset of ChargeShaft.
  [InlineData("air")]
  [InlineData("coalpile")]
  [InlineData("furnace-chargepile")]
  [InlineData("hearthmetal-pigiron")]
  [InlineData("hearthmetal-castiron")]
  public void The_hearth_cell_admits_the_pool(string path) {
    Assert.True(
      WildcardUtil.Match(
        new Vintagestory.API.Common.AssetLocation(IiexCodes.HearthCell),
        new Vintagestory.API.Common.AssetLocation("iiex:" + path)
      )
    );
  }

  /// <summary>The pool member matches on the <c>hearthmetal-</c> separator, not on the bare prefix.</summary>
  [Theory]
  [InlineData("hearthmetal-pigiron", true)]
  [InlineData("hearthmetal-castiron", true)]
  [InlineData("hearthmetal-somefuturealloy", true)]
  [InlineData("hearthmetalother", false)]
  [InlineData("hearthmetalslag", false)]
  [InlineData("hearthmetal", false)]
  public void The_pool_member_matches_on_the_separator_not_on_the_prefix(
    string path,
    bool admitted
  ) =>
    Assert.Equal(
      admitted,
      WildcardUtil.Match(
        new Vintagestory.API.Common.AssetLocation(IiexCodes.HearthCell),
        new Vintagestory.API.Common.AssetLocation("iiex:" + path)
      )
    );

  /// <summary>Inside an alternation <c>*</c> is a regex quantifier; outside one it is an ordinary glob.</summary>
  [Theory]
  // Glob spelling inside an alternation: inverted.
  [InlineData("*:@(air|hearthmetal-*)", "hearthmetal-pigiron", false)]
  [InlineData("*:@(air|hearthmetal-*)", "hearthmetal-castiron", false)]
  [InlineData("*:@(air|hearthmetal-*)", "hearthmetal", true)]
  // Regex spelling inside an alternation: what the constant ships.
  [InlineData("*:@(air|hearthmetal-.*)", "hearthmetal-pigiron", true)]
  [InlineData("*:@(air|hearthmetal-.*)", "hearthmetal-castiron", true)]
  [InlineData("*:@(air|hearthmetal-.*)", "hearthmetal", false)]
  [InlineData("*:@(air|hearthmetal-.*)", "hearthmetalother", false)]
  // The same glob outside an alternation.
  [InlineData("*:hearthmetal-*", "hearthmetal-pigiron", true)]
  [InlineData("*:hearthmetal-*", "hearthmetal", false)]
  public void A_star_inside_an_alternation_is_a_regex_and_a_star_outside_one_is_a_glob(
    string wildcard,
    string path,
    bool matches
  ) =>
    Assert.Equal(
      matches,
      WildcardUtil.Match(
        new Vintagestory.API.Common.AssetLocation(wildcard),
        new Vintagestory.API.Common.AssetLocation("iiex:" + path)
      )
    );

  [Fact]
  public void The_hearth_cell_keeps_the_domain_wildcard_that_makes_it_work() {
    Assert.StartsWith("*:", IiexCodes.HearthCell);
    Assert.StartsWith("*:", IiexCodes.ChargeShaft);
  }

  #region The rig's copies of these strings

  /// <summary>Pins <see cref="FurnaceLayoutRig"/>'s glyph literals equal to the <see cref="IiexCodes"/> constants.</summary>
  [Fact]
  public void The_layout_rigs_glyphs_still_match_the_shipped_constants() {
    Assert.Equal(IiexCodes.ChargeShaft, FurnaceLayoutRig.ShaftGlyph);
    Assert.Equal(IiexCodes.HearthCell, FurnaceLayoutRig.HearthGlyph);
  }

  #endregion

  #region The domain half of an alternation

  /// <summary>A domainless alternation defaults to <c>game:</c> and admits no modded member.</summary>
  [Theory]
  [InlineData(
    "*:@(air|coalpile|furnace-chargepile)",
    "iiex:furnace-chargepile",
    true
  )]
  [InlineData("*:@(air|coalpile|furnace-chargepile)", "game:air", true)]
  [InlineData("*:@(air|coalpile|furnace-chargepile)", "game:coalpile", true)]
  [InlineData(
    "@(air|coalpile|furnace-chargepile)",
    "iiex:furnace-chargepile",
    false
  )]
  [InlineData("@(air|coalpile|furnace-chargepile)", "game:air", true)]
  [InlineData("game:coalpile", "iiex:coalpile", false)]
  [InlineData("*:coalpile", "iiex:coalpile", true)]
  public void A_bare_alternation_is_game_domained_and_cannot_admit_a_modded_block(
    string wildcard,
    string code,
    bool matches
  ) =>
    Assert.Equal(
      matches,
      WildcardUtil.Match(
        new Vintagestory.API.Common.AssetLocation(wildcard),
        new Vintagestory.API.Common.AssetLocation(code)
      )
    );

  /// <summary><c>*:</c> admits the path from any mod domain, unlike <c>VanillaCodes</c>' domainless masonry route.</summary>
  [Fact]
  public void The_domain_wildcard_admits_any_mods_matching_path_and_that_is_the_trade() {
    Assert.True(
      WildcardUtil.Match(
        new Vintagestory.API.Common.AssetLocation(IiexCodes.ChargeShaft),
        new Vintagestory.API.Common.AssetLocation("someothermod:coalpile")
      )
    );
    Assert.False(
      WildcardUtil.Match(
        new Vintagestory.API.Common.AssetLocation(VanillaCodes.CoalBed),
        new Vintagestory.API.Common.AssetLocation("someothermod:coalpile")
      )
    );
  }

  #endregion
}
