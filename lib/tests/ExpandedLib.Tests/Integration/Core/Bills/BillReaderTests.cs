using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Bills;
using ExpandedLib.Catalogues;
using ExpandedLib.Checks;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The core readers' edges, read through the expansion over stub recipes and blocks.</summary>
[Collection("WorldState")]
public class BillReaderTests : IDisposable {
  private const string Iron = "game:ingot-iron";

  private readonly TestWorld _world = new();
  private int _blockId = 6100;

  public BillReaderTests() {
    BillSources.ResetForWorld();
    BillSources.Register("exlib:grid", new GridBillSource());
    BillSources.Register("exlib:construction", new ConstructionBillSource());
    BillSources.Register("exlib:process", new ProcessBillSource());
    CraftSequenceRegistry.Shared.Clear();
    JobRegistry.Shared.Clear();
  }

  public void Dispose() {
    BillSources.ResetForWorld();
    ExlibChecks.ClearDeclarations();
    ProcessRouteRegistry.Shared.Clear();
    CraftSequenceRegistry.Shared.Clear();
  }

  private Item Item(string code) => _world.RegisterItem(code);

  private static CraftingRecipeIngredient Ingredient(
    Item item,
    int quantity,
    bool tool = false
  ) =>
    new() {
      Type = EnumItemClass.Item,
      Code = item.Code,
      Quantity = quantity,
      IsTool = tool,
      Consume = !tool,
      ResolvedItemStack = new ItemStack(item, quantity),
    };

  /// <summary>The recipe as a client has it.</summary>
  private GridRecipe Recipe(
    CollectibleObject product,
    int count,
    string name,
    JObject? attributes = null,
    params CraftingRecipeIngredient[] ingredients
  ) =>
    _world.Received(
      new GridRecipe {
        Name = new AssetLocation(name),
        Width = ingredients.Length,
        Height = 1,
        Output = new CraftingRecipeIngredient {
          Type = product is Block ? EnumItemClass.Block : EnumItemClass.Item,
          Code = product.Code,
          ResolvedItemStack = new ItemStack(product, count),
        },
        Ingredients = [],
        IngredientPattern = "",
        ResolvedIngredients = ingredients,
        Attributes = new JsonObject(attributes ?? []),
      }
    );

  private IReadOnlyList<BillLine> Bill(string code, int count) =>
    ExpandedLib.Bills.Bill.Expand(_world.World, code, count);

  private static BillLine One(
    IEnumerable<BillLine> bill,
    BillLineKind kind,
    string code
  ) => Assert.Single(bill, l => l.Kind == kind && l.Code == code);

  // Fails when the grid reader reads every quantity as 1: the iron reads 2, not 6. Fails too when
  // a client's tool, Consume false and no IsTool, reads as used up.
  [Fact]
  public void A_grid_recipe_sums_its_cells_and_keeps_its_tool() {
    Item plate = Item("t:plate");
    Item iron = Item(Iron);
    Item hammer = Item("game:hammer-iron");
    _world.World.GridRecipes.Add(
      Recipe(
        plate,
        2,
        "t:plate",
        null,
        Ingredient(iron, 3),
        Ingredient(hammer, 1, tool: true)
      )
    );

    IReadOnlyList<BillLine> bill = Bill("t:plate", 3);

    Assert.Equal(2, One(bill, BillLineKind.Work, "t:plate").Count);
    Assert.DoesNotContain(
      bill,
      l => l.Code == "t:plate" && l.Kind != BillLineKind.Work
    );
    Assert.Equal(6, One(bill, BillLineKind.Store, Iron).Count);
    BillLine kept = One(bill, BillLineKind.Kept, "game:hammer-iron");
    Assert.Equal(1, kept.Count);
  }

  // Fails when a diagram the recipe spends is kept: it then reads Kept, not 3 spent.
  [Fact]
  public void A_diagram_is_kept_unless_the_recipe_spends_it() {
    Item part = Item("t:part");
    Item iron = Item(Iron);
    Item diagram = Item("game:diagram-part");
    _world.World.GridRecipes.Add(
      Recipe(
        part,
        1,
        "t:part",
        new JObject { ["diagram"] = "game:diagram-part" },
        Ingredient(iron, 1)
      )
    );

    Assert.Equal(
      1,
      One(Bill("t:part", 3), BillLineKind.Kept, "game:diagram-part").Count
    );

    _world.World.GridRecipes.Clear();
    _world.World.GridRecipes.Add(
      Recipe(
        part,
        1,
        "t:part",
        new JObject {
          ["diagram"] = "game:diagram-part",
          ["consumeDiagram"] = true,
        },
        Ingredient(iron, 1)
      )
    );
    BillSources.Register("exlib:grid", new GridBillSource());

    Assert.Equal(
      3,
      One(Bill("t:part", 3), BillLineKind.Store, "game:diagram-part").Count
    );
    Assert.NotNull(diagram);
  }

  // Fails when a recipe keyed to a diagram, with no craft sequence, is at the hand grid.
  [Fact]
  public void A_diagram_recipe_is_made_at_the_block_with_the_diagram_slot() {
    Item part = Item("t:part");
    Item iron = Item(Iron);
    Item("game:diagram-part");
    var bench = new Block {
      Code = new AssetLocation("t:crafting-bench-n"),
      BlockId = _blockId++,
      Attributes = JsonObject.FromJson("""{"diagramStation":true}"""),
    };
    bench.VariantStrict["side"] = "n";
    bench.Variant = new(bench.VariantStrict);
    _world.Register(bench);
    _world.World.GridRecipes.Add(
      Recipe(
        part,
        1,
        "t:part",
        new JObject { ["diagram"] = "game:diagram-part" },
        Ingredient(iron, 1)
      )
    );

    BillEdge edge = Assert.Single(new GridBillSource().Edges(_world.World));

    Assert.Equal("t:crafting-bench-*", edge.Station);
  }

  // Fails when the liquid a recipe drains is left off the bill.
  [Fact]
  public void A_liquid_bill_adds_its_litres_to_stores() {
    Item part = Item("t:pickled");
    Item iron = Item(Iron);
    _world.World.GridRecipes.Add(
      Recipe(
        part,
        1,
        "t:pickled",
        new JObject {
          ["liquidContainerProps"] = new JObject {
            ["requiresContent"] = new JObject {
              ["code"] = "game:waterportion",
            },
            ["requiresLitres"] = 2.5,
          },
        },
        Ingredient(iron, 1)
      )
    );

    Assert.Equal(
      5,
      One(Bill("t:pickled", 2), BillLineKind.Store, "game:waterportion").Count
    );
  }

  // Fails when a sequence's step tools are consumed or its machine is lost.
  [Fact]
  public void A_sequenced_recipe_keeps_its_step_tools_at_its_machine() {
    Item part = Item("t:bent");
    Item iron = Item(Iron);
    _world.World.GridRecipes.Add(
      Recipe(part, 1, "t:bent", null, Ingredient(iron, 1))
    );
    CraftSequenceRegistry.Shared.Contribute(
      new CraftSequenceSet(
        CraftSequenceSet.CurrentSchema,
        "tvicebench",
        [
          new CraftSequence(
            "t:bent",
            [
              new CraftStep(
                "game:hammer-*",
                "game:tongs-*",
                1f,
                null,
                null,
                null
              ),
            ],
            []
          ),
        ]
      )
    );

    IReadOnlyList<BillLine> bill = Bill("t:bent", 4);

    Assert.Equal(
      ("tvicebench", BillDepartment.Bench),
      (
        One(bill, BillLineKind.Work, "t:bent").Text,
        One(bill, BillLineKind.Work, "t:bent").Department
      )
    );
    Assert.Equal(1, One(bill, BillLineKind.Kept, "game:hammer-*").Count);
    Assert.Equal(1, One(bill, BillLineKind.Kept, "game:tongs-*").Count);
  }

  private Block Built(
    string code,
    JObject stages,
    JObject? attributes = null,
    params (string Key, string Value)[] variants
  ) {
    Block block = TestBlocks.Configure(new Block(), code, _blockId++, variants);
    block.BlockEntityBehaviors =
    [
      new BlockEntityBehaviorType
      {
        Name = "ExRightClickConstructable",
        properties = new JsonObject(stages),
      },
    ];
    if (attributes != null)
      block.Attributes = new JsonObject(attributes);
    _world.Register(block);
    return block;
  }

  private static JObject Stage(params (string Code, int Quantity)[] stacks) =>
    new() {
      ["requireStacks"] = new JArray(
        stacks.Select(s => new JObject {
          ["type"] = "item",
          ["code"] = s.Code,
          ["quantity"] = s.Quantity,
        })
      ),
    };

  // Fails when the frame's recipe or a stage a click builds is left off, a tool step is consumed, or the first stage,
  // which the frame's recipe pays, is added to it (mutant: no stage skipped, iron 9): iron reads 2 + 3.
  [Fact]
  public void A_stage_built_block_reads_its_frame_and_every_stage() {
    Item iron = Item(Iron);
    Block press = Built(
      "t:press",
      new JObject {
        ["stages"] = new JArray(
          Stage((Iron, 4)),
          new JObject(Stage((Iron, 3), ("game:plate-{metal}", 2))) {
            ["tool"] = "hammer",
          }
        ),
      }
    );
    _world.World.GridRecipes.Add(
      Recipe(press, 1, "t:press", null, Ingredient(iron, 2))
    );

    IReadOnlyList<BillLine> bill = Bill("t:press", 1);

    Assert.Equal(
      BillDepartment.Erecting,
      One(bill, BillLineKind.Work, "t:press").Department
    );
    Assert.Equal(5, One(bill, BillLineKind.Store, Iron).Count);
    Assert.Equal(2, One(bill, BillLineKind.Any, "game:plate-*").Count);
    Assert.Equal(1, One(bill, BillLineKind.Kept, "hammer").Count);
  }

  // Fails when a frame's bill drops the diagram its recipe is keyed to, or reads a spent one as kept (mutant: Frame over
  // ResolvedIngredients).
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_frame_reads_the_diagram_of_its_recipe(bool spent) {
    const string diagram = "game:diagram-press";
    Item iron = Item(Iron);
    Item(diagram);
    JObject stages = new() {
      ["stages"] = new JArray(new JObject(), Stage((Iron, 4))),
    };
    JObject keyed = new() { ["diagram"] = diagram };
    if (spent)
      keyed["consumeDiagram"] = true;
    Block press = Built("t:press", stages);
    _world.World.GridRecipes.Add(
      Recipe(press, 1, "t:press", keyed, Ingredient(iron, 2))
    );

    IReadOnlyList<BillLine> bill = Bill("t:press", 1);

    Assert.Equal(
      1,
      One(bill, spent ? BillLineKind.Store : BillLineKind.Kept, diagram).Count
    );
    Assert.Equal(6, One(bill, BillLineKind.Store, Iron).Count);
  }

  // Fails when the registration is unread (iron none, no frame line), the first stage is added to the registered
  // frame (iron 4 + 9), or a crafted block takes the registered frame too.
  [Fact]
  public void A_block_no_recipe_crafts_bills_its_registered_frame() {
    Item iron = Item(Iron);
    JObject stages = new() {
      ["stages"] = new JArray(Stage((Iron, 9)), Stage((Iron, 4))),
    };
    Built("t:legs", new JObject { ["stages"] = new JArray(new JObject()) });
    Built("t:press", stages);
    Built("t:plain", stages);
    Block made = Built("t:crafted", stages);
    _world.World.GridRecipes.Add(
      Recipe(made, 1, "t:crafted", null, Ingredient(iron, 2))
    );
    BillSources.RegisterFrame("t:press", "t:legs");
    BillSources.RegisterFrame("t:crafted", "t:legs");

    IReadOnlyList<BillLine> bill = Bill("t:press", 1);

    Assert.Equal(1, One(bill, BillLineKind.Work, "t:legs").Count);
    Assert.Equal(4, One(bill, BillLineKind.Store, Iron).Count);
    Assert.DoesNotContain(Bill("t:plain", 1), l => l.Code == "t:legs");
    Assert.DoesNotContain(Bill("t:crafted", 1), l => l.Code == "t:legs");
  }

  // Fails when the registered frame gives no handbook edge, or gives one to a block a recipe crafts.
  [Fact]
  public void A_block_no_recipe_crafts_is_built_of_its_registered_frame() {
    JObject stages = new() { ["stages"] = new JArray(new JObject()) };
    Built("t:press", stages);
    Block made = Built("t:crafted", stages);
    _world.World.GridRecipes.Add(Recipe(made, 1, "t:crafted", null));
    BillSources.RegisterFrame("t:*", "t:legs");

    ProcessEdge edge = Assert.Single(
      new ConstructionTextSource().Edges(_world.World)
    );

    Assert.Equal(("t:legs", "t:press"), (edge.Input, edge.Output));
    Assert.Equal("exlib:processtext-action-built", edge.Action);
  }

  // Fails when an optional stage's stacks or tool are asked for in the block's bill (mutant: the Optional skip
  // dropped from the stages read).
  [Fact]
  public void An_optional_stage_asks_for_nothing() {
    Item(Iron);
    Built(
      "t:bench",
      new JObject {
        ["stages"] = new JArray(
          new JObject(),
          Stage((Iron, 4)),
          new JObject(Stage((Iron, 3), ("game:candle", 2))) {
            ["tool"] = "hammer",
            ["optional"] = true,
          }
        ),
      }
    );

    IReadOnlyList<BillLine> bill = Bill("t:bench", 1);

    Assert.Equal(4, One(bill, BillLineKind.Store, Iron).Count);
    Assert.DoesNotContain(bill, l => l.Code is "game:candle" or "hammer");
  }

  // Fails when a stage-built block turned east leaves its frame off because the recipe crafts the north one: iron reads 2 + 4.
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  public void A_turned_stage_built_block_takes_the_frame_of_the_north_recipe(
    string side
  ) {
    Item iron = Item(Iron);
    Block north = Built(
      "t:press-n",
      new JObject { ["stages"] = new JArray(new JObject(), Stage((Iron, 4))) },
      null,
      ("side", "n")
    );
    Built(
      "t:press-e",
      new JObject { ["stages"] = new JArray(new JObject(), Stage((Iron, 4))) },
      null,
      ("side", "e")
    );
    _world.World.GridRecipes.Add(
      Recipe(north, 1, "t:press-n", null, Ingredient(iron, 2))
    );

    Assert.Equal(
      6,
      One(Bill($"t:press-{side}", 1), BillLineKind.Store, Iron).Count
    );
  }

  // Fails when a frame recipe that crafts another side than the north one leaves the frame off: iron reads 4.
  [Theory]
  [InlineData("n")]
  [InlineData("s")]
  public void A_stage_built_block_takes_the_frame_of_a_recipe_crafting_any_side(
    string side
  ) {
    Item iron = Item(Iron);
    Block south = Built(
      "t:press-s",
      new JObject { ["stages"] = new JArray(new JObject(), Stage((Iron, 4))) },
      null,
      ("side", "s")
    );
    Built(
      "t:press-n",
      new JObject { ["stages"] = new JArray(new JObject(), Stage((Iron, 4))) },
      null,
      ("side", "n")
    );
    _world.World.GridRecipes.Add(
      Recipe(south, 1, "t:press-s", null, Ingredient(iron, 2))
    );

    Assert.Equal(
      6,
      One(Bill($"t:press-{side}", 1), BillLineKind.Store, Iron).Count
    );
  }

  private static double Kept(BillEdge edge, string tool) =>
    Assert
      .Single(edge.Inputs, i => i.Code == tool && i.Use == BillUse.Kept)
      .Quantity;

  // Fails when each stage's tool is counted: the hammer reads 2.
  [Fact]
  public void A_tool_two_stages_ask_for_is_kept_once() {
    Item(Iron);
    JObject Hammered() => new(Stage((Iron, 1))) { ["tool"] = "game:hammer-*" };
    Built(
      "t:press",
      new JObject { ["stages"] = new JArray(Hammered(), Hammered()) }
    );

    BillEdge edge = Assert.Single(
      new ConstructionBillSource().Edges(_world.World)
    );

    Assert.Equal(1, Kept(edge, "game:hammer-*"));
  }

  // Fails when each step's tool is counted (the hammer reads 3), or a tool in two cells of the grid reads 1.
  [Theory]
  [InlineData(0, 1)]
  [InlineData(1, 1)]
  [InlineData(2, 2)]
  public void A_step_tool_is_kept_as_often_as_it_is_held_at_once(
    int cells,
    int held
  ) {
    Item part = Item("t:bowl");
    Item iron = Item(Iron);
    Item hammer = Item("game:hammer-iron");
    _world.World.GridRecipes.Add(
      Recipe(
        part,
        1,
        "t:bowl",
        null,
        [
          Ingredient(iron, 1),
          .. Enumerable
            .Range(0, cells)
            .Select(_ => Ingredient(hammer, 1, true)),
        ]
      )
    );
    CraftStep step = new("game:hammer-iron", null, 1f, null, null, null);
    CraftSequenceRegistry.Shared.Contribute(
      new CraftSequenceSet(
        CraftSequenceSet.CurrentSchema,
        "tvicebench",
        [new CraftSequence("t:bowl", [step, step, step], [])]
      )
    );

    BillEdge edge = Assert.Single(new GridBillSource().Edges(_world.World));

    Assert.Equal(held, Kept(edge, "game:hammer-iron"));
  }

  // Fails when a frame made alike of either of two bricks asks for the one of its first recipe.
  [Fact]
  public void A_frame_made_alike_of_several_bricks_takes_any_of_them() {
    Block press = Built(
      "t:press",
      new JObject { ["stages"] = new JArray(new JObject(), Stage((Iron, 4))) }
    );
    Item(Iron);
    foreach (string brick in new[] { "game:brick-red", "game:brick-tan" })
      _world.World.GridRecipes.Add(
        Recipe(press, 1, brick, null, Ingredient(Item(brick), 6))
      );

    Assert.Equal(
      6,
      One(
        Bill("t:press", 1),
        BillLineKind.Any,
        "@(game:brick-red|game:brick-tan)"
      ).Count
    );
  }

  // Fails when a cell's block is counted once instead of for each offset, or the air is listed.
  [Fact]
  public void A_structure_reads_each_cell_for_its_offset_count() {
    Item iron = Item(Iron);
    var offsets = new JArray(
      new[] { 1, 1, 1, 2 }.Select(
        (w, i) =>
          new JObject {
            ["x"] = i,
            ["y"] = 0,
            ["z"] = 0,
            ["w"] = w,
          }
      )
    );
    Block furnace = Built(
      "t:furnace",
      new JObject { ["stages"] = new JArray(Stage((Iron, 1))) },
      new JObject {
        ["multiblockStructure"] = new JObject {
          ["blockNumbers"] = new JObject {
            ["game:brick-fire"] = 1,
            ["game:air"] = 2,
          },
          ["offsets"] = offsets,
        },
      }
    );
    Assert.Equal(
      3,
      One(Bill("t:furnace", 1), BillLineKind.Store, "game:brick-fire").Count
    );
    Assert.DoesNotContain(Bill("t:furnace", 1), l => l.Code == "game:air");
    Assert.NotNull(iron);
    Assert.NotNull(furnace);
  }

  // Fails when voxels are divided by a constant or the ingot read is rounded down: 84 voxels read 2 ingots.
  [Fact]
  public void A_smithing_recipe_reads_ingots_by_the_handbook_voxel_count() {
    var ingot = new ItemIngot { Code = new AssetLocation(Iron), ItemId = 7001 };
    _world.Register(ingot);
    var voxels = new bool[16, 6, 16];
    for (int i = 0; i < 84; i++)
      voxels[i % 16, i / 16 % 6, i / 96] = true;
    var recipe = new SmithingRecipe {
      Voxels = voxels,
      Ingredients = [Ingredient(ingot, 1)],
      Output = new JsonItemStack {
        Type = EnumItemClass.Item,
        Code = new AssetLocation("t:pin"),
      },
    };

    BillEdge edge = Assert.IsType<BillEdge>(GridBillSource.Smithing(recipe));

    Assert.Equal(BillDepartment.Smithy, edge.Department);
    Assert.Equal((Iron, 2d), (edge.Inputs[0].Code, edge.Inputs[0].Quantity));
    Assert.Contains(
      edge.Inputs,
      i => i.Code == "game:hammer-*" && i.Use == BillUse.Kept
    );
    Assert.Equal(GridBillSource.AnvilStation, edge.Station);
  }

  private static SmithingRecipe Forging(string output, int stack, int voxels) {
    var made = new bool[16, 6, 16];
    for (int i = 0; i < voxels; i++)
      made[i % 16, i / 16 % 6, i / 96] = true;
    return new SmithingRecipe {
      Voxels = made,
      Ingredients =
      [
        new CraftingRecipeIngredient
        {
          Type = EnumItemClass.Item,
          Code = new AssetLocation("game:ironbloom"),
          Quantity = 1,
        },
      ],
      Output = new JsonItemStack {
        Type = EnumItemClass.Item,
        Code = new AssetLocation(output),
        Quantity = stack,
      },
    };
  }

  // Fails when Forgings drops a game: plan, lists another code's, mixes up the plans' ingots or yields, or loses
  // their loaded order: nails come 4 from 1 ingot then 8 from 2.
  [Fact]
  public void Forgings_lists_each_smithing_plan_of_a_game_code_in_loaded_order() {
    var registry = new RecipeRegistrySystem();
    _world.Mods.Register(registry);
    registry.SmithingRecipes.AddRange([
      Forging("game:nails", 4, 36),
      Forging("game:plate", 1, 81),
      Forging("game:nails", 8, 54),
    ]);

    IReadOnlyList<BillEdge> plans = ExpandedLib.Bills.Bill.Forgings(
      _world.World,
      "game:nails"
    );

    Assert.Equal(
      [(4, 1d), (8, 2d)],
      plans.Select(e => (e.Yield, e.Inputs[0].Quantity))
    );
    Assert.All(
      plans,
      e =>
        Assert.Equal(
          ("game:nails", BillDepartment.Smithy, "game:ironbloom"),
          (e.Output, e.Department, e.Inputs[0].Code)
        )
    );
    Assert.Equal(
      2d,
      Assert
        .Single(ExpandedLib.Bills.Bill.Forgings(_world.World, "game:plate"))
        .Inputs[0]
        .Quantity
    );
    Assert.Empty(ExpandedLib.Bills.Bill.Forgings(_world.World, "game:rod"));
    Assert.Null(GridBillSource.Smithing(registry.SmithingRecipes[0]));
  }

  // Fails when Forgings throws or answers for a world without the recipe registry.
  [Fact]
  public void Forgings_is_empty_where_the_game_has_no_recipe_registry() {
    Assert.Empty(ExpandedLib.Bills.Bill.Forgings(_world.World, "game:nails"));
  }

  // Fails when a stop takes the thinnest stop or the thickest one (the mid stop takes the thick one), or the
  // runner block is consumed.
  [Fact]
  public void A_route_stop_takes_one_of_the_next_thicker_stop() {
    ExlibChecks.Runs("t", "tshear", "t:shear");
    ProcessRouteRegistry.Shared.Contribute(
      new ProcessRoute(
        ProcessRoute.CurrentSchema,
        "tfamily",
        null,
        [
          new ProcessStage(3f, null, ["tshear"], Iron),
          new ProcessStage(2f, null, ["tshear"], "t:mid"),
          new ProcessStage(1f, null, ["tshear"], "t:thin"),
        ]
      )
    );

    IReadOnlyList<BillLine> bill = Bill("t:thin", 5);

    Assert.Equal(5, One(bill, BillLineKind.Work, "t:thin").Count);
    Assert.Equal(5, One(bill, BillLineKind.Work, "t:mid").Count);
    Assert.Equal(5, One(bill, BillLineKind.Store, Iron).Count);
    Assert.Equal(1, One(bill, BillLineKind.Kept, "t:shear").Count);
  }

  // Fails when a machine's declared product is expanded as a recipe instead of read as made by its machine.
  [Fact]
  public void A_declared_product_reads_made_by_its_machine() {
    Item burden = Item("t:burden");
    Item stick = Item("game:stick");
    ExlibChecks.Produces("t", "t:burden", "the floor", "t:floor", "game:stick");

    IReadOnlyList<BillLine> bill = Bill("t:burden", 4);

    BillLine line = One(bill, BillLineKind.MadeBy, "t:burden");
    Assert.Equal(("t:floor", 4d), (line.Text, line.Count));
    Assert.NotNull(burden);
    Assert.NotNull(stick);
  }

  // Fails when a product worked on a registered block stays in stores: the brick and its hoop are missed.
  [Fact]
  public void A_lone_product_worked_on_a_registered_block_takes_the_block_and_the_fitting() {
    Brick("game:course-red", "game:brick-red", 4);
    Fitted("t:hooped-red-n", "game:course-red", "t:hoop");

    IReadOnlyList<BillLine> bill = Bill("t:hooped-red-n", 3);

    Assert.Equal(
      (BillDepartment.Erecting, ""),
      (
        One(bill, BillLineKind.Work, "t:hooped-red-n").Department,
        One(bill, BillLineKind.Work, "t:hooped-red-n").Text
      )
    );
    Assert.Equal(1, One(bill, BillLineKind.Work, "game:course-red").Count);
    Assert.DoesNotContain(
      bill,
      l => l.Code == "game:course-red" && l.Kind != BillLineKind.Work
    );
    Assert.Equal(8, One(bill, BillLineKind.Store, "game:brick-red").Count);
    Assert.Equal(3, One(bill, BillLineKind.NoRoute, "t:hoop").Count);
  }

  // Fails when a declared product with no block reads as no route: the text of its source is the
  // station.
  [Fact]
  public void A_declared_product_with_no_block_reads_made_by_its_source_text() {
    Item burden = Item("t:burden");
    ExlibChecks.Produces("t", "t:burden", "the floor");

    BillLine line = One(Bill("t:burden", 2), BillLineKind.MadeBy, "t:burden");

    Assert.Equal(("the floor", 2d), (line.Text, line.Count));
    Assert.NotNull(burden);
  }

  private static JObject Structure(
    (string Selector, int Number)[] numbers,
    params (int Number, int Y)[] cells
  ) =>
    new() {
      ["multiblockStructure"] = new JObject {
        ["blockNumbers"] = new JObject(
          numbers.Select(n => new JProperty(n.Selector, n.Number))
        ),
        ["offsets"] = new JArray(
          cells.Select(
            (c, i) =>
              new JObject {
                ["x"] = i,
                ["y"] = c.Y,
                ["z"] = 0,
                ["w"] = c.Number,
              }
          )
        ),
      },
    };

  // Fails when the filler a structure places for itself is listed as a cell to build.
  [Fact]
  public void A_structures_filler_cells_are_not_listed() {
    Built(
      "t:kiln",
      new JObject(),
      Structure(
        [("game:brick-fire", 1), ("exlib:structurefiller", 2)],
        (1, 0),
        (2, 1),
        (2, 2)
      )
    );

    IReadOnlyList<BillLine> bill = Bill("t:kiln", 1);

    Assert.Equal(1, One(bill, BillLineKind.Store, "game:brick-fire").Count);
    Assert.DoesNotContain(bill, l => l.Code == "exlib:structurefiller");
  }

  private Block Brick(string code, string brick, int yield) {
    Block block = TestBlocks.Configure(new Block(), code, _blockId++);
    _world.Register(block);
    Item item = Item(brick);
    Item mortar =
      _world.World.GetItem(new AssetLocation("game:mortar"))
      ?? Item("game:mortar");
    _world.World.GridRecipes.Add(
      Recipe(
        block,
        yield,
        code,
        null,
        Ingredient(item, 8),
        Ingredient(mortar, 1)
      )
    );
    return block;
  }

  private void Fitted(string code, string on, string fitting) {
    _world.Register(TestBlocks.Configure(new Block(), code, _blockId++));
    if (_world.World.GetItem(new AssetLocation(fitting)) == null)
      Item(fitting);
    BillSources.RegisterWorkedBlock(on);
    ExlibChecks.Produces("t", code, "a fitting on a brick", on, fitting);
  }

  // Fails when a cell of a finished block is not priced as the block it is laid on (mutant: Masonry reads no
  // finished blocks), the finished block gets a bill of its own, or the registration outlives the world.
  [Fact]
  public void A_finished_block_in_a_cell_is_priced_as_the_block_under_it() {
    Brick("game:laid-red", "game:burnedbrick-red", 4);
    _world.Register(
      TestBlocks.Configure(new Block(), "t:lined-red", _blockId++)
    );
    BillSources.RegisterFinishedBlock("t:lined-*", "game:laid-red");
    Furnace("t:lined-*", (2, 0), (2, 0), (2, 0), (2, 0), (3, 1));

    IReadOnlyList<BillLine> bill = Bill("t:hearth-n", 1);
    Assert.Equal(
      8,
      One(bill, BillLineKind.Store, "game:burnedbrick-red").Count
    );
    Assert.DoesNotContain(bill, l => l.Code.StartsWith("t:lined"));
    Assert.Equal(
      BillLineKind.NoRoute,
      Assert.Single(Bill("t:lined-red", 1)).Kind
    );

    BillSources.ResetForWorld();
    Assert.Empty(BillSources.FinishedBlocks());
  }

  // A hearth of one cell with the top two levels up, seen from the hearth in both, and what lies between.
  private void Furnace(string cell, params (int Number, int Y)[] cells) {
    JObject drawing = Structure(
      [
        ("t:hearth-n", 1),
        (cell, 2),
        ("t:top-n", 3),
        ("exlib:structurefiller", 4),
      ],
      [(1, 0), .. cells]
    );
    foreach (string side in new[] { "n", "e" }) {
      Built($"t:hearth-{side}", new JObject(), drawing, ("side", side));
      Built(
        $"t:top-{side}",
        new JObject { ["stages"] = new JArray(Stage((Iron, 5))) },
        drawing,
        ("side", side)
      );
    }
    Item(Iron);
  }

  // Fails when the hearth leaves its top out, the top takes the hearth or the cells in, or a turned
  // hearth takes the north one for a part.
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  public void A_structure_belongs_to_the_block_at_its_origin(string side) {
    Furnace("game:stone", (2, 0), (2, 0), (3, 1));

    IReadOnlyList<BillLine> hearth = Bill($"t:hearth-{side}", 1);
    IReadOnlyList<BillLine> top = Bill($"t:top-{side}", 1);

    Assert.Equal(
      [$"t:hearth-{side}", "t:top-n"],
      hearth.Where(l => l.Kind == BillLineKind.Work).Select(l => l.Code)
    );
    Assert.Equal(1, One(hearth, BillLineKind.Work, "t:top-n").Count);
    Assert.Equal(2, One(hearth, BillLineKind.Store, "game:stone").Count);
    Assert.Equal(5, One(hearth, BillLineKind.Store, Iron).Count);
    Assert.Equal(
      [(BillLineKind.Work, $"t:top-{side}"), (BillLineKind.Store, Iron)],
      top.Select(l => (l.Kind, l.Code))
    );
  }

  // Fails when the fittings of a structure are left out of its owner's bill, are paid again by a part of it, or
  // outlive the world (mutants: no fittings read; the part's edge reads them; the reset keeps them).
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  public void A_structures_fittings_are_paid_by_its_owner(string side) {
    Furnace("game:stone", (2, 0), (3, 1));
    Item("t:plate");
    BillSources.RegisterFittings("t:*", [new BillInput("t:plate", 9)]);
    BillSources.RegisterFittings("t:*", [new BillInput("t:plate", 7)]);

    IReadOnlyList<BillLine> hearth = Bill($"t:hearth-{side}", 1);
    IReadOnlyList<BillLine> top = Bill($"t:top-{side}", 1);

    Assert.Equal(7, One(hearth, BillLineKind.NoRoute, "t:plate").Count);
    Assert.DoesNotContain(top, l => l.Code == "t:plate");

    BillSources.ResetForWorld();
    BillSources.RegisterCore();

    Assert.DoesNotContain(
      Bill($"t:hearth-{side}", 1),
      l => l.Code == "t:plate"
    );
  }

  // Fails when a bound cell stays a finished block, takes a band of its own, or a level whose courses do
  // not touch takes one band: level 0 is one course over the filler, level 2 is two courses.
  [Fact]
  public void A_bound_course_takes_one_fitting_and_its_bricks() {
    Brick("game:course-red", "game:brick-red", 4);
    Fitted("t:banded-red-n", "game:course-red", "t:band");
    Furnace(
      "t:banded-*",
      (4, 0),
      (2, 0),
      (2, 2),
      (2, 2),
      (3, 1),
      (2, 2),
      (4, 3)
    );

    IReadOnlyList<BillLine> bill = Bill("t:hearth-n", 1);

    Assert.Equal(3, One(bill, BillLineKind.NoRoute, "t:band").Count);
    Assert.Equal(1, One(bill, BillLineKind.Work, "game:course-red").Count);
    Assert.Equal(8, One(bill, BillLineKind.Store, "game:brick-red").Count);
    Assert.DoesNotContain(bill, l => l.Code.StartsWith("t:banded"));
  }

  // Fails when a cell takes the first brick loaded or the dearer one, or only one of several alike, or
  // the bricks are rounded up cell by cell: 5 cells of 4 a craft are 2 crafts.
  [Fact]
  public void A_cell_takes_any_of_the_cheapest_bricks_that_pass() {
    Brick("game:hard-a", "game:hardbrick-a", 2);
    Brick("game:course-tan", "game:brick-tan", 4);
    Brick("game:course-red", "game:brick-red", 4);
    Furnace("game:@(hard-a|course-.*)", (2, 0), (2, 0), (2, 1), (2, 1), (2, 1));

    IReadOnlyList<BillLine> bill = Bill("t:hearth-n", 1);

    Assert.Equal(
      (2d, 8d),
      (
        One(
          bill,
          BillLineKind.Work,
          "@(game:course-red|game:course-tan)"
        ).Count,
        One(
          bill,
          BillLineKind.Work,
          "@(game:course-red|game:course-tan)"
        ).Pieces
      )
    );
    Assert.Equal(
      16,
      One(bill, BillLineKind.Any, "@(game:brick-red|game:brick-tan)").Count
    );
    Assert.Equal(2, One(bill, BillLineKind.Store, "game:mortar").Count);
  }

  // Fails when a cell asking for another facing of a block than its recipe makes stays a finished block.
  [Fact]
  public void A_turned_vanilla_block_is_laid_by_its_recipe() {
    Brick("game:slab-down-free", "game:brick-fire", 4);
    _world.Register(
      TestBlocks.Configure(new Block(), "game:slab-up-free", _blockId++)
    );
    Furnace("game:slab-up-free", (2, 0), (2, 1));

    IReadOnlyList<BillLine> bill = Bill("t:hearth-n", 1);

    Assert.Equal(1, One(bill, BillLineKind.Work, "game:slab-down-free").Count);
    Assert.Equal(8, One(bill, BillLineKind.Store, "game:brick-fire").Count);
  }

  // Fails when a cell asking for another facing of a block than its recipe makes stays a finished block,
  // where the code spells its side as one letter (mutant: Turned reads BlockFacing.FromCode).
  [Fact]
  public void A_block_turned_by_a_letter_is_laid_by_its_recipe() {
    Brick("game:course-n", "game:brick-fire", 4);
    _world.Register(
      TestBlocks.Configure(new Block(), "game:course-w", _blockId++)
    );
    Furnace("game:course-w", (2, 0), (2, 1));

    IReadOnlyList<BillLine> bill = Bill("t:hearth-n", 1);

    Assert.Equal(1, One(bill, BillLineKind.Work, "game:course-n").Count);
    Assert.Equal(8, One(bill, BillLineKind.Store, "game:brick-fire").Count);
  }
}
