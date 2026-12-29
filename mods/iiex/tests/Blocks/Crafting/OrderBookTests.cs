using System.Linq;
using System.Text;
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

/// <summary>A ledger's orders leaving its table as an order book and going back on one.</summary>
[Collection("RccSettings")]
public class OrderBookTests {
  private const string OrderBook = "iiex:orderbook";
  private const string Brown = "game:book-normal-brown";
  private const string Brickred = "game:book-normal-brickred";

  private static ItemOrderBook Items(TestWorld world) {
    var item = new ItemOrderBook {
      Code = new AssetLocation(OrderBook),
      ItemId = 90001,
      MaxStackSize = 1,
    };
    world.Register(item);
    world.RegisterItem(Brickred);
    world.RegisterItem(Brown);
    return item;
  }

  private static (TestWorld World, TestPlayer Player, BlockPos Pos) Topped() {
    var (world, _, _, player, pos) = Bare();
    Items(world);
    PayTop(world, player, pos);
    Hand(player);
    return (world, player, pos);
  }

  private static (TestWorld World, TestPlayer Player, BlockPos Pos) Ledger() {
    var (world, player, pos) = Topped();
    Hand(player, Of(world, Brown));
    Click(world, player, pos);
    return (world, player, pos);
  }

  private static ItemStack Of(TestWorld world, string code) =>
    new(world.World.GetItem(new AssetLocation(code)));

  private static void Hand(TestPlayer player, params ItemStack?[] stacks) {
    for (int i = 0; i < TestPlayer.HotbarSlots; i++)
      player.Hotbar[i].Itemstack = i < stacks.Length ? stacks[i] : null;
  }

  private static BlockEntityLedger Entity(TestWorld world, BlockPos pos) =>
    (BlockEntityLedger)world.GetBlockEntity(pos)!;

  private static string At(TestWorld world, BlockPos pos) =>
    world.GetBlock(pos).Code.Path[..^2];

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

  private static string Code(ItemStack stack) =>
    stack.Collectible.Code.ToString();

  private static object?[] Errors(TestPlayer player) =>
    [
      .. player
        .Player.ReceivedCalls()
        .Where(c =>
          c.GetMethodInfo().Name == nameof(IServerPlayer.SendIngameError)
        )
        .Select(c => c.GetArguments()[0]),
    ];

  private static string Saved(LedgerBook book) {
    var tree = new TreeAttribute();
    book.ToTree(tree);
    return tree.ToJsonToken();
  }

  private static void Order(LedgerBook book, string title) {
    book.SetText("me", title, "");
    Assert.Equal(LedgerOutcome.Changed, book.Enter("me", "Me", 1, true));
  }

  private static void Fill(LedgerBook book) {
    Order(book, "one");
    Order(book, "two");
    Order(book, "three");
    Order(book, "four");
    book.Tick("Me", 1, "line");
    book.Take("me", "Me", 1);
    book.Complete("me", "Me", 2, 3);
    book.Remove("me", 3, true);
    book.AddHead("other", "game:stick", 5);
  }

  private static ItemStack Written(TestWorld world, string attribute) {
    ItemStack book = Of(world, Brown);
    book.Attributes.SetString(attribute, "words");
    return book;
  }

  // Fails when the orders do not travel (mutant: To drops the orders) or the paid colour is not stored on the
  // new table (mutant: wildCards["book"] not set from the item).
  [Fact]
  public void The_book_comes_off_and_goes_on_as_it_was() {
    var (world, player, pos) = Ledger();
    Fill(Entity(world, pos).Book);
    string before = Saved(Entity(world, pos).Book);

    TakeOff(world, player, pos);
    ItemStack taken = Assert.Single(Held(player));
    Assert.Equal(OrderBook, Code(taken));
    Assert.Equal(Brown, taken.Attributes.GetString(ItemOrderBook.PaidKey));
    Assert.Equal("crafting-officetable", At(world, pos));

    Click(world, player, pos);

    Assert.Empty(Held(player));
    Assert.Equal("crafting-ledger", At(world, pos));
    BlockEntityLedger ledger = Entity(world, pos);
    Assert.True(ledger.IsConstructed);
    Assert.Equal(Brown, ledger.PaidBook);
    Assert.Equal(before, Saved(ledger.Book));
    Order(ledger.Book, "five");
    Assert.Equal(5, ledger.Book.Open.Max(o => o.Number));
  }

  // Fails when a draft alone leaves the book blank (mutant: drafts left out of IsBlank).
  [Fact]
  public void A_draft_alone_makes_an_order_book() {
    var (world, player, pos) = Ledger();
    Entity(world, pos).Book.AddHead("me", "game:stick", 1);

    TakeOff(world, player, pos);

    Assert.Equal(OrderBook, Code(Assert.Single(Held(player))));
  }

  // Fails when a book with nothing left in it stays an order book (mutant: always an order book).
  [Fact]
  public void A_book_with_every_order_removed_gives_the_paid_book_back() {
    var (world, player, pos) = Ledger();
    LedgerBook book = Entity(world, pos).Book;
    Order(book, "one");
    book.Remove("me", 1, true);

    TakeOff(world, player, pos);

    Assert.Equal(Brown, Code(Assert.Single(Held(player))));
  }

  // Fails when the stage refunds the paid book beside the order book (mutant: Forget not called), or a blank
  // ledger spills an order book (mutant: the IsBlank guard of SpillBook removed).
  [Theory]
  [InlineData(true, OrderBook)]
  [InlineData(false, Brown)]
  public void A_broken_ledger_gives_one_book(bool written, string expected) {
    var (world, player, pos) = Ledger();
    if (written)
      Order(Entity(world, pos).Book, "one");

    var drops = Broken(world, player, pos);

    Assert.Equal(
      [(expected, 1)],
      drops.Where(d => d.Code.Contains("book")).ToArray()
    );
  }

  // Fails when the book is spilled for survival players only (mutant: SpillBook behind the game mode).
  [Fact]
  public void A_creative_player_breaking_the_ledger_gets_the_order_book() {
    var (world, player, pos) = Ledger();
    Order(Entity(world, pos).Book, "one");
    player.GameMode = EnumGameMode.Creative;

    var drops = Broken(world, player, pos);

    Assert.Contains((OrderBook, 1), drops);
  }

  // Fails when a blast takes the orders or gives them twice (mutant: SpillBook only where a player broke it).
  [Fact]
  public void A_blast_leaves_the_order_book() {
    var (world, _, pos) = Ledger();
    Order(Entity(world, pos).Book, "one");
    world.Drops.Clear();

    world
      .GetBlock(pos)
      .OnBlockExploded(world.World, pos, pos, EnumBlastType.RockBlast, null!);

    Assert.Single(world.Drops, d => Code(d) == OrderBook);
  }

  // Fails when a take-off does not change the table before the next click (mutant: the SetBlock of the change
  // removed).
  [Fact]
  public void A_second_take_off_gives_nothing() {
    var (world, player, pos) = Ledger();
    Order(Entity(world, pos).Book, "one");

    TakeOff(world, player, pos);
    ItemStack first = Assert.Single(Held(player));
    var other = PlayerOf(world);
    Hand(other);
    TakeOff(world, other, pos);

    Assert.Same(first, Assert.Single(Held(player)));
    Assert.Empty(Held(other));
  }

  // Fails when a picked ledger carries its book (mutant: OnPickBlock returns the order book).
  [Fact]
  public void A_picked_ledger_carries_nothing() {
    var (world, _, pos) = Ledger();
    Order(Entity(world, pos).Book, "one");

    ItemStack picked = world.GetBlock(pos).OnPickBlock(world.World, pos);

    Assert.StartsWith("iiex:crafting-ledger-", Code(picked));
    Assert.Empty(picked.Attributes);
  }

  // Fails when an attribute is left out of the list of writing (one mutant each), or a refusal takes the book.
  [Theory]
  [InlineData("text")]
  [InlineData("textCodes")]
  [InlineData("title")]
  [InlineData("signedby")]
  [InlineData("transcribedby")]
  public void A_written_book_is_refused(string attribute) {
    var (world, player, pos) = Topped();
    Hand(player, Written(world, attribute));

    Click(world, player, pos);

    Assert.Equal("crafting-officetable", At(world, pos));
    Assert.Equal([BlockCandleCounter.WrittenBookCode], Errors(player));
    Assert.Single(Held(player));
  }

  private static (TestWorld World, TestPlayer Player, BlockPos Pos) Frame() {
    TestWorld world = StandPlaced();
    Items(world);
    var pos = new BlockPos(64, 64, 64);
    Place(world, "crafting-ledger", pos);
    return (world, PlayerOf(world), pos);
  }

  // Fails when an old frame swallows a written book (mutant: RefusesWritten returns false).
  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  public void An_old_frame_refuses_the_written_book_it_would_take(int slot) {
    var (world, player, pos) = Frame();
    Hand(
      player,
      slot == 0 ? null : new ItemStack(world.RegisterItem("game:stick"))
    );
    player.Hotbar[slot].Itemstack = Written(world, "text");

    Click(world, player, pos);

    Assert.False(Entity(world, pos).IsConstructed);
    Assert.Equal([BlockCandleCounter.WrittenBookCode], Errors(player));
    Assert.NotNull(player.Hotbar[slot].Itemstack);
  }

  // Fails when a written book that would not be taken refuses too (mutant: any written book in the hotbar
  // refuses).
  [Fact]
  public void An_old_frame_takes_the_blank_book_in_hand() {
    var (world, player, pos) = Frame();
    Hand(player, Of(world, Brown), Written(world, "text"));

    Click(world, player, pos);

    Assert.True(Entity(world, pos).IsConstructed);
  }

  // Fails when the check runs on a built ledger (mutant: the IsConstructed guard removed).
  [Fact]
  public void A_written_book_in_the_hotbar_does_not_stop_the_candles() {
    var (world, player, pos) = Ledger();
    Hand(
      player,
      new ItemStack(world.RegisterItem("game:candle"), 3),
      Written(world, "text")
    );

    Click(world, player, pos);

    Assert.True(Entity(world, pos).CandlesFitted);
  }

  // Fails when the frame's book stage takes an order book (mutant: the stage's codes include it).
  [Fact]
  public void An_old_frame_does_not_take_an_order_book() {
    var (world, player, pos) = Frame();
    Hand(player, Of(world, OrderBook));

    Click(world, player, pos);

    Assert.False(Entity(world, pos).IsConstructed);
    Assert.Single(Held(player));
  }

  // Fails when a book given blank is stored without a paid book (mutant: the default in Finish changed).
  [Fact]
  public void A_blank_order_book_fits_and_comes_off_brickred() {
    var (world, player, pos) = Topped();
    Hand(player, Of(world, OrderBook));

    Click(world, player, pos);
    Assert.True(Entity(world, pos).IsConstructed);
    Assert.Empty(Held(player));
    TakeOff(world, player, pos);

    Assert.Equal(Brickred, Code(Assert.Single(Held(player))));
  }

  // Fails when a ledger with no stored book gives nothing back (mutant: the take-off gives the stage's drops).
  [Fact]
  public void A_ledger_with_no_stored_book_gives_a_brickred_one() {
    var (world, player, pos) = Ledger();
    TableChange.Forget(Entity(world, pos), "book");
    Hand(player);

    TakeOff(world, player, pos);

    Assert.Equal(Brickred, Code(Assert.Single(Held(player))));
  }

  // Fails when completed orders are counted (mutant: the done test removed).
  [Fact]
  public void The_tooltip_counts_the_open_orders() {
    var world = new TestWorld();
    ItemOrderBook item = Items(world);
    var book = new LedgerBook();
    Fill(book);
    ItemStack stack = ItemOrderBook.Of(world.World, "iiex", book, Brown);

    Assert.Equal(2, ItemOrderBook.OpenOrders(stack));
    Assert.Equal(0, ItemOrderBook.OpenOrders(new ItemStack(item)));
    var text = new StringBuilder();
    item.GetHeldItemInfo(new DummySlot(stack), text, world.World, false);
    Assert.Contains("orderbook-open", text.ToString());
  }
}
