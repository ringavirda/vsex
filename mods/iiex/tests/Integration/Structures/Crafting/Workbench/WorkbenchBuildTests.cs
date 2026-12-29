using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Recipes.Grid.Crafting;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The workbench as built: its three stages and their bills, the frame recipe, the cell in front of
/// the face vice and the way every cell turns, the vice's boxes against its drawing, and the vice worked by
/// hand.</summary>
[Collection(LangCollection.Name)]
public class WorkbenchBuildTests {
  private static ExBlockDef Def() =>
    BlockWorkbench.Definitions("iiex").Single();

  internal static string ShapePath() =>
    MegablockFrames.ShapeFile("iiex:crafting/workbench");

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

  private static JToken ViceCell() =>
    (
      (JArray)DefinitionLayouts.Resolved(Def())["attributes"]!["fillerOffsets"]!
    ).Single(c => (int)c["x"]! == 0 && (int)c["z"]! == 1 && (int)c["y"]! == 0);

  private static JToken JawCell() =>
    (
      (JArray)DefinitionLayouts.Resolved(Def())["attributes"]!["fillerOffsets"]!
    ).Single(c => (int)c["y"]! == 1 && (int)c["z"]! == 0);

  private static JToken JawEndCell() =>
    (
      (JArray)DefinitionLayouts.Resolved(Def())["attributes"]!["fillerOffsets"]!
    ).Single(c => (int)c["y"]! == 1 && (int)c["z"]! == 1);

  #region Stages and recipe

  // Fails when a stage is added, dropped or reordered, or the frame stage starts taking a payment.
  [Fact]
  public void The_frame_stage_is_first_and_takes_nothing() {
    Assert.Equal(3, Stages().Count);
    Assert.Equal(new[] { "Frame" }, Added(Stages()[0]));
    Assert.Null(Stages()[0]["requireStacks"]);
  }

  // Fails when the top stage's plank count, code or stored wood changes, or its bolt count or code.
  [Fact]
  public void The_top_stage_pays_five_planks_and_one_bolt() {
    Assert.Equal(2, ((JArray)Stages()[1]["requireStacks"]!).Count);
    Assert.Equal("game:plank-*", (string)Required(1, 0)["code"]!);
    Assert.Equal(5, (int)Required(1, 0)["quantity"]!);
    Assert.Equal("wood", (string)Required(1, 0)["storeWildCard"]!);
    Assert.Equal("iiex:bolt", (string)Required(1, 1)["code"]!);
    Assert.Equal(1, (int)Required(1, 1)["quantity"]!);
    Assert.Equal(new[] { "Top" }, Added(Stages()[1]));
  }

  // Fails when the vice stage stops paying one leg vice, or pays another item.
  [Fact]
  public void The_vice_stage_pays_one_leg_vice() {
    Assert.Single((JArray)Stages()[2]["requireStacks"]!);
    Assert.Equal("iiex:legvice", (string)Required(2, 0)["code"]!);
    Assert.Equal(1, (int)Required(2, 0)["quantity"]!);
    Assert.Equal(new[] { "Vices" }, Added(Stages()[2]));
  }

  // Fails when a stage adds a group the shipped shape does not have, which would build nothing.
  [Fact]
  public void Every_stage_adds_a_group_the_shape_draws() {
    var groups = JObject.Parse(File.ReadAllText(ShapePath()))["elements"]!
      .Select(e => (string)e["name"]!)
      .ToList();

    Assert.All(Stages().SelectMany(Added), g => Assert.Contains(g, groups));
  }

  // Fails when the recipe's pattern, plank count or nail count changes, or it stops being the frame alone.
  [Fact]
  public void The_hand_grid_recipe_is_four_planks_and_one_nails() {
    JToken recipe = CraftingStationRecipeDefinitions
      .Definitions("iiex")
      .SelectMany(d => d.ToJson() is JArray a ? a : [d.ToJson()])
      .Single(r => (string?)r["name"] == "Workbench");
    JToken ingredients = recipe["ingredients"]!;

    Assert.Equal("PNP,P_P", (string)recipe["ingredientPattern"]!);
    Assert.Equal(
      "iiex:crafting-workbench-n",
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
    Assert.Equal(
      4,
      "PNP,P_P".Count(c => c == 'P') * (int)ingredients["P"]!["quantity"]!
    );
    Assert.Equal(1, "PNP,P_P".Count(c => c == 'N'));
  }

  // Fails when the vice's control stops waiting for the vice stage, or a control besides the piece's appears.
  [Fact]
  public void The_vice_control_is_built_with_the_vice_stage() {
    JArray controls = (JArray)
      DefinitionLayouts.Resolved(Def())["attributes"]!["controls"]!;

    Assert.Equal(
      ["vice:2", "piece:0"],
      controls.Select(c => $"{(string)c["id"]!}:{(int)c["stage"]!}")
    );
  }

  #endregion

  #region Cells and drawn volume

  // Fails when a drawn volume of 8 voxels or more lies in a cell the footprint does not declare.
  [Fact]
  public void Every_cell_the_drawing_fills_is_declared() {
    IEnumerable<(int, int, int)> declared =
    [
      (0, 0, 0),
      .. (
        (JArray)
          DefinitionLayouts.Resolved(Def())["attributes"]!["fillerOffsets"]!
      ).Select(c => ((int)c["x"]!, (int)c["y"]!, (int)c["z"]!)),
    ];

    List<string> unclaimed = DrawnFootprint.Unclaimed(
      ShapePath(),
      declared,
      "WorkBlank",
      "WorkShaped",
      "WorkParts",
      "WorkAssembled"
    );

    Assert.True(
      unclaimed.Count == 0,
      $"Cells with {DrawnFootprint.MinDrawnVolume} cubic voxels or more drawn and no declaration: {string.Join("; ", unclaimed)}"
    );
  }

  // Fails when a reserved cell is declared over air the drawing leaves empty.
  [Fact]
  public void Every_reserved_cell_holds_drawn_volume() {
    List<string> empty = DrawnFootprint.Underfilled(
      ShapePath(),
      (JArray)DefinitionLayouts.Resolved(Def())["attributes"]!["fillerOffsets"]!
    );

    Assert.True(
      empty.Count == 0,
      $"Reserved cells with under {DrawnFootprint.MinDrawnVolume} cubic voxels drawn: {string.Join("; ", empty)}"
    );
  }

  // Fails when a drawn cell is measured by sampling instead of the exact intersection: a 4.5 x 2 x 1.25 jaw,
  // one voxel deep in the cell, reads 7.5 and slips under the 8 voxel line.
  [Fact]
  public void A_drawn_volume_is_measured_exactly_against_its_cell() {
    string dir = Directory.CreateTempSubdirectory("drawnfootprint").FullName;
    try {
      string shape = Path.Combine(dir, "s.json");
      File.WriteAllText(
        shape,
        "{\"elements\": [{\"name\": \"Jaw\", \"from\": [0.5, 16, 15.75], \"to\": [5, 18, 17]}]}"
      );

      Assert.Equal(
        ["(0,1,1) holds 9"],
        DrawnFootprint.Unclaimed(shape, [(0, 0, 0)])
      );
      Assert.Empty(
        DrawnFootprint.Underfilled(
          shape,
          JArray.Parse("[{\"x\": 0, \"y\": 1, \"z\": 1}]")
        )
      );
    } finally {
      Directory.Delete(dir, true);
    }
  }

  private static float[] Sixteenths(JToken box) =>
    [
      .. new[] { "x1", "y1", "z1", "x2", "y2", "z2" }.Select(k =>
        MathF.Round((float)box[k]! * 16f, 2)
      ),
    ];

  private static void AssertBoxes(float[][] want, IEnumerable<JToken> got) =>
    Assert.Equal(want, got.Select(Sixteenths).ToArray());

  // Fails when the collision box of the vice cell leaves the pinned box, or stops waiting for the vice stage.
  [Fact]
  public void The_vice_cell_collides_as_the_vice_is_pinned() {
    JToken cell = ViceCell();

    AssertBoxes(
      [
        [0f, 1f, -2f, 6f, 19f, 6f],
      ],
      [cell["collisionBox"]!]
    );
    Assert.Equal(2, (int)cell["collisionBox"]!["stage"]!);
  }

  // Fails when a cell above the vice collides again, or the pinned box of the vice cell stops being the
  // only box that holds the jaws.
  [Fact]
  public void The_cells_above_the_vice_carry_no_boxes() {
    Assert.Empty((JArray)JawCell()["collisionBoxes"]!);
    Assert.Empty((JArray)JawEndCell()["collisionBoxes"]!);
    Assert.Null(JawCell()["controls"]);
    Assert.Null(JawEndCell()["controls"]);
  }

  // Fails when the vice's control box leaves the pinned box, loses its id or its stage, or a west cell
  // is claimed again.
  [Fact]
  public void The_vice_control_box_is_the_pinned_box() {
    JToken[] controls = [.. ViceCell()["controls"]!];

    Assert.Equal(["vice"], controls.Select(c => (string)c["id"]!));
    AssertBoxes(
      [
        [0f, 1f, -2f, 6f, 19f, 6f],
      ],
      controls.Select(c => c["box"]!)
    );
    Assert.Equal(2, (int)controls[0]["box"]!["stage"]!);
    Assert.DoesNotContain(
      (
        (JArray)
          DefinitionLayouts.Resolved(Def())["attributes"]!["fillerOffsets"]!
      ),
      c => (int)c["x"]! < 0
    );
  }

  #endregion

  #region Placed in a world

  internal static TestWorld StandPlaced() {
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
        Def(),
      }
    )
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        world.DefineBlock(def, variant);
    return world;
  }

  internal static (BlockWorkbench Block, BlockEntityWorkbench Bench) PlaceBench(
    TestWorld world,
    string side,
    BlockPos pos
  ) {
    var block = (BlockWorkbench)
      world.World.GetBlock(
        new AssetLocation($"iiex:crafting-workbench-{side}")
      );
    var player = world.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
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
    return (block, (BlockEntityWorkbench)world.GetBlockEntity(pos)!);
  }

  internal static Item Registered(
    TestWorld world,
    string code,
    string group,
    string variant
  ) {
    Item item = world.RegisterItem(code);
    item.VariantStrict[group] = variant;
    return item;
  }

  // Fails when the definition drops its BlockEntityInteract behaviour or the top stage's payment: the
  // click on the placed frame never reaches the construction and the top stays unpaid.
  [Fact]
  public void A_click_on_the_placed_frame_pays_the_top_stage() {
    TestWorld world = StandPlaced();
    var pos = new BlockPos(64, 64, 64);
    var (block, bench) = PlaceBench(world, "n", pos);
    TestPlayer player = world.Player();
    player.Entity.WatchedAttributes.SetString("playerUID", "test");
    world.World.PlayerByUid("test").Returns(player.Player);
    player.Hotbar[0].Itemstack = new ItemStack(
      Registered(world, "game:plank-aged", "wood", "aged"),
      5
    );
    player.Hotbar[1].Itemstack = new ItemStack(
      world.RegisterItem("iiex:bolt"),
      1
    );
    player.Entity.RightHandItemSlot.Returns(player.ActiveSlot);
    var rcc = (ExRightClickConstruction)
      ReflectionHelpers.GetField(
        bench.GetBehavior<ExRightClickConstructable>()!,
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
    Assert.True(player.Hotbar[1].Empty);
  }

  private static (
    TestWorld World,
    BlockWorkbench Block,
    BlockEntityWorkbench Bench,
    TestPlayer Player,
    BlockPos Pos
  ) PlaceTopPaid() {
    TestWorld world = StandPlaced();
    var pos = new BlockPos(64, 64, 64);
    var (_, bench) = PlaceBench(world, "n", pos);
    var block = (BlockWorkbench)world.World.BlockAccessor.GetBlock(pos);
    TestPlayer player = world.Player();
    player.Entity.WatchedAttributes.SetString("playerUID", "test");
    world.World.PlayerByUid("test").Returns(player.Player);
    player.Entity.RightHandItemSlot.Returns(player.ActiveSlot);
    player.Hotbar[0].Itemstack = new ItemStack(
      Registered(world, "game:plank-aged", "wood", "aged"),
      5
    );
    player.Hotbar[1].Itemstack = new ItemStack(
      world.RegisterItem("iiex:bolt"),
      1
    );
    block.OnBlockInteractStart(
      world.World,
      player.Player,
      new BlockSelection { Position = pos.Copy() }
    );
    return (world, block, bench, player, pos);
  }

  private static BlockPos[] ViceCellsOf(BlockWorkbench block, BlockPos pos) =>
    new[] { new Vec3i(0, 1, 0), new Vec3i(0, 1, 1), new Vec3i(0, 0, 1) }
      .Select(o => ExOrientation.RotateOffset(o, block.StructureAngle))
      .Select(o => pos.AddCopy(o.X, o.Y, o.Z))
      .ToArray();

  private static bool Fitted(TestWorld world, BlockPos cell) =>
    world.World.BlockAccessor.GetBlock(cell).Id
    == world.World.GetBlock(StructureFillers.FillerCode).Id;

  internal static void HoldVice(TestWorld world, TestPlayer player) {
    player.Hotbar[0].Itemstack = new ItemStack(
      world.RegisterItem("iiex:legvice"),
      1
    );
    player.Entity.RightHandItemSlot.Returns(player.Hotbar[0]);
  }

  internal static void ClickBench(
    TestWorld world,
    BlockWorkbench block,
    TestPlayer player,
    BlockPos pos
  ) =>
    block.OnBlockInteractStart(
      world.World,
      player.Player,
      new BlockSelection { Position = pos.Copy() }
    );

  // Fails when the built bench still requires the vice stage: the paid top leaves the bench unbuilt.
  [Fact]
  public void A_bench_with_its_top_paid_is_built_without_the_vice() {
    var (_, _, bench, _, _) = PlaceTopPaid();

    Assert.True(bench.IsConstructed);
    Assert.False(bench.ViceFitted);
  }

  // Fails when the vice stage stops being optional: the built bench says it is unfinished and its help
  // asks for the leg vice.
  [Fact]
  public void A_bench_with_its_top_paid_asks_for_no_vice() {
    var (world, block, bench, player, _) = PlaceTopPaid();

    string info = Info(bench, player);

    Assert.DoesNotContain(ExlibLang.ConstructionInfoUnfinished, info);
    Assert.DoesNotContain(ExlibLang.ConstructionInfoNext, info);
    Assert.Equal(
      new[] { "iiex:blockhelp-workbench-open" },
      Help(block, world, bench, null)
    );
  }

  // Fails when the vice stage stops being optional: the bare frame counts two stages to pay.
  [Fact]
  public void A_bare_frame_counts_the_top_as_its_only_stage() {
    TestWorld world = StandPlaced();
    var (_, bench) = PlaceBench(world, "n", new BlockPos(64, 64, 64));

    string info = Info(bench, world.Player());

    Assert.Contains(ExlibLang.ConstructionInfoUnfinished, info);
    Assert.Equal(
      new object[] { 0, 1 },
      Assert
        .Single(
          Lang.AvailableLanguages["en"]!.ReceivedCalls(),
          c =>
            c.GetMethodInfo().Name == "Get"
            && c.GetArguments()[0] as string
              == ExlibLang.ConstructionInfoUnfinished
        )
        .GetArguments()[1]
    );
  }

  private static string Info(BlockEntityWorkbench bench, TestPlayer player) {
    TestLang.Init();
    Lang.AvailableLanguages["en"]!.ClearReceivedCalls();
    var text = new StringBuilder();
    bench.GetBlockInfo(player.Player, text);
    return text.ToString();
  }

  // Fails when a held leg vice offers no fit line, or the line shows with another hand or on a fitted bench.
  [Fact]
  public void The_help_offers_the_vice_fit_only_to_a_held_vice_on_a_bare_bench() {
    var (world, block, bench, player, pos) = PlaceTopPaid();
    const string Fit = "iiex:blockhelp-workbench-fitvice";
    string[] Offered() {
      ReflectionHelpers.SetField(block, "api", world.Api);
      var sel = new BlockSelection { Position = pos.Copy() };
      player.Player.CurrentBlockSelection.Returns(sel);
      return
      [
        .. block
          .GetPlacedBlockInteractionHelp(world.World, sel, player.Player)
          .Select(wi => wi.ActionLangCode),
      ];
    }

    Assert.DoesNotContain(Fit, Offered());
    HoldVice(world, player);
    Assert.Contains(Fit, Offered());
    ClickBench(world, block, player, pos);
    HoldVice(world, player);
    Assert.True(bench.ViceFitted);
    Assert.DoesNotContain(Fit, Offered());
  }

  // Fails when the unfitted bench claims the vice's cells at placement, not at the fitting.
  [Fact]
  public void An_unfitted_bench_claims_no_vice_cell() {
    var (world, block, _, _, pos) = PlaceTopPaid();

    Assert.All(ViceCellsOf(block, pos), c => Assert.False(Fitted(world, c)));
  }

  // Fails when paying the leg vice on the built bench stops fitting it, or stops claiming its cells.
  [Fact]
  public void A_leg_vice_paid_on_the_built_bench_fits_it_and_claims_its_cells() {
    var (world, block, bench, player, pos) = PlaceTopPaid();
    HoldVice(world, player);

    ClickBench(world, block, player, pos);

    Assert.True(bench.ViceFitted);
    Assert.All(ViceCellsOf(block, pos), c => Assert.True(Fitted(world, c)));
    Assert.True(player.Hotbar[0].Empty);
  }

  // Fails when a fit claims a cell a block already stands in (the claim check off).
  [Fact]
  public void A_fit_is_refused_while_a_block_stands_in_a_vice_cell() {
    var (world, block, bench, player, pos) = PlaceTopPaid();
    BlockPos cell = ViceCellsOf(block, pos)[2];
    world.Place(
      cell,
      TestBlocks.Configure(new Block(), "game:rock-granite", 200)
    );
    HoldVice(world, player);

    ClickBench(world, block, player, pos);

    Assert.False(bench.ViceFitted);
    Assert.False(player.Hotbar[0].Empty);
    player
      .ServerPlayer!.Received()
      .SendIngameError(
        BlockWorkbench.ViceBlockedCode,
        Arg.Any<string>(),
        Arg.Any<object[]>()
      );
    Assert.Equal(
      "game:rock-granite",
      world.World.BlockAccessor.GetBlock(cell).Code.ToString()
    );
  }

  private static void ClaimCell(TestWorld world, BlockPos cell) =>
    world
      .World.Claims.TestAccess(
        Arg.Any<IPlayer>(),
        Arg.Is<BlockPos>(p => p.Equals(cell)),
        Arg.Any<EnumBlockAccessFlags>()
      )
      .Returns(EnumWorldAccessResponse.LandClaimed);

  // Fails when a fit lays a filler in another player's claim, takes the vice for it, or does not name the owner.
  [Fact]
  public void A_fit_is_refused_while_a_vice_cell_is_claimed() {
    var (world, block, bench, player, pos) = PlaceTopPaid();
    BlockPos cell = ViceCellsOf(block, pos)[2];
    ClaimCell(world, cell);
    HoldVice(world, player);

    ClickBench(world, block, player, pos);

    Assert.False(bench.ViceFitted);
    Assert.False(player.Hotbar[0].Empty);
    Assert.All(ViceCellsOf(block, pos), c => Assert.False(Fitted(world, c)));
    world
      .World.Claims.Received()
      .TryAccess(
        player.Player,
        Arg.Is<BlockPos>(p => p.Equals(cell)),
        EnumBlockAccessFlags.BuildOrBreak
      );
  }

  // Fails when a shift click with a block in hand works the built bench instead of passing to the placement.
  [Fact]
  public void A_shift_click_with_a_block_leaves_the_built_bench_to_the_placement() {
    var (world, block, _, player, pos) = PlaceTopPaid();
    player.Hold(
      new ItemStack(TestBlocks.Configure(new Block(), "game:rock-granite", 200))
    );
    player.Entity.Controls.ShiftKey = true;

    Assert.False(
      block.OnBlockInteractStart(
        world.World,
        player.Player,
        new BlockSelection { Position = pos.Copy() }
      )
    );
  }

  // Fails when a bench with its top paid and no vice fitted takes Ctrl+Shift as the outline gesture.
  [Fact]
  public void A_ctrl_shift_click_on_a_bench_without_a_vice_is_not_taken() {
    var (world, block, _, player, pos) = PlaceTopPaid();
    player.Hold(
      new ItemStack(TestBlocks.Configure(new Block(), "game:rock-granite", 200))
    );
    player.CtrlHeld = true;
    player.Entity.Controls.ShiftKey = true;

    Assert.False(
      block.OnBlockInteractStart(
        world.World,
        player.Player,
        new BlockSelection { Position = pos.Copy() }
      )
    );
  }

  // Fails when a bench still being built answers with its own verbs after the construction passed the click.
  [Fact]
  public void An_unbuilt_bench_answers_no_verb_of_its_own() {
    var (world, block, bench, player, pos) = PlaceTopPaid();
    RccFake.Plant(bench, 0, 3);

    Assert.False(
      block.OnBlockInteractStart(
        world.World,
        player.Player,
        new BlockSelection { Position = pos.Copy() }
      )
    );
  }

  // Fails when a fit claims the vice's cells over an entity standing in one.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_fit_is_refused_while_an_entity_stands_in_a_vice_cell(
    bool animal
  ) {
    var (world, block, bench, player, pos) = PlaceTopPaid();
    BlockPos cell = ViceCellsOf(block, pos)[2];
    Action leave = StandingEntity.In(world, cell, animal);
    HoldVice(world, player);
    const string Locale = "x-vicefit";
    var svc = Substitute.For<ITranslationService>();
    svc.Get(Arg.Any<string>(), Arg.Any<object[]>())
      .Returns(ci => Locale + "|" + ci.Arg<string>());
    svc.HasTranslation(Arg.Any<string>(), Arg.Any<bool>(), Arg.Any<bool>())
      .Returns(true);
    svc.HasTranslation(Arg.Any<string>(), Arg.Any<bool>()).Returns(true);
    Lang.AvailableLanguages[Locale] = svc;
    player.ServerPlayer!.LanguageCode.Returns(Locale);

    try {
      ClickBench(world, block, player, pos);
    } finally {
      Lang.AvailableLanguages.Remove(Locale);
    }

    Assert.False(bench.ViceFitted);
    Assert.Equal(1, player.Hotbar[0].StackSize);
    Assert.All(ViceCellsOf(block, pos), c => Assert.False(Fitted(world, c)));
    player
      .ServerPlayer!.Received()
      .SendIngameError(
        "entityintersecting",
        Locale + "|game:placefailure-entityintersecting",
        Arg.Any<object[]>()
      );

    leave();
    ClickBench(world, block, player, pos);

    Assert.True(bench.ViceFitted);
    Assert.All(ViceCellsOf(block, pos), c => Assert.True(Fitted(world, c)));
    Assert.True(player.Hotbar[0].Empty);
  }

  // Fails when the refusal sends a code a shipped language has no text for, or sends none.
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void A_refused_fit_says_why_in_each_language(string lang) {
    var (world, block, _, player, pos) = PlaceTopPaid();
    world.Place(
      ViceCellsOf(block, pos)[0],
      TestBlocks.Configure(new Block(), "game:rock-granite", 200)
    );
    HoldVice(world, player);
    player.Player.ClearReceivedCalls();

    ClickBench(world, block, player, pos);

    string code = (string)
      Assert
        .Single(
          player.Player.ReceivedCalls(),
          c => c.GetMethodInfo().Name == nameof(IServerPlayer.SendIngameError)
        )
        .GetArguments()[0]!;
    var strings = JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "lang", $"{lang}.json")
      )
    );
    Assert.False(
      string.IsNullOrWhiteSpace((string?)strings[$"game:ingameerror-{code}"]),
      $"{lang} {code}"
    );
  }

  // Fails when removing a fitted bench leaves the vice's fillers standing.
  [Fact]
  public void Removing_a_fitted_bench_clears_the_vice_cells() {
    var (world, block, _, player, pos) = PlaceTopPaid();
    HoldVice(world, player);
    ClickBench(world, block, player, pos);

    block.OnBlockRemoved(world.World, pos);

    Assert.All(
      ViceCellsOf(block, pos),
      c => Assert.False(Fitted(world, c), c.ToString() + " at " + pos)
    );
  }

  #endregion

  #region The vice by hand

  private static (
    BlockWorkbench Block,
    BlockEntityWorkbench Bench,
    TestWorld World
  ) Stand(bool constructed = true) {
    var world = new TestWorld();
    var block = TestBlocks.Configure(
      new BlockWorkbench(),
      "iiex:crafting-workbench-n",
      100,
      ("side", "n")
    );
    block.BlockEntityBehaviors =
    [
      new BlockEntityBehaviorType { Name = "ExRightClickConstructable" },
    ];
    var pos = new BlockPos(5, 1, 5);
    var bench = new BlockEntityWorkbench { Pos = pos, Block = block };
    bench.DisablePickRangeCheck();
    world.Place(pos, block, bench);
    world.Initialize(bench);
    if (constructed)
      RccFake.Complete(bench);
    return (block, bench, world);
  }

  private static bool ClickVice(
    BlockWorkbench block,
    TestWorld world,
    BlockEntityWorkbench bench,
    string? box = "vice"
  ) {
    TestPlayer player = world.Player();
    var sel = new BlockSelection {
      Position = bench.Pos.Copy(),
      SelectionBoxId = box,
    };
    BlockPos cell = bench.Pos.AddCopy(
      ExOrientation.RotateOffset(new Vec3i(0, 0, 1), block.StructureAngle)
    );
    return ((IFillerInteractionTarget)block).OnFillerInteractStart(
      world.World,
      player.Player,
      sel,
      cell
    );
  }

  // Fails when a click on the vice's box stops toggling the vice, or toggles it only one way.
  [Fact]
  public void The_vice_box_opens_and_shuts_the_vice() {
    var (block, bench, world) = Stand();

    Assert.True(ClickVice(block, world, bench));
    Assert.True(bench.ViceOpen);
    Assert.True(ClickVice(block, world, bench));
    Assert.False(bench.ViceOpen);
  }

  // Fails when the vice answers a click on the bench's body, which only the box may work.
  [Fact]
  public void A_click_beside_the_vice_box_leaves_the_vice() {
    var (block, bench, world) = Stand();

    ClickVice(block, world, bench, box: null);

    Assert.False(bench.ViceOpen);
  }

  private static string[] Help(
    BlockWorkbench block,
    TestWorld world,
    BlockEntityWorkbench bench,
    string? box
  ) {
    ReflectionHelpers.SetField(block, "api", world.Api);
    var sel = new BlockSelection {
      Position = bench.Pos.Copy(),
      SelectionBoxId = box,
    };
    var player = Substitute.For<IPlayer>();
    player.CurrentBlockSelection.Returns(sel);
    return
    [
      .. block
        .GetPlacedBlockInteractionHelp(world.World, sel, player)
        .Select(wi => wi.ActionLangCode),
    ];
  }

  // Fails when the vice's box offers the wrong verb for its state, or the body offers a vice verb.
  [Theory]
  [InlineData("vice", false, "iiex:blockhelp-vice-open")]
  [InlineData("vice", true, "iiex:blockhelp-vice-close")]
  [InlineData(null, false, "iiex:blockhelp-workbench-open")]
  [InlineData(null, true, "iiex:blockhelp-workbench-open")]
  public void The_help_names_the_verb_of_what_is_looked_at(
    string? box,
    bool open,
    string offered
  ) {
    var (block, bench, world) = Stand();
    bench.ViceOpen = open;
    string[] verbs =
    [
      "iiex:blockhelp-vice-open",
      "iiex:blockhelp-vice-close",
      "iiex:blockhelp-workbench-open",
    ];

    string[] help = Help(block, world, bench, box);

    Assert.Contains(offered, help);
    Assert.All(
      verbs.Where(v => v != offered),
      v => Assert.DoesNotContain(v, help)
    );
  }

  // Fails when the help of a frame whose click pays a stage names the vice or the window.
  [Fact]
  public void An_unbuilt_frame_offers_no_bench_verb() {
    var (block, bench, world) = Stand(constructed: false);

    string[] help = Help(block, world, bench, "vice");

    Assert.DoesNotContain("iiex:blockhelp-vice-open", help);
    Assert.DoesNotContain("iiex:blockhelp-workbench-open", help);
  }

  // Fails when a bench with unpaid stages lets its vice be worked.
  [Fact]
  public void An_unbuilt_frame_cannot_work_the_vice() {
    var (block, bench, world) = Stand(constructed: false);

    ClickVice(block, world, bench);

    Assert.False(bench.ViceOpen);
  }

  // Fails when the vice's open flag stops being saved, so a reload shuts an open vice.
  [Fact]
  public void The_vice_state_is_saved_under_the_clip_actions_key() {
    var (_, bench, _) = Stand();
    bench.ViceOpen = true;
    var tree = new TreeAttribute();

    bench.ToTreeAttributes(tree);

    Assert.True(tree.GetBool("viceOpen"));
    var loaded = new BlockEntityWorkbench {
      Pos = bench.Pos,
      Block = bench.Block,
    };
    loaded.FromTreeAttributes(tree, Stand().World.World);
    Assert.True(loaded.ViceOpen);
  }

  // Fails when reading a saved bench asks a stack for its Collectible, which a load has not resolved yet (mutant:
  // DrawKey keys a slot by Itemstack.Collectible.Code).
  [Fact]
  public void A_bench_with_items_loads_from_its_saved_bytes() {
    var (_, bench, _) = Stand();
    bench.Inventory[0].Itemstack = new ItemStack(
      new Item { Code = new AssetLocation("iiex:bolt"), ItemId = 7 },
      2
    );
    var tree = new TreeAttribute();
    bench.ToTreeAttributes(tree);
    int filled = Enumerable
      .Range(0, bench.Inventory.Count)
      .Count(i => !bench.Inventory[i].Empty);
    Assert.True(filled > 0);

    var loaded = new BlockEntityWorkbench {
      Pos = bench.Pos,
      Block = bench.Block,
    };
    loaded.FromTreeAttributes(
      TreeAttribute.CreateFromBytes(tree.ToBytes()),
      Stand().World.World
    );

    Assert.Equal(
      filled,
      Enumerable
        .Range(0, loaded.Inventory.Count)
        .Count(i => !loaded.Inventory[i].Empty)
    );
  }

  // Fails when the Craft button crafts on a bench whose stages are unpaid, or stops crafting on a built one.
  [Theory]
  [InlineData(true, 0, 1)]
  [InlineData(false, 1, 0)]
  public void The_craft_packet_works_only_on_a_built_bench(
    bool constructed,
    int gridLeft,
    int made
  ) {
    var (_, bench, world) = Stand(constructed);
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
      ResolvedIngredients =
      [
        new CraftingRecipeIngredient
        {
          Type = EnumItemClass.Item,
          Code = stick.Code,
          Quantity = 1,
          ResolvedItemStack = new ItemStack(stick),
        },
      ],
    };
    world.World.GridRecipes.Returns([recipe]);
    bench.GridSlotArray[0].Itemstack = new ItemStack(stick);
    TestPlayer holder = world.Player();
    IPlayer player = holder.Player;
    world
      .World.Claims.TryAccess(
        player,
        Arg.Any<BlockPos>(),
        Arg.Any<EnumBlockAccessFlags>()
      )
      .Returns(true);

    bench.OnReceivedClientPacket(
      player,
      BlockEntityWorkbench.PacketIdCraft,
      null!
    );

    Assert.Equal(gridLeft, bench.GridSlotArray[0].StackSize);
    Assert.Equal(
      made,
      holder.Hotbar.Where(s => !s.Empty).Sum(s => s.StackSize)
    );
    Assert.True(bench.OutputSlotArray.All(s => s.Empty));
  }

  // Fails when the open clip loses its Hold ending, which regenerating the shape from the drawing rewrites to
  // Repeat, or the shape keeps a clip the vice no longer uses.
  [Fact]
  public void The_shipped_shape_holds_its_open_clip_alone() {
    JArray animations = (JArray)
      JObject.Parse(File.ReadAllText(ShapePath()))["animations"]!;

    JToken open = Assert.Single(animations);
    Assert.Equal("open", (string)open["code"]!);
    Assert.Equal("Hold", (string)open["onAnimationEnd"]!);
  }

  // Fails when the vice's action stops being the open clip scrubbed over the jaw angle: another state key, a
  // range other than one frame below shut to the clip's last angle, or a clip action left for the close clip.
  [Fact]
  public void The_open_clip_follows_the_jaw_angle() {
    JArray actions = (JArray)
      DefinitionLayouts.Resolved(Def())["attributes"]!["clipActions"]!;

    JToken open = Assert.Single(actions);
    Assert.Equal("open", (string)open["clip"]!);
    Assert.Equal("viceJaw", (string)open["state"]!);
    Assert.Equal("frame", (string)open["pose"]!);
    Assert.Equal(-BenchDrawing.ViceFrameAngle, (float)open["range"]![0]!, 3);
    Assert.Equal(BenchDrawing.ViceMaxAngle, (float)open["range"]![1]!, 3);
  }

  // Fails when the clip's frames and angles stop matching the constants the jaw is posed from: the leg turns the
  // open angle at frame 33, rests shut at frames 0 and 1 and the clip's last angle at its last frame.
  [Fact]
  public void The_open_clip_turns_the_leg_to_the_angle_its_frames_name() {
    JToken open = Assert.Single(
      (JArray)JObject.Parse(File.ReadAllText(ShapePath()))["animations"]!
    );
    JToken[] keys = [.. open["keyframes"]!];

    float AngleAt(int frame) =>
      (float)
        keys.Single(k => (int)k["frame"]! == frame)["elements"]![
          "ViceLegMoving"
        ]!["rotationX"]!;

    Assert.Equal(BenchDrawing.ViceClipFrames, (int)open["quantityframes"]!);
    Assert.Equal(0f, AngleAt(0));
    Assert.Equal(0f, AngleAt(1));
    Assert.Equal(BenchDrawing.ViceOpenAngle, AngleAt(33), 2);
    Assert.Equal(
      BenchDrawing.ViceMaxAngle,
      AngleAt(BenchDrawing.ViceClipFrames - 1),
      2
    );
  }

  internal static float[] Vec(JToken? point) =>
    [.. ((JArray)point!).Select(v => (float)v)];

  // The element of that name with its from, in the shape's absolute frame; a child's offset is its parent's.
  internal static (JObject? Element, float[] From, float[] Size) Find(
    JArray elements,
    string name,
    float[] origin
  ) {
    foreach (JObject element in elements.Cast<JObject>()) {
      float[] from = Vec(element["from"]);
      float[] to = Vec(element["to"]);
      float[] at =
      [
        origin[0] + from[0],
        origin[1] + from[1],
        origin[2] + from[2],
      ];
      if ((string)element["name"]! == name)
        return (
          element,
          at,
          [to[0] - from[0], to[1] - from[1], to[2] - from[2]]
        );
      if (
        element["children"] is JArray children
        && Find(children, name, at) is { Element: not null } found
      )
        return found;
    }
    return (null, origin, origin);
  }

  /// <summary>The gap between the vice's jaw faces at the faces' mid height, in voxels, with the moving leg turned
  /// by an angle: read from the shipped shape, the fixed face's front against the moving face's back.</summary>
  internal static float JawGap(float degrees) {
    var elements = (JArray)
      JObject.Parse(File.ReadAllText(ShapePath()))["elements"]!;
    float[] none = [0f, 0f, 0f];
    JObject leg = Find(elements, "ViceLegMoving", none).Element!;
    (_, float[] movingFrom, float[] movingSize) = Find(
      elements,
      "ViceFaceMoving",
      none
    );
    (_, float[] fixedFrom, float[] fixedSize) = Find(
      elements,
      "ViceFaceFixed",
      none
    );
    float[] pivot = Vec(leg["rotationOrigin"]);
    float frontZ = fixedFrom[2] + fixedSize[2];
    float midY = fixedFrom[1] + (fixedSize[1] / 2f);

    float s = MathF.Sin(degrees * MathF.PI / 180f);
    float c = MathF.Cos(degrees * MathF.PI / 180f);
    (float Y, float Z) Turn(float y, float z) =>
      (
        pivot[1] + ((y - pivot[1]) * c) - ((z - pivot[2]) * s),
        pivot[2] + ((y - pivot[1]) * s) + ((z - pivot[2]) * c)
      );
    (float y0, float z0) = Turn(movingFrom[1], movingFrom[2]);
    (float y1, float z1) = Turn(movingFrom[1] + movingSize[1], movingFrom[2]);
    return z0 + ((midY - y0) / (y1 - y0) * (z1 - z0)) - frontZ;
  }

  // Fails when the gap the jaw angle gives is not the thickness asked for, which poses the leg off its faces.
  [Theory]
  [InlineData(0.5f)]
  [InlineData(1f)]
  [InlineData(3.5f)]
  [InlineData(4.24f)]
  [InlineData(5f)]
  public void The_jaw_angle_brings_the_faces_to_the_thickness(float thickness) {
    float gap = JawGap(BenchDrawing.JawAngle(thickness));

    Assert.Equal(thickness, gap, 0.05f);
  }

  // Fails when the shut vice leaves a gap between its faces, or the hand-open angle stops being the open clip's
  // own (16 degrees).
  [Fact]
  public void The_faces_touch_shut_and_part_at_the_open_angle() {
    Assert.Equal(0f, JawGap(0f), 0.01f);
    Assert.Equal(0f, BenchDrawing.JawAngle(0f), 3);
    Assert.True(JawGap(BenchDrawing.ViceOpenAngle) > 4f);
  }

  #endregion
}
