using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Crafting.BlockEntities;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The bench recipes of the furnace parts: a part whose bench bill is masonry or planks alone is made on the Craft
/// button with no tool and no sequence; every other part, its bill iron or nailed timber, keeps a held-tool sequence and lays no tool in its bill.</summary>
[Collection(SharedIiex.Name)]
public class FurnacePartRecipeTests(SharedIiex shared) {
  private const int HandWidth = 3;
  private const string HandMachine = "hand";

  private static GridRecipe[] Named(TestWorld world, string name) =>
    [
      .. world.World.GridRecipes.Where(r =>
        string.Equals(r.Name?.ToString(), name, StringComparison.Ordinal)
      ),
    ];

  private static bool LaysTool(GridRecipe recipe) =>
    recipe.ResolvedIngredients.Any(i =>
      i?.Code?.Path is { } path
      && (
        path.StartsWith("hammer-", StringComparison.Ordinal)
        || path.StartsWith("trowel-", StringComparison.Ordinal)
        || path.StartsWith("chisel-", StringComparison.Ordinal)
      )
    );

  private static ItemSlot[] Laid(TestWorld world, GridRecipe recipe) {
    ItemSlot[] grid =
    [
      .. Enumerable
        .Range(0, HandWidth * HandWidth)
        .Select(_ => (ItemSlot)new DummySlot()),
    ];
    for (int i = 0; i < recipe.ResolvedIngredients.Length; i++)
      if (recipe.ResolvedIngredients[i] is { } ingredient) {
        ItemSlot slot = grid[
          (i / recipe.Width * HandWidth) + (i % recipe.Width)
        ];
        slot.Itemstack =
          ingredient.ResolvedItemStack?.Clone()
          ?? world
            .World.Collectibles.Where(c => c?.Code != null)
            .Select(c => new ItemStack(c))
            .First(s => ingredient.SatisfiesAsIngredient(s, false));
        slot.Itemstack.StackSize = 64;
      }
    return grid;
  }

  private bool MatchesAt(GridRecipe recipe, string machine, string? diagram) {
    TestWorld world = shared.World;
    TestPlayer player = TestPlayer.Create(world);
    ItemSlot[] grid = Laid(world, recipe);
    using (CraftSequenceGate.At(machine, diagram))
      return recipe.Matches(player.Player, world.World, grid, HandWidth);
  }

  // Fails when a masonry-first or planks-only part gains a sequence in craftsequences/workbench.json or lays a tool in its bill, or when it
  // loses its diagram: the hand grid then matches it, at the first Assert.False.
  [Theory]
  [InlineData("iiex:blast furnace hearth", "iiex:diagram-furnace-blast")]
  [InlineData("iiex:puddling firebox", "iiex:diagram-furnace-puddlinghearth")]
  [InlineData("iiex:hollow fire", "iiex:diagram-furnace-hollowfire")]
  [InlineData("iiex:puddling roof", "iiex:diagram-furnace-puddlinghearth")]
  public void A_masonry_first_part_is_made_on_the_craft_button_at_the_bench_only(
    string name,
    string diagram
  ) {
    GridRecipe[] own = Named(shared.World, name);

    Assert.NotEmpty(own);
    foreach (GridRecipe recipe in own) {
      Assert.Null(
        CraftSequenceRegistry.Shared.Sequence(
          BlockEntityWorkbench.Machine,
          name
        )
      );
      Assert.False(LaysTool(recipe), $"{name} lays a tool");
      Assert.Equal(diagram, RecipeDiagram.Of(recipe));
      Assert.False(
        MatchesAt(recipe, BlockEntityWorkbench.Machine, null),
        $"{name} matches the hand grid"
      );
      Assert.True(
        MatchesAt(recipe, BlockEntityWorkbench.Machine, diagram),
        $"{name} is refused at the bench"
      );
    }
  }

  // Fails when a part whose bill is iron or nailed timber loses its sequence or lays its hammer in the bill again.
  [Theory]
  [InlineData("iiex:cupola hearth")]
  [InlineData("iiex:cupola top")]
  [InlineData("iiex:blast furnace top")]
  [InlineData("iiex:puddling hearth")]
  [InlineData("iiex:twin tub blower frame")]
  [InlineData("iiex:cupola hat")]
  [InlineData("iiex:cupola hat (from the cone)")]
  public void Any_other_part_keeps_a_sequence_and_holds_its_tool(string name) {
    GridRecipe[] own = Named(shared.World, name);

    Assert.NotEmpty(own);
    foreach (GridRecipe recipe in own) {
      Assert.NotNull(
        CraftSequenceRegistry.Shared.Sequence(
          BlockEntityWorkbench.Machine,
          name
        )
      );
      Assert.False(LaysTool(recipe), $"{name} lays a tool");
      string diagram = RecipeDiagram.Of(recipe)!;
      Assert.False(
        MatchesAt(recipe, HandMachine, diagram),
        $"{name} matches a hand grid under its diagram"
      );
      Assert.True(
        MatchesAt(recipe, BlockEntityWorkbench.Machine, diagram),
        $"{name} is refused at the bench"
      );
    }
  }
}
