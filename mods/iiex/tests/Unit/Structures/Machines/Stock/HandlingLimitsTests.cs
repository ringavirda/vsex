using ExpandedLib.Industry.Forming;
using IronIndustryExpanded.Structures.Machines.Stock;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The sizes the forge and the hollow fire take, read off pieces of the shipped forms.</summary>
public class HandlingLimitsTests {
  private static WorkPiece Piece(
    string form,
    float thickness,
    string? family = null
  ) => new(StockFormRegistry.Shared.All[form], thickness, 0f, family);

  // Fails when the forge's length limit drops below 5 (4 refuses the bloom).
  [Fact]
  public void Forge_takes_the_bloom() =>
    Assert.True(HandlingLimits.ForgeFits(Piece("bloom", 2f)));

  // Fails when the length check turns strict (`<` 10 refuses a bar exactly 10 long).
  [Fact]
  public void Forge_takes_merchant_bar_at_1_0() {
    WorkPiece bar = Piece("merchantbar", 1f);

    Assert.Equal(10f, bar.Length, 2);
    Assert.True(HandlingLimits.ForgeFits(bar));
  }

  // Fails when the forge's length limit rises to 16 (the bar at 13.3 is taken).
  [Fact]
  public void Forge_refuses_merchant_bar_at_0_75() {
    WorkPiece bar = Piece("merchantbar", 0.75f);

    Assert.Equal(13.33f, bar.Length, 2);
    Assert.False(HandlingLimits.ForgeFits(bar));
  }

  // Fails when the length check is removed: the plate bar is 4 wide and passes the width alone.
  [Fact]
  public void Forge_refuses_plate_bar() {
    WorkPiece bar = Piece("platebar", 0.25f);

    Assert.Equal(20f, bar.Length, 2);
    Assert.False(HandlingLimits.ForgeFits(bar));
  }

  // Fails when the width check is removed or its limit passes 12.
  [Fact]
  public void Forge_refuses_a_piece_over_10_wide() {
    WorkPiece plate = Piece("pile4", 2f, "flatwide");

    Assert.Equal(20f, plate.Width, 2);
    Assert.False(HandlingLimits.ForgeFits(plate));
  }

  // Fails when the hollow's length limit is 48 (the 44 long piece is taken) or turns strict (the 40 is refused).
  [Fact]
  public void Hollow_takes_a_piece_to_exactly_40_and_refuses_one_at_44() {
    WorkPiece at40 = Piece("pile2", 1f, "grooved");
    WorkPiece at44 = Piece("pile2", 0.95f, "grooved");

    Assert.Equal(40f, at40.Length, 2);
    Assert.Equal(44.3f, at44.Length, 1);
    Assert.True(HandlingLimits.HollowFits(at40));
    Assert.False(HandlingLimits.HollowFits(at44));
  }

  // Fails when the hollow's width limit falls back to 12 (the 20 wide plate is refused).
  [Fact]
  public void Hollow_takes_a_20_wide_plate() {
    WorkPiece plate = Piece("pile4", 2f, "flatwide");

    Assert.Equal(20f, plate.Width, 2);
    Assert.True(HandlingLimits.HollowFits(plate));
  }

  // Fails when the thickness check is removed (the 3.5 thick piece is short and narrow enough).
  [Fact]
  public void Hollow_refuses_a_piece_over_3_thick() {
    WorkPiece thick = Piece("bloom", 3.5f);

    Assert.False(HandlingLimits.HollowFits(thick));
    Assert.True(HandlingLimits.HollowFits(Piece("bloom", 3f)));
  }

  // Fails when the grooved spread is not -1 (the 1.0 stage is 10 long, not 20) or a stage runs past the hollow's 40.
  [Theory]
  [InlineData(1.75f, 6.53f)]
  [InlineData(1.5f, 8.89f)]
  [InlineData(1.25f, 12.8f)]
  [InlineData(1f, 20f)]
  public void Hollow_takes_every_grooved_bloom_stage(
    float thickness,
    float length
  ) {
    WorkPiece stage = Piece("bloom", thickness, "grooved");

    Assert.Equal(length, stage.Length, 1);
    Assert.True(HandlingLimits.HollowFits(stage));
  }
}
