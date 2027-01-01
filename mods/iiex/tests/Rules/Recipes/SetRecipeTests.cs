using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The bench's recipe sets: each set's diagram sits in the bench's diagram slot and the cells of the 5 x 5 grid
/// pick the member.</summary>
[Collection(SharedIiex.Name)]
public class SetRecipeTests(SharedIiex shared) {
  private const int Width = 5;
  private const string CanalDiagram = "iiex:diagram-molten-canal";
  private const string SmallFlaskDiagram = "iiex:diagram-molten-smallflask";
  private const string RivetedPipeDiagram = "iiex:diagram-pipe-riveted";
  private const string CastPipeDiagram = "iiex:diagram-pipe-cast";
  private const string FittingsDiagram = "iiex:diagram-pipe-fittings";
  private const string RivetedPassthrough = "iiex:pipe-riveted-passthrough-";
  private const string RivetedPassthroughBend =
    "iiex:pipe-riveted-passthroughbend-";
  private const string RivetedValve = "iiex:pipe-riveted-valve-";

  private static IEnumerable<GridRecipe> SetOf(
    TestWorld world,
    string diagram
  ) =>
    world.World.GridRecipes.Where(r =>
      r.Width == Width && r.Height == Width && RecipeDiagram.Of(r) == diagram
    );

  private static GridRecipe[] MemberOf(
    TestWorld world,
    string diagram,
    string output
  ) =>
    [
      .. SetOf(world, diagram)
        .Where(r =>
          r.Output.ResolvedItemStack.Collectible.Code.ToString()
            .StartsWith(output)
        ),
    ];

  private static ItemStack FirstSatisfying(
    TestWorld world,
    CraftingRecipeIngredient ingredient
  ) =>
    world
      .World.Collectibles.Where(c => c?.Code != null)
      .Select(c => new ItemStack(c))
      .First(s => ingredient.SatisfiesAsIngredient(s, false));

  private void MatchesOnlyItself(string diagram, string output, int count) {
    TestWorld world = shared.World;
    TestPlayer player = TestPlayer.Create(world);
    GridRecipe[] own = MemberOf(world, diagram, output);

    Assert.Equal(count, own.Length);
    foreach (GridRecipe recipe in own) {
      ItemSlot[] grid =
      [
        .. Enumerable
          .Range(0, Width * Width)
          .Select(_ => (ItemSlot)new DummySlot()),
      ];
      for (int i = 0; i < recipe.ResolvedIngredients.Length; i++)
        if (recipe.ResolvedIngredients[i] is { } ingredient) {
          grid[i].Itemstack =
            ingredient.ResolvedItemStack?.Clone()
            ?? FirstSatisfying(world, ingredient);
          grid[i].Itemstack.StackSize = 64;
        }

      GridRecipe[] matched;
      using (CraftSequenceGate.At(BlockEntityWorkbench.Machine, diagram))
        matched =
        [
          .. SetOf(world, diagram)
            .Where(r => r.Matches(player.Player, world.World, grid, Width)),
        ];

      Assert.True(
        matched.SequenceEqual([recipe]),
        $"{recipe.Name} matched {string.Join("; ", matched.Select(m => m.Name))}"
      );
    }
  }

  private void HandGridRefuses(string diagram, string output) {
    TestWorld world = shared.World;
    GridRecipe[] own = MemberOf(world, diagram, output);

    Assert.NotEmpty(own);
    Assert.DoesNotContain(
      HandGrid.Orders(world.World),
      o => own.Contains(o.Grid)
    );
  }

  private void WalkCrafts(
    string diagram,
    string output,
    int recipes,
    int? crafted = null
  ) {
    TestWorld world = shared.World;
    GridRecipe[] own = MemberOf(world, diagram, output);

    Assert.Equal(recipes, own.Length);
    Assert.All(own, r => Assert.Equal(diagram, RecipeDiagram.Of(r)));
    Assert.DoesNotContain(
      CraftWalkGuards.WalkedResult.Findings,
      f => f.Contains(output)
    );
    Assert.Equal(
      crafted ?? recipes,
      CraftWalkGuards.WalkedResult.Crafted.Count(c =>
        (c.Output.StartsWith(output) || c.Output.StartsWith("core:" + output))
        && c.Station.StartsWith("iiex:crafting-workbench")
      )
    );
  }

  // Fails when two members share a layout: the bend given the straight's cells matches both recipes.
  [Theory]
  [InlineData("iiex:molten-canal-straight-", 11)]
  [InlineData("iiex:molten-canal-bend-", 11)]
  [InlineData("iiex:molten-canal-tjunction-", 11)]
  [InlineData("iiex:molten-canal-xjunction-", 11)]
  [InlineData("iiex:molten-canal-start-", 11)]
  [InlineData("iiex:molten-canal-slope-", 11)]
  [InlineData("iiex:molten-canal-tap-", 11)]
  public void Each_canal_member_matches_exactly_one_recipe_of_its_set(
    string output,
    int recipes
  ) => MatchesOnlyItself(CanalDiagram, output, recipes);

  // Fails when HandGrid.Orders drops its width check: the 5 x 5 member is then one of the hand grid's orders, at the DoesNotContain.
  [Theory]
  [InlineData("iiex:molten-canal-straight-")]
  [InlineData("iiex:molten-canal-bend-")]
  [InlineData("iiex:molten-canal-tjunction-")]
  [InlineData("iiex:molten-canal-xjunction-")]
  [InlineData("iiex:molten-canal-start-")]
  [InlineData("iiex:molten-canal-slope-")]
  [InlineData("iiex:molten-canal-tap-")]
  public void The_hand_grid_refuses_each_canal_member(string output) =>
    HandGridRefuses(CanalDiagram, output);

  // Fails when the bench stops crafting a member: no craft of it at iiex:crafting-workbench is recorded, at the last Assert.Equal.
  [Theory]
  [InlineData("iiex:molten-canal-straight-", 11)]
  [InlineData("iiex:molten-canal-bend-", 11)]
  [InlineData("iiex:molten-canal-tjunction-", 11)]
  [InlineData("iiex:molten-canal-xjunction-", 11)]
  [InlineData("iiex:molten-canal-start-", 11)]
  [InlineData("iiex:molten-canal-slope-", 11)]
  [InlineData("iiex:molten-canal-tap-", 11)]
  public void The_walk_crafts_each_canal_member_at_the_bench(
    string output,
    int recipes
  ) => WalkCrafts(CanalDiagram, output, recipes);

  // Fails when the small flask's recipe is dropped or leaves iiex:diagram-molten-smallflask.
  [Theory]
  [InlineData("iiex:casting-smallflask-", 1)]
  public void Each_sand_cell_matches_exactly_one_recipe_of_its_set(
    string output,
    int recipes
  ) => MatchesOnlyItself(SmallFlaskDiagram, output, recipes);

  // Fails when HandGrid.Orders drops its width check.
  [Theory]
  [InlineData("iiex:casting-smallflask-")]
  public void The_hand_grid_refuses_each_sand_cell(string output) =>
    HandGridRefuses(SmallFlaskDiagram, output);

  // Fails when the bench stops crafting a member: no craft of it at iiex:crafting-workbench is recorded, at the last Assert.Equal.
  [Theory]
  [InlineData("iiex:casting-smallflask-", 1)]
  public void The_walk_crafts_each_sand_cell_at_the_bench(
    string output,
    int recipes
  ) => WalkCrafts(SmallFlaskDiagram, output, recipes);

  // Fails when two members share a layout: the tee given the straight's cells matches both recipes.
  [Theory]
  [InlineData("iiex:pipe-riveted-straight-", 1)]
  [InlineData("iiex:pipe-riveted-bend-", 1)]
  [InlineData("iiex:pipe-riveted-tjunction-", 1)]
  [InlineData("iiex:pipe-riveted-xjunction-", 1)]
  [InlineData("iiex:pipe-riveted-junction-", 1)]
  [InlineData("iiex:pipe-riveted-corner-", 1)]
  public void Each_pipe_member_matches_exactly_one_recipe_of_its_set(
    string output,
    int recipes
  ) => MatchesOnlyItself(RivetedPipeDiagram, output, recipes);

  // Fails when HandGrid.Orders drops its width check.
  [Theory]
  [InlineData("iiex:pipe-riveted-straight-")]
  [InlineData("iiex:pipe-riveted-bend-")]
  [InlineData("iiex:pipe-riveted-tjunction-")]
  [InlineData("iiex:pipe-riveted-xjunction-")]
  [InlineData("iiex:pipe-riveted-junction-")]
  [InlineData("iiex:pipe-riveted-corner-")]
  public void The_hand_grid_refuses_each_pipe_member(string output) =>
    HandGridRefuses(RivetedPipeDiagram, output);

  // Fails when a member's recipe is dropped or leaves iiex:diagram-pipe-cast.
  [Theory]
  [InlineData("iiex:pipe-cast-straight-", 1)]
  [InlineData("iiex:pipe-cast-bend-", 1)]
  [InlineData("iiex:pipe-cast-tjunction-", 1)]
  [InlineData("iiex:pipe-cast-xjunction-", 1)]
  [InlineData("iiex:pipe-cast-junction-", 1)]
  [InlineData("iiex:pipe-cast-corner-", 1)]
  public void Each_cast_pipe_member_matches_exactly_one_recipe_of_its_set(
    string output,
    int recipes
  ) => MatchesOnlyItself(CastPipeDiagram, output, recipes);

  // Fails when HandGrid.Orders drops its width check, or a member's recipe no longer needs the diagram slot.
  [Theory]
  [InlineData("iiex:pipe-cast-straight-")]
  [InlineData("iiex:pipe-cast-bend-")]
  [InlineData("iiex:pipe-cast-tjunction-")]
  [InlineData("iiex:pipe-cast-xjunction-")]
  [InlineData("iiex:pipe-cast-junction-")]
  [InlineData("iiex:pipe-cast-corner-")]
  public void The_hand_grid_refuses_each_cast_pipe_member(string output) =>
    HandGridRefuses(CastPipeDiagram, output);

  // A pattern's boards may lie anywhere.
  // Fails when a set recipe's centre cell is left empty: the centre ingredient is null at the Assert.
  [Theory]
  [InlineData(CanalDiagram)]
  [InlineData(SmallFlaskDiagram)]
  [InlineData(RivetedPipeDiagram)]
  public void No_set_recipe_leaves_its_centre_cell_empty(string diagram) {
    GridRecipe[] set =
    [
      .. SetOf(shared.World, diagram)
        .Where(r => !r.Output.Code.Path.StartsWith("pattern-")),
    ];

    Assert.NotEmpty(set);
    Assert.All(
      set,
      r =>
        Assert.True(
          r.ResolvedIngredients[Width * Width / 2]?.ResolvedItemStack != null,
          $"{r.Name} leaves the centre cell empty"
        )
    );
  }

  // Fails when one member's key is dropped: the set no longer holds the recipe, at MemberOf's count.
  [Theory]
  [InlineData("iiex:pipe-riveted-straight-", 1, 1)]
  [InlineData("iiex:pipe-riveted-bend-", 1, 1)]
  [InlineData("iiex:pipe-riveted-tjunction-", 1, 1)]
  [InlineData("iiex:pipe-riveted-xjunction-", 1, 1)]
  [InlineData("iiex:pipe-riveted-junction-", 1, 1)]
  [InlineData("iiex:pipe-riveted-corner-", 1, 1)]
  public void The_walk_crafts_each_pipe_member_at_the_bench(
    string output,
    int recipes,
    int crafted
  ) => WalkCrafts(RivetedPipeDiagram, output, recipes, crafted);

  // Fails when pipe-fittings leaves the diagram's types or the passthrough takes another set's diagram.
  [Fact]
  public void Each_riveted_passthrough_matches_exactly_one_recipe_of_its_set() =>
    MatchesOnlyItself(FittingsDiagram, RivetedPassthrough, 8);

  // Fails when the passthrough's recipe is cut to a 3 x 3 grid.
  [Fact]
  public void The_hand_grid_refuses_the_riveted_passthrough() =>
    HandGridRefuses(FittingsDiagram, RivetedPassthrough);

  // Fails when the passthrough's craft sequence asks for a tool no player can get.
  [Fact]
  public void The_walk_crafts_each_riveted_passthrough_at_the_bench() =>
    WalkCrafts(FittingsDiagram, RivetedPassthrough, 8);

  // Fails when the passthrough takes other than two bricks of its own colour and one riveted straight (mutant: the
  // brick quantity 1 -> 2 in its cell).
  [Fact]
  public void The_riveted_passthrough_pays_two_bricks_and_a_riveted_straight() =>
    PaysTwoBricksAndASegment(
      RivetedPassthrough,
      "iiex:pipe-riveted-straight-*"
    );

  // Fails when the bend's cells take the riveted straight: its grid then matches the passthrough's recipe too.
  [Fact]
  public void Each_riveted_passthrough_bend_matches_exactly_one_recipe_of_its_set() =>
    MatchesOnlyItself(FittingsDiagram, RivetedPassthroughBend, 8);

  // Fails when the bend's recipe is cut to a 3 x 3 grid.
  [Fact]
  public void The_hand_grid_refuses_the_riveted_passthrough_bend() =>
    HandGridRefuses(FittingsDiagram, RivetedPassthroughBend);

  // Fails when the passthrough bend's craft sequence asks for a tool no player can get.
  [Fact]
  public void The_walk_crafts_each_riveted_passthrough_bend_at_the_bench() =>
    WalkCrafts(FittingsDiagram, RivetedPassthroughBend, 8);

  // Fails when the bend takes other than two bricks of its own colour and one riveted bend (mutant: the brick
  // quantity 1 -> 2 in its cell).
  [Fact]
  public void The_riveted_passthrough_bend_pays_two_bricks_and_a_riveted_bend() =>
    PaysTwoBricksAndASegment(
      RivetedPassthroughBend,
      "iiex:pipe-riveted-bend-*"
    );

  // Fails when the valve takes the passthrough's layout and ingredients: one grid then matches both.
  [Fact]
  public void The_riveted_valve_matches_exactly_one_recipe_of_its_set() =>
    MatchesOnlyItself(FittingsDiagram, RivetedValve, 1);

  // Fails when the valve's recipe is cut to a 3 x 3 grid.
  [Fact]
  public void The_hand_grid_refuses_the_riveted_valve() =>
    HandGridRefuses(FittingsDiagram, RivetedValve);

  // Fails when the valve's craft sequence asks for a tool no player can get.
  [Fact]
  public void The_walk_crafts_the_riveted_valve_at_the_bench() =>
    WalkCrafts(FittingsDiagram, RivetedValve, 1);

  // Fails when the valve takes other than one riveted straight and one each of its two castings (mutant: the frame's
  // quantity 1 -> 2 in its cell).
  [Fact]
  public void The_riveted_valve_pays_a_riveted_straight_and_its_two_castings() {
    GridRecipe valve = Assert.Single(
      MemberOf(shared.World, FittingsDiagram, RivetedValve)
    );

    Assert.Equal(
      [
        "iiex:cast-valve-frame x1",
        "iiex:cast-valve-gate x1",
        "iiex:pipe-riveted-straight-* x1",
      ],
      valve
        .ResolvedIngredients.Where(i => i != null)
        .Select(i =>
          $"{i.ResolvedItemStack?.Collectible.Code ?? i.Code} x{i.ResolvedItemStack?.StackSize ?? i.Quantity}"
        )
        .Order(StringComparer.Ordinal)
    );
  }

  // Fails when the cast valve takes other than one each of its five parts (mutant: the bush's ingredient removed).
  [Fact]
  public void The_cast_valve_pays_its_five_parts() {
    GridRecipe valve = Assert.Single(
      MemberOf(shared.World, FittingsDiagram, "iiex:pipe-cast-valve-")
    );

    Assert.Equal(
      [
        "iiex:bolt x1",
        "iiex:bush-brass x1",
        "iiex:castvalvebody-main-turned x1",
        "iiex:handwheel x1",
        "iiex:turnedrod-iron x1",
      ],
      valve
        .ResolvedIngredients.Where(i => i != null)
        .Select(i =>
          $"{i.ResolvedItemStack?.Collectible.Code ?? i.Code} x{i.ResolvedItemStack?.StackSize ?? i.Quantity}"
        )
        .Order(StringComparer.Ordinal)
    );
  }

  private void PaysTwoBricksAndASegment(string member, string segment) {
    GridRecipe[] own = MemberOf(shared.World, FittingsDiagram, member);

    Assert.NotEmpty(own);
    Assert.All(
      own,
      r => {
        string brick = r.Output.ResolvedItemStack.Collectible.Code.Path.Split(
          '-'
        )[^2];
        string[] paid =
        [
          .. r
            .ResolvedIngredients.Where(i => i != null)
            .Select(i =>
              $"{i.ResolvedItemStack?.Collectible.Code ?? i.Code} x{i.ResolvedItemStack?.StackSize ?? i.Quantity}"
            )
            .Order(StringComparer.Ordinal),
        ];
        Assert.Equal(
          [
            $"game:burnedbrick-{brick} x1",
            $"game:burnedbrick-{brick} x1",
            $"{segment} x1",
          ],
          paid
        );
      }
    );
  }
}
