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
using IronIndustryExpanded.BlockStructures.Crafting.BlockEntities;
using IronIndustryExpanded.BlockStructures.Crafting.Blocks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The order ledger as built: its three stages, the cells it claims, the way its candles, book and
/// charcoal are drawn, its two slots and what a break gives back.</summary>
[Collection("RccSettings")]
public class LedgerBlockTests {
  private static ExBlockDef Def() => BlockLedger.Definitions("iiex").Single();

  private static JArray Stages() =>
    (JArray)
      DefinitionLayouts.Resolved(Def())["entityBehaviors"]!.Single(b =>
        (string?)b["name"] == "ExRightClickConstructable"
      )["properties"]!["stages"]!;

  private static string[] Added(JToken stage) =>
    stage["addElements"]!.Select(e => (string)e!).ToArray();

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
    // What the top of an old table breaks into.
    world.RegisterItem("game:plank-oak");
    world.RegisterItem("game:metalnailsandstrips-iron");
    return world;
  }

  private static (BlockLedger Block, BlockEntityLedger Ledger) Place(
    TestWorld world,
    string side,
    BlockPos pos
  ) {
    var block = (BlockLedger)
      world.World.GetBlock(new AssetLocation($"iiex:crafting-ledger-{side}"));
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
    return (
      (BlockLedger)world.GetBlock(pos),
      (BlockEntityLedger)world.GetBlockEntity(pos)!
    );
  }

  private static TestPlayer PlayerOf(TestWorld world) {
    TestPlayer player = world.Player();
    player.Entity.WatchedAttributes.SetString("playerUID", "test");
    world.World.PlayerByUid("test").Returns(player.Player);
    player.Entity.RightHandItemSlot.Returns(player.ActiveSlot);
    return player;
  }

  private static void Hold(TestPlayer player, ItemStack? stack) {
    player.Hotbar[0].Itemstack = stack;
    player.Entity.RightHandItemSlot.Returns(player.Hotbar[0]);
  }

  private static ItemStack Book(TestWorld world, int n = 1) =>
    new(world.RegisterItem("game:book-normal-brown"), n);

  private static string[] BuiltElements(BlockEntityLedger ledger) =>
    ledger.GetBehavior<ExRightClickConstructable>()!.shape.SelectiveElements
    ?? [];

  private static bool Click(
    TestWorld world,
    TestPlayer player,
    BlockPos principal,
    BlockPos clicked
  ) =>
    world
      .GetBlock(clicked)
      .OnBlockInteractStart(
        world.World,
        player.Player,
        new BlockSelection { Position = clicked.Copy() }
      );

  private static BlockPos Cell(BlockLedger block, BlockPos pos, Vec3i offset) {
    Vec3i o = ExOrientation.RotateOffset(offset, block.StructureAngle);
    return pos.AddCopy(o.X, o.Y, o.Z);
  }

  private static (
    TestWorld World,
    BlockLedger Block,
    BlockEntityLedger Ledger,
    TestPlayer Player,
    BlockPos Pos
  ) PlaceBuilt(string side = "n") {
    TestWorld world = StandPlaced();
    var pos = new BlockPos(64, 64, 64);
    var (block, ledger) = Place(world, side, pos);
    TestPlayer player = PlayerOf(world);
    Hold(player, Book(world));
    Click(world, player, pos, pos);
    Hold(player, null);
    return (world, block, ledger, player, pos);
  }

  #region Stages

  // Fails when a stage is added, dropped or reordered, or the frame stage takes anything.
  [Fact]
  public void The_frame_stage_is_first_and_takes_nothing() {
    Assert.Equal(3, Stages().Count);
    Assert.Equal(new[] { "Frame", "Top" }, Added(Stages()[0]));
    Assert.Null(Stages()[0]["requireStacks"]);
  }

  // Fails when the book stage's code or count changes, or it pays anything else the drawing does not show.
  [Fact]
  public void The_book_stage_pays_one_book_of_any_colour() {
    JToken stage = Stages()[1];

    Assert.Single((JArray)stage["requireStacks"]!);
    Assert.Equal(
      ExpandedLib.Definitions.ConstructionStage.AnyOfCode(BlockLedger.BookCode),
      (string)stage["requireStacks"]![0]!["code"]!
    );
    Assert.Equal("book", (string)stage["requireStacks"]![0]!["storeAs"]!);
    Assert.Equal(1, (int)stage["requireStacks"]![0]!["quantity"]!);
    Assert.Equal(new[] { "Book" }, Added(stage));
    Assert.Null(stage["optional"]);
  }

  // Fails when the candle stage's count changes or it stops being the optional last stage.
  [Fact]
  public void The_candle_stage_is_an_optional_fitting_of_three_candles() {
    JToken stage = Stages()[2];

    Assert.True((bool)stage["optional"]!);
    Assert.Equal("game:candle", (string)stage["requireStacks"]![0]!["code"]!);
    Assert.Equal(3, (int)stage["requireStacks"]![0]!["quantity"]!);
    Assert.Equal(new[] { "Candles" }, Added(stage));
  }

  // Fails when the built stage moves: the frame alone then opens, or the paid book does not.
  [Fact]
  public void The_frame_alone_opens_nothing_and_a_click_with_a_book_pays_it() {
    TestWorld world = StandPlaced();
    var pos = new BlockPos(64, 64, 64);
    var (_, ledger) = Place(world, "n", pos);
    TestPlayer player = PlayerOf(world);
    Hold(player, null);

    Click(world, player, pos, pos);
    Assert.False(ledger.IsConstructed);
    Assert.Equal(0, ledger.WindowToggles);

    Hold(player, Book(world));
    Click(world, player, pos, pos);
    Assert.True(ledger.IsConstructed);
    Assert.True(player.Hotbar[0].Empty);
    Assert.Contains("Book/*", BuiltElements(ledger));
  }

  // Fails when a placed ledger stops drawing its top with its legs (mutant: "Top" left out of the first stage).
  [Fact]
  public void A_placed_ledger_draws_the_legs_and_the_top() {
    TestWorld world = StandPlaced();
    var (_, ledger) = Place(world, "n", new BlockPos(64, 64, 64));

    Assert.Equal(["Frame/*", "Top/*"], BuiltElements(ledger));
  }

  #endregion

  #region Cells

  // Fails when the footprint claims the cell above the book or leaves out the cell above the candles.
  [Fact]
  public void The_footprint_claims_the_book_cell_and_the_cell_above_the_candles() {
    var cells = (
      (JArray)DefinitionLayouts.Resolved(Def())["attributes"]!["fillerOffsets"]!
    )
      .Select(o => ((int)o["x"]!, (int)o["y"]!, (int)o["z"]!))
      .ToHashSet();

    Assert.Equal([(1, 0, 0), (1, 1, 0)], cells);
  }

  // Fails when a claimed cell stops forwarding a click to the ledger, in any facing.
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void A_click_on_each_claimed_cell_pays_the_book(string side) {
    foreach (var offset in new[] { (0, 0), (1, 0), (1, 1) }) {
      TestWorld world = StandPlaced();
      var pos = new BlockPos(64, 64, 64);
      var (block, ledger) = Place(world, side, pos);
      TestPlayer player = PlayerOf(world);
      Hold(player, Book(world));

      BlockPos clicked = Cell(
        block,
        pos,
        new Vec3i(offset.Item1, offset.Item2, 0)
      );
      Assert.NotEqual(0, world.GetBlock(clicked).Id);
      Click(world, player, pos, clicked);

      Assert.True(ledger.IsConstructed, $"{side} cell {offset}");
    }
  }

  // Fails when the candle cell is looked up unrotated: a flame lights and an empty hand snuffs only on the cell the
  // base's offset turns to, at every side.
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void The_candles_are_tended_on_a_turned_ledger(string side) {
    var (world, block, ledger, player, pos) = PlaceBuilt(side);
    Hold(player, new ItemStack(world.RegisterItem("game:candle"), 3));
    Click(world, player, pos, pos);
    Assert.True(ledger.CandlesFitted);
    BlockPos candles = Cell(block, pos, new Vec3i(1, 1, 0));
    BlockPos other = Cell(block, pos, new Vec3i(1, 0, 0));

    ItemStack torch = BlowInRig.LitTorch(world);
    OfficeTableBlockTests.ClientClick(player, other, torch, sneak: false);
    Assert.False(ledger.Lit);
    OfficeTableBlockTests.ClientClick(player, candles, torch, sneak: false);
    Assert.True(ledger.Lit);

    Hold(player, null);
    Click(world, player, pos, candles);
    Assert.False(ledger.Lit);
  }

  // Fails when the press that lights the candles goes on to the window (mutant: ControlPress.Take dropped from
  // LightCandles).
  [Fact]
  public void The_press_that_lights_the_candles_opens_no_window() {
    var (world, block, ledger, player, pos) = PlaceBuilt();
    Hold(player, new ItemStack(world.RegisterItem("game:candle"), 3));
    Click(world, player, pos, pos);
    BlockPos candles = Cell(block, pos, new Vec3i(1, 1, 0));
    ItemStack torch = BlowInRig.LitTorch(world);
    Hold(player, torch);
    player.Entity.RightHandItemSlot.Returns(player.ActiveSlot);

    int starts = player.HoldButton(
      new BlockSelection {
        Position = candles,
        Face = BlockFacing.UP,
        HitPosition = new Vec3d(0.5, 1, 0.5),
      },
      1.5f
    );

    Assert.True(ledger.Lit);
    Assert.Equal(1, starts);
    Assert.Equal(0, ledger.WindowToggles);

    OfficeTableBlockTests.ClientClick(player, candles, torch, sneak: false);
    Assert.Equal(1, ledger.WindowToggles);
  }

  #endregion

  #region Candles

  // Fails when candles do not fit at any time after the book, or the fit stops drawing them.
  [Fact]
  public void Three_candles_fit_after_the_book() {
    var (world, _, ledger, player, pos) = PlaceBuilt();
    Hold(player, new ItemStack(world.RegisterItem("game:candle"), 3));

    Click(world, player, pos, pos);

    Assert.True(ledger.CandlesFitted);
    Assert.True(player.Hotbar[0].Empty);
    Assert.Contains("Candles/*", BuiltElements(ledger));
  }

  // Fails when a stack of fewer than three candles pays or is refused without saying so.
  [Fact]
  public void Two_candles_are_refused_and_nothing_is_taken() {
    var (world, _, ledger, player, pos) = PlaceBuilt();
    Hold(player, new ItemStack(world.RegisterItem("game:candle"), 2));
    player.Player.ClearReceivedCalls();

    Click(world, player, pos, pos);

    Assert.False(ledger.CandlesFitted);
    Assert.Equal(2, player.Hotbar[0].StackSize);
    Assert.Equal(
      BlockLedger.CandlesShortCode,
      Assert
        .Single(
          player.Player.ReceivedCalls(),
          c => c.GetMethodInfo().Name == nameof(IServerPlayer.SendIngameError)
        )
        .GetArguments()[0]
    );
  }

  // Fails when a ledger saved lit stops burning, or the base's light stops following the candles.
  [Fact]
  public void The_light_follows_the_fitted_candles() {
    var (world, block, ledger, _, pos) = PlaceBuilt();

    ledger.Lit = true;

    Assert.False(ledger.CandlesBurn);
    Assert.NotEqual(
      BlockLedger.LitHsv,
      block.GetLightHsv(world.World.BlockAccessor, pos)
    );
  }

  // Fails when a broken ledger with burning candles leaves their light (mutant: the GlowRelight.Clear call of
  // BlockEntityCandleCounter.OnBlockRemoved removed).
  [Fact]
  public void A_broken_ledger_takes_the_candle_light_out() {
    var (world, _, ledger, player, pos) = PlaceBuilt();
    Hold(player, new ItemStack(world.RegisterItem("game:candle"), 3));
    Click(world, player, pos, pos);
    ledger.Lit = true;
    Assert.True(ledger.CandlesBurn);
    world.World.BlockAccessor.ClearReceivedCalls();

    ledger.OnBlockRemoved();

    world
      .World.BlockAccessor.Received(1)
      .RemoveBlockLight(
        Arg.Is<byte[]>(h => h.SequenceEqual(BlockLedger.LitHsv)),
        pos
      );
  }

  #endregion

  #region Drawn

  private static readonly string[] AllBuilt =
  [
    "Frame/*",
    "Top/*",
    "Book/*",
    "Candles/*",
  ];

  // Fails when the charcoal draws before the book that carries it is paid, or without a medium in its slot.
  [Theory]
  [InlineData(true, new[] { "Frame/*", "Book/*" }, true)]
  [InlineData(true, new[] { "Frame/*" }, false)]
  [InlineData(false, new[] { "Frame/*", "Book/*" }, false)]
  public void Charcoal_is_drawn_with_a_medium_and_the_book_paid(
    bool medium,
    string[] built,
    bool shown
  ) {
    string[] drawn = BlockEntityLedger.Compose(built, medium, false);

    Assert.Equal(shown, drawn.Contains("Charcoal/*"));
  }

  // Fails when the candles stop splitting into body and flames, or the lit flames and the unlit wicks swap.
  [Theory]
  [InlineData(true, "Candles/WicksLit/*", "Candles/WicksUnlit/*")]
  [InlineData(false, "Candles/WicksUnlit/*", "Candles/WicksLit/*")]
  public void The_candles_draw_the_wicks_of_their_state(
    bool lit,
    string shown,
    string hidden
  ) {
    string[] drawn = BlockEntityLedger.Compose(AllBuilt, false, lit);

    Assert.Contains(shown, drawn);
    Assert.DoesNotContain(hidden, drawn);
    Assert.Contains("Candles/Cube16/*", drawn);
    Assert.DoesNotContain("Candles/*", drawn);
  }

  #endregion

  #region Slots

  private static BlockEntityLedger Bare(TestWorld world) {
    var pos = new BlockPos(0, 1, 0);
    var ledger = new BlockEntityLedger {
      Pos = pos,
      Block = TestBlocks.Configure(new Block(), "iiex:crafting-ledger-n", 100),
    };
    world.Place(pos, ledger.Block, ledger);
    world.Initialize(ledger);
    return ledger;
  }

  // Fails when the input slot takes a drawing medium, which a Shift-click would then put before the medium
  // slot, or refuses a diagram or a plain item.
  [Fact]
  public void The_input_slot_takes_a_diagram_and_a_plain_item_and_no_charcoal() {
    var world = new TestWorld();
    ItemStack charcoal = new(world.RegisterItem("game:charcoal"), 1);
    ItemStack coal = new(world.RegisterItem("game:ore-lignite"), 1);
    ItemStack diagram = new(world.RegisterItem("iiex:diagram-shear"), 1);
    ItemStack plain = new(world.RegisterItem("game:plank-oak"), 1);
    ItemSlot input = Bare(world).Inventory[BlockEntityLedger.InputSlot];

    Assert.False(input.CanHold(new DummySlot(charcoal)));
    Assert.False(input.CanHold(new DummySlot(coal)));
    Assert.True(input.CanHold(new DummySlot(diagram)));
    Assert.True(input.CanHold(new DummySlot(plain)));
  }

  // Fails when the medium slot takes anything but a drawing medium.
  [Fact]
  public void The_medium_slot_takes_charcoal_and_coal_only() {
    var world = new TestWorld();
    ItemStack charcoal = new(world.RegisterItem("game:charcoal"), 1);
    ItemStack plain = new(world.RegisterItem("game:plank-oak"), 1);
    ItemSlot medium = Bare(world).Inventory[BlockEntityLedger.MediumSlot];

    Assert.True(medium.CanHold(new DummySlot(charcoal)));
    Assert.False(medium.CanHold(new DummySlot(plain)));
  }

  #endregion

  #region Break

  private static void SetRatio(float ratio) {
    (
      (Dictionary<string, System.Func<float>>)
        typeof(ExRccSettings)
          .GetField(
            "_brokenDropsRatios",
            System.Reflection.BindingFlags.NonPublic
              | System.Reflection.BindingFlags.Static
          )!
          .GetValue(null)!
    ).Clear();
    ExRccSettings.ReplaceBrokenDropsRatio("iiex", () => ratio);
  }

  private static IEnumerable<(string Code, int Count)> Dropped(
    TestWorld world
  ) =>
    world
      .Drops.Select(d => (d.Collectible.Code.ToString(), d.StackSize))
      .OrderBy(d => d.Item1);

  // Fails when a frame broken before its book is paid drops anything but the office table and the top its frame
  // holds.
  [Fact]
  public void A_frame_broken_before_the_book_drops_the_frame() {
    SetRatio(1f);
    TestWorld world = StandPlaced();
    var pos = new BlockPos(64, 64, 64);
    var (_, ledger) = Place(world, "n", pos);
    TestPlayer player = PlayerOf(world);
    world.Drops.Clear();

    world.World.BlockAccessor.BreakBlock(pos, player.Player);

    Assert.Equal(
      [
        ("game:metalnailsandstrips-iron", 1),
        ("game:plank-oak", 4),
        ("iiex:crafting-officetable-n", 1),
      ],
      Dropped(world)
    );
  }

  // Fails when a finished ledger loses the book it was paid with, drops it twice, or loses what its slots hold.
  [Fact]
  public void A_finished_ledger_drops_one_ledger_and_its_slots() {
    SetRatio(1f);
    var (world, _, ledger, player, pos) = PlaceBuilt();
    ledger.Inventory[BlockEntityLedger.MediumSlot].Itemstack = new ItemStack(
      world.RegisterItem("game:charcoal"),
      2
    );
    ledger.Inventory[BlockEntityLedger.InputSlot].Itemstack = new ItemStack(
      world.RegisterItem("iiex:diagram-shear"),
      1
    );
    world.Drops.Clear();

    world.World.BlockAccessor.BreakBlock(pos, player.Player);

    Assert.Equal(
      [
        ("game:book-normal-brown", 1),
        ("game:charcoal", 2),
        ("game:metalnailsandstrips-iron", 1),
        ("game:plank-oak", 4),
        ("iiex:crafting-officetable-n", 1),
        ("iiex:diagram-shear", 1),
      ],
      Dropped(world)
    );
  }

  #endregion
}
