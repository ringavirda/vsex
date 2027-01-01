using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Crafting;
using IronIndustryExpanded.Structures.Crafting.OfficeTable;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using Xunit;
using static IronIndustryExpanded.Tests.OfficeTableBlockTests;

namespace IronIndustryExpanded.Tests;

/// <summary>The board and the book going on the office table and coming off it: the payment, the refusals, the
/// state that moves with the change and the top a finished table gives back.</summary>
[Collection("RccSettings")]
public class OfficeTableChangeTests {
  private const string Bare_ = "crafting-officetable";
  private const string Drawing = "crafting-designtable";
  private const string Ledger = "crafting-ledger";
  private const string Dropped = "iiex:crafting-officetable-n";

  private static ItemStack Plank(TestWorld world, string wood, int count = 1) =>
    new(
      WorkbenchBuildTests.Registered(world, $"game:plank-{wood}", "wood", wood),
      count
    );

  private static ItemStack Nails(TestWorld world, string metal = "iron") =>
    new(
      WorkbenchBuildTests.Registered(
        world,
        $"game:metalnailsandstrips-{metal}",
        "metal",
        metal
      )
    );

  private static ItemStack Book(TestWorld world) =>
    Stack(world, "game:book-normal-brown", 1);

  private static string At(TestWorld world, BlockPos pos) =>
    world.GetBlock(pos).Code.Path[..^2];

  private static string Path(TestWorld world, BlockPos pos) =>
    world.GetBlock(pos).Code.Path;

  private static BlockEntityCandleCounter Counter(
    TestWorld world,
    BlockPos pos
  ) => (BlockEntityCandleCounter)world.GetBlockEntity(pos)!;

  private static void Hand(TestPlayer player, params ItemStack?[] stacks) {
    for (int i = 0; i < TestPlayer.HotbarSlots; i++)
      player.Hotbar[i].Itemstack = i < stacks.Length ? stacks[i] : null;
  }

  private static void Board(
    TestWorld world,
    TestPlayer player,
    BlockPos pos,
    string wood = "oak"
  ) {
    Hand(player, Plank(world, wood), Nails(world));
    Click(world, player, pos);
    Hand(player);
  }

  private static void TakeOff(TestWorld world, TestPlayer player, BlockPos cell) {
    player.Entity.Controls.ShiftKey = true;
    Click(world, player, cell);
    player.Entity.Controls.ShiftKey = false;
  }

  private static (string Code, int Count)[] Held(TestPlayer player) =>
    [
      .. Enumerable
        .Range(0, TestPlayer.HotbarSlots)
        .Select(i => player.Hotbar[i].Itemstack)
        .OfType<ItemStack>()
        .Select(s => (s.Collectible.Code.ToString(), s.StackSize))
        .OrderBy(s => s.Item1),
    ];

  private static object?[] Errors(TestPlayer player) =>
    [
      .. player
        .Player.ReceivedCalls()
        .Where(c =>
          c.GetMethodInfo().Name == nameof(IServerPlayer.SendIngameError)
        )
        .Select(c => c.GetArguments()[0]),
    ];

  // Fails when a player's lit torch lights nothing: the server's step of the torch does nothing (mutant: the SetLit
  // call dropped from OnTryIgniteBlock), or the client lights the candles itself.
  [Theory]
  [InlineData(Bare_)]
  [InlineData(Drawing)]
  [InlineData(Ledger)]
  public void The_games_torch_lights_the_candles_of_every_table(string table) {
    var (world, block, _, player, pos) = Bare();
    PayTop(world, player, pos);
    FitCandles(world, player, pos);
    if (table == Drawing)
      Board(world, player, pos);
    else if (table == Ledger) {
      Hand(player, Book(world));
      Click(world, player, pos);
    }
    Assert.Equal(table, At(world, pos));
    BlockPos candles = Cell(block, pos, 1, 1);
    ItemStack torch = BlowInRig.LitTorch(world);
    var selection = new BlockSelection {
      Position = candles.Copy(),
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 1, 0.5),
    };
    player.Hold(torch);
    player.Entity.RightHandItemSlot.Returns(player.ActiveSlot);
    player.LookAt(selection);
    void Use() {
      var handling = EnumHandHandling.NotHandled;
      torch.Collectible.OnHeldUseStart(
        player.ActiveSlot,
        player.Entity,
        selection,
        null,
        EnumHandInteract.HeldItemInteract,
        true,
        ref handling
      );
      Assert.NotEqual(EnumHandHandling.NotHandled, handling);
      player.Entity.Controls.HandUse = EnumHandInteract.HeldItemInteract;
      torch.Collectible.OnHeldUseStep(
        0f,
        player.ActiveSlot,
        player.Entity,
        selection,
        null
      );
    }

    world.World.Side.Returns(EnumAppSide.Client);
    Assert.True(
      world
        .Accessor.GetBlock(candles)
        .OnBlockInteractStart(world.World, player.Player, selection)
    );
    Use();
    Assert.False(Counter(world, pos).Lit);

    world.World.Side.Returns(EnumAppSide.Server);
    Use();
    Assert.True(Counter(world, pos).Lit);
  }

  private static void Stone(TestWorld world, BlockPos cell) =>
    world.Place(
      cell,
      new Block {
        BlockId = 4711,
        Code = new AssetLocation("game:rock-granite"),
      }
    );

  private static void Deny(TestWorld world) =>
    world
      .World.Claims.TestAccess(
        Arg.Any<IPlayer>(),
        Arg.Any<BlockPos>(),
        Arg.Any<EnumBlockAccessFlags>()
      )
      .Returns(EnumWorldAccessResponse.LandClaimed);

  private static void Crowd(TestWorld world, TestPlayer player) =>
    world
      .World.GetIntersectingEntities(
        Arg.Any<BlockPos>(),
        Arg.Any<Cuboidf[]>(),
        Arg.Any<ActionConsumable<Entity>>()
      )
      .Returns([player.Entity]);

  private static int Occupied(TestWorld world, Block block, BlockPos pos) =>
    new[] { (0, 0), (1, 0), (0, 1), (1, 1) }.Count(c =>
      world.GetBlock(Cell(block, pos, c.Item1, c.Item2)).Id != 0
    );

  // Fails when only the plank opens the board (mutant: Takes reads the first material only), or the click pays
  // nothing from the hotbar.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_plank_or_nails_in_hand_pays_both(bool plankInHand) {
    var (world, _, _, player, pos) = Bare();
    PayTop(world, player, pos);
    ItemStack plank = Plank(world, "oak", 2);
    ItemStack nails = Nails(world);
    Hand(player, plankInHand ? plank : nails, plankInHand ? nails : plank);

    Assert.True(Click(world, player, pos));

    Assert.Equal(Drawing, At(world, pos));
    Assert.True(Counter(world, pos).IsConstructed);
    Assert.Equal([("game:plank-oak", 1)], Held(player));
  }

  // Fails when a book does not finish the table as the ledger.
  [Fact]
  public void A_book_in_hand_makes_the_ledger() {
    var (world, _, _, player, pos) = Bare();
    PayTop(world, player, pos);
    Hand(player, Book(world));

    Click(world, player, pos);

    Assert.Equal(Ledger, At(world, pos));
    Assert.True(Counter(world, pos).IsConstructed);
    Assert.Empty(Held(player));
  }

  // Fails when the paid wood is not stored through the change (mutant: To writes no wildcards).
  [Fact]
  public void The_board_comes_off_in_the_wood_it_was_paid_in() {
    var (world, _, _, player, pos) = Bare();
    PayTop(world, player, pos);
    Board(world, player, pos, "birch");

    TakeOff(world, player, pos);

    Assert.Equal(Bare_, At(world, pos));
    Assert.Equal(
      [("game:metalnailsandstrips-iron", 1), ("game:plank-birch", 1)],
      Held(player)
    );
  }

  // Fails when what does not fit the pack is not dropped at the table (mutant: the SpawnItemEntity call
  // removed).
  [Fact]
  public void What_the_pack_cannot_hold_is_dropped() {
    var (world, _, _, player, pos) = Bare();
    PayTop(world, player, pos);
    Board(world, player, pos);
    Hand(
      player,
      [
        null,
        .. Enumerable
          .Range(1, TestPlayer.HotbarSlots - 1)
          .Select(_ => Stack(world, "game:stick", 1)),
      ]
    );
    world.Drops.Clear();

    TakeOff(world, player, pos);

    Assert.Equal(
      "game:metalnailsandstrips-iron",
      Assert.Single(world.Drops).Collectible.Code.ToString()
    );
  }

  // Fails when the board is fitted over a taken cell (mutant: the CanPlace check removed), or the refusal
  // takes the payment.
  [Fact]
  public void A_stone_over_the_left_half_refuses_the_board() {
    var (world, block, _, player, pos) = Bare();
    PayTop(world, player, pos);
    Stone(world, Cell(block, pos, 0, 1));
    Hand(player, Plank(world, "oak"), Nails(world));

    Click(world, player, pos);

    Assert.Equal(Bare_, At(world, pos));
    Assert.Equal([BlockCandleCounter.BlockedCode], Errors(player));
    Assert.Equal(2, Held(player).Length);
  }

  private static void ClaimCell(TestWorld world, BlockPos cell) =>
    world
      .World.Claims.TestAccess(
        Arg.Any<IPlayer>(),
        Arg.Is<BlockPos>(p => p.Equals(cell)),
        Arg.Any<EnumBlockAccessFlags>()
      )
      .Returns(EnumWorldAccessResponse.LandClaimed);

  // Fails when the board is fitted into another player's claim, takes the payment, or does not name the owner.
  [Fact]
  public void A_claim_over_the_left_half_refuses_the_board() {
    var (world, block, _, player, pos) = Bare();
    PayTop(world, player, pos);
    BlockPos cell = Cell(block, pos, 0, 1);
    ClaimCell(world, cell);
    Hand(player, Plank(world, "oak"), Nails(world));

    Click(world, player, pos);

    Assert.Equal(Bare_, At(world, pos));
    Assert.Empty(Errors(player));
    Assert.Equal(2, Held(player).Length);
    world
      .World.Claims.Received()
      .TryAccess(
        player.Player,
        Arg.Is<BlockPos>(p => p.Equals(cell)),
        EnumBlockAccessFlags.BuildOrBreak
      );
  }

  // Fails when the cell over the left half is checked for the book too (mutant: the board's cells checked for
  // every target).
  [Fact]
  public void A_stone_over_the_left_half_takes_the_book() {
    var (world, block, _, player, pos) = Bare();
    PayTop(world, player, pos);
    Stone(world, Cell(block, pos, 0, 1));
    Hand(player, Book(world));

    Click(world, player, pos);

    Assert.Equal(Ledger, At(world, pos));
  }

  // Fails when a change goes through over a full slot (mutant: MayChange's slot check removed).
  [Fact]
  public void An_item_in_any_slot_refuses_the_take_off() {
    var (world, _, _, player, pos) = Bare();
    PayTop(world, player, pos);
    Board(world, player, pos);
    var inventory = Counter(world, pos).Inventory;

    for (int i = 0; i < inventory.Count; i++) {
      inventory[i].Itemstack = Stack(world, "game:stick", 1);
      player.Player.ClearReceivedCalls();

      TakeOff(world, player, pos);

      Assert.Equal(Drawing, At(world, pos));
      Assert.Equal([BlockCandleCounter.ClearCode], Errors(player));
      Assert.Empty(Held(player));
      inventory[i].Itemstack = null;
    }
  }

  // Fails when a claim does not hold off a change (mutant: MayChange's claim check removed).
  [Fact]
  public void A_foreign_claim_refuses_both_ways() {
    var (world, _, _, player, pos) = Bare();
    PayTop(world, player, pos);
    Board(world, player, pos);
    Deny(world);

    TakeOff(world, player, pos);
    Assert.Equal(Drawing, At(world, pos));
    Assert.Empty(Held(player));

    var (other, _, _, second, at) = Bare();
    PayTop(other, second, at);
    Deny(other);
    Hand(second, Plank(other, "oak"), Nails(other));
    Click(other, second, at);
    Assert.Equal(Bare_, At(other, at));
    Assert.Equal(2, Held(second).Length);
  }

  // Fails when the board is fitted around an entity (mutant: the EntityInTheWay check removed).
  [Fact]
  public void An_entity_in_the_way_refuses_the_board() {
    var (world, _, _, player, pos) = Bare();
    PayTop(world, player, pos);
    Crowd(world, player);
    Hand(player, Plank(world, "oak"), Nails(world));

    Click(world, player, pos);

    Assert.Equal(Bare_, At(world, pos));
    Assert.Equal(["entityintersecting"], Errors(player));
    Assert.Equal(2, Held(player).Length);
  }

  // Fails when an unpaid board is fitted (mutant: the result of the payment ignored).
  [Fact]
  public void A_short_hotbar_refuses_and_takes_nothing() {
    var (world, _, _, player, pos) = Bare();
    PayTop(world, player, pos);
    Hand(player, Plank(world, "oak"));

    Click(world, player, pos);

    Assert.Equal(Bare_, At(world, pos));
    Assert.Equal([BlockCandleCounter.ShortCode], Errors(player));
    Assert.Equal([("game:plank-oak", 1)], Held(player));
  }

  // Fails when the refusals are said in another order (mutant: MayChange moved after the cell check, or the
  // entity check before it).
  [Fact]
  public void The_first_refusal_is_the_one_said() {
    var (world, block, _, player, pos) = Bare();
    PayTop(world, player, pos);
    Crowd(world, player);
    Hand(player, Plank(world, "oak"));
    Click(world, player, pos);
    Assert.Equal(["entityintersecting"], Errors(player));

    Stone(world, Cell(block, pos, 0, 1));
    player.Player.ClearReceivedCalls();
    Click(world, player, pos);
    Assert.Equal([BlockCandleCounter.BlockedCode], Errors(player));

    Deny(world);
    player.Player.ClearReceivedCalls();
    Click(world, player, pos);
    Assert.Empty(Errors(player));
  }

  // Fails when the flame does not move with the change (mutant: dt_lit left out of Carried).
  [Fact]
  public void Lit_candles_stay_lit_through_both_changes() {
    var (world, _, _, player, pos) = Bare();
    PayTop(world, player, pos);
    FitCandles(world, player, pos);
    Counter(world, pos).SetLit(true);

    Board(world, player, pos);
    AssertLit(world, pos, Drawing);

    TakeOff(world, player, pos);
    AssertLit(world, pos, Bare_);
  }

  private static void AssertLit(TestWorld world, BlockPos pos, string code) {
    Assert.Equal(code, At(world, pos));
    Assert.True(Counter(world, pos).CandlesBurn);
    Assert.Equal(
      BlockCandleCounter.LitHsv,
      world.GetBlock(pos).GetLightHsv(world.World.BlockAccessor, pos)
    );
  }

  // Fails when the change takes another side than the table's (mutant: Counterpart always "-n").
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void A_change_keeps_the_facing(string side) {
    TestWorld world = StandPlaced();
    var pos = new BlockPos(64, 64, 64);
    var bare = world.World.GetBlock(
      new AssetLocation($"iiex:crafting-officetable-{side}")
    );
    world.World.BlockAccessor.SetBlock(bare.BlockId, pos, new ItemStack(bare));
    TestPlayer player = PlayerOf(world);
    PayTop(world, player, pos);

    Board(world, player, pos);
    Assert.Equal($"crafting-designtable-{side}", Path(world, pos));

    TakeOff(world, player, pos);
    Assert.Equal($"crafting-officetable-{side}", Path(world, pos));
  }

  // Fails when a change leaves the old table's fillers or counts them as taken cells (mutant: the own-filler
  // filter removed in Finish).
  [Fact]
  public void The_cells_follow_the_board() {
    var (world, block, _, player, pos) = Bare();
    PayTop(world, player, pos);

    Board(world, player, pos);
    Assert.Equal(4, Occupied(world, block, pos));
    TakeOff(world, player, pos);
    Assert.Equal(3, Occupied(world, block, pos));
    Board(world, player, pos);
    Assert.Equal(4, Occupied(world, block, pos));
  }

  // Fails when the empty hand takes the board off from the candles' cell (mutant: the onCandles guard removed).
  [Fact]
  public void The_candles_cell_never_takes_the_board_off() {
    var (world, block, _, player, pos) = Bare();
    PayTop(world, player, pos);
    FitCandles(world, player, pos);
    Board(world, player, pos);
    Counter(world, pos).SetLit(true);
    BlockPos candles = Cell(block, pos, 1, 1);

    TakeOff(world, player, candles);
    Assert.False(Counter(world, pos).Lit);
    TakeOff(world, player, candles);

    Assert.Equal(Drawing, At(world, pos));
    Assert.Empty(Held(player));
  }

  // Fails when a click takes the board off without sneak (mutant: the ShiftKey test removed) or with a held
  // item (mutant: the held stack test removed).
  [Theory]
  [InlineData(false, false)]
  [InlineData(true, true)]
  public void The_board_comes_off_by_sneak_and_an_empty_hand_only(
    bool sneak,
    bool holds
  ) {
    var (world, _, _, player, pos) = Bare();
    PayTop(world, player, pos);
    Board(world, player, pos);
    if (holds)
      Hand(player, Stack(world, "game:stick", 1));
    player.Entity.Controls.ShiftKey = sneak;

    Click(world, player, pos);

    Assert.Equal(Drawing, At(world, pos));
  }

  // Fails when the bill is a literal and not the target block's own stage (mutant: the stages read from a new
  // definition).
  [Fact]
  public void The_board_takes_what_the_cost_profile_asks() {
    var (world, _, _, player, pos) = Bare();
    PayTop(world, player, pos);
    world
      .World.GetBlock(
        new AssetLocation(
          $"iiex:{Drawing}-{world.GetBlock(pos).LastCodePart()}"
        )
      )
      .BlockEntityBehaviors.First(b => b.Name == "ExRightClickConstructable")
      .properties.Token["stages"]![1]!["requireStacks"]![0]!["quantity"] =
      new JValue(3);
    Hand(player, Plank(world, "oak", 4), Nails(world));

    Click(world, player, pos);

    Assert.Equal(Drawing, At(world, pos));
    Assert.Equal([("game:plank-oak", 1)], Held(player));
  }

  // Fails when a finished table's break leaves the top behind (mutant: DropTop not called), or the nails come
  // back whole at a zero salvage share (mutant: the lost list ignored).
  [Theory]
  [InlineData(1f)]
  [InlineData(0f)]
  public void A_broken_finished_table_gives_the_top_back(float ratio) {
    var (world, _, _, player, pos) = Bare();
    PayTop(world, player, pos);
    Board(world, player, pos, "birch");
    int nails = (int)ratio;

    var drops = Broken(world, player, pos, ratio);

    Assert.Equal(
      [("game:plank-birch", 1), ("game:plank-oak", 4)],
      drops.Where(d => d.Code.StartsWith("game:plank-"))
    );
    Assert.Equal(
      2 * nails,
      drops.Where(d => d.Code.Contains("nails")).Sum(d => d.Count)
    );
    Assert.Contains((Dropped, 1), drops);
  }

  // Fails when a creative break scatters the top (mutant: the game mode test removed).
  [Fact]
  public void A_creative_break_gives_no_top() {
    var (world, _, _, player, pos) = Bare();
    PayTop(world, player, pos);
    Board(world, player, pos);
    player.GameMode = EnumGameMode.Creative;

    Assert.DoesNotContain(
      Broken(world, player, pos),
      d => d.Count == 4 && d.Code == "game:plank-oak"
    );
  }

  private static (TestWorld, TestPlayer, BlockPos) OldFrame() {
    TestWorld world = StandPlaced();
    var pos = new BlockPos(64, 64, 64);
    Place(world, "crafting-designtable", pos);
    TestPlayer player = PlayerOf(world);
    Board(world, player, pos);
    return (world, player, pos);
  }

  // Fails when a table finished on its own frame gives no top (mutant: OweTop removed from DropTop).
  [Fact]
  public void A_table_finished_from_its_own_frame_gives_its_old_top() {
    var (world, player, pos) = OldFrame();

    Assert.Equal(
      [
        ("game:metalnailsandstrips-iron", 1),
        ("game:metalnailsandstrips-iron", 1),
        ("game:plank-oak", 1),
        ("game:plank-oak", 4),
        (Dropped, 1),
      ],
      Broken(world, player, pos)
    );
  }

  // Fails when a frame taken down stores no top (mutant: OweTop removed from TakeOff) or Unfit forgets its
  // metal (mutant: Unfit removes every key).
  [Fact]
  public void A_frame_taken_down_stores_an_iron_top() {
    var (world, player, pos) = OldFrame();
    Assert.Equal("iron", TableChange.WildCards(Counter(world, pos))["metal"]);

    TakeOff(world, player, pos);

    Assert.Equal(Bare_, At(world, pos));
    var stored = TableChange.WildCards(Counter(world, pos));
    Assert.Equal(("oak", "iron"), (stored["topwood"], stored["metal"]));
  }

  // Fails when the board takes steel (mutant: Skipping removed from the board stage), before a board or after
  // one has come off.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Steel_nails_are_refused_on_an_iron_top(bool afterTakeOff) {
    var (world, _, _, player, pos) = Bare();
    PayTop(world, player, pos);
    if (afterTakeOff) {
      Board(world, player, pos);
      TakeOff(world, player, pos);
    }
    Hand(player, Plank(world, "oak"), Nails(world, "steel"));
    player.Player.ClearReceivedCalls();

    Click(world, player, pos);

    Assert.Equal(Bare_, At(world, pos));
    Assert.Equal([BlockCandleCounter.ShortCode], Errors(player));
  }

  // Fails when the top takes steel (mutant: Skipping removed from the top stage).
  [Fact]
  public void Steel_nails_do_not_pay_the_top() {
    var (world, _, table, player, pos) = Bare();
    Hand(player, Plank(world, "oak", 4), Nails(world, "steel"));

    Click(world, player, pos);

    Assert.False(table.IsConstructed);
    Assert.Equal(
      [("game:metalnailsandstrips-steel", 1), ("game:plank-oak", 4)],
      Held(player)
    );
  }

  // Fails when a change passes another player's reinforcement (mutant: the TakingRefusal test removed from
  // MayChange) or stops the holder's own (mutant: TakingRefusal refuses every reinforced block).
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_reinforced_table_takes_its_holders_board_only(bool own) {
    var (world, _, _, player, pos) = Bare();
    PayTop(world, player, pos);
    Reinforce(world, pos, own ? player : world.Player("owner", "Owner"));
    player
      .Player.GetGroup(Arg.Any<int>())
      .Returns((PlayerGroupMembership)null!);
    player.Player.ClearReceivedCalls();

    Board(world, player, pos);

    Assert.Equal(own ? Drawing : Bare_, At(world, pos));
    Assert.Equal(own ? [] : ["exlib-handassembly-reinforced"], Errors(player));
  }

  // Fails when the board comes off past another player's reinforcement (mutant: the TakingRefusal test removed
  // from MayChange).
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_reinforced_table_gives_its_board_to_its_holder_only(bool own) {
    var (world, _, _, player, pos) = Bare();
    PayTop(world, player, pos);
    Board(world, player, pos);
    Reinforce(world, pos, own ? player : world.Player("owner", "Owner"));
    player
      .Player.GetGroup(Arg.Any<int>())
      .Returns((PlayerGroupMembership)null!);

    TakeOff(world, player, pos);

    Assert.Equal(own ? Bare_ : Drawing, At(world, pos));
  }

  // Fails when an open window's inventory outlives the change (mutant: Close removed from To) or only one
  // player's is closed (mutant: Close stops after the first).
  [Fact]
  public void A_change_closes_the_old_inventory_for_everyone() {
    var (world, _, _, player, pos) = Bare();
    PayTop(world, player, pos);
    Board(world, player, pos);
    InventoryBase inventory = Counter(world, pos).Inventory;
    TestPlayer other = world.Player("other", "Other");
    player.Player.InventoryManager.OpenInventory(inventory);
    other.Player.InventoryManager.OpenInventory(inventory);

    TakeOff(world, player, pos);

    Assert.Equal(Bare_, At(world, pos));
    Assert.Empty(inventory.openedByPlayerGUIds);
    Assert.False(player.Player.InventoryManager.HasInventory(inventory));
    Assert.False(other.Player.InventoryManager.HasInventory(inventory));
  }

  // The record the plumb and square leaves on the block at pos.
  private static void Reinforce(
    TestWorld world,
    BlockPos pos,
    TestPlayer holder
  ) {
    world.StartModSystem<ModSystemBlockReinforcement>();
    Block block = world.GetBlock(pos);
    block.BlockBehaviors =
    [
      .. block.BlockBehaviors,
      new BlockBehaviorReinforcable(block),
    ];
    block.CollectibleBehaviors = [.. block.BlockBehaviors];
    byte[] data = SerializerUtil.Serialize(
      new Dictionary<int, BlockReinforcement> {
        [(pos.Y % 32 << 16) | (pos.Z % 32 << 8) | (pos.X % 32)] = new() {
          PlayerUID = holder.Player.PlayerUID,
          Strength = 3,
        },
      }
    );
    world
      .Accessor.GetChunkAtBlockPos(pos)
      .GetModdata("reinforcements")
      .Returns(data);
  }

  // Fails when the client changes the block itself (mutant: the side test removed from Finish or TakeOff).
  [Fact]
  public void A_client_click_changes_nothing() {
    var (world, _, _, player, pos) = Bare();
    PayTop(world, player, pos);
    Hand(player, Plank(world, "oak"), Nails(world));
    world.World.Side.Returns(EnumAppSide.Client);

    Assert.True(Click(world, player, pos));
    Assert.Equal(Bare_, At(world, pos));
    Assert.Equal(2, Held(player).Length);

    world.World.Side.Returns(EnumAppSide.Server);
    Click(world, player, pos);
    Hand(player);
    world.World.Side.Returns(EnumAppSide.Client);
    TakeOff(world, player, pos);
    Assert.Equal(Drawing, At(world, pos));
    Assert.Empty(Held(player));
  }

  // Fails when the bare table leaves out a way it is finished, before or after its top (mutant: the loop over
  // Finishes removed from the info, or ChangeHelp not overridden).
  [Fact]
  public void The_bare_table_names_both_ways_once_its_top_is_on() {
    var (world, block, _, player, pos) = Bare();
    string Info() => block.GetPlacedBlockInfo(world.World, pos, player.Player);
    Assert.DoesNotContain("officetable-info", Info());

    PayTop(world, player, pos);

    Assert.Contains("officetable-info-board", Info());
    Assert.Contains("officetable-info-book", Info());
    Assert.Equal(
      ["iiex:blockhelp-officetable-board", "iiex:blockhelp-officetable-book"],
      Help(world, player, pos)
        .Where(line => line.Contains("officetable"))
        .Distinct()
    );
  }

  // Fails when a finish line shows no material, one line stands for both of the board's, or the book line leaves
  // out the order book.
  [Fact]
  public void The_bare_table_shows_what_each_finish_takes() {
    var (world, block, _, player, pos) = Bare();
    PayTop(world, player, pos);
    Plank(world, "oak");
    Nails(world);
    Book(world);
    world.RegisterItem("iiex:orderbook");

    Assert.Equal(
      [
        "blockhelp-officetable-board game:plank-oak",
        "blockhelp-officetable-board game:metalnailsandstrips-iron",
        "blockhelp-officetable-book game:book-normal-brown iiex:orderbook",
      ],
      block
        .GetPlacedBlockInteractionHelp(
          world.World,
          new BlockSelection { Position = pos.Copy() },
          player.Player
        )
        .Where(line => line.ActionLangCode.Contains("officetable"))
        .Select(line =>
          string.Join(
            " ",
            line.Itemstacks.Select(s => s.Collectible.Code.ToString())
              .Prepend(line.ActionLangCode["iiex:".Length..])
          )
        )
    );
  }

  // Fails when the candles' cell offers to take the board off, with or without candles on it, or another cell
  // stops offering it.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void The_candles_cell_offers_no_take_off(bool fitted) {
    var (world, block, _, player, pos) = Bare();
    PayTop(world, player, pos);
    if (fitted)
      FitCandles(world, player, pos);
    Board(world, player, pos);
    var table = (IFillerInteractionTarget)world.GetBlock(pos);
    string?[] At(int x, int y) =>
      [
        .. table
          .GetFillerInteractionHelp(
            world.World,
            new BlockSelection { Position = pos.Copy() },
            player.Player,
            Cell(block, pos, x, y)
          )
          .Select(line => line.ActionLangCode),
      ];

    Assert.DoesNotContain("iiex:blockhelp-officetable-takeoff", At(1, 1));
    Assert.Contains("iiex:blockhelp-officetable-takeoff", At(1, 0));
  }

  // Fails when a finished table does not say its board comes off.
  [Fact]
  public void A_finished_table_names_the_take_off() {
    var (world, _, _, player, pos) = Bare();
    PayTop(world, player, pos);
    Board(world, player, pos);

    Assert.Contains(
      "iiex:blockhelp-officetable-takeoff",
      Help(world, player, pos)
    );
  }

  private static string[] Help(
    TestWorld world,
    TestPlayer player,
    BlockPos pos
  ) =>
    [
      .. world
        .GetBlock(pos)
        .GetPlacedBlockInteractionHelp(
          world.World,
          new BlockSelection { Position = pos.Copy() },
          player.Player
        )
        .Select(i => i.ActionLangCode)
        .OfType<string>(),
    ];
}
