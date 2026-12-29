using System;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.Stock;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The work piece: gauge and round state carried on the item stack; a gap lands in two feeds.</summary>
public class WorkPieceTests {
  private static ItemStack Stack() =>
    new(new TestWorld().RegisterItem("iiex:stock-bloom"));

  #region The piece is one gauge across its whole width

  [Theory]
  [InlineData("bloom", 2f)]
  [InlineData("bloom", 1.5f)]
  [InlineData("bloom", 1f)]
  [InlineData("bloom", 0.5f)]
  [InlineData("pile4", 2f)]
  [InlineData("pile4", 1f)]
  [InlineData("pile4", 0.5f)]
  public void A_pieces_width_is_the_whole_forms_width(
    string formName,
    float thickness
  ) {
    StockForm form = StockFormRegistry.Shared.All[formName];

    Assert.Equal(
      form.WidthAt(thickness),
      new WorkPiece(form, thickness, 0f).Width,
      3
    );
  }

  [Fact]
  public void A_bloom_rolled_out_is_the_bar_of_the_set_that_rolled_it() {
    var merchant = new WorkPiece(Stock.Bloom, 0.5f, 0f, "flat");
    var square = new WorkPiece(Stock.Bloom, 1f, 0f, "grooved");
    var plate = new WorkPiece(Stock.Bloom, 0.25f, 0f, "flatwide");

    Assert.Equal(2f, merchant.Width, 3);
    Assert.Equal(20f, merchant.Length, 2);
    Assert.Equal(1f, square.Width, 3);
    Assert.Equal(20f, square.Length, 2);
    Assert.Equal(4f, plate.Width, 3);
    Assert.Equal(20f, plate.Length, 2);
    // The same gauge on the other family is the other spread.
    Assert.Equal(2f * MathF.Cbrt(4f), plate.WidthAt(0.5f), 3);
    Assert.Equal(2f, plate.WidthAt(0.5f, "flat"), 3);
  }

  [Fact]
  public void A_fresh_piece_is_at_the_forms_base_thickness() {
    WorkPiece fresh = WorkPiece.Fresh(Stock.Bloom);

    Assert.Equal(Stock.Bloom.BaseThickness, fresh.Thickness);
    Assert.Equal(Stock.Bloom.BaseWidth, fresh.Width, 3);
    Assert.Equal(Stock.Bloom.BaseLength, fresh.Length, 3);
    Assert.Equal(0f, fresh.Gap); // and it is half way through nothing
  }

  [Fact]
  public void A_piece_never_spreads_past_the_forms_ceiling() {
    StockForm bloom = Stock.Bloom;

    Assert.Equal(
      bloom.MaxWidth,
      new WorkPiece(bloom, 0.1f, 0f, "flatwide").Width,
      3
    );
  }

  #endregion

  #region A gap costs two feeds

  [Fact]
  public void Round_one_lands_the_half_step_and_round_two_lands_the_gap() {
    WorkPiece piece = WorkPiece.Fresh(Stock.Bloom); // 2.0

    WorkPiece half = piece.Feed(1.5f);
    Assert.Equal(1.75f, half.Thickness, 3);
    Assert.Equal(1.5f, half.Gap); // it is half way through the 1.5 gap

    WorkPiece landed = half.Feed(1.5f);
    Assert.Equal(1.5f, landed.Thickness, 3);
    Assert.Equal(0f, landed.Gap); // and standing on it again
  }

  [Fact]
  public void Two_feeds_take_a_piece_through_one_whole_gap() {
    WorkPiece piece = new WorkPiece(Stock.Bloom, 2f, 0f).Feed(1.5f).Feed(1.5f);

    Assert.Equal(1.5f, piece.Thickness, 3);
    Assert.Equal(0f, piece.Gap);
    Assert.Equal(2, WorkPiece.FeedsPerGap);
  }

  [Fact]
  public void A_gap_the_piece_is_not_half_way_through_starts_its_own_round_one() {
    // A gap the piece has not started counts as that gap's round one.
    var half = new WorkPiece(Stock.Bloom, 1.75f, 1.5f);

    Assert.Equal(1.375f, half.RoundTarget(1.0f), 3);
    Assert.Equal(1.375f, half.Feed(1.0f).Thickness, 3);
    Assert.Equal(1.0f, half.Feed(1.0f).Gap);
  }

  #endregion

  #region Cropping (what a shear takes out of a piece)

  [Fact]
  public void A_fresh_piece_is_whole_and_worth_its_jobs_whole_count() {
    WorkPiece piece = WorkPiece.Fresh(Stock.Bloom);

    Assert.False(piece.IsPartCropped);
    Assert.Equal(4, piece.CropsLeft(4));
    Assert.False(piece.IsSpent(4));
  }

  [Fact]
  public void Each_crop_takes_one_product_and_leaves_the_rest_in_the_piece() {
    WorkPiece piece = WorkPiece.Fresh(Stock.Bloom);

    piece = piece.Crop(4);
    Assert.True(piece.IsPartCropped);
    Assert.Equal(3, piece.CropsLeft(4));

    piece = piece.Crop(4).Crop(4);
    Assert.Equal(1, piece.CropsLeft(4));
    Assert.False(piece.IsSpent(4));
  }

  [Fact]
  public void A_worked_out_piece_is_spent_and_cannot_yield_another() {
    WorkPiece piece = WorkPiece.Fresh(Stock.Bloom);
    for (int i = 0; i < 4; i++)
      piece = piece.Crop(4);

    Assert.True(piece.IsSpent(4));
    Assert.Equal(0, piece.CropsLeft(4));
    // A crop past spent is a no-op, not a negative tally.
    Assert.Equal(4, piece.Crop(4).Cropped);
  }

  // Fails when the shear counts a cut a product (mutant: CutsLeft returns CropsLeft), takes none for a spent piece
  // or fewer than one for the piece's last product.
  [Theory]
  [InlineData(0, 4, 3)]
  [InlineData(1, 4, 2)]
  [InlineData(2, 4, 1)]
  [InlineData(3, 4, 1)]
  [InlineData(4, 4, 0)]
  [InlineData(0, 2, 1)]
  public void A_piece_takes_one_cut_fewer_than_its_products(
    int cropped,
    int count,
    int cuts
  ) {
    var piece = new WorkPiece(Stock.Bloom, 1.5f, 0f, "flat", cropped);

    Assert.Equal(cuts, piece.CutsLeft(count));
  }

  [Fact]
  public void A_crop_moves_nothing_but_the_tally() {
    // A crop changes only the tally; length is the art's, not the piece's.
    var piece = new WorkPiece(Stock.Bloom, 1.5f, 1.0f, "flat");

    WorkPiece cropped = piece.Crop(6);

    Assert.Equal(piece with { Cropped = 1 }, cropped);
  }

  [Fact]
  public void The_jobs_count_stays_the_authority_when_it_is_retuned() {
    // The tally counts crops taken, not crops remaining.
    WorkPiece piece = WorkPiece.Fresh(Stock.Bloom).Crop(4).Crop(4);

    Assert.Equal(2, piece.CropsLeft(4));
    Assert.Equal(4, piece.CropsLeft(6));
    Assert.True(piece.IsSpent(2));
  }

  #endregion

  #region Stack round-trip (the piece survives the carry-back)

  [Fact]
  public void A_piece_survives_a_round_trip_through_its_stack() {
    // Round-trip state lives on the item stack.
    var original = new WorkPiece(Stock.Bloom, 1.75f, 1.5f, "flat");
    ItemStack stack = Stack();
    original.ToStack(stack);

    WorkPiece? read = WorkPiece.FromStack(stack);

    Assert.NotNull(read);
    Assert.Equal(Stock.Bloom, read!.Form);
    Assert.Equal(1.75f, read.Thickness, 3);
    Assert.Equal(1.5f, read.Gap, 3); // the gap it is half way through survives
    Assert.Equal("flat", read.Family);
  }

  [Fact]
  public void Rewriting_a_stack_replaces_the_previous_state() {
    ItemStack stack = Stack();
    new WorkPiece(Stock.Bloom, 1.75f, 1.5f, "flat").ToStack(stack);
    WorkPiece.Fresh(Stock.Bloom).ToStack(stack);

    WorkPiece? read = WorkPiece.FromStack(stack);

    Assert.Equal(Stock.Bloom.BaseThickness, read!.Thickness);
    Assert.Equal(0f, read.Gap);
    Assert.Null(read.Family);
  }

  [Fact]
  public void The_crop_tally_survives_the_carry_back_too() {
    var piece = new WorkPiece(Stock.Bloom, 1.5f, 0f, "flat", Cropped: 2);
    ItemStack stack = Stack();
    piece.ToStack(stack);

    Assert.Equal(2, WorkPiece.FromStack(stack)!.Cropped);
  }

  [Fact]
  public void An_uncropped_piece_carries_no_crop_state_at_all() {
    // Absence, not zero: two whole pieces still stack together.
    ItemStack stack = Stack();
    new WorkPiece(Stock.Bloom, 1.5f, 0f, "flat", 3).ToStack(stack);
    Assert.NotNull(stack.Attributes["stockCropped"]);

    WorkPiece.Fresh(Stock.Bloom).ToStack(stack);

    Assert.Null(stack.Attributes["stockCropped"]);
    Assert.Equal(0, WorkPiece.FromStack(stack)!.Cropped);
  }

  [Fact]
  public void A_stack_with_no_work_state_is_not_a_work_piece() {
    Assert.Null(WorkPiece.FromStack(null));
    Assert.Null(WorkPiece.FromStack(Stack())); // never rolled, carries nothing
  }

  [Fact]
  public void An_unknown_form_is_refused_rather_than_guessed() {
    // A stack naming an unregistered form must not fall back to a default form.
    ItemStack stack = Stack();
    stack.Attributes.SetString("stockForm", "nosuchform");

    Assert.Null(WorkPiece.FromStack(stack));
  }

  [Fact]
  public void A_piece_rolled_under_the_per_side_model_reads_as_its_least_worked_side() {
    // No gap was recorded under the old model.
    ItemStack stack = Stack();
    stack.Attributes.SetString("stockForm", "bloom");
    stack.Attributes["stripThickness"] = new FloatArrayAttribute([1f, 2f]);
    stack.Attributes["stripTurned"] = new BoolArrayAttribute([true, false]);

    WorkPiece? read = WorkPiece.FromStack(stack);

    Assert.Equal(2f, read!.Thickness);
    Assert.Equal(0f, read.Gap);
  }

  [Fact]
  public void Writing_a_migrated_piece_back_drops_the_per_side_keys() {
    // One-way: a piece that has been through the mill once stops carrying both forms.
    ItemStack stack = Stack();
    stack.Attributes.SetString("stockForm", "bloom");
    stack.Attributes["stripThickness"] = new FloatArrayAttribute([2f]);
    stack.Attributes["stripTurned"] = new BoolArrayAttribute([true]);

    WorkPiece.FromStack(stack)!.ToStack(stack);

    Assert.Null(stack.Attributes["stripThickness"]);
    Assert.Null(stack.Attributes["stripTurned"]);
  }

  #endregion

  #region Fresh stock off the crafting grid

  /// <summary>Fresh stock exactly as the game hands it over: the form lives on the item type, the stack carries nothing.</summary>
  private static ItemStack FreshStock(TestWorld world, StockForm form) {
    Item item = world.RegisterItem($"iiex:stock-{form.Name}");
    item.Attributes = new JsonObject(
      Newtonsoft.Json.Linq.JToken.Parse(
        $$"""{ "stockForm": "{{form.Name}}" }"""
      )
    );
    return new ItemStack(item);
  }

  [Fact]
  public void Stock_straight_off_the_grid_is_already_a_work_piece() {
    // Reads only from the item type; nothing has been written to the stack yet.
    ItemStack stack = FreshStock(new TestWorld(), Stock.Bloom);

    WorkPiece? piece = WorkPiece.FromStack(stack);

    Assert.NotNull(piece);
    Assert.Equal(Stock.Bloom, piece!.Form);
    Assert.Equal(Stock.Bloom.BaseThickness, piece.Thickness);
  }

  [Fact]
  public void The_stack_state_wins_over_the_item_types_declaration() {
    // The stack's own state takes priority over the item type's declaration.
    var world = new TestWorld();
    ItemStack stack = FreshStock(world, Stock.Bloom);
    new WorkPiece(Stock.Bloom, 0.5f, 0f).ToStack(stack);

    Assert.Equal(0.5f, WorkPiece.FromStack(stack)!.Thickness);
  }

  [Fact]
  public void An_item_type_naming_an_unknown_form_is_still_refused() {
    var world = new TestWorld();
    Item item = world.RegisterItem("iiex:stock-phantom");
    item.Attributes = new JsonObject(
      Newtonsoft.Json.Linq.JToken.Parse("""{ "stockForm": "nosuchform" }""")
    );

    Assert.Null(WorkPiece.FromStack(new ItemStack(item)));
  }

  #endregion
}
