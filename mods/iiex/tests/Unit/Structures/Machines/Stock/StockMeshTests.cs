using ExpandedLib.Industry.Forming;
using IronIndustryExpanded.Structures.Machines.Stock;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Scales the composed mesh, including half-steps that no route names and no art draws.</summary>
public class StockMeshTests {
  // The bloom spreads only on the wide set, so a piece must name it to grow wider.
  private static WorkPiece Wide(float thickness, float gap) =>
    new(Stock.Bloom, thickness, gap, "flatwide");

  [Fact]
  public void A_fresh_piece_is_its_base_shape_untouched() {
    Vec3f scale = StockMesh.ScaleOf(WorkPiece.Fresh(Stock.Bloom));

    Assert.Equal(1f, scale.X, 3);
    Assert.Equal(1f, scale.Y, 3);
    Assert.Equal(1f, scale.Z, 3);
  }

  [Fact]
  public void A_rolled_piece_is_thinner_wider_and_longer() {
    // Every axis moves, each taken from the piece's own dimensions.
    Vec3f scale = StockMesh.ScaleOf(Wide(1f, 0f));

    Assert.True(scale.Y < 1f, "it should be thinner");
    Assert.True(scale.X > 1f, "and wider");
    Assert.True(scale.Z > 1f, "and longer");
  }

  [Fact]
  public void A_half_step_sits_between_the_two_rungs_it_lies_between() {
    // A half-step must read strictly between the two rungs it lies between.
    float atBase = StockMesh.ScaleOf(Wide(2f, 0f)).X;
    float atHalfStep = StockMesh.ScaleOf(Wide(1.75f, 1.5f)).X;
    float atGap = StockMesh.ScaleOf(Wide(1.5f, 0f)).X;

    Assert.True(atBase < atHalfStep && atHalfStep < atGap);
  }

  [Fact]
  public void A_form_with_no_authored_size_falls_back_to_the_base_shape() {
    var degenerate = new StockForm("degenerate", 0f, 3f, 8f, 16f, 0.5f);

    Vec3f scale = StockMesh.ScaleOf(new WorkPiece(degenerate, 1f, 0f));

    Assert.Equal(1f, scale.X, 3);
    Assert.Equal(1f, scale.Y, 3);
    Assert.Equal(1f, scale.Z, 3);
  }

  #region Cache key

  [Fact]
  public void Pieces_that_look_the_same_share_a_cached_mesh() {
    // Only geometry affects the cache key.
    var a = new WorkPiece(Stock.Bloom, 2f, 0f);
    var b = new WorkPiece(Stock.Bloom, 2f, 1.5f); // mid round, identical shape

    Assert.Equal(StockMesh.CacheKey(a), StockMesh.CacheKey(b));
    Assert.Equal(
      StockMesh.CacheKey(a),
      StockMesh.CacheKey(new WorkPiece(Stock.Bloom, 2f, 0f))
    );
  }

  [Fact]
  public void Pieces_that_look_different_do_not() {
    var bloom = new WorkPiece(Stock.Bloom, 2f, 0f);

    Assert.NotEqual(
      StockMesh.CacheKey(bloom),
      StockMesh.CacheKey(new WorkPiece(Stock.Bloom, 1f, 0f))
    );
    Assert.NotEqual(
      StockMesh.CacheKey(bloom),
      StockMesh.CacheKey(new WorkPiece(Stock.MerchantBar, 2f, 0f))
    );
    // The family fork is part of the appearance.
    Assert.NotEqual(
      StockMesh.CacheKey(bloom),
      StockMesh.CacheKey(bloom with { Family = "grooved" })
    );
  }

  // Fails when a piece with crops taken is keyed as an uncropped one, so its mesh is drawn full length (mutant: the
  // crops left out of CacheKey).
  [Fact]
  public void A_cropped_piece_has_a_key_of_its_own() {
    var bar = new WorkPiece(Stock.Bloom, 2f, 0f);

    Assert.NotEqual(
      StockMesh.CacheKey(bar),
      StockMesh.CacheKey(bar with { Cropped = 1 })
    );
    Assert.NotEqual(
      StockMesh.CacheKey(bar with { Cropped = 1 }),
      StockMesh.CacheKey(bar with { Cropped = 3 })
    );
    Assert.False(StockMesh.IsPlainMesh(bar with { Cropped = 1 }));
  }

  // Fails when the share of length kept ignores the crops, or loses the last product (mutants: cropped not read;
  // the clamp to one product removed).
  [Theory]
  [InlineData(0, 4, 1f)]
  [InlineData(1, 4, 0.75f)]
  [InlineData(3, 4, 0.25f)]
  [InlineData(4, 4, 0.25f)]
  [InlineData(2, 0, 1f)]
  public void A_cropped_piece_keeps_the_share_its_cuts_leave(
    int cropped,
    int count,
    float kept
  ) =>
    Assert.Equal(
      kept,
      StockMesh.LengthKept(
        new WorkPiece(Stock.Bloom, 2f, 0f, Cropped: cropped),
        count
      ),
      3
    );

  #endregion
}
