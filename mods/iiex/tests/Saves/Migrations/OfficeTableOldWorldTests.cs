using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Crafting.BlockEntities;
using IronIndustryExpanded.BlockStructures.Crafting.Blocks;
using IronIndustryExpanded.BlockStructures.Crafting.Ledger;
using IronIndustryExpanded.Items;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;
using static IronIndustryExpanded.Tests.OfficeTableBlockTests;

namespace IronIndustryExpanded.Tests;

/// <summary>The alpha's drawing table and ledger in a world with the office table: the saved trees of
/// <see cref="AlphaTrees"/> come apart and go on again, and the unfinished frames stay as they were.</summary>
[Collection("RccSettings")]
public class OfficeTableOldWorldTests {
  private const string DrawingClass = "iiex.BlockEntityDesignTable";
  private const string LedgerClass = "iiex.BlockEntityLedger";
  private const string Bare_ = "crafting-officetable";
  private const string Dropped = "iiex:crafting-officetable-n";
  private const string Brickred = "game:book-normal-brickred";
  private const string IronNails = "game:metalnailsandstrips-iron";

  private static TestWorld OldWorld() {
    TestWorld world = StandPlaced();
    world.Register(
      new ItemOrderBook {
        Code = new AssetLocation("iiex:orderbook"),
        ItemId = 90001,
        MaxStackSize = 1,
      }
    );
    foreach (
      string code in new[]
      {
        Brickred,
        "game:candle",
        "game:charcoal",
        "game:paper-parchment",
        "iiex:diagram-furnace-blast",
      }
    )
      world.RegisterItem(code);
    WorkbenchBuildTests.Registered(world, "game:plank-birch", "wood", "birch");
    WorkbenchBuildTests.Registered(world, "game:plank-oak", "wood", "oak");
    WorkbenchBuildTests.Registered(
      world,
      "game:metalnailsandstrips-steel",
      "metal",
      "steel"
    );
    WorkbenchBuildTests.Registered(
      world,
      "game:metalnailsandstrips-iron",
      "metal",
      "iron"
    );
    return world;
  }

  // Loads the first save of a class as the game does: behaviours, tree, then Initialize.
  private static (TestWorld World, TestPlayer Player, BlockPos Pos) Load(
    string classKey,
    System.Action<TreeAttribute>? edit = null
  ) {
    TestWorld world = OldWorld();
    AlphaTrees.Saved save = AlphaTrees.All.First(s => s.Class == classKey);
    TreeAttribute tree = AlphaTrees.Build(save.Tree, world.World);
    edit?.Invoke(tree);
    var pos = new BlockPos(
      tree.GetInt("posx"),
      tree.GetInt("posy"),
      tree.GetInt("posz")
    );
    Block block = world.World.GetBlock(new AssetLocation(save.Block));
    BlockEntity be = world.Api.ClassRegistry.CreateBlockEntity(
      block.EntityClass
    );
    world.Place(pos, block, be);
    be.CreateBehaviors(block, world.World);
    be.FromTreeAttributes(tree, world.World);
    world.Initialize(be);
    return (world, PlayerOf(world), pos);
  }

  private static BlockEntityCandleCounter Counter(
    TestWorld world,
    BlockPos pos
  ) => (BlockEntityCandleCounter)world.GetBlockEntity(pos)!;

  private static string At(TestWorld world, BlockPos pos) =>
    world.GetBlock(pos).Code.Path;

  private static void Empty(TestWorld world, BlockPos pos) {
    foreach (ItemSlot slot in Counter(world, pos).Inventory)
      slot.Itemstack = null;
  }

  private static void TakeOff(TestWorld world, TestPlayer player, BlockPos pos) {
    player.Entity.Controls.ShiftKey = true;
    Click(world, player, pos);
    player.Entity.Controls.ShiftKey = false;
  }

  private static ItemStack[] Held(TestPlayer player) =>
    [
      .. Enumerable
        .Range(0, TestPlayer.HotbarSlots)
        .Select(i => player.Hotbar[i].Itemstack)
        .OfType<ItemStack>(),
    ];

  private static (string Code, int Count)[] Counted(TestPlayer player) =>
    [
      .. Held(player)
        .Select(s => (s.Collectible.Code.ToString(), s.StackSize))
        .OrderBy(s => s.Item1),
    ];

  private static void AssertAlphaOrders(LedgerBook book) {
    LedgerOrder order = Assert.Single(book.History);
    Assert.Equal((4, "Second furnace"), (order.Number, order.Title));
    Assert.Empty(book.Open);
    Assert.Equal(5, book.Next);
  }

  // Fails when the orders are lost on the way off or on (mutant: To does not copy lg_book).
  [Fact]
  public void The_alpha_ledger_comes_off_as_an_order_book_and_goes_on_again() {
    var (world, player, pos) = Load(LedgerClass);
    Empty(world, pos);

    TakeOff(world, player, pos);

    Assert.Equal($"{Bare_}-n", At(world, pos));
    ItemStack taken = Assert.Single(Held(player));
    Assert.Equal("iiex:orderbook", taken.Collectible.Code.ToString());
    var written = new LedgerBook();
    written.FromTree(
      taken.Attributes.GetTreeAttribute(ItemOrderBook.BookKey),
      world.World
    );
    AssertAlphaOrders(written);

    Click(world, player, pos);

    Assert.Equal("crafting-ledger-n", At(world, pos));
    Assert.Empty(Held(player));
    var ledger = (BlockEntityLedger)Counter(world, pos);
    AssertAlphaOrders(ledger.Book);
    Assert.Equal(Brickred, ledger.PaidBook);
    Assert.True(ledger.CandlesBurn);
  }

  // Fails when a ledger with nothing written gives an order book (mutant: the IsBlank test of TakenOff).
  [Fact]
  public void A_blank_alpha_ledger_gives_its_brickred_book_back() {
    var (world, player, pos) = Load(
      LedgerClass,
      tree => tree.RemoveAttribute(ItemOrderBook.BookKey)
    );
    Empty(world, pos);

    TakeOff(world, player, pos);

    Assert.Equal([(Brickred, 1)], Counted(player));
  }

  // Fails when the board comes off a table with something in its slots (mutant: MayChange skips the slots).
  [Fact]
  public void The_alpha_drawing_table_comes_off_only_with_its_slots_empty() {
    var (world, player, pos) = Load(DrawingClass);

    TakeOff(world, player, pos);

    Assert.Equal("crafting-designtable-w", At(world, pos));
    Assert.Empty(Held(player));
    ((IServerPlayer)player.Player)
      .Received()
      .SendIngameError(BlockCandleCounter.ClearCode);

    Empty(world, pos);
    TakeOff(world, player, pos);

    Assert.Equal($"{Bare_}-w", At(world, pos));
    Assert.Equal(
      [("game:metalnailsandstrips-iron", 1), ("game:plank-birch", 1)],
      Counted(player)
    );
  }

  // Fails when a table taken down from the alpha owes no top (mutant: OweTop removed from TakeOff), or not the
  // board's wood (mutant: OweTop always takes oak).
  [Theory]
  [InlineData(DrawingClass, "game:plank-birch")]
  [InlineData(LedgerClass, "game:plank-oak")]
  public void A_table_taken_down_from_the_alpha_still_gives_its_old_top(
    string classKey,
    string planks
  ) {
    var (world, player, pos) = Load(classKey);
    Empty(world, pos);
    TakeOff(world, player, pos);
    Assert.True(Counter(world, pos).IsConstructed);

    Assert.Equal(
      [("game:candle", 3), (IronNails, 1), (planks, 4), (Dropped, 1)],
      Broken(world, player, pos)
    );
  }

  // Fails when the old top takes the board's metal (mutant: OweTop keeps a stored metal).
  [Fact]
  public void A_steel_board_from_the_alpha_owes_an_iron_top() {
    var (world, player, pos) = Load(
      DrawingClass,
      tree => ((ITreeAttribute)tree["wildcards"]).SetString("metal", "steel")
    );
    Empty(world, pos);

    Assert.Equal(
      [
        ("game:candle", 3),
        (IronNails, 1),
        ("game:metalnailsandstrips-steel", 1),
        ("game:plank-birch", 1),
        ("game:plank-birch", 4),
        (Dropped, 1),
      ],
      Broken(world, player, pos)
    );
  }

  // Fails when an unfinished frame counts as built or as the bare table (mutant: IsConstructed always true).
  [Theory]
  [InlineData(DrawingClass, "crafting-designtable")]
  [InlineData(LedgerClass, "crafting-ledger")]
  public void An_unpaid_alpha_frame_is_finished_in_place(
    string classKey,
    string code
  ) {
    var (world, player, pos) = Load(classKey, Unpaid);
    string placed = At(world, pos);
    Assert.StartsWith(code, placed);
    BlockEntityCandleCounter frame = Counter(world, pos);
    Assert.False(frame.IsConstructed);
    player.Hotbar[0].Itemstack =
      classKey == DrawingClass
        ? new ItemStack(
          world.World.GetItem(new AssetLocation("game:plank-birch"))
        )
        : new ItemStack(world.World.GetItem(new AssetLocation(Brickred)));
    player.Hotbar[1].Itemstack =
      classKey == DrawingClass
        ? new ItemStack(
          world.World.GetItem(
            new AssetLocation("game:metalnailsandstrips-iron")
          )
        )
        : null;

    Click(world, player, pos);

    Assert.Equal(placed, At(world, pos));
    Assert.Same(frame, Counter(world, pos));
    Assert.True(frame.IsConstructed);
    Assert.Empty(Held(player));
  }

  // Fails when a broken unpaid frame gives itself (mutant: the GetDrops override removed) or no top (mutant:
  // OweTop removed from DropTop).
  [Theory]
  [InlineData(DrawingClass)]
  [InlineData(LedgerClass)]
  public void A_broken_unpaid_alpha_frame_gives_the_table_and_its_top(
    string classKey
  ) {
    var (world, player, pos) = Load(classKey, Unpaid);

    Assert.Equal(
      [(IronNails, 1), ("game:plank-oak", 4), (Dropped, 1)],
      Broken(world, player, pos)
    );
  }

  // Fails when a finished block from a bag or a chest owes no top (mutant: OweTop removed from DropTop).
  [Theory]
  [InlineData("crafting-designtable")]
  [InlineData("crafting-ledger")]
  public void A_frame_from_a_bag_broken_gives_the_table_and_its_top(string code) {
    TestWorld world = OldWorld();
    var pos = new BlockPos(64, 64, 64);
    Place(world, code, pos);

    Assert.Equal(
      [(IronNails, 1), ("game:plank-oak", 4), (Dropped, 1)],
      Broken(world, PlayerOf(world), pos)
    );
  }

  // Fails when a table on its legs gives a top (mutant: the bare table's entity drops the old top too).
  [Fact]
  public void A_new_table_on_its_legs_gives_the_legs_alone() {
    TestWorld world = OldWorld();
    var pos = new BlockPos(64, 64, 64);
    Place(world, Bare_, pos);

    Assert.Equal([(Dropped, 1)], Broken(world, PlayerOf(world), pos));
  }

  // Fails when a frame from a bag claims other cells than it did (mutant: the drawing table's layout drawn
  // ". #").
  [Theory]
  [InlineData("crafting-designtable", 4)]
  [InlineData("crafting-ledger", 3)]
  public void A_frame_from_a_bag_places_on_its_old_cells(string code, int cells) {
    TestWorld world = OldWorld();
    var pos = new BlockPos(64, 64, 64);

    Block block = Place(world, code, pos);

    Assert.Equal(code, block.Code.Path[..^2]);
    Assert.False(Counter(world, pos).IsConstructed);
    Assert.Equal(
      cells,
      new[] { (0, 0), (1, 0), (0, 1), (1, 1) }.Count(c =>
        world.GetBlock(Cell(block, pos, c.Item1, c.Item2)).Id != 0
      )
    );
  }

  private static void Unpaid(TreeAttribute tree) {
    tree.SetInt("currentStage", 0);
    tree.RemoveAttribute("wildcards");
    tree.RemoveAttribute("inventory");
    tree.RemoveAttribute(ItemOrderBook.BookKey);
  }
}
