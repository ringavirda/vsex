using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Crafting.BlockEntities;
using IronIndustryExpanded.BlockStructures.Crafting.Blocks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using NSubstitute.Extensions;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the workbench as a placed block: its reserved cells, art frame and grid-over-output inventory.</summary>
public class WorkbenchTests {
  private static ExBlockDef Def() =>
    BlockWorkbench.Definitions("iiex").Single();

  private static BlockWorkbench BlockFor(string side) =>
    TestBlocks.Configure(
      new BlockWorkbench(),
      $"iiex:crafting-workbench-{side}",
      100,
      ("side", side)
    );

  // Holds no vice routes: the shared registry carries whatever another test loaded, which this world cannot resolve.
  private sealed class GridOrdersBench : BlockEntityWorkbench {
    protected override JobRegistry ViceJobs { get; } = new();
  }

  private static BlockEntityWorkbench Bench(TestWorld world) {
    var pos = new BlockPos(0, 1, 0);
    var be = new GridOrdersBench {
      Pos = pos,
      Block = TestBlocks.Configure(
        new Block(),
        "iiex:crafting-workbench-n",
        100
      ),
    };
    world.Place(pos, be.Block, be);
    world.Initialize(be); // the real Initialize, so the inventory captures the API
    return be;
  }

  // Fails when a tree with no "layout" key (a bench saved before the layout was persisted) loads Layout as
  // null, which Initialize then draws from and throws on.
  [Fact]
  public void A_bench_saved_without_a_layout_loads_with_an_empty_one() {
    var world = new TestWorld();
    var pos = new BlockPos(0, 1, 0);
    var be = new BlockEntityWorkbench {
      Pos = pos,
      Block = TestBlocks.Configure(
        new Block(),
        "iiex:crafting-workbench-n",
        100
      ),
    };
    world.Place(pos, be.Block, be);

    be.FromTreeAttributes(
      new Vintagestory.API.Datastructures.TreeAttribute(),
      world.World
    );
    world.Initialize(be);

    Assert.Equal("", be.Layout);
  }

  #region Footprint and frame

  // Fails when the footprint drops or moves the far half of the top, the cells over the jaws or the cell in
  // front of the vice.
  [Fact]
  public void The_footprint_reserves_the_far_half_and_the_cells_the_vice_reaches() {
    var cells = (
      (JArray)DefinitionLayouts.Resolved(Def())["attributes"]!["fillerOffsets"]!
    )
      .Select(o => ((int)o["x"]!, (int)o["y"]!, (int)o["z"]!))
      .OrderBy(c => c)
      .ToList();

    // Layout `O #` at z=0, a column over the principal and one at z=1: the far half of the bench top, the
    // cells the jaws reach into and the cell in front of the vice.
    Assert.Equal([(0, 0, 1), (0, 1, 0), (0, 1, 1), (1, 0, 0)], cells);
  }

  // Fails when the shape's spin or the block's structure angle stops being the side angle, in any facing.
  [Theory]
  [InlineData("n", 0)]
  [InlineData("e", 270)]
  [InlineData("s", 180)]
  [InlineData("w", 90)]
  public void The_mesh_and_the_footprint_turn_together(string side, int angle) {
    int shapeAngle = (int)
      DefinitionLayouts.Resolved(Def())["shape"]!["rotateYByType"]![
        $"*-{side}"
      ]!;

    Assert.Equal(angle, shapeAngle);
    Assert.Equal(angle, Normalise(BlockFor(side).StructureAngle));
  }

  // Fails when each of the four facings turns the mesh and the footprint apart, so a drawn part reaches
  // past the cells the bench declares.
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void The_drawn_mesh_stays_in_the_declared_cells_in_every_facing(
    string side
  ) {
    TestWorld world = WorkbenchBuildTests.StandPlaced();
    var (block, _) = WorkbenchBuildTests.PlaceBench(
      world,
      side,
      new BlockPos(64, 64, 64)
    );

    string? misfit = MegablockFrames.Misfit(
      WorkbenchBuildTests.ShapePath(),
      (int)System.Math.Round(block.Shape.rotateY),
      block,
      block.StructureAngle
    );

    Assert.True(misfit == null, misfit);
  }

  // Fails when the north variant is spun or the footprint turned off the drawn frame.
  [Fact]
  public void The_drawn_frame_is_the_north_variant() {
    // The vices mount on the +Z edge of the art, the edge the player works from.
    Assert.Equal(
      0,
      (int)DefinitionLayouts.Resolved(Def())["shape"]!["rotateYByType"]!["*-n"]!
    );
    Assert.Equal(0, Normalise(BlockFor("n").StructureAngle));
  }

  // Fails when the +180 is put back on the shape's spin or on StructureAngle: the bench then lands with the
  // vice and the cell in front of it on the side away from the player who placed it.
  [Theory]
  [InlineData("north", 0, -3)]
  [InlineData("east", 3, 0)]
  [InlineData("south", 0, 3)]
  [InlineData("west", -3, 0)]
  public void The_bench_lands_with_its_vice_toward_the_player_who_placed_it(
    string stand,
    int dx,
    int dz
  ) {
    TestWorld world = WorkbenchBuildTests.StandPlaced();
    var pos = new BlockPos(64, 64, 64);
    var player = world.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
    player.Entity.Pos.SetPos(pos.X + 0.5 + dx, pos.Y + 0.5, pos.Z + 0.5 + dz);
    var block = (BlockWorkbench)
      world.World.GetBlock(new AssetLocation("iiex:crafting-workbench-n"));
    string failure = "";
    Assert.True(
      block.TryPlaceBlock(
        world.World,
        player.Player,
        new ItemStack(block),
        new BlockSelection {
          Position = pos.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 1, 0.5),
        },
        ref failure
      ),
      failure
    );

    var placed = (BlockWorkbench)world.GetBlock(pos);
    BlockFacing front = ExOrientation.RotateFacing(
      BlockFacing.SOUTH,
      placed.StructureAngle
    );
    Assert.Equal(stand, front.Code);
    Assert.Equal(
      Normalise(placed.StructureAngle),
      Normalise((int)System.Math.Round(placed.Shape.rotateY))
    );
  }

  private static int Normalise(int angle) => ((angle % 360) + 360) % 360;

  #endregion

  #region Break

  // Fails when the entity's break skips the container drop: the grid stack and the output stack stay unspawned.
  [Fact]
  public void Breaking_the_bench_drops_its_grid_and_output() {
    var world = new TestWorld();
    Item rod = world.RegisterItem("game:rod-iron");
    Item stick = world.RegisterItem("game:stick");
    BlockEntityWorkbench bench = Bench(world);
    bench.GridSlotArray[7].Itemstack = new ItemStack(rod, 2);
    bench.OutputSlotArray[0].Itemstack = new ItemStack(stick, 4);
    world.Drops.Clear();

    bench.OnBlockBroken();

    Assert.Equal(
      [("game:rod-iron", 2), ("game:stick", 4)],
      world
        .Drops.Select(d => (d.Collectible.Code.ToString(), d.StackSize))
        .OrderBy(d => d.Item1)
    );
  }

  #endregion

  #region Inventory

  [Fact]
  public void The_inventory_is_a_five_by_five_grid_over_an_output_slot() {
    var world = new TestWorld();
    BlockEntityWorkbench bench = Bench(world);

    Assert.Equal(25, BlockEntityWorkbench.GridSlots);
    Assert.Equal(26, BlockEntityWorkbench.DiagramSlot);
    Assert.Equal(BlockEntityWorkbench.ScaleSlot + 1, bench.Inventory.Count);
    Assert.False(
      bench
        .Inventory[BlockEntityWorkbench.DiagramSlot]
        .CanHold(
          new DummySlot(new ItemStack(world.RegisterItem("game:rod-iron")))
        )
    );

    // Grid first and contiguous; the matcher reads the array row-major off the grid width.
    Assert.All(
      bench.GridSlotArray,
      s => Assert.IsType<ItemSlotMachineInput>(s)
    );
    Assert.All(
      bench.OutputSlotArray,
      s => Assert.IsType<ItemSlotMachineOutput>(s)
    );
  }

  [Fact]
  public void The_output_row_refuses_what_a_player_tries_to_put_in_it() {
    var world = new TestWorld();
    BlockEntityWorkbench bench = Bench(world);
    var source = new DummySlot(
      new ItemStack(world.RegisterItem("game:rod-iron"))
    );

    Assert.All(bench.OutputSlotArray, s => Assert.False(s.CanTakeFrom(source)));
    Assert.All(bench.OutputSlotArray, s => Assert.False(s.CanHold(source)));
  }

  #endregion

  #region Distributing a result

  private static (TestWorld World, ItemSlot[] Outputs, Item Item) Outputs(
    int maxStackSize = 16
  ) {
    var world = new TestWorld();
    Item item = world.RegisterItem("game:rod-iron");
    item.MaxStackSize = maxStackSize;
    ItemSlot[] slots =
    [
      .. Enumerable.Range(0, 5).Select(_ => (ItemSlot)new DummySlot()),
    ];
    return (world, slots, item);
  }

  [Fact]
  public void A_result_larger_than_one_stack_spreads_across_the_row() {
    var (world, outputs, item) = Outputs(maxStackSize: 16);

    // 48 against a 16 cap is the design's own worked case.
    bool fits = BlockEntityWorkbench.Distribute(
      outputs,
      new ItemStack(item, 48),
      world.World,
      simulate: false
    );

    Assert.True(fits);
    Assert.Equal([16, 16, 16, 0, 0], outputs.Select(s => s.StackSize));
  }

  [Fact]
  public void A_partial_stack_is_topped_up_before_a_new_slot_is_opened() {
    var (world, outputs, item) = Outputs(maxStackSize: 16);
    outputs[0].Itemstack = new ItemStack(item, 10);

    BlockEntityWorkbench.Distribute(
      outputs,
      new ItemStack(item, 12),
      world.World,
      simulate: false
    );

    // Repeat crafting tops up an open slot, not a new one.
    Assert.Equal([16, 6, 0, 0, 0], outputs.Select(s => s.StackSize));
  }

  [Fact]
  public void A_result_that_does_not_fit_is_refused_without_writing_anything() {
    var (world, outputs, item) = Outputs(maxStackSize: 16);
    foreach (ItemSlot slot in outputs)
      slot.Itemstack = new ItemStack(item, 16);

    bool fits = BlockEntityWorkbench.Distribute(
      outputs,
      new ItemStack(item, 1),
      world.World,
      simulate: true
    );

    // The simulate pass lets a craft be refused without consuming the grid.
    Assert.False(fits);
    Assert.All(outputs, s => Assert.Equal(16, s.StackSize));
  }

  [Fact]
  public void A_simulated_fit_writes_nothing_either() {
    var (world, outputs, item) = Outputs(maxStackSize: 16);

    bool fits = BlockEntityWorkbench.Distribute(
      outputs,
      new ItemStack(item, 48),
      world.World,
      simulate: true
    );

    Assert.True(fits);
    Assert.All(outputs, s => Assert.True(s.Empty));
  }

  #endregion

  #region Client side

  // Fails when TryCraft's side check is dropped and the client crafts the matched recipe itself.
  [Fact]
  public void A_client_craft_leaves_the_grid_to_the_server() {
    var world = new TestWorld();
    Item stick = world.RegisterItem("game:stick");
    Item plank = world.RegisterItem("game:plank");
    var recipe = new GridRecipe {
      Width = 1,
      Height = 1,
      Output = new CraftingRecipeIngredient {
        Type = EnumItemClass.Item,
        Code = plank.Code,
        Quantity = 1,
        ResolvedItemStack = new ItemStack(plank),
      },
    };
    recipe.ResolvedIngredients =
    [
      new CraftingRecipeIngredient
      {
        Type = EnumItemClass.Item,
        Code = stick.Code,
        Quantity = 1,
        ResolvedItemStack = new ItemStack(stick),
      },
    ];
    ((IWorldAccessor)world.ClientApi.World).GridRecipes.Returns([recipe]);
    world.Api.Event.ReturnsForAll(true);
    BlockEntityWorkbench be = Bench(world);
    be.GridSlotArray[0].Itemstack = new ItemStack(stick);
    var player = world.Player();
    be.Api = world.ClientApi;

    Assert.False(be.TryCraft(player.Player));
    Assert.Equal(1, be.GridSlotArray[0].StackSize);
    Assert.All(be.OutputSlotArray, s => Assert.True(s.Empty));
  }

  #endregion

  #region Craft station

  /// <summary>A grid recipe of <paramref name="width"/> by <paramref name="height"/> whose cells listed in
  /// <paramref name="cells"/> take <paramref name="cell"/>; the other cells are empty.</summary>
  private static GridRecipe Pattern(
    int width,
    int height,
    Item cell,
    Item product,
    params int[] cells
  ) {
    var ingredients = new CraftingRecipeIngredient[width * height];
    foreach (int i in cells)
      ingredients[i] = new CraftingRecipeIngredient {
        Type = EnumItemClass.Item,
        Code = cell.Code,
        Id = "A",
        Quantity = 1,
        ResolvedItemStack = new ItemStack(cell),
      };
    return new GridRecipe {
      Width = width,
      Height = height,
      ResolvedIngredients = ingredients,
      Output = new CraftingRecipeIngredient {
        Type = EnumItemClass.Item,
        Code = product.Code,
        Quantity = 1,
        ResolvedItemStack = new ItemStack(product),
      },
    };
  }

  // Fails when the pattern is laid transposed: the row's second cell would land on slot 5.
  [Fact]
  public void Bench_orders_lay_the_pattern() {
    var world = new TestWorld();
    Item stick = world.RegisterItem("game:stick");
    Item plank = world.RegisterItem("game:plank");
    world.World.GridRecipes.Returns([Pattern(2, 2, stick, plank, 0, 1, 2, 3)]);
    BlockEntityWorkbench bench = Bench(world);

    CraftOrder order = Assert.Single(bench.Orders(world.World));

    Assert.Equal([0, 1, 5, 6], order.Inputs.Select(i => i.Slot));
    Assert.Equal([25], order.OutputSlots);
    Assert.Equal(BlockEntityWorkbench.PacketIdCraft, order.PressId);
  }

  // Fails when the wider-than-grid guard goes: a 6 x 1 recipe passes the height guard and is rejected by this one alone.
  [Fact]
  public void Bench_orders_leave_out_a_recipe_wider_than_the_grid() {
    var world = new TestWorld();
    Item stick = world.RegisterItem("game:stick");
    Item plank = world.RegisterItem("game:plank");
    world.World.GridRecipes.Returns([Pattern(6, 1, stick, plank, 0)]);
    BlockEntityWorkbench bench = Bench(world);

    Assert.Empty(bench.Orders(world.World));
  }

  // Fails when the taller-than-grid guard goes: a 1 x 6 recipe would lay its sixth cell on the first output slot.
  [Fact]
  public void Bench_orders_leave_out_a_recipe_taller_than_the_grid() {
    var world = new TestWorld();
    Item stick = world.RegisterItem("game:stick");
    Item plank = world.RegisterItem("game:plank");
    world.World.GridRecipes.Returns([Pattern(1, 6, stick, plank, 0, 5)]);
    BlockEntityWorkbench bench = Bench(world);

    Assert.Empty(bench.Orders(world.World));
  }

  // Fails when a shapeless recipe keeps its pattern slots: its two inputs sit at 1 and 3 in the grid.
  [Fact]
  public void Bench_orders_pack_a_shapeless_recipe_from_slot_zero() {
    var world = new TestWorld();
    Item stick = world.RegisterItem("game:stick");
    Item plank = world.RegisterItem("game:plank");
    GridRecipe recipe = Pattern(2, 2, stick, plank, 1, 3);
    recipe.Shapeless = true;
    foreach (CraftingRecipeIngredient ingredient in recipe.ResolvedIngredients!)
      if (ingredient != null)
        ingredient.Id = null;
    recipe.ResolvedIngredients[1]!.Name = "B";
    recipe.ResolvedIngredients[3]!.Name = "B";
    world.World.GridRecipes.Returns([recipe]);
    BlockEntityWorkbench bench = Bench(world);

    CraftOrder order = Assert.Single(bench.Orders(world.World));

    Assert.Equal(
      [(0, "B"), (1, "B")],
      order.Inputs.Select(i => (i.Slot, i.Name))
    );
  }

  // Fails when TryCraft goes back to OnCreatedByCrafting alone, which drops the recipe's CopyAttributesFrom.
  [Fact]
  public void Bench_product_copies_attributes_as_the_hand_grid() {
    var world = new TestWorld();
    Item stick = world.RegisterItem("game:stick");
    Item plank = world.RegisterItem("game:plank");
    GridRecipe recipe = Pattern(1, 1, stick, plank, 0);
    recipe.CopyAttributesFrom = "A";
    world.World.GridRecipes.Returns([recipe]);
    world.Api.Event.ReturnsForAll(true);
    BlockEntityWorkbench bench = Bench(world);
    var held = new ItemStack(stick);
    held.Attributes.SetInt("grade", 7);
    bench.GridSlotArray[0].Itemstack = held;
    var player = world.Player();
    player.Entity.Api = world.Api;

    Assert.True(bench.TryCraft(player.Player));

    Assert.Equal(
      7,
      Assert
        .Single(player.Hotbar.Where(s => !s.Empty))
        .Itemstack.Attributes.GetInt("grade")
    );
  }

  #endregion
}
