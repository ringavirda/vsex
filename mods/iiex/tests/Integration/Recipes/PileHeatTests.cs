using System;
using System.Linq;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.Items;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A pile joined in the hand grid leaves it at the mean heat of its pieces, taken as the game takes it: the
/// recipe matched, the output made into the output slot, the input consumed.</summary>
[Collection(IiexWorldCollection.Name)]
public class PileHeatTests : IClassFixture<IiexWorld>, System.IDisposable {
  private readonly TestWorld _world;

  public PileHeatTests(IiexWorld shared) {
    _world = shared.World;
    if (Piles().Length == 0)
      CraftWalkGuards.AddRecipes(_world);
    GradeCarryTests.Resolve(_world);
    CollectibleBehaviorGrade.Attach(_world.Api);
  }

  public void Dispose() => GradeLadders.Shared.Clear();

  private const int Size = HandGrid.Size;
  private const float Hot = 1000f;

  private GridRecipe[] Piles() =>
    [
      .. _world.World.GridRecipes.Where(r =>
        r.Output?.ResolvedItemStack?.Collectible is ItemStockPiece
      ),
    ];

  private static int Pieces(GridRecipe recipe) =>
    recipe.ResolvedIngredients.Count(i => i != null);

  private ItemSlot[] Laid(
    GridRecipe recipe,
    System.Func<int, ItemStack, ItemStack> set
  ) {
    ItemSlot[] grid =
    [
      .. Enumerable
        .Range(0, Size * Size)
        .Select(_ => (ItemSlot)new DummySlot()),
    ];
    int n = 0;
    for (int i = 0; i < recipe.ResolvedIngredients.Length; i++)
      if (recipe.ResolvedIngredients[i] is { } ingredient) {
        ItemStack stack = ingredient.ResolvedItemStack.Clone();
        stack.StackSize = 3;
        stack.Attributes.SetInt(Grades.Attribute, 3);
        grid[(i / recipe.Width * Size) + (i % recipe.Width)].Itemstack = set(
          n++,
          stack
        );
      }
    return grid;
  }

  private static ItemStack Heated(
    IWorldAccessor world,
    ItemStack stack,
    float t
  ) {
    stack.Collectible.SetTemperature(world, stack, t, false);
    return stack;
  }

  // The game's own sequence for one craft out of the grid.
  private ItemStack Craft(GridRecipe recipe, ItemSlot[] grid) {
    TestWorld world = _world;
    TestPlayer player = TestPlayer.Create(world);
    Assert.True(recipe.Matches(player.Player, world.World, grid, Size));
    var output = new DummySlot();
    recipe.GenerateOutputStack(grid, output);
    ItemStack made = output.TakeOutWhole();
    Assert.True(recipe.ConsumeInput(player.Player, grid, Size));
    return made;
  }

  private static float Temperature(TestWorld world, ItemStack stack) =>
    stack.Collectible.GetTemperature(world.World, stack);

  // Fails when no pile recipe is found or one is not made by a stock piece class (a later pile recipe would not get the hook).
  [Fact]
  public void Every_pile_recipe_is_found() => Assert.True(Piles().Length >= 7);

  // Fails when the hook is gone from the pile's class (the pile comes out at the game's default 20) or the mean is replaced by
  // the first piece's heat: one piece hot and the rest cold gives (Hot + 20 * (n - 1)) / n.
  [Fact]
  public void A_pile_of_hot_and_cold_pieces_comes_out_at_their_mean() {
    TestWorld world = _world;
    foreach (GridRecipe recipe in Piles()) {
      ItemSlot[] grid = Laid(
        recipe,
        (n, s) => n == 0 ? Heated(world.World, s, Hot) : s
      );
      int pieces = Pieces(recipe);

      ItemStack made = Craft(recipe, grid);

      Assert.Equal(
        (Hot + (pieces - 1) * GlobalConstants.CollectibleDefaultTemperature)
          / pieces,
        Temperature(world, made),
        1
      );
    }
  }

  // Fails when the pieces are not all counted: heats 200, 300 ... average to 200 + 50 * (n - 1).
  [Fact]
  public void A_pile_of_pieces_at_different_heats_comes_out_at_the_average() {
    TestWorld world = _world;
    foreach (GridRecipe recipe in Piles()) {
      ItemSlot[] grid = Laid(
        recipe,
        (n, s) => Heated(world.World, s, 200f + 100f * n)
      );
      int pieces = Pieces(recipe);

      ItemStack made = Craft(recipe, grid);

      Assert.Equal(200f + 50f * (pieces - 1), Temperature(world, made), 1);
    }
  }

  // Fails when a cold pile gets a temperature attribute (the cold check is dropped): it would no longer stack with a
  // pile made of cold pieces.
  [Fact]
  public void A_pile_of_cold_pieces_has_no_temperature_and_stacks_with_another() {
    TestWorld world = _world;
    foreach (GridRecipe recipe in Piles()) {
      ItemStack first = Craft(recipe, Laid(recipe, (_, s) => s));
      ItemStack second = Craft(recipe, Laid(recipe, (_, s) => s));

      Assert.Null(first.Attributes["temperature"]);
      Assert.True(
        first.Equals(
          world.World,
          second,
          GlobalConstants.IgnoredStackAttributes
        )
      );
    }
  }

  // Fails when the grade is no longer the lowest of the pieces' or is lost with the heat: the last piece is No. 2 and
  // the rest No. 3; pieces off the ladder, the blooms, make a No. 1 pile.
  [Fact]
  public void A_hot_pile_keeps_the_lowest_grade() {
    TestWorld world = _world;
    foreach (GridRecipe recipe in Piles()) {
      int pieces = Pieces(recipe);
      ItemSlot[] grid = Laid(
        recipe,
        (n, s) => {
          s.Attributes.SetInt("grade", n == pieces - 1 ? 2 : 3);
          return Heated(world.World, s, Hot);
        }
      );

      ItemStack made = Craft(recipe, grid);

      bool graded =
        GradeLadders.Shared.For(
          recipe
            .ResolvedIngredients.First(i => i != null)
            .ResolvedItemStack.Collectible
        ) != null;
      Assert.Equal(graded ? 2 : 1, Grades.Of(made));
      Assert.Equal(Hot, Temperature(world, made), 1);
    }
  }

  // Fails when a craft after the first reads a spent grid: three crafts of one stack each give the pile at the heat of its
  // pieces, and each consumes one piece of every slot.
  [Fact]
  public void Several_crafts_from_stacks_each_come_out_hot() {
    TestWorld world = _world;
    foreach (GridRecipe recipe in Piles()) {
      ItemSlot[] grid = Laid(recipe, (_, s) => Heated(world.World, s, 600f));

      for (int craft = 0; craft < 3; craft++)
        Assert.Equal(600f, Temperature(world, Craft(recipe, grid)), 1);

      Assert.All(grid, slot => Assert.True(slot.Empty));
    }
  }

  // Fails when the pile's heat is held or reset instead of left to cool from where it was (SetTemperature with the
  // game's cooldown delay, or a stack written at 20): a quarter hour later 900 degrees reads 765.
  [Fact]
  public void The_pile_cools_on_from_the_carried_heat() {
    TestWorld world = _world;
    GridRecipe recipe = Piles()[0];
    ItemStack made = Craft(
      recipe,
      Laid(recipe, (_, s) => Heated(world.World, s, 900f))
    );
    Assert.Equal(900f, Temperature(world, made), 1);

    world.AdvanceHours(0.25);

    Assert.Equal(
      900f - 0.25f * 120f * (900f / 200f),
      Temperature(world, made),
      1
    );
  }
}
