using ExpandedLib.Definitions;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Checks the code table's facing overloads against the emitted <c>multiblockFacings</c> attribute.</summary>
public class IiexCodesTests {
  /// <summary>The emitted <c>multiblockFacings</c> for a one-cell layout whose only legend is <paramref name="code"/>.</summary>
  private static JToken? FacingsFor(string code) =>
    (
      (JObject)
        ExBlockDef
          .Create("iiex", "codeprobe")
          .MultiblockLayout(s => s.Legend('H', code).Layer(0, "H"))
          .ToJson()["attributes"]!
    )["multiblockFacings"];

  // Fails when a brick is left out of the ring's legend, or a wide or other brick gets in.
  [Theory]
  [InlineData("hoopedbrick-thin-black-n", true, false)]
  [InlineData("hoopedbrick-thin-brown-n", true, false)]
  [InlineData("hoopedbrick-thincorner-cream-n", true, false)]
  [InlineData("hoopedbrick-thin-gray-n", true, false)]
  [InlineData("bandedbrick-thin-orange-n", true, false)]
  [InlineData("bandedbrick-thin-red-n", true, false)]
  [InlineData("bandedbrick-thincorner-tan-e", true, false)]
  [InlineData("bandedbrick-thin-clinker-n", true, false)]
  [InlineData("bandedbrick-thin-clinkerrough-n", true, false)]
  [InlineData("hoopedbrick-thin-fire-n", true, true)]
  [InlineData("hoopedbrick-thin-tier1-s", true, true)]
  [InlineData("bandedbrick-thin-tier2-n", true, true)]
  [InlineData("bandedbrick-thincorner-tier3-w", true, true)]
  [InlineData("hoopedbrick-thin-clinkerrough-n", false, false)]
  [InlineData("hoopedbrick-face-red-n", false, false)]
  [InlineData("bandedbrick-face-fire-n", false, false)]
  public void The_puddling_ring_takes_these_bricks(
    string path,
    bool ring,
    bool open
  ) {
    AssetLocation code = new($"iiex:{path}");

    Assert.Equal(
      ring,
      WildcardUtil.Match(new AssetLocation(IiexCodes.PuddlingRing), code)
    );
    Assert.Equal(
      open,
      WildcardUtil.Match(new AssetLocation(IiexCodes.PuddlingRingOpen), code)
    );
  }

  #region The two spellings of a facing

  [Theory]
  [InlineData("north", "n")]
  [InlineData("west", "w")]
  [InlineData("east", "e")]
  [InlineData("south", "s")]
  public void A_side_group_takes_a_facing_and_keeps_the_letter(
    string side,
    string letter
  ) {
    string code = IiexBlocks.FurnaceColdblasttop.WithSide(
      BlockFacing.FromCode(side)
    );

    Assert.Equal($"iiex:furnace-coldblasttop-{letter}", code);
    Assert.NotNull(FacingsFor(code));
  }

  [Theory]
  [InlineData("north", "n")]
  [InlineData("south", "s")]
  [InlineData("east", "e")]
  [InlineData("west", "w")]
  public void An_orientation_group_takes_the_same_facing_and_keeps_the_letter(
    string side,
    string letter
  ) {
    string code = IiexBlocks.FurnaceTwintubblower.WithOrientation(
      BlockFacing.FromCode(side)
    );

    Assert.Equal($"iiex:furnace-twintubblower-{letter}", code);
    Assert.NotNull(FacingsFor(code));
  }

  [Theory]
  [InlineData("north")]
  [InlineData("south")]
  [InlineData("east")]
  [InlineData("west")]
  public void A_vanilla_sourced_group_takes_the_same_facing_and_keeps_the_full_word(
    string side
  ) {
    string code = IiexBlocks.SlagBrickstairs.WithHorizontalorientation(
      BlockFacing.FromCode(side)
    );

    Assert.Equal($"iiex:slag-brickstairs-up-{side}-*", code);
  }

  #endregion

  #region The negative control

  [Fact]
  public void A_wildcarded_code_is_not_orientation_checked() {
    Assert.Null(FacingsFor(IiexBlocks.FurnaceColdblasttop.Any));
    Assert.Null(FacingsFor(IiexBlocks.FurnaceChargedoor.Any));
  }

  #endregion
}
