using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The brick flues at the bench: listed under the smoke stack's diagram, and made from the same bricks with
/// the diagram in the slot and without it.</summary>
[Collection(SharedIiex.Name)]
public class WorkbenchFlueTests(SharedIiex shared) {
  private const string Diagram = "iiex:diagram-smokestack";
  private const string Straight = "iiex:flue-straight-{0}-ns";
  private const string Junction = "iiex:flue-junction-{0}-neswud";

  private static readonly string[] Common =
  [
    "fire",
    "black",
    "brown",
    "cream",
    "gray",
    "orange",
    "red",
    "tan",
    "clinker",
  ];

  private static readonly string[] Bricks =
  [
    .. Common,
    "tier1",
    "tier2",
    "tier3",
  ];

  private IWorldAccessor World => shared.World.World;

  private static string Made(GridRecipe recipe) =>
    recipe.Output.ResolvedItemStack.Collectible.Code.ToString();

  private static string Bill(GridRecipe recipe) =>
    $"{Made(recipe)} x{recipe.Output.ResolvedItemStack.StackSize} {recipe.Width}x{recipe.Height}: "
    + string.Join(
      ",",
      recipe.ResolvedIngredients.Select(i =>
        i == null ? "-" : $"{i.Quantity} {i.ResolvedItemStack.Collectible.Code}"
      )
    );

  // Fails when a flue or a brick of it is not keyed to the diagram, or the intake is not listed first.
  [Fact]
  public void The_smoke_stack_diagram_lists_the_intake_and_both_flues() {
    using var rig = new WindowRig(1f, 800, 600);
    rig.LoadLang(
      "iiex",
      Path.Combine(RepoPaths.Assets("iiex"), "lang", "en.json")
    );
    string[][] groups =
    [
      .. WorkbenchPatterns
        .Groups(World, Diagram)
        .Select(g => g.Select(Made).ToArray()),
    ];

    Assert.Equal(3, groups.Length);
    Assert.Equal(
      Common.Select(b => $"iiex:smokestack-intake-{b}-n").Order(),
      groups[0].Order()
    );
    Assert.Equal(
      Bricks.Select(b => string.Format(Straight, b)).Order(),
      groups[1].Order()
    );
    Assert.Equal(
      Bricks.Select(b => string.Format(Junction, b)).Order(),
      groups[2].Order()
    );
  }

  // Fails when the diagram's bill, layout or yield is not the hand grid's, or either of the two is missing.
  [Fact]
  public void The_bench_bills_are_the_hand_grids() {
    GridRecipe[] flues =
    [
      .. World.GridRecipes.Where(r =>
        r.Output?.ResolvedItemStack is { } made
        && made.Collectible.Code.ToString().StartsWith("iiex:flue-")
      ),
    ];
    string[] hand =
    [
      .. flues.Where(r => RecipeDiagram.Of(r) == null).Select(Bill).Order(),
    ];
    string[] bench =
    [
      .. flues.Where(r => RecipeDiagram.Of(r) == Diagram).Select(Bill).Order(),
    ];

    Assert.Equal(24, hand.Length);
    Assert.Equal(hand, bench);
  }

  // Fails when the laid bricks are matched to another recipe than the slot's, or one press makes two crafts of them.
  [Theory]
  [InlineData(Straight, "red", true)]
  [InlineData(Straight, "red", false)]
  [InlineData(Straight, "tier2", true)]
  [InlineData(Straight, "tier2", false)]
  [InlineData(Junction, "red", true)]
  [InlineData(Junction, "red", false)]
  [InlineData(Junction, "tier2", true)]
  [InlineData(Junction, "tier2", false)]
  public void The_craft_button_makes_four_flues_once(
    string flue,
    string brick,
    bool diagram
  ) {
    string code = string.Format(flue, brick);
    var pos = new BlockPos(2, 1, 2);
    Block block = World.GetBlock(
      new AssetLocation("iiex:crafting-workbench-n")
    );
    var bench = new BlockEntityWorkbench { Pos = pos, Block = block };
    shared.World.Place(pos, block, bench);
    shared.World.Initialize(bench);
    RccFake.Complete(bench);
    CraftOrder order = bench
      .Orders(World)
      .Single(o =>
        o.Grid is { } recipe
        && RecipeDiagram.Of(recipe) == Diagram
        && Made(recipe) == code
      );
    foreach (CraftInput input in order.Inputs)
      if (diagram || input.Slot != BlockEntityWorkbench.DiagramSlot) {
        ItemStack laid = input.Ingredient.ResolvedItemStack.Clone();
        laid.StackSize = input.Ingredient.Quantity;
        bench.Inventory[input.Slot].Itemstack = laid;
      }
    TestPlayer player = TestPlayer.Create(shared.World);

    Assert.Equal(
      diagram ? Diagram : null,
      RecipeDiagram.Of(bench.LaidRecipe(player.Player)!)
    );
    Assert.True(bench.TryCraft(player.Player));
    Assert.False(bench.TryCraft(player.Player));

    ItemStack made = Assert.Single(
      bench
        .OutputSlotArray.Concat(player.Hotbar)
        .Where(s => !s.Empty)
        .Select(s => s.Itemstack)
    );
    Assert.Equal(code, made.Collectible.Code.ToString());
    Assert.Equal(4, made.StackSize);
    Assert.All(bench.GridSlotArray, s => Assert.True(s.Empty));
    Assert.Equal(
      diagram ? 1 : 0,
      bench.Inventory[BlockEntityWorkbench.DiagramSlot].StackSize
    );
  }

  // Fails when the hand grid's flue recipes are keyed to the diagram or hidden from Created by.
  [Fact]
  public void The_hand_grid_flues_need_no_station() {
    GridRecipe[] hand =
    [
      .. World.GridRecipes.Where(r =>
        r.Output?.ResolvedItemStack is { } made
        && made.Collectible.Code.ToString().StartsWith("iiex:flue-")
        && !RecipeDiagram.NeedsStation(r)
      ),
    ];

    Assert.Equal(24, hand.Length);
    Assert.All(hand, r => Assert.True(r.ShowInCreatedBy));
  }
}
