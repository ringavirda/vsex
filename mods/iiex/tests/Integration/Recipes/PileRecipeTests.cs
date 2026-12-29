using System;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Crafting.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Piles are joined in the crafting grid: two blooms side by side or end to end, four blooms, four bars or four bar halves two on
/// two.</summary>
[Collection(SharedIiex.Name)]
public class PileRecipeTests(SharedIiex shared) {
  private TestWorld _world => shared.World;

  private GridRecipe[] Making(string pile) =>
    _world
      .World.GridRecipes.Where(r =>
        r.Output?.ResolvedItemStack?.Collectible.Code.ToString() == pile
      )
      .ToArray();

  // Fails when the two-bloom recipe changes its shape, count or input: the pile is two blooms in a row of two.
  [Fact]
  public void Two_blooms_side_by_side_make_the_two_bloom_pile() {
    GridRecipe recipe = Assert.Single(Making("iiex:stock-bloompile2"));

    Assert.Equal((2, 1), (recipe.Width, recipe.Height));
    Assert.Equal(
      ["iiex:stock-bloom", "iiex:stock-bloom"],
      recipe
        .ResolvedIngredients.Where(i => i != null)
        .Select(i => i.Code.ToString())
    );
    Assert.Equal(1, recipe.Output.ResolvedItemStack.StackSize);
  }

  // Fails when the rod pile's recipe is laid as a row (the ingot pile's layout) or takes another count or input: the pile
  // is two blooms in a column.
  [Fact]
  public void Two_blooms_end_to_end_make_the_rod_pile() {
    GridRecipe recipe = Assert.Single(Making("iiex:stock-bloompilerod"));

    Assert.Equal((1, 2), (recipe.Width, recipe.Height));
    Assert.False(recipe.Shapeless);
    Assert.Equal(
      ["iiex:stock-bloom", "iiex:stock-bloom"],
      recipe
        .ResolvedIngredients.Where(i => i != null)
        .Select(i => i.Code.ToString())
    );
    Assert.Equal(1, recipe.Output.ResolvedItemStack.StackSize);
  }

  // Fails when the four-bloom recipe is a row or takes another count: the pile is two blooms on two.
  [Fact]
  public void Four_blooms_two_on_two_make_the_four_bloom_pile() {
    GridRecipe recipe = Assert.Single(Making("iiex:stock-bloompile4"));

    Assert.Equal((2, 2), (recipe.Width, recipe.Height));
    Assert.Equal(
      4,
      recipe.ResolvedIngredients.Count(i =>
        i?.Code.ToString() == "iiex:stock-bloom"
      )
    );
  }

  // Fails when either piece stops making its pile, or a piece of another kind makes it: one recipe a kind, each four of
  // the one piece, so a grid that mixes the two kinds matches neither.
  [Theory]
  [InlineData("iiex:stock-pile4", "iiex:merchantbar", "iiex:squarebar")]
  [InlineData(
    "iiex:stock-rodpile",
    "iiex:merchantbarhalf",
    "iiex:squarebarhalf"
  )]
  public void Four_of_one_kind_make_the_pile(
    string pile,
    string merchant,
    string square
  ) {
    GridRecipe[] recipes = Making(pile);

    Assert.Equal(2, recipes.Length);
    foreach (string piece in new[] { merchant, square }) {
      GridRecipe recipe = Assert.Single(
        recipes,
        r => r.ResolvedIngredients.Any(i => i?.Code.ToString() == piece)
      );
      Assert.Equal((2, 2), (recipe.Width, recipe.Height));
      Assert.Equal(
        4,
        recipe.ResolvedIngredients.Count(i => i?.Code.ToString() == piece)
      );
      Assert.Equal(1, recipe.Output.ResolvedItemStack.StackSize);
    }
  }

  private bool Matches(string pile, string bloomCode, float? thickness) {
    var stack = new ItemStack(
      _world.World.GetItem(new AssetLocation(bloomCode))
    );
    if (thickness is { } t)
      new WorkPiece(Stock.Bloom, t, 0f, "flat").ToStack(stack);
    return Making(pile)
      .All(recipe =>
        recipe
          .ResolvedIngredients.Where(i => i != null)
          .All(i => stack.Collectible.MatchesForCrafting(stack, recipe, i))
      );
  }

  // Fails when MatchesForCrafting stops reading the gauge (the base-state check returns true): a bloom rolled to 1.75 or 1.5
  // joins a pile; an unrolled one still does, whether it is a bare item or carries its work piece.
  [Theory]
  [InlineData("iiex:stock-bloompile2", null, true)]
  [InlineData("iiex:stock-bloompile2", 2f, true)]
  [InlineData("iiex:stock-bloompile2", 1.75f, false)]
  [InlineData("iiex:stock-bloompile2", 1.5f, false)]
  [InlineData("iiex:stock-bloompilerod", null, true)]
  [InlineData("iiex:stock-bloompilerod", 1.75f, false)]
  [InlineData("iiex:stock-bloompile4", null, true)]
  [InlineData("iiex:stock-bloompile4", 2f, true)]
  [InlineData("iiex:stock-bloompile4", 1.75f, false)]
  [InlineData("iiex:stock-bloompile4", 1.5f, false)]
  public void A_part_rolled_bloom_joins_no_pile(
    string pile,
    float? thickness,
    bool joins
  ) => Assert.Equal(joins, Matches(pile, "iiex:stock-bloom", thickness));

  private bool BarJoins(
    string bar,
    int? grade,
    string pile = "iiex:stock-pile4"
  ) {
    var stack = new ItemStack(_world.World.GetItem(new AssetLocation(bar)));
    if (grade is { } g)
      stack.Attributes.SetInt("grade", g);
    return Making(pile)
      .Where(r => r.ResolvedIngredients.Any(i => i?.Code.ToString() == bar))
      .All(recipe =>
        recipe
          .ResolvedIngredients.Where(i => i != null)
          .All(i => stack.Collectible.MatchesForCrafting(stack, recipe, i))
      );
  }

  // Fails when a No. 1 square bar joins a pile (the grade check returns true), or a bar of No. 2 or 3 stops joining:
  // a stack with no grade attribute is No. 1.
  [Theory]
  [InlineData(null, false)]
  [InlineData(1, false)]
  [InlineData(2, true)]
  [InlineData(3, true)]
  public void A_square_bar_joins_the_four_bar_pile_at_No_2_or_better(
    int? grade,
    bool joins
  ) => Assert.Equal(joins, BarJoins("iiex:squarebar", grade));

  // Fails when the grade check reaches merchant bars: four plain merchant bars are No. 1 and still make the pile.
  [Theory]
  [InlineData(null)]
  [InlineData(2)]
  public void A_merchant_bar_joins_the_four_bar_pile_at_any_grade(int? grade) =>
    Assert.True(BarJoins("iiex:merchantbar", grade));

  // Fails when a No. 1 square half joins the rod pile (the rod pile left out of ItemSquareBar's pile codes), or the
  // grade check reaches merchant halves.
  [Theory]
  [InlineData("iiex:squarebarhalf", null, false)]
  [InlineData("iiex:squarebarhalf", 1, false)]
  [InlineData("iiex:squarebarhalf", 2, true)]
  [InlineData("iiex:squarebarhalf", 3, true)]
  [InlineData("iiex:merchantbarhalf", null, true)]
  public void A_square_half_joins_the_rod_pile_at_No_2_and_a_merchant_half_at_any_grade(
    string half,
    int? grade,
    bool joins
  ) => Assert.Equal(joins, BarJoins(half, grade, "iiex:stock-rodpile"));

  // Fails when a bench bill stops asking the stack's own item (mutant: CraftBills.Pays asks MatchesForCrafting of a vessel
  // only): a bloom the mill has begun to roll then pays for a pile of blooms.
  [Theory]
  [InlineData("iiex:stock-bloom", null, true)]
  [InlineData("iiex:stock-bloom", 2f, true)]
  [InlineData("iiex:stock-bloom", 1.75f, false)]
  [InlineData("iiex:stock-bloompile2", null, false)]
  public void A_rolled_bloom_or_a_laid_pile_pays_no_bench_bill(
    string code,
    float? thickness,
    bool pays
  ) {
    TestWorld world = shared.World;
    TestPlayer player = TestPlayer.Create(world);
    CraftOrder order = new BlockEntityWorkbench()
      .Orders(world.World)
      .First(o =>
        o.Product.Collectible.Code.ToString() == "iiex:stock-bloompile2"
      );
    ItemSlot[] grid =
    [
      .. Enumerable
        .Range(0, BlockEntityWorkbench.GridSlots)
        .Select(_ => (ItemSlot)new DummySlot()),
    ];
    foreach (CraftInput input in order.Inputs) {
      var piece = new ItemStack(world.World.GetItem(new AssetLocation(code)));
      if (thickness is { } t)
        new WorkPiece(Stock.Bloom, t, 0f, "flat").ToStack(piece);
      player.Hotbar[input.Slot].Itemstack = piece;
      grid[input.Slot].Itemstack = player.Hotbar[input.Slot].TakeOutWhole();
    }
    var sequence = new CraftSequence(
      order.Recipe!,
      [new CraftStep("game:hammer-*", null, 5f, null, null, null)],
      []
    );
    var run = new CraftSequenceRun(sequence, order, grid, new Random(1));
    var hammer = new DummySlot(
      new ItemStack(
        world.World.GetItem(new AssetLocation("game:hammer-copper"))
      )
    );

    Assert.Equal(
      pays ? CraftSequenceProgress.Working : CraftSequenceProgress.Idle,
      run.Hold(world.World, 0.1f, hammer, null, false)
    );
  }
}
