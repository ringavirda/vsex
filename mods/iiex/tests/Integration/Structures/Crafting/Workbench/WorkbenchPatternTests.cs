using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What the bench's diagram slot makes, as the window reads it: the member recipes, the shadows and
/// marks over the grid, and the steps.</summary>
[Collection(SharedIiex.Name)]
public class WorkbenchPatternTests(SharedIiex shared) {
  private const string Canal = "iiex:diagram-molten-canal";

  private IWorldAccessor World => shared.World.World;

  private CraftingRecipeIngredient Ingredient(
    string code,
    string id,
    int quantity = 1
  ) {
    var ingredient = new CraftingRecipeIngredient {
      Type = EnumItemClass.Item,
      Code = new AssetLocation(code),
      Id = id,
      Quantity = quantity,
    };
    Assert.True(ingredient.Resolve(World, "WorkbenchPatternTests"));
    return ingredient;
  }

  private static GridRecipe Recipe(
    int width,
    int height,
    params CraftingRecipeIngredient?[] cells
  ) =>
    new() {
      Name = new AssetLocation("iiex:test pattern"),
      Width = width,
      Height = height,
      ResolvedIngredients = cells,
    };

  private ItemSlot[] Grid(params (int Slot, string Code, int Count)[] laid) {
    ItemSlot[] grid = [.. Enumerable.Range(0, 25).Select(_ => new DummySlot())];
    foreach ((int slot, string code, int count) in laid)
      grid[slot].Itemstack = new ItemStack(
        World.GetItem(new AssetLocation(code)),
        count
      );
    return grid;
  }

  private static string Code(ItemStack? stack) =>
    stack!.Collectible.Code.ToString();

  // Fails when Members lists every keyed recipe whatever its diagram: a recipe keyed to another diagram is listed.
  [Fact]
  public void Members_are_the_recipes_keyed_to_the_slot_diagram() {
    GridRecipe other = Recipe(1, 1, Ingredient("game:stick", "A"));
    other.Attributes = new JsonObject(
      Newtonsoft.Json.Linq.JObject.FromObject(
        new { diagram = "iiex:diagram-other" }
      )
    );
    IList<GridRecipe> recipes = World.GridRecipes;
    recipes.Add(other);
    try {
      IReadOnlyList<GridRecipe> members = WorkbenchPatterns.Members(
        World,
        Canal
      );

      Assert.True(members.Count >= 13);
      Assert.Equal(
        recipes.Count(r => r.Attributes?["diagram"].AsString() == Canal),
        members.Count
      );
      Assert.All(
        members,
        r => Assert.Equal(Canal, r.Attributes["diagram"].AsString())
      );
      Assert.DoesNotContain(other, members);
      Assert.Empty(WorkbenchPatterns.Members(World, null));
    } finally {
      recipes.Remove(other);
    }
  }

  // Fails when the bench's diagramStation attribute is removed: MadeAt finds no station and lists no use.
  [Fact]
  public void The_canal_straight_is_made_at_the_bench() {
    Block straight = World.GetBlock(
      new AssetLocation("iiex:molten-canal-straight-fire-ns")
    );

    IReadOnlyList<DiagramUse> uses = [.. RecipeDiagram.MadeAt(World, straight)];

    Assert.NotEmpty(uses);
    Assert.All(
      uses,
      use => {
        Assert.StartsWith("crafting-workbench", use.Station.Code.Path);
        Assert.Equal(Canal, use.Diagram.Code.ToString());
        Assert.Equal(Canal, RecipeDiagram.Of(use.Recipe));
      }
    );
  }

  // Fails when rows and columns swap: the cell at row 0, column 1 of a 2 x 3 recipe lands on slot 5, not 1, and the last on 8, not 10.
  [Fact]
  public void Shadows_are_the_empty_cells_of_the_chosen_member() {
    CraftingRecipeIngredient stick = Ingredient("game:stick", "A");
    GridRecipe recipe = Recipe(2, 3, null, stick, null, null, stick, null);

    IReadOnlyList<WorkbenchCell> cells = WorkbenchPatterns.Cells(
      recipe,
      Grid(),
      World
    );

    Assert.Equal([1, 10], cells.Select(c => c.Slot));
    Assert.All(cells, c => Assert.Equal(WorkbenchMark.Shadow, c.Mark));
    Assert.All(cells, c => Assert.Equal("game:stick", Code(c.Shows)));
  }

  // Fails when the occupied check is dropped: the laid stick's cell is shadowed again.
  [Fact]
  public void An_occupied_cell_casts_no_shadow() {
    CraftingRecipeIngredient stick = Ingredient("game:stick", "A");
    GridRecipe recipe = Recipe(2, 1, stick, stick);

    IReadOnlyList<WorkbenchCell> cells = WorkbenchPatterns.Cells(
      recipe,
      Grid((0, "game:stick", 1)),
      World
    );

    WorkbenchCell cell = Assert.Single(cells);
    Assert.Equal(1, cell.Slot);
    Assert.Equal(WorkbenchMark.Shadow, cell.Mark);
  }

  // Fails when any stack satisfies a cell: the ingot in the stick's cell is no longer wrong, and the stack in
  // a cell that wants nothing goes unmarked.
  [Fact]
  public void A_wrong_stack_is_marked() {
    CraftingRecipeIngredient stick = Ingredient("game:stick", "A");
    GridRecipe recipe = Recipe(2, 1, stick, null);

    IReadOnlyList<WorkbenchCell> cells = WorkbenchPatterns.Cells(
      recipe,
      Grid((0, "game:ingot-copper", 1), (4, "game:ingot-copper", 1)),
      World
    );

    Assert.Equal([0, 4], cells.Select(c => c.Slot));
    Assert.All(cells, c => Assert.Equal(WorkbenchMark.Wrong, c.Mark));
    Assert.NotNull(cells[0].Wants);
    Assert.Null(cells[1].Wants);
  }

  // Fails when the count is ignored: a stack of one in a cell that needs three is not marked short.
  [Fact]
  public void A_short_stack_shows_what_it_needs() {
    CraftingRecipeIngredient sticks = Ingredient("game:stick", "A", 3);
    GridRecipe recipe = Recipe(1, 1, sticks);

    WorkbenchCell cell = Assert.Single(
      WorkbenchPatterns.Cells(recipe, Grid((0, "game:stick", 1)), World)
    );

    Assert.Equal(WorkbenchMark.Short, cell.Mark);
    Assert.Equal(3, cell.Wants!.Quantity);
    Assert.Empty(
      WorkbenchPatterns.Cells(recipe, Grid((0, "game:stick", 3)), World)
    );
  }

  // Fails when the origin is always the top left: a stick laid at slot 12 would then be wrong where the recipe
  // wants nothing, and the shadow would not stand at 17.
  [Fact]
  public void A_small_recipe_shadows_where_the_laid_stacks_agree() {
    GridRecipe recipe = Recipe(
      1,
      2,
      Ingredient("game:stick", "A"),
      Ingredient("game:ingot-copper", "B")
    );

    WorkbenchCell agreed = Assert.Single(
      WorkbenchPatterns.Cells(recipe, Grid((12, "game:stick", 1)), World)
    );
    Assert.Equal(17, agreed.Slot);
    Assert.Equal(WorkbenchMark.Shadow, agreed.Mark);

    GridRecipe single = Recipe(1, 1, Ingredient("game:stick", "A"));
    Assert.Equal(
      3,
      WorkbenchPatterns.Origin(
        single,
        Grid((9, "game:stick", 1), (3, "game:stick", 1))
      )
    );
    Assert.Equal(0, WorkbenchPatterns.Origin(single, Grid()));
  }

  // Fails when the cells are written into the slots: the grid then holds the shadowed stick.
  [Fact]
  public void Cells_put_nothing_in_the_grid() {
    CraftingRecipeIngredient stick = Ingredient("game:stick", "A");
    ItemSlot[] grid = Grid();

    WorkbenchPatterns.Cells(Recipe(2, 1, stick, stick), grid, World);

    Assert.All(grid, s => Assert.True(s.Empty));
  }

  // Fails when the lock is ignored: the shadow of the second ingot cell stays null after copper is laid.
  [Fact]
  public void A_laid_variant_locks_its_key() {
    CraftingRecipeIngredient ingot = Ingredient("game:ingot-*", "A");
    GridRecipe recipe = Recipe(2, 1, ingot, ingot);

    WorkbenchCell open = Assert.Single(
      WorkbenchPatterns.Cells(recipe, Grid((0, "game:ingot-copper", 1)), World)
    );
    Assert.Equal("game:ingot-copper", Code(open.Shows));

    IReadOnlyList<WorkbenchCell> bare = WorkbenchPatterns.Cells(
      recipe,
      Grid(),
      World
    );
    Assert.All(bare, c => Assert.Null(c.Shows));
    Assert.Contains(
      WorkbenchPatterns.Variants(ingot, World),
      s => Code(s) == "game:ingot-tin"
    );
  }

  // Fails when every step reads the first step's hits: the second step shows 2 instead of 5.
  [Fact]
  public void Steps_read_the_bench_sequence() {
    var recipe = Recipe(1, 1, Ingredient("game:stick", "A"));
    recipe.Name = new AssetLocation("iiex:test two-step pattern");
    CraftSequenceRegistry.Shared.Contribute(
      new CraftSequenceSet(
        CraftSequenceSet.CurrentSchema,
        "workbench",
        [
          new CraftSequence(
            "iiex:test two-step pattern",
            [
              new CraftStep(
                "game:hammer-*",
                null,
                0f,
                null,
                "iiex:one",
                null,
                Hits: 2
              ),
              new CraftStep(
                "game:stick",
                "game:hammer-*",
                0f,
                null,
                null,
                null,
                Hits: 5
              ),
            ],
            []
          ),
        ]
      )
    );

    IReadOnlyList<WorkbenchStepLine> steps = WorkbenchPatterns.Steps(
      recipe,
      World
    );

    Assert.Equal([2, 5], steps.Select(s => s.Hits));
    Assert.Equal(["iiex:one", null], steps.Select(s => s.Help));
    string[] hammers =
    [
      .. World
        .SearchItems(new AssetLocation("game:hammer-*"))
        .Select(i => i.Code.ToString()),
    ];
    Assert.True(hammers.Length > 1, "one hammer only: nothing to cycle");
    Assert.Equal(hammers, steps[0].Tools.Select(Code));
    Assert.Empty(steps[0].Offhands);
    Assert.Equal(["game:stick"], steps[1].Tools.Select(Code));
    Assert.Equal(hammers, steps[1].Offhands.Select(Code));
    Assert.Equal(
      [hammers[0], hammers[1], hammers[^1], hammers[0]],
      new long[] { 0, 1, hammers.Length - 1, hammers.Length }.Select(t =>
        Code(WorkbenchStepLine.Shown(steps[0].Tools, t))
      )
    );
    Assert.Null(WorkbenchStepLine.Shown(steps[0].Offhands, 3));
    Assert.Empty(
      WorkbenchPatterns.Steps(
        Recipe(1, 1, Ingredient("game:stick", "A")),
        World
      )
    );
  }

  // Fails when Tools searches the items at every look, hands a later look the stacks of an earlier one, or
  // serves one world the items another found.
  [Fact]
  public void A_tool_pattern_is_searched_once_in_a_world() {
    Item hammer = World.SearchItems(new AssetLocation("game:hammer-*"))[0];
    IWorldAccessor Loaded() {
      var world = Substitute.For<IWorldAccessor>();
      world.Api.ObjectCache.Returns([]);
      world.SearchItems(Arg.Any<AssetLocation>()).Returns([hammer]);
      return world;
    }
    IWorldAccessor first = Loaded();
    IWorldAccessor second = Loaded();

    ItemStack one = Assert.Single(
      WorkbenchPatterns.Tools(first, "game:hammer-*")
    );
    ItemStack two = Assert.Single(
      WorkbenchPatterns.Tools(first, "game:hammer-*")
    );
    Assert.Single(WorkbenchPatterns.Tools(second, "game:hammer-*"));

    Assert.NotSame(one, two);
    first.Received(1).SearchItems(Arg.Any<AssetLocation>());
    second.Received(1).SearchItems(Arg.Any<AssetLocation>());
  }
}
