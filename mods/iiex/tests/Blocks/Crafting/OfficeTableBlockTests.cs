using System.Collections.Generic;
using System.Linq;
using ExpandedLib;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures;
using IronIndustryExpanded.Structures.Crafting.DesignTable;
using IronIndustryExpanded.Structures.Crafting.Ledger;
using IronIndustryExpanded.Structures.Crafting.OfficeTable;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The bare table as built: the top it is paid, the cells it claims, its candles, the clicks it leaves
/// to the held item and what a break gives back from it and from the tables finished on it.</summary>
[Collection("RccSettings")]
public class OfficeTableBlockTests {
  private static ExBlockDef Def() =>
    BlockOfficeTable.Definitions("iiex").Single();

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
        BlockDesignTable.Definitions("iiex").Single(),
        BlockLedger.Definitions("iiex").Single(),
      }
    )
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        world.DefineBlock(def, variant);
    return world;
  }

  internal static Block Place(TestWorld world, string code, BlockPos pos) {
    Block block = world.World.GetBlock(new AssetLocation($"iiex:{code}-n"));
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
    return world.GetBlock(pos);
  }

  internal static TestPlayer PlayerOf(TestWorld world) {
    TestPlayer player = world.Player();
    player.Entity.WatchedAttributes.SetString("playerUID", "test");
    world.World.PlayerByUid("test").Returns(player.Player);
    player.Entity.RightHandItemSlot.Returns(player.Hotbar[0]);
    return player;
  }

  internal static ItemStack Stack(TestWorld world, string code, int count) =>
    new(world.RegisterItem(code), count);

  internal static (
    TestWorld World,
    BlockOfficeTable Block,
    BlockEntityOfficeTable Table,
    TestPlayer Player,
    BlockPos Pos
  ) Bare() {
    TestWorld world = StandPlaced();
    var pos = new BlockPos(64, 64, 64);
    var block = (BlockOfficeTable)Place(world, "crafting-officetable", pos);
    var table = (BlockEntityOfficeTable)world.GetBlockEntity(pos)!;
    return (world, block, table, PlayerOf(world), pos);
  }

  internal static bool Click(
    TestWorld world,
    TestPlayer player,
    BlockPos cell
  ) =>
    world
      .GetBlock(cell)
      .OnBlockInteractStart(
        world.World,
        player.Player,
        new BlockSelection { Position = cell.Copy() }
      );

  /// <summary>A right click on <paramref name="cell"/>'s top face in the client's order, with
  /// <paramref name="held"/> in hand, held for one step.</summary>
  internal static void ClientClick(
    TestPlayer player,
    BlockPos cell,
    ItemStack? held,
    bool sneak
  ) {
    player.Hold(held);
    player.Entity.RightHandItemSlot.Returns(player.ActiveSlot);
    player.Click(
      new BlockSelection {
        Position = cell.Copy(),
        Face = BlockFacing.UP,
        HitPosition = new Vec3d(0.5, 1, 0.5),
      },
      sneak,
      ctrl: false,
      sprint: false,
      seconds: TestPlayer.InteractStepSeconds,
      slices: null
    );
  }

  internal static void PayTop(TestWorld world, TestPlayer player, BlockPos pos) {
    player.Hotbar[0].Itemstack = new ItemStack(
      WorkbenchBuildTests.Registered(world, "game:plank-oak", "wood", "oak"),
      4
    );
    player.Hotbar[1].Itemstack = new ItemStack(
      WorkbenchBuildTests.Registered(
        world,
        "game:metalnailsandstrips-iron",
        "metal",
        "iron"
      )
    );
    Click(world, player, pos);
    player.Hotbar[0].Itemstack = null;
  }

  internal static void FitCandles(
    TestWorld world,
    TestPlayer player,
    BlockPos pos
  ) {
    player.Hotbar[0].Itemstack = Stack(world, "game:candle", 3);
    Click(world, player, pos);
    player.Hotbar[0].Itemstack = null;
  }

  internal static BlockPos Cell(Block block, BlockPos pos, int x, int y) {
    Vec3i o = ExOrientation.RotateOffset(
      new Vec3i(x, y, 0),
      ((BlockCandleCounter)block).StructureAngle
    );
    return pos.AddCopy(o.X, o.Y, o.Z);
  }

  internal static ExRightClickConstructable Building(BlockEntity be) =>
    be.GetBehavior<ExRightClickConstructable>()!;

  internal static (string Code, int Count)[] Broken(
    TestWorld world,
    TestPlayer player,
    BlockPos pos,
    float ratio = 1f
  ) {
    ExRccSettings.ResetForWorld();
    ExRccSettings.ReplaceBrokenDropsRatio("iiex", () => ratio);
    ExRccSettings.RegisterBrokenDropsLost("iiex", IiexBreakReturns.Lost);
    world.Drops.Clear();
    world.World.BlockAccessor.BreakBlock(pos, player.Player);
    ExRccSettings.ResetForWorld();
    return
    [
      .. world
        .Drops.Select(d => (d.Collectible.Code.ToString(), d.StackSize))
        .OrderBy(d => d.Item1),
    ];
  }

  // Fails when the top's planks or nails change in count or code, its wood is stored under another key, or the
  // stage is renamed.
  [Fact]
  public void The_top_is_four_planks_and_one_nails() {
    JToken stage = Def().ToJson()["entityBehaviors"]!.Single(b =>
      (string?)b["name"] == "ExRightClickConstructable"
    )["properties"]!["stages"]![1]!;

    Assert.Equal("top", (string)stage["name"]!);
    Assert.Null(stage["optional"]);
    Assert.Equal(
      [("game:plank-*", 4, "topwood"), ("metalnailsandstrips-*", 1, "metal")],
      stage["requireStacks"]!.Select(i =>
        (
          (string)i["code"]!,
          (int)i["quantity"]!,
          (string?)i["storeAs"] ?? (string)i["storeWildCard"]!
        )
      )
    );
  }

  // Fails when the cost profiles have no entry for the bare table's stages (mutant: the officetable-rcc row
  // removed).
  [Fact]
  public void The_bare_tables_stages_have_a_recipe_cost_entry() {
    var entry = IiexRecipeConfig.DefaultCatalogue()["officetable-rcc"];

    Assert.Equal(
      ("rcc", "iiex:crafting-officetable-*"),
      (entry.Type, entry.Match)
    );
  }

  // Fails when the footprint claims the cell over the left half or leaves out one of the other three (mutant:
  // the cell (0, 1, 0) added to the layout file).
  [Fact]
  public void The_table_claims_three_cells() {
    var (world, block, _, _, pos) = Bare();

    Assert.NotEqual(0, world.GetBlock(Cell(block, pos, 1, 0)).Id);
    Assert.NotEqual(0, world.GetBlock(Cell(block, pos, 1, 1)).Id);
    Assert.Equal(0, world.GetBlock(Cell(block, pos, 0, 1)).Id);
  }

  // Fails when a cell of a placed table stands on other boxes than its layout file gives it, or on those of the
  // unturned drawing (mutant: the boxes of a cell read without the structure angle).
  [Theory]
  [InlineData("crafting-officetable", "n")]
  [InlineData("crafting-officetable", "e")]
  [InlineData("crafting-officetable", "s")]
  [InlineData("crafting-officetable", "w")]
  [InlineData("crafting-ledger", "n")]
  [InlineData("crafting-ledger", "e")]
  [InlineData("crafting-ledger", "s")]
  [InlineData("crafting-ledger", "w")]
  [InlineData("crafting-designtable", "n")]
  [InlineData("crafting-designtable", "e")]
  [InlineData("crafting-designtable", "s")]
  [InlineData("crafting-designtable", "w")]
  public void Each_cell_stands_on_its_layout_boxes_as_the_mesh_is_turned(
    string code,
    string side
  ) {
    TestWorld world = StandPlaced();
    var pos = new BlockPos(64, 64, 64);
    var block = (BlockCandleCounter)
      world.World.GetBlock(new AssetLocation($"iiex:{code}-{side}"));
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
    LayoutAsset layout = BlockLayouts.Of(block)!;

    foreach ((var at, CellBoxes boxes) in layout.ToCellBoxes()) {
      Vec3i off = ExOrientation.RotateOffset(
        new Vec3i(at.X, at.Y, at.Z),
        block.StructureAngle
      );
      BlockPos cell = pos.AddCopy(off.X, off.Y, off.Z);

      Assert.Equal(
        Corners(
          ExOrientation.RotateBoxes(
            boxes.At(0).Collision,
            (int)block.Shape.rotateY
          )
        ),
        Corners(world.GetBlock(cell).GetCollisionBoxes(world.Accessor, cell))
      );
    }
  }

  private static IEnumerable<string> Corners(Cuboidf[]? boxes) =>
    (boxes ?? []).Select(b =>
      $"{b.MinX:0.####} {b.MinY:0.####} {b.MinZ:0.####} {b.MaxX:0.####} {b.MaxY:0.####} {b.MaxZ:0.####}"
    );

  // Fails when candles go on the legs, or the paid top does not build the table so that they cannot be lit
  // (mutant: Paid returns false).
  [Fact]
  public void Candles_wait_for_the_top_and_light_after_it() {
    var (world, block, table, player, pos) = Bare();
    FitCandles(world, player, pos);
    Assert.False(table.CandlesFitted);
    Assert.False(table.IsConstructed);

    PayTop(world, player, pos);
    Assert.True(table.IsConstructed);
    FitCandles(world, player, pos);
    Assert.True(table.CandlesFitted);

    ClientClick(
      player,
      Cell(block, pos, 1, 1),
      BlowInRig.LitTorch(world),
      false
    );

    Assert.True(table.CandlesBurn);
    Assert.Equal(
      BlockOfficeTable.LitHsv,
      block.GetLightHsv(world.World.BlockAccessor, pos)
    );
  }

  // Fails when the game starts the lighting press again (mutant: ControlPress.Take dropped from LightCandles).
  [Fact]
  public void The_press_that_lights_the_candles_is_started_once() {
    var (world, block, table, player, pos) = Bare();
    PayTop(world, player, pos);
    FitCandles(world, player, pos);
    player.Hold(BlowInRig.LitTorch(world));
    player.Entity.RightHandItemSlot.Returns(player.ActiveSlot);

    int starts = player.HoldButton(
      new BlockSelection {
        Position = Cell(block, pos, 1, 1),
        Face = BlockFacing.UP,
        HitPosition = new Vec3d(0.5, 1, 0.5),
      },
      1.5f
    );

    Assert.True(table.CandlesBurn);
    Assert.Equal(1, starts);
  }

  // Fails when the bare table keeps a click its candles do not take (mutant: the null OpenHelpCode check taken
  // out of Click).
  [Fact]
  public void A_click_on_the_bare_table_is_left_to_the_held_item() {
    var (world, _, table, player, pos) = Bare();
    PayTop(world, player, pos);

    Assert.False(Click(world, player, pos));
    Assert.Equal(0, table.WindowToggles);
  }

  // Fails when the bare table names a window in its help (mutant: OpenHelpCode returns the drawing table's).
  [Fact]
  public void The_help_offers_no_window() {
    var (world, block, _, player, pos) = Bare();
    PayTop(world, player, pos);

    string?[] lines =
    [
      .. block
        .GetPlacedBlockInteractionHelp(
          world.World,
          new BlockSelection { Position = pos.Copy() },
          player.Player
        )
        .Select(i => i.ActionLangCode),
    ];

    Assert.DoesNotContain(
      lines,
      line => line == null || line.EndsWith("-open")
    );
  }

  // Fails when a broken table loses itself or what was paid on it (mutant: GetDrops returns nothing).
  [Fact]
  public void A_broken_table_gives_itself_and_what_was_paid() {
    var (world, _, _, player, pos) = Bare();
    PayTop(world, player, pos);
    FitCandles(world, player, pos);

    Assert.Equal(
      [
        ("game:candle", 3),
        ("game:metalnailsandstrips-iron", 1),
        ("game:plank-oak", 4),
        ("iiex:crafting-officetable-n", 1),
      ],
      Broken(world, player, pos)
    );
  }

  // Fails when a broken drawing table or ledger gives its own frame instead of the bare one and the top (mutant:
  // the GetDrops override removed).
  [Theory]
  [InlineData("crafting-designtable")]
  [InlineData("crafting-ledger")]
  public void A_broken_finished_frame_gives_the_bare_table(string code) {
    TestWorld world = StandPlaced();
    WorkbenchBuildTests.Registered(world, "game:plank-oak", "wood", "oak");
    WorkbenchBuildTests.Registered(
      world,
      "game:metalnailsandstrips-iron",
      "metal",
      "iron"
    );
    var pos = new BlockPos(64, 64, 64);
    Place(world, code, pos);
    Assert.Empty(
      Building(world.GetBlockEntity(pos)!)
        .shape.SelectiveElements.Intersect(["Board/*", "Book/*"])
    );

    Assert.Equal(
      [
        ("game:metalnailsandstrips-iron", 1),
        ("game:plank-oak", 4),
        ("iiex:crafting-officetable-n", 1),
      ],
      Broken(world, PlayerOf(world), pos)
    );
  }

  // Fails when the candles stop splitting into body and wicks on the bare table.
  [Theory]
  [InlineData(true, "Candles/WicksLit/*", "Candles/WicksUnlit/*")]
  [InlineData(false, "Candles/WicksUnlit/*", "Candles/WicksLit/*")]
  public void The_candles_draw_the_wicks_of_their_state(
    bool lit,
    string shown,
    string hidden
  ) {
    string[] drawn = BlockEntityOfficeTable.Compose(
      ["Frame/*", "Top/*", "Candles/*"],
      lit
    );

    Assert.Contains(shown, drawn);
    Assert.DoesNotContain(hidden, drawn);
    Assert.Contains("Candles/Cube16/*", drawn);
    Assert.DoesNotContain("Candles/*", drawn);
  }
}
