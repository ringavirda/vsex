using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Motion;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Recipes.Grid.Crafting;
using IronIndustryExpanded.Structures.Crafting.DesignTable;
using IronIndustryExpanded.Structures.Crafting.OfficeTable;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The drawing table as built: its two stages, the optional candle fitting and their bills, the frame
/// recipe, the four cells and the way they turn, the drawn contents and the hand-lit candles.</summary>
public class DrawingTableTests {
  private static ExBlockDef Def() =>
    BlockDesignTable.Definitions("iiex").Single();

  private static BlockDesignTable BlockFor(string side) =>
    TestBlocks.Configure(
      new BlockDesignTable(),
      $"iiex:crafting-designtable-{side}",
      100,
      ("side", side)
    );

  private static JArray Stages() {
    JToken rcc = DefinitionLayouts.Resolved(Def())["entityBehaviors"]!.Single(
      b => (string?)b["name"] == "ExRightClickConstructable"
    );
    return (JArray)rcc["properties"]!["stages"]!;
  }

  private static string[] Added(JToken stage) =>
    stage["addElements"]?.Select(e => (string)e!).ToArray() ?? [];

  private static JToken Required(int stage, int index) =>
    ((JArray)Stages()[stage]["requireStacks"]!)[index];

  private static int Normalise(int angle) => ((angle % 360) + 360) % 360;

  #region Stages and recipe

  // Fails when a stage is added, dropped or reordered, or one pays what the drawing does not show.
  [Fact]
  public void The_frame_stage_is_first_and_takes_nothing() {
    Assert.Equal(3, Stages().Count);
    Assert.Equal(new[] { "Frame" }, Added(Stages()[0]));
    Assert.Null(Stages()[0]["requireStacks"]);
  }

  // Fails when the board stage's plank or nails count, code or stored key changes.
  [Fact]
  public void The_board_stage_pays_one_plank_and_one_nails() {
    Assert.Equal(2, ((JArray)Stages()[1]["requireStacks"]!).Count);
    Assert.Equal("game:plank-*", (string)Required(1, 0)["code"]!);
    Assert.Equal(1, (int)Required(1, 0)["quantity"]!);
    Assert.Equal("wood", (string)Required(1, 0)["storeWildCard"]!);
    Assert.Equal("metalnailsandstrips-*", (string)Required(1, 1)["code"]!);
    Assert.Equal(1, (int)Required(1, 1)["quantity"]!);
    Assert.Equal("metal", (string)Required(1, 1)["storeWildCard"]!);
    Assert.Equal(new[] { "Board" }, Added(Stages()[1]));
  }

  // Fails when the candle stage's candle count or code changes, or it stops being the optional last stage.
  [Fact]
  public void The_candle_stage_is_an_optional_fitting_of_three_candles() {
    Assert.True((bool)Stages()[2]["optional"]!);
    Assert.Null(Stages()[1]["optional"]);
    Assert.Single((JArray)Stages()[2]["requireStacks"]!);
    Assert.Equal("game:candle", (string)Required(2, 0)["code"]!);
    Assert.Equal(3, (int)Required(2, 0)["quantity"]!);
    Assert.Equal(new[] { "Candles" }, Added(Stages()[2]));
  }

  // Fails when the legs' pattern, plank count or nail count changes, or a table other than the office one is crafted.
  [Fact]
  public void The_hand_grid_recipe_is_the_office_tables_legs() {
    JToken[] recipes =
    [
      .. CraftingStationRecipeDefinitions
        .Definitions("iiex")
        .SelectMany(d => d.ToJson() is JArray a ? a : [d.ToJson()]),
    ];
    JToken recipe = recipes.Single(r => (string?)r["name"] == "Office Table");
    JToken ingredients = recipe["ingredients"]!;

    Assert.DoesNotContain(
      recipes,
      r => ((string)r["output"]!["code"]!).Contains("designtable")
    );
    Assert.Equal("P_P,PNP", (string)recipe["ingredientPattern"]!);
    Assert.Equal(
      "iiex:crafting-officetable-n",
      (string)recipe["output"]!["code"]!
    );
    Assert.Equal("game:plank-*", (string)ingredients["P"]!["code"]!);
    Assert.Equal(1, (int)ingredients["P"]!["quantity"]!);
    Assert.Equal(
      "game:metalnailsandstrips-*",
      (string)ingredients["N"]!["code"]!
    );
    Assert.Equal(
      new[] { "iron" },
      ingredients["N"]!["allowedVariants"]!.Select(v => (string)v!)
    );
    Assert.Equal(1, (int)ingredients["N"]!["quantity"]!);
  }

  // Fails when a paper board draws on the unpaid frame or is left off the paid board (mutant: Cube14 moved back
  // under Frame in the shape).
  [Fact]
  public void The_paper_boards_are_drawn_with_the_board() {
    JObject shape = JObject.Parse(
      File.ReadAllText(MegablockFrames.ShapeFile("iiex:crafting/designtable"))
    );
    string[] Drawn(int stage) =>
      [
        .. Added(Stages()[stage])
          .SelectMany(group =>
            shape["elements"]!
              .Single(e => (string?)e["name"] == group)
              .SelectTokens("$..name")
              .Select(n => (string)n!)
          ),
      ];

    Assert.DoesNotContain("Cube14", Drawn(0));
    Assert.DoesNotContain("Cube15", Drawn(0));
    Assert.Contains("Cube14", Drawn(1));
    Assert.Contains("Cube15", Drawn(1));
  }

  #endregion

  #region Cells and facing

  // Fails when the footprint's layout drops or moves one of the three cells beside the principal.
  [Fact]
  public void The_footprint_reserves_three_cells_two_by_two() {
    var cells = (
      (JArray)DefinitionLayouts.Resolved(Def())["attributes"]!["fillerOffsets"]!
    )
      .Select(o => ((int)o["x"]!, (int)o["y"]!, (int)o["z"]!))
      .ToHashSet();

    Assert.Equal([(1, 0, 0), (0, 1, 0), (1, 1, 0)], cells);
  }

  // Fails when the shape's spin or the block's structure angle stops being the side angle, in any facing.
  [Theory]
  [InlineData("n", 0)]
  [InlineData("e", 270)]
  [InlineData("s", 180)]
  [InlineData("w", 90)]
  public void The_mesh_and_the_cells_turn_together(string side, int angle) {
    int shapeAngle = (int)
      Def().ToJson()["shape"]!["rotateYByType"]![$"*-{side}"]!;

    Assert.Equal(angle, shapeAngle);
    Assert.Equal(angle, Normalise(BlockFor(side).StructureAngle));
  }

  // Fails when the +180 is put back on the shape's spin or on StructureAngle: the table then lands with the
  // cell the candles stand beside, and its drawn front, on the side away from the player who placed it.
  [Theory]
  [InlineData("north", 0, -3)]
  [InlineData("east", 3, 0)]
  [InlineData("south", 0, 3)]
  [InlineData("west", -3, 0)]
  public void The_table_lands_facing_the_player_who_placed_it(
    string stand,
    int dx,
    int dz
  ) {
    TestWorld world = StandPlaced();
    var pos = new BlockPos(64, 64, 64);
    var player = world.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
    player.Entity.Pos.SetPos(pos.X + 0.5 + dx, pos.Y + 0.5, pos.Z + 0.5 + dz);
    var block = (BlockDesignTable)
      world.World.GetBlock(new AssetLocation("iiex:crafting-designtable-n"));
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

    var placed = (BlockDesignTable)world.GetBlock(pos);
    BlockFacing front = ExOrientation.RotateFacing(
      BlockFacing.SOUTH,
      placed.StructureAngle
    );
    Assert.Equal(stand, front.Code);
    Assert.Equal(
      Normalise(placed.StructureAngle),
      Normalise((int)Math.Round(placed.Shape.rotateY))
    );
  }

  // Fails when a reserved cell is declared over air the drawing leaves empty.
  [Fact]
  public void Every_reserved_cell_holds_drawn_volume() {
    var offsets = (JArray)
      DefinitionLayouts.Resolved(Def())["attributes"]!["fillerOffsets"]!;

    List<string> empty = DrawnFootprint.Underfilled(
      MegablockFrames.ShapeFile("iiex:crafting/designtable"),
      offsets
    );

    Assert.True(
      empty.Count == 0,
      $"Reserved cells with under {DrawnFootprint.MinDrawnVolume} cubic voxels drawn: {string.Join("; ", empty)}"
    );
  }

  #endregion

  #region Drawn contents

  private static readonly string[] AllBuilt =
  [
    "Frame/*",
    "Board/*",
    "Candles/*",
  ];

  // Fails when the candles stop splitting into body and flames, or the lit flames and the unlit wicks swap.
  [Theory]
  [InlineData(true, "Candles/WicksLit/*", "Candles/WicksUnlit/*")]
  [InlineData(false, "Candles/WicksUnlit/*", "Candles/WicksLit/*")]
  public void The_candles_draw_the_wicks_of_their_state(
    bool lit,
    string shown,
    string hidden
  ) {
    string[] drawn = BlockEntityDesignTable.Compose(
      AllBuilt,
      false,
      0,
      false,
      lit
    );

    Assert.Contains(shown, drawn);
    Assert.DoesNotContain(hidden, drawn);
    Assert.Contains("Candles/Cube16/*", drawn);
    Assert.Contains("Candles/Cube2/*", drawn);
    Assert.DoesNotContain("Candles/*", drawn);
  }

  // Fails when the counter's motion behaviour is not given the composed set, or keeps the set it had when the
  // synced state changes it.
  [Fact]
  public void The_counter_draws_what_it_composes() {
    var world = new TestWorld { ClientTesselates = true };
    world.RegisterClasses(
      typeof(BlockStructureFiller).Assembly,
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    world
      .ClientApi.Render.UploadMultiTextureMesh(Arg.Any<MeshData>())
      .Returns(_ => new MultiTextureMeshRef([], []));
    // The table's block behaviours and the office table it turns into are not registered here.
    world.Log.Expect(EnumLogType.Warning, "Block or Collectible behavior");
    world.Log.Expect(
      EnumLogType.Warning,
      "Failed resolving a blocks block drop"
    );
    ExBlockDef def = BlockDesignTable.Definitions("iiex").Single();
    Block block = world.DefineBlock(def, DefinitionCodes.Expand(def).First());
    var pos = new BlockPos(5, 64, 5);
    world.Accessor.SetBlock(block.Id, pos);
    var table = (BlockEntityDesignTable)world.GetBlockEntity(pos)!;
    RccFake.Complete(table);
    ClientTwin twin = ClientTwin.Stand(world, table)[0];
    string[] Drawn() {
      DrawnCell.Of(twin);
      MotionRenderer
        .For(world.ClientApi)
        .OnRenderFrame(0f, EnumRenderStage.Before);
      return twin.Twin.GetBehavior<BEBehaviorMotion>()!.Shown!.Elements!;
    }

    Assert.Contains("Candles/WicksUnlit/*", Drawn());
    table.SetLit(true);
    twin.Sync();

    string[] lit = Drawn();
    Assert.Contains("Candles/WicksLit/*", lit);
    Assert.DoesNotContain("Candles/WicksUnlit/*", lit);
  }

  // Fails when a slot's contents draw before the board that carries them is built.
  [Fact]
  public void Contents_wait_for_the_board() {
    string[] drawn = BlockEntityDesignTable.Compose(
      ["Frame/*"],
      true,
      3,
      true,
      false
    );

    Assert.Equal(["Frame/*"], drawn);
  }

  // Fails when the mat, charcoal or scrolls follow the wrong slot.
  [Fact]
  public void Charcoal_and_scrolls_follow_their_slots() {
    string[] bare = BlockEntityDesignTable.Compose(
      AllBuilt,
      false,
      0,
      false,
      false
    );
    string[] full = BlockEntityDesignTable.Compose(
      AllBuilt,
      true,
      0,
      true,
      false
    );

    Assert.Contains("Papers/*", bare);
    Assert.DoesNotContain("Charcoal/*", bare);
    Assert.DoesNotContain("Scrolls/*", bare);
    Assert.Contains("Charcoal/*", full);
    Assert.Contains("Scrolls/*", full);
  }

  // Fails when the stack draws more or fewer sheets than the slot's count up to the drawn five.
  [Theory]
  [InlineData(0, 0)]
  [InlineData(1, 1)]
  [InlineData(4, 4)]
  [InlineData(5, 5)]
  [InlineData(16, 5)]
  public void The_stack_draws_a_sheet_per_parchment_up_to_five(
    int count,
    int sheets
  ) {
    string[] drawn = BlockEntityDesignTable.Compose(
      AllBuilt,
      false,
      count,
      false,
      false
    );

    Assert.Equal(
      Enumerable.Range(1, sheets).Select(i => $"PaperStack/Sheet{i}/*"),
      drawn.Where(e => e.StartsWith("PaperStack/"))
    );
  }

  // Fails when the shipped shape gets a clip back, which would draw the elements it keys apart from the
  // still body every frame.
  [Fact]
  public void The_shipped_shape_has_no_clip() {
    JObject shape = JObject.Parse(
      File.ReadAllText(MegablockFrames.ShapeFile("iiex:crafting/designtable"))
    );

    Assert.Null(shape["animations"]);
  }

  #endregion

  #region Candles

  private static IPlayer Player(ItemStack? held) {
    var slot = new DummySlot(held);
    var player = Substitute.For<IPlayer>();
    player.InventoryManager.ActiveHotbarSlot.Returns(slot);
    return player;
  }

  private static ItemStack Flame(TestWorld world) =>
    new(new ItemFirestarter { Code = new AssetLocation("game:firestarter") });

  private static (
    BlockDesignTable Block,
    BlockEntityDesignTable Table,
    TestWorld World
  ) Stand(string side, bool constructed = true) {
    var world = new TestWorld();
    BlockDesignTable block = BlockFor(side);
    var pos = new BlockPos(5, 1, 5);
    block.BlockEntityBehaviors =
    [
      new BlockEntityBehaviorType { Name = "ExRightClickConstructable" },
    ];
    var be = new BlockEntityDesignTable { Pos = pos, Block = block };
    world.Place(pos, block, be);
    world.Initialize(be);
    if (constructed)
      RccFake.Complete(be);
    return (block, be, world);
  }

  private static bool ClickCell(
    BlockDesignTable block,
    TestWorld world,
    BlockEntityDesignTable table,
    IPlayer player,
    Vec3i cell
  ) {
    var sel = new BlockSelection { Position = table.Pos.Copy() };
    BlockPos clicked = table.Pos.AddCopy(
      ExOrientation.RotateOffset(cell, block.StructureAngle)
    );
    return ((IFillerInteractionTarget)block).OnFillerInteractStart(
      world.World,
      player,
      sel,
      clicked
    );
  }

  private static (
    TestWorld World,
    BlockDesignTable Block,
    BlockEntityDesignTable Table,
    TestPlayer Player,
    BlockPos Pos
  ) Candled(string side = "e") {
    var placed = PlaceBoardPaid(side);
    HoldCandles(placed.World, placed.Player, 3);
    ClickTable(placed.World, placed.Block, placed.Player, placed.Pos);
    Assert.True(placed.Table.CandlesFitted);
    return placed;
  }

  // Fails when a flame on the candle cell lights nothing (mutant: the SetLit call dropped from LightCandles for
  // the unsneaking rows, from OnTryIgniteBlock for the sneaking ones).
  [Theory]
  [InlineData(true, false)]
  [InlineData(true, true)]
  [InlineData(false, false)]
  [InlineData(false, true)]
  public void A_flame_on_the_candle_cell_lights_the_candles(
    bool torch,
    bool sneak
  ) {
    var (world, block, table, player, pos) = Candled();
    ItemStack flame = torch
      ? BlowInRig.LitTorch(world)
      : BlowInRig.Firestarter(world);

    OfficeTableBlockTests.ClientClick(
      player,
      CandleCellOf(block, pos),
      flame,
      sneak
    );

    Assert.True(table.Lit);
    Assert.Equal(0, table.WindowToggles);
    Assert.Same(flame, player.ActiveSlot.Itemstack);
    Assert.Equal(1, flame.StackSize);
  }

  // Fails when a torch held to the candle cell lights nothing (mutant: the SetLit call dropped from
  // OnTryIgniteBlock, or the filler answering no IIgnitable).
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_torch_held_on_the_candle_cell_lights_the_candles(bool sneak) {
    var (world, block, table, player, pos) = Candled();

    player.UseHeld(
      CandleCellOf(block, pos),
      BlowInRig.LitTorch(world),
      null,
      null,
      sneak,
      ctrl: false,
      3.2f
    );

    Assert.True(table.Lit);
  }

  // Fails when the press that lights the candles goes on to the window (mutant: ControlPress.Take dropped from
  // LightCandles).
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void The_press_that_lights_the_candles_opens_no_window(bool torch) {
    var (world, block, table, player, pos) = Candled();
    BlockPos candles = CandleCellOf(block, pos);
    player.Hold(
      torch ? BlowInRig.LitTorch(world) : BlowInRig.Firestarter(world)
    );
    player.Entity.RightHandItemSlot.Returns(player.ActiveSlot);

    int starts = player.HoldButton(
      new BlockSelection {
        Position = candles.Copy(),
        Face = BlockFacing.UP,
        HitPosition = new Vec3d(0.5, 1, 0.5),
      },
      1.5f
    );

    Assert.True(table.Lit);
    Assert.Equal(1, starts);
    Assert.Equal(0, table.WindowToggles);

    OfficeTableBlockTests.ClientClick(
      player,
      candles,
      player.ActiveSlot.Itemstack,
      sneak: false
    );
    Assert.Equal(1, table.WindowToggles);
  }

  // Fails when a press that lit the candles while sneaking opens the window once sneak is let go (mutants: the
  // HeldFlames mark dropped from OnTryIgniteBlock, or set only while the candles are unlit).
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void Letting_sneak_go_after_lighting_opens_no_window(bool torch) {
    var (world, block, table, player, pos) = Candled();
    BlockPos candles = CandleCellOf(block, pos);
    ItemStack flame = torch
      ? BlowInRig.LitTorch(world)
      : BlowInRig.Firestarter(world);
    var aim = new BlockSelection {
      Position = candles.Copy(),
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 1, 0.5),
    };
    foreach (long at in new[] { 0L, 900L, 1800L }) {
      world.World.ElapsedMilliseconds.Returns(at);
      player.UseHeld(
        candles,
        flame,
        null,
        null,
        sneak: true,
        ctrl: false,
        0.1f
      );
    }
    player.Hold(flame);
    player.Entity.RightHandItemSlot.Returns(player.ActiveSlot);

    world.World.ElapsedMilliseconds.Returns(2100L);
    int starts = player.HoldButton(aim, 1.5f);

    Assert.True(table.Lit);
    Assert.Equal(1, starts);
    Assert.Equal(0, table.WindowToggles);

    OfficeTableBlockTests.ClientClick(player, candles, flame, sneak: false);
    Assert.Equal(1, table.WindowToggles);
  }

  // Fails when a flame click long after the lighting press still counts as it (mutant: the age check dropped from
  // StillHeld).
  [Fact]
  public void A_later_flame_click_on_candles_lit_sneaking_opens_the_window() {
    var (world, block, table, player, pos) = Candled();
    BlockPos candles = CandleCellOf(block, pos);
    ItemStack torch = BlowInRig.LitTorch(world);
    player.UseHeld(candles, torch, null, null, sneak: true, ctrl: false, 0.1f);

    world.World.ElapsedMilliseconds.Returns(1000L);
    OfficeTableBlockTests.ClientClick(player, candles, torch, sneak: false);

    Assert.True(table.Lit);
    Assert.Equal(1, table.WindowToggles);
  }

  // Fails when a flame lights the candles from a cell other than theirs (mutant: the IsCandleCell check dropped
  // from OnTryIgniteBlock), or the client lights them itself (mutant: the side check dropped).
  [Fact]
  public void Only_the_server_lights_the_candles_and_only_from_their_cell() {
    var (world, block, table, player, pos) = Candled();
    BlockPos candles = CandleCellOf(block, pos);
    EnumIgniteState Try(BlockPos aim) {
      player.LookAt(new BlockSelection { Position = aim.Copy() });
      return block.OnTryIgniteBlock(player.Entity, pos, 0f);
    }

    Assert.Equal(EnumIgniteState.NotIgnitable, Try(pos));
    Assert.False(table.Lit);

    world.World.Side.Returns(EnumAppSide.Client);
    Assert.Equal(EnumIgniteState.NotIgnitablePreventDefault, Try(candles));
    Assert.False(table.Lit);
  }

  // Fails when LightCandles takes a click with nothing to light (mutants: CandlesFitted, Lit,
  // IsCandleCell or IsFlame dropped, one row each).
  [Theory]
  [InlineData(false, false, true, true)]
  [InlineData(true, true, true, true)]
  [InlineData(true, false, true, false)]
  [InlineData(true, false, false, true)]
  public void Elsewhere_the_click_still_opens_the_window(
    bool fitted,
    bool lit,
    bool flame,
    bool onCandles
  ) {
    var (world, block, table, player, pos) = PlaceBoardPaid("e");
    if (fitted) {
      HoldCandles(world, player, 3);
      ClickTable(world, block, player, pos);
    }
    table.Lit = lit;

    OfficeTableBlockTests.ClientClick(
      player,
      onCandles ? CandleCellOf(block, pos) : pos,
      flame ? BlowInRig.Firestarter(world) : null,
      sneak: false
    );

    Assert.Equal(1, table.WindowToggles);
    Assert.Equal(lit, table.Lit);
  }

  // Fails when an empty hand stops snuffing lit candles, or snuffs from another cell.
  [Fact]
  public void An_empty_hand_snuffs_lit_candles_only_on_their_cell() {
    var (block, table, world) = Stand("s");
    table.Lit = true;

    ClickCell(block, world, table, Player(null), new Vec3i(0, 0, 0));
    Assert.True(table.Lit);

    ClickCell(block, world, table, Player(null), new Vec3i(1, 1, 0));
    Assert.False(table.Lit);
  }

  // Fails when the block check goes: a sneaking click with a block in hand is then taken by the table, which opens
  // the window or starts a step.
  [Fact]
  public void Sneaking_with_a_block_in_hand_leaves_the_click_to_the_game() {
    var (block, table, world) = Stand("n");
    TestPlayer player = world.Player();
    player.Entity.Controls.ShiftKey = true;
    player.Hold(new ItemStack(block));

    Assert.False(
      ClickCell(block, world, table, player.Player, new Vec3i(0, 0, 0))
    );
  }

  // Fails when the take-off reaches the candles' cell: the click then takes the board off.
  [Fact]
  public void Sneaking_with_an_empty_hand_on_the_candle_cell_takes_nothing_off() {
    var (block, table, world) = Stand("n");
    TestPlayer player = world.Player();
    player.Entity.Controls.ShiftKey = true;

    Assert.True(
      ClickCell(block, world, table, player.Player, new Vec3i(1, 1, 0))
    );
    Assert.Equal(0, table.WindowToggles);
  }

  // Fails when a table with unpaid stages takes a flame as its candles.
  [Fact]
  public void An_unfinished_table_has_no_candles_to_light() {
    var (block, table, world) = Stand("n", constructed: false);

    ClickCell(block, world, table, Player(Flame(world)), new Vec3i(1, 1, 0));

    Assert.False(table.Lit);
  }

  // Fails when the light stops following the state: lit always, unlit never, or lit before finishing.
  [Fact]
  public void The_light_follows_the_candles() {
    var (block, table, world) = Stand("n");
    byte[] Light() => block.GetLightHsv(world.World.BlockAccessor, table.Pos);

    Assert.NotEqual(BlockDesignTable.LitHsv, Light());
    table.Lit = true;
    Assert.Equal(BlockDesignTable.LitHsv, Light());

    var (block2, table2, world2) = Stand("n", constructed: false);
    table2.Lit = true;
    Assert.NotEqual(
      BlockDesignTable.LitHsv,
      block2.GetLightHsv(world2.World.BlockAccessor, table2.Pos)
    );
  }

  // Fails when the client's table takes lit candles from its tree without lighting its cell (mutant: the Follow call
  // of BlockEntityCandleCounter.Relight removed).
  [Fact]
  public void Candles_lit_by_the_tree_light_the_clients_cell() {
    var (_, table, world) = Stand("n");
    table.Lit = true;
    var tree = new TreeAttribute();
    table.ToTreeAttributes(tree);
    table.Lit = false;
    table.Api = world.ClientApi;
    IBlockAccessor client = world.ClientApi.World.BlockAccessor;
    int id = client.GetBlock(table.Pos).BlockId;
    client.ClearReceivedCalls();

    table.FromTreeAttributes(tree, world.ClientApi.World);

    client.Received(1).ExchangeBlock(id, table.Pos);
  }

  // Fails when a broken table with burning candles leaves their light (mutant: the GlowRelight.Clear call of
  // BlockEntityCandleCounter.OnBlockRemoved removed).
  [Fact]
  public void A_broken_table_takes_the_candle_light_out() {
    var (_, table, world) = Stand("n");
    table.Lit = true;
    Assert.True(table.CandlesBurn);
    world.World.BlockAccessor.ClearReceivedCalls();

    table.OnBlockRemoved();

    world
      .World.BlockAccessor.Received(1)
      .RemoveBlockLight(
        Arg.Is<byte[]>(h => h.SequenceEqual(BlockDesignTable.LitHsv)),
        table.Pos
      );
  }

  private static string[] CandleHelp(
    BlockDesignTable block,
    TestWorld world,
    BlockEntityDesignTable table
  ) {
    ReflectionHelpers.SetField(block, "api", world.Api);
    var sel = new BlockSelection { Position = table.Pos.Copy() };
    BlockPos candles = table.Pos.AddCopy(
      ExOrientation.RotateOffset(new Vec3i(1, 1, 0), block.StructureAngle)
    );
    return
    [
      .. ((IFillerInteractionTarget)block)
        .GetFillerInteractionHelp(world.World, sel, null!, candles)
        .Select(wi => wi.ActionLangCode),
    ];
  }

  // Fails when the open line is offered on a frame whose click pays a stage instead.
  [Fact]
  public void An_unbuilt_frame_offers_no_open_line() {
    var (block, table, world) = Stand("n", constructed: false);
    ReflectionHelpers.SetField(block, "api", world.Api);

    string[] help =
    [
      .. block
        .GetPlacedBlockInteractionHelp(
          world.World,
          new BlockSelection { Position = table.Pos.Copy() },
          null!
        )
        .Select(wi => wi.ActionLangCode),
    ];

    Assert.DoesNotContain("iiex:blockhelp-designtable-open", help);
    Assert.DoesNotContain(
      "iiex:blockhelp-designtable-light",
      CandleHelp(block, world, table)
    );
  }

  // Fails when the candles' light line names no sneak.
  [Fact]
  public void The_candles_light_line_names_sneak() {
    var (block, table, world) = Stand("n");

    WorldInteraction line = ((IFillerInteractionTarget)block)
      .GetFillerInteractionHelp(
        world.World,
        new BlockSelection { Position = table.Pos.Copy() },
        null!,
        table.Pos.AddCopy(
          ExOrientation.RotateOffset(new Vec3i(1, 1, 0), block.StructureAngle)
        )
      )
      .Single(wi => wi.ActionLangCode == "iiex:blockhelp-designtable-light");

    Assert.Equal("shift", line.HotKeyCode);
  }

  // Fails when a lit candle cell offers light instead of snuff, or an unlit one offers snuff.
  [Theory]
  [InlineData(
    true,
    "iiex:blockhelp-designtable-snuff",
    "iiex:blockhelp-designtable-light"
  )]
  [InlineData(
    false,
    "iiex:blockhelp-designtable-light",
    "iiex:blockhelp-designtable-snuff"
  )]
  public void The_candle_cell_offers_the_verb_its_state_allows(
    bool lit,
    string offered,
    string withheld
  ) {
    var (block, table, world) = Stand("n");
    table.Lit = lit;

    string[] help = CandleHelp(block, world, table);

    Assert.Contains(offered, help);
    Assert.DoesNotContain(withheld, help);
    Assert.Contains("iiex:blockhelp-designtable-open", help);
  }

  #endregion

  #region Placed in a world

  private static TestWorld StandPlaced() {
    var world = new TestWorld();
    world.RegisterClasses(
      typeof(BlockStructureFiller).Assembly,
      typeof(IndustryModule).Assembly,
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    world.RegisterClass(
      "BlockEntityInteract",
      typeof(BlockBehaviorBlockEntityInteract)
    );
    foreach (
      ExBlockDef def in new[]
      {
        ExDefinitions
          .DefinitionsOf(typeof(BlockStructureFiller), "exlib")
          .Single(),
        BlockOfficeTable.Definitions("iiex").Single(),
        Def(),
      }
    )
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        world.DefineBlock(def, variant);
    return world;
  }

  private static (
    BlockDesignTable Block,
    BlockEntityDesignTable Table
  ) PlaceTable(TestWorld world, string side, BlockPos pos) {
    var block = (BlockDesignTable)
      world.World.GetBlock(
        new AssetLocation($"iiex:crafting-designtable-{side}")
      );
    var player = world.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
    Assert.True(
      block.DoPlaceBlock(
        world.World,
        player.Player,
        new BlockSelection {
          Position = pos.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 1, 0.5),
        },
        new ItemStack(block)
      )
    );
    return (block, (BlockEntityDesignTable)world.GetBlockEntity(pos)!);
  }

  private static Item Registered(
    TestWorld world,
    string code,
    string group,
    string variant
  ) {
    Item item = world.RegisterItem(code);
    item.VariantStrict[group] = variant;
    return item;
  }

  // Fails when the definition drops its BlockEntityInteract behaviour: the click on the placed frame
  // never reaches the construction and the board stage stays unpaid.
  [Fact]
  public void A_click_on_the_placed_frame_pays_the_board_stage() {
    TestWorld world = StandPlaced();
    var pos = new BlockPos(64, 64, 64);
    var (block, table) = PlaceTable(world, "n", pos);
    TestPlayer player = world.Player();
    player.Entity.WatchedAttributes.SetString("playerUID", "test");
    world.World.PlayerByUid("test").Returns(player.Player);
    player.Hotbar[0].Itemstack = new ItemStack(
      Registered(world, "game:plank-aged", "wood", "aged"),
      1
    );
    player.Hotbar[1].Itemstack = new ItemStack(
      Registered(world, "game:metalnailsandstrips-iron", "metal", "iron"),
      1
    );
    player.Entity.RightHandItemSlot.Returns(player.ActiveSlot);
    var rcc = (ExRightClickConstruction)
      ReflectionHelpers.GetField(
        table.GetBehavior<ExRightClickConstructable>()!,
        "rcc"
      )!;

    bool handled = block.OnBlockInteractStart(
      world.World,
      player.Player,
      new BlockSelection { Position = pos.Copy() }
    );

    Assert.True(handled);
    Assert.Equal(1, rcc.CurrentCompletedStage);
    Assert.True(player.Hotbar[0].Empty);
  }

  private static (
    TestWorld World,
    BlockDesignTable Block,
    BlockEntityDesignTable Table,
    TestPlayer Player,
    BlockPos Pos
  ) PlaceBoardPaid(string side = "n") {
    TestWorld world = StandPlaced();
    var pos = new BlockPos(64, 64, 64);
    var (block, table) = PlaceTable(world, side, pos);
    TestPlayer player = world.Player();
    player.Entity.WatchedAttributes.SetString("playerUID", "test");
    world.World.PlayerByUid("test").Returns(player.Player);
    player.Entity.RightHandItemSlot.Returns(player.ActiveSlot);
    player.Hotbar[0].Itemstack = new ItemStack(
      Registered(world, "game:plank-aged", "wood", "aged"),
      1
    );
    player.Hotbar[1].Itemstack = new ItemStack(
      Registered(world, "game:metalnailsandstrips-iron", "metal", "iron"),
      1
    );
    block.OnBlockInteractStart(
      world.World,
      player.Player,
      new BlockSelection { Position = pos.Copy() }
    );
    return (world, block, table, player, pos);
  }

  private static void HoldCandles(TestWorld world, TestPlayer player, int n) {
    player.Hotbar[0].Itemstack = new ItemStack(
      world.RegisterItem("game:candle"),
      n
    );
    player.Entity.RightHandItemSlot.Returns(player.Hotbar[0]);
  }

  private static BlockPos CandleCellOf(BlockDesignTable block, BlockPos pos) {
    Vec3i o = ExOrientation.RotateOffset(
      new Vec3i(1, 1, 0),
      block.StructureAngle
    );
    return pos.AddCopy(o.X, o.Y, o.Z);
  }

  private static string[] BuiltElements(BlockEntityDesignTable table) =>
    table.GetBehavior<ExRightClickConstructable>()!.shape.SelectiveElements
    ?? [];

  private static void ClickTable(
    TestWorld world,
    BlockDesignTable block,
    TestPlayer player,
    BlockPos pos
  ) =>
    block.OnBlockInteractStart(
      world.World,
      player.Player,
      new BlockSelection { Position = pos.Copy() }
    );

  private static object? SentError(TestPlayer player) =>
    Assert
      .Single(
        player.Player.ReceivedCalls(),
        c => c.GetMethodInfo().Name == nameof(IServerPlayer.SendIngameError)
      )
      .GetArguments()[0];

  // Fails when the table is still unbuilt after its board is paid (the candle stage required): the click then
  // pays a stage and the window never opens without candles.
  [Fact]
  public void A_table_built_after_two_stages_opens_its_window_without_candles() {
    var (world, block, table, player, pos) = PlaceBoardPaid();
    player.Hotbar[0].Itemstack = null;
    player.Entity.RightHandItemSlot.Returns(player.Hotbar[0]);
    int before = table.WindowToggles;

    ClickTable(world, block, player, pos);

    Assert.True(table.IsConstructed);
    Assert.False(table.CandlesFitted);
    Assert.Equal(before + 1, table.WindowToggles);
    Assert.DoesNotContain("Candles/*", BuiltElements(table));
  }

  // Fails when the fit stops taking three candles, or stops drawing them.
  [Fact]
  public void The_fit_takes_three_candles_and_draws_them() {
    var (world, block, table, player, pos) = PlaceBoardPaid("e");
    HoldCandles(world, player, 3);

    ClickTable(world, block, player, pos);

    Assert.True(table.CandlesFitted);
    Assert.True(player.Hotbar[0].Empty);
    Assert.Contains("Candles/*", BuiltElements(table));
  }

  // Fails when a stack of fewer than three candles pays or is refused without saying so.
  [Fact]
  public void A_stack_of_two_candles_is_refused_and_nothing_is_taken() {
    var (world, block, table, player, pos) = PlaceBoardPaid();
    HoldCandles(world, player, 2);
    player.Player.ClearReceivedCalls();

    ClickTable(world, block, player, pos);

    Assert.False(table.CandlesFitted);
    Assert.Equal(2, player.Hotbar[0].StackSize);
    Assert.Equal(BlockDesignTable.CandlesShortCode, SentError(player));
  }

  // Fails when the candle stage stops being optional: the built table says it is unfinished and asks for candles.
  [Fact]
  public void A_built_table_asks_for_no_candles() {
    var (_, _, table, player, _) = PlaceBoardPaid();
    TestLang.Init();
    var text = new System.Text.StringBuilder();

    table.GetBlockInfo(player.Player, text);

    Assert.DoesNotContain(
      ExlibLang.ConstructionInfoUnfinished,
      text.ToString()
    );
    Assert.DoesNotContain(ExlibLang.ConstructionInfoNext, text.ToString());
  }

  // Fails when a flame lights candles that are not fitted, or the light follows the lit flag alone.
  [Fact]
  public void Lighting_needs_fitted_candles() {
    var (world, block, table, player, pos) = PlaceBoardPaid();
    player.Hold(BlowInRig.LitTorch(world));
    BlockPos candles = CandleCellOf(block, pos);

    ((IFillerInteractionTarget)block).OnFillerInteractStart(
      world.World,
      player.Player,
      new BlockSelection { Position = pos.Copy() },
      candles
    );
    Assert.False(table.Lit);

    table.Lit = true;
    Assert.False(table.CandlesBurn);
    Assert.NotEqual(
      BlockDesignTable.LitHsv,
      block.GetLightHsv(world.World.BlockAccessor, pos)
    );
  }

  // Fails when a code of the fitting or its help line has no text in a shipped language.
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void The_candle_fitting_speaks_in_each_language(string lang) {
    var strings = JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "lang", $"{lang}.json")
      )
    );
    foreach (
      string key in new[]
      {
        $"game:ingameerror-{BlockDesignTable.CandlesShortCode}",
        "blockhelp-designtable-fitcandles",
      }
    )
      Assert.False(
        string.IsNullOrWhiteSpace((string?)strings[key]),
        $"{lang} {key}"
      );
  }

  #endregion

  #region Light

  // Fails when SetLit stops re-lighting the block, or re-lights on a state it already holds.
  [Fact]
  public void Lighting_the_candles_marks_the_block_dirty_once_per_change() {
    var (_, table, world) = Stand("n");
    world.Accessor.ClearReceivedCalls();

    table.SetLit(true);
    world.Accessor.Received(1).MarkBlockDirty(table.Pos);

    world.Accessor.ClearReceivedCalls();
    table.SetLit(true);
    world.Accessor.DidNotReceive().MarkBlockDirty(Arg.Any<BlockPos>());
  }

  // Replays the server's relight calls into the chunk illuminator as the client's relight thread runs them.
  private static void Replay(LightRig rig, IBlockAccessor accessor) {
    foreach (var call in accessor.ReceivedCalls()) {
      object?[] args = call.GetArguments();
      switch (call.GetMethodInfo().Name) {
        case nameof(IBlockAccessor.RemoveBlockLight):
          rig.Remove((byte[])args[0]!, (BlockPos)args[1]!);
          break;
        case nameof(IBlockAccessor.ExchangeBlock):
          rig.SameBlockExchange((BlockPos)args[1]!, (int)args[0]!);
          break;
      }
    }
    accessor.ClearReceivedCalls();
  }

  // Fails when lighting the candles leaves the room dark, or snuffing them leaves the light of the lit candles
  // behind (mutants: the Relight call out of SetLit; the old light left out of the removal).
  [Fact]
  public void Lit_candles_light_a_neighbour_cell_and_snuffed_candles_take_the_light_away() {
    var (block, table, world) = Stand("n");
    var blocks = new List<Block> { new() { BlockId = 0 } };
    while (blocks.Count < block.Id)
      blocks.Add(new Block { BlockId = blocks.Count });
    blocks.Add(block);
    var rig = new LightRig(world.Accessor, blocks);
    rig.SetBlock(table.Pos, block.Id);
    var beside = table.Pos.EastCopy();
    Assert.Equal(0, rig.Light(beside));
    world.Accessor.ClearReceivedCalls();

    table.SetLit(true);
    Replay(rig, world.Accessor);
    int lit = rig.Light(beside);

    table.SetLit(false);
    Replay(rig, world.Accessor);

    Assert.Equal(BlockCandleCounter.LitHsv[2] - 1, lit);
    Assert.Equal(0, rig.Light(beside));
  }

  // Fails when a candle state that reaches the client by a sync, as it does on a reload, leaves the client's light
  // as it was, or a sync of the state it holds relights (mutant: the Relight call out of FromTreeAttributes).
  [Fact]
  public void A_synced_candle_state_relights_the_client_cell_once() {
    var (_, source, world) = Stand("n");
    source.SetLit(true);
    var tree = new TreeAttribute();
    source.ToTreeAttributes(tree);
    var be = new BlockEntityDesignTable {
      Pos = new BlockPos(5, 1, 5),
      Block = source.Block,
    };
    be.Api = world.ClientApi;
    RccFake.Complete(be);
    IBlockAccessor client = world.ClientApi.World.BlockAccessor;
    client.ClearReceivedCalls();

    be.FromTreeAttributes(tree, world.ClientApi.World);
    client.Received(1).ExchangeBlock(source.Block.Id, be.Pos);

    client.ClearReceivedCalls();
    be.FromTreeAttributes(tree, world.ClientApi.World);
    client.DidNotReceive().ExchangeBlock(Arg.Any<int>(), Arg.Any<BlockPos>());
  }

  // Fails when a synced change of the candles leaves the client's block un-lit, or a sync of the
  // same state re-lights it.
  [Fact]
  public void A_synced_change_of_the_candles_marks_the_block_dirty_and_the_same_state_does_not() {
    var (_, source, world) = Stand("n");
    source.SetLit(true);
    var tree = new TreeAttribute();
    source.ToTreeAttributes(tree);
    var be = new BlockEntityDesignTable {
      Pos = new BlockPos(5, 1, 5),
      Block = source.Block,
    };
    be.Api = world.ClientApi;
    world.ClientApi.World.BlockAccessor.ClearReceivedCalls();

    be.FromTreeAttributes(tree, world.ClientApi.World);
    Assert.True(be.Lit);
    world.ClientApi.World.BlockAccessor.Received(1).MarkBlockDirty(be.Pos);

    world.ClientApi.World.BlockAccessor.ClearReceivedCalls();
    be.FromTreeAttributes(tree, world.ClientApi.World);
    world
      .ClientApi.World.BlockAccessor.DidNotReceive()
      .MarkBlockDirty(Arg.Any<BlockPos>());
  }

  // Fails when the base stores the lit state under another key, so a table saved before the base reads unlit.
  [Fact]
  public void A_lit_table_saved_before_the_base_still_burns() {
    var (_, source, world) = Stand("n");
    var tree = new TreeAttribute();
    tree.SetBool("dt_lit", true);
    var be = new BlockEntityDesignTable {
      Pos = new BlockPos(5, 1, 5),
      Block = source.Block,
    };
    be.Api = world.ClientApi;

    be.FromTreeAttributes(tree, world.ClientApi.World);

    Assert.True(be.Lit);
  }

  // Fails when the candle cell is looked up unrotated: a flame lights and an empty hand snuffs only on the cell
  // the base's offset turns to, at every side.
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void The_candles_are_tended_on_any_turned_table(string side) {
    var (world, block, table, player, pos) = Candled(side);
    BlockPos candles = CandleCellOf(block, pos);

    OfficeTableBlockTests.ClientClick(
      player,
      candles,
      BlowInRig.Firestarter(world),
      sneak: false
    );
    Assert.True(table.Lit);

    OfficeTableBlockTests.ClientClick(player, candles, null, sneak: false);
    Assert.False(table.Lit);
  }

  #endregion
}
