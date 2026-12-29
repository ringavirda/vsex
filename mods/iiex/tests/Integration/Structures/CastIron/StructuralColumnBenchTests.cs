using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Machines;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Crafting.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The column parts bolted up at the bench as the loaded world holds their recipes, the cost catalogue applied: how many
/// flange rings the bench draws for each part, and that a shaft with one ring is not bolted.</summary>
[Collection(ItemViewsCollection.Name)]
public class StructuralColumnBenchTests(
  StructuralColumnBenchTests.CostedWorld shared
) : IClassFixture<StructuralColumnBenchTests.CostedWorld> {
  /// <summary>The loaded game and its recipes with the normal cost level applied, shared by every case.</summary>
  public sealed class CostedWorld : IDisposable {
    public TestWorld World { get; } = CraftWalkGuards.LoadWithRecipes();

    public CostedWorld() {
      CraftSequenceGate.Register(World.Api.Event);
      Dictionary<string, RecipeCostEntry> catalogue =
        IiexRecipeConfig.DefaultCatalogue();
      ExRecipeCosts.EnsureNormalExtracted(World.Api, catalogue);
      ExRecipeCosts.Apply(World.Api, catalogue, ExRecipeCosts.ProfileNormal);
    }

    public void Dispose() => World.Dispose();
  }

  private static string Cap(string word) => char.ToUpper(word[0]) + word[1..];

  private GridRecipe Recipe(string section, string part) =>
    shared.World.World.GridRecipes.Single(r =>
      r.Name.ToString() == $"iiex:cast-iron {section} column {part}"
    );

  private BlockEntityWorkbench Placed(GridRecipe recipe, int flanges) {
    TestWorld world = shared.World;
    var pos = new BlockPos(2, 1, 2);
    Block block = world.World.GetBlock(
      new AssetLocation("iiex:crafting-workbench-n")
    );
    var bench = new BlockEntityWorkbench { Pos = pos, Block = block };
    world.Place(pos, block, bench);
    world.Initialize(bench);
    RccFake.Complete(bench);
    foreach (
      CraftInput input in bench
        .Orders(world.World)
        .Single(o => ReferenceEquals(o.Grid, recipe))
        .Inputs
    ) {
      ItemStack laid = input.Ingredient.ResolvedItemStack.Clone();
      laid.StackSize = laid.Collectible.Code.Path.StartsWith("castflange-")
        ? flanges
        : input.Ingredient.Quantity;
      bench.Inventory[input.Slot].Itemstack = laid;
    }
    return bench;
  }

  private static int Flanges(BlockEntityWorkbench bench) =>
    bench
      .GridSlotArray.Where(s =>
        !s.Empty && s.Itemstack.Collectible.Code.Path.StartsWith("castflange-")
      )
      .Sum(s => s.StackSize);

  private void Bolt(BlockEntityWorkbench bench, TestPlayer player, int steps) {
    TestWorld world = shared.World;
    player.HoldOffHand(
      new ItemStack(
        world.World.GetItem(new AssetLocation("game:hammer-copper"))
      )
    );
    for (int i = 0; i < steps; i++)
      player.Interact(
        bench.Pos,
        new ItemStack(
          world.World.GetItem(new AssetLocation("game:wrench-iron"))
        ),
        seconds: 2.2f
      );
  }

  private static IEnumerable<ItemStack> Made(
    BlockEntityWorkbench bench,
    TestPlayer player
  ) =>
    bench
      .OutputSlotArray.Concat(player.Hotbar)
      .Where(s =>
        !s.Empty
        && s.Itemstack.Collectible.Code.Path.StartsWith("castiron-column-")
      )
      .Select(s => s.Itemstack);

  // Fails when the loaded recipe or the bench's order takes other than a shaft's two flange rings and one for a base and a head
  // (mutants: the shaft's Quantity is 1; the bench's order draws one of every cell).
  [Theory]
  [InlineData("round", "base", 1)]
  [InlineData("round", "shaft", 2)]
  [InlineData("round", "head", 1)]
  [InlineData("square", "base", 1)]
  [InlineData("square", "shaft", 2)]
  [InlineData("square", "head", 1)]
  public void The_bench_draws_the_parts_flange_rings(
    string section,
    string part,
    int flanges
  ) {
    GridRecipe recipe = Recipe(section, part);
    BlockEntityWorkbench bench = Placed(recipe, flanges: 0);

    CraftInput ring = bench
      .Orders(shared.World.World)
      .Single(o => ReferenceEquals(o.Grid, recipe))
      .Inputs.Single(i => i.Ingredient.Code.Path == $"castflange-{section}");

    Assert.Equal(flanges, ring.Ingredient.Quantity);
  }

  // Fails when a shaft bolts up from fewer than two flange rings, or leaves one of the two on the grid (mutants: the shaft's
  // Quantity is 1; the bench's order draws one of every cell).
  [Theory]
  [InlineData("round")]
  [InlineData("square")]
  public void A_shaft_bolts_up_from_two_flange_rings_and_takes_both(
    string section
  ) {
    BlockEntityWorkbench bench = Placed(Recipe(section, "shaft"), flanges: 2);
    TestPlayer player = TestPlayer.Create(shared.World);

    Bolt(bench, player, steps: 2);

    ItemStack made = Assert.Single(Made(bench, player));
    Assert.Equal(
      $"iiex:castiron-column-{section}-shaft",
      made.Collectible.Code.ToString()
    );
    Assert.Equal(0, Flanges(bench));
  }

  // Fails when a shaft with one flange ring is bolted up: the bench takes its one ring and gives the block.
  [Theory]
  [InlineData("round")]
  [InlineData("square")]
  public void A_shaft_with_one_flange_ring_is_not_bolted_up(string section) {
    BlockEntityWorkbench bench = Placed(Recipe(section, "shaft"), flanges: 1);
    TestPlayer player = TestPlayer.Create(shared.World);

    Bolt(bench, player, steps: 2);

    Assert.Empty(Made(bench, player));
    Assert.Equal(1, Flanges(bench));
  }
}
