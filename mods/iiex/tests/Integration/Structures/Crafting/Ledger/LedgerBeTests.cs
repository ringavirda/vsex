using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Bills;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Crafting.Ledger;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The order ledger's block entity as the keeper of its book: the medium an order takes, the
/// refusals a player reads, the claim's rights, and the window's requests.</summary>
public class LedgerBeTests {
  private const string Part = "iiex:part";

  private static BlockEntityLedger Ledger(TestWorld world, bool built = true) {
    var ledger = new BlockEntityLedger {
      Pos = new BlockPos(0, 1, 0),
      Block = TestBlocks.Configure(
        new BlockLedger(),
        "iiex:crafting-ledger-n",
        100
      ),
    };
    ledger.DisablePickRangeCheck();
    ledger.Block.BlockEntityBehaviors =
    [
      new BlockEntityBehaviorType { Name = "ExRightClickConstructable" },
    ];
    world.Place(ledger.Pos, ledger.Block, ledger);
    world.Initialize(ledger);
    if (built)
      RccFake.Complete(ledger);
    world.RegisterItem(Part);
    return ledger;
  }

  private static ItemSlot Charcoal(
    TestWorld world,
    BlockEntityLedger ledger,
    int count
  ) {
    ItemSlot slot = ledger.Inventory[BlockEntityLedger.MediumSlot];
    slot.Itemstack = new ItemStack(world.RegisterItem("game:charcoal"), count);
    return slot;
  }

  private static string[] Refusals(TestPlayer player) =>
    [
      .. player
        .Player.ReceivedCalls()
        .Where(c =>
          c.GetMethodInfo().Name == nameof(IServerPlayer.SendIngameError)
        )
        .Select(c => (string)c.GetArguments()[0]!),
    ];

  private static void Claim(TestWorld world, EnumWorldAccessResponse answer) =>
    world
      .World.Claims.TestAccess(
        Arg.Any<IPlayer>(),
        Arg.Any<BlockPos>(),
        EnumBlockAccessFlags.BuildOrBreak
      )
      .Returns(answer);

  // Fails when Enter takes no medium or more than one, or the order is not written.
  [Fact]
  public void Entering_takes_one_charcoal() {
    var world = new TestWorld();
    BlockEntityLedger ledger = Ledger(world);
    ItemSlot medium = Charcoal(world, ledger, 2);
    TestPlayer ann = world.Player("ann", "Ann");
    world.AdvanceDays(3);

    ledger.AddHead(ann.Player, Part, 2);
    ledger.SetText(ann.Player, "Bearings", "");
    ledger.Enter(ann.Player);

    Assert.Equal(1, medium.StackSize);
    Assert.Equal(1, ledger.OpenCount);
    Assert.Equal("Bearings", ledger.LastTitle);
    LedgerOrder order = ledger.Book.Open[0];
    Assert.Equal(("ann", "Ann"), (order.AuthorUid, order.Author));
    Assert.Equal(world.Calendar.TotalDays, order.Entered);
    Assert.Empty(Refusals(ann));
  }

  // Fails when a missing medium is not told, or the draft is lost with the refusal.
  [Fact]
  public void Entering_without_charcoal_says_so_and_keeps_the_draft() {
    var world = new TestWorld();
    BlockEntityLedger ledger = Ledger(world);
    TestPlayer ann = world.Player("ann", "Ann");
    ledger.Enter(ann.Player);
    Assert.Empty(Refusals(ann));

    ledger.AddHead(ann.Player, Part, 2);
    ledger.Enter(ann.Player);

    Assert.Equal(["iiex-ledger-nomedium"], Refusals(ann));
    Assert.Equal(0, ledger.OpenCount);
    Assert.Single(ledger.Book.Draft("ann")!.Heads);
  }

  // Fails when the medium is taken before the book is found full, or a full book is not told.
  [Fact]
  public void A_full_book_takes_no_charcoal() {
    var world = new TestWorld();
    BlockEntityLedger ledger = Ledger(world);
    ItemSlot medium = Charcoal(world, ledger, 32);
    TestPlayer ann = world.Player("ann", "Ann");
    for (int i = 0; i < 31; i++) {
      ledger.AddHead(ann.Player, Part, 1);
      ledger.Enter(ann.Player);
    }

    Assert.Equal(["iiex-ledger-full"], Refusals(ann));
    Assert.Equal(30, ledger.OpenCount);
    Assert.Equal(2, medium.StackSize);
  }

  // Fails when a draft with no room for a product, or an order with none for a choice, is left as it was without a word
  // (mutants: ManyHeads or ManyChoices not told to the player), or a line the full draft has says it too.
  [Fact]
  public void A_full_draft_says_so() {
    var world = new TestWorld();
    BlockEntityLedger ledger = Ledger(world);
    TestPlayer ann = world.Player("ann", "Ann");
    for (int i = 0; i < LedgerBook.MaxHeads; i++)
      ledger.Book.AddHead("ann", "iiex:p" + i, 1);
    world.RegisterItem("iiex:p0");
    ledger.Choose(
      ann.Player,
      0,
      [
        .. Enumerable
          .Range(0, LedgerBook.MaxChoices)
          .Select(i => new BillChoice("iiex:c" + i, "iiex:t")),
      ]
    );

    ledger.AddHead(ann.Player, "iiex:p0", 1);
    Assert.Empty(Refusals(ann));

    ledger.AddHead(ann.Player, Part, 1);
    ledger.Choose(ann.Player, 0, [new BillChoice("iiex:more", "iiex:t")]);

    Assert.Equal(
      ["iiex-ledger-manyproducts", "iiex-ledger-manychoices"],
      Refusals(ann)
    );
    LedgerDraft draft = ledger.Book.Draft("ann")!;
    Assert.Equal(LedgerBook.MaxHeads, draft.Heads.Count);
    Assert.Equal(LedgerBook.MaxChoices, draft.Choices.Count);
  }

  // Fails when a code no collectible has is written into a draft.
  [Fact]
  public void A_code_that_is_not_loaded_is_not_added() {
    var world = new TestWorld();
    BlockEntityLedger ledger = Ledger(world);
    TestPlayer ann = world.Player("ann", "Ann");

    ledger.AddHead(ann.Player, "iiex:gone", 1);
    ledger.AddHead(ann.Player, "", 1);

    Assert.Null(ledger.Book.Draft("ann"));
  }

  // Fails when a stranger completes, or releases or removes without the claim, or the refusal names another rule.
  [Fact]
  public void A_stranger_on_a_claim_is_refused_and_told_why() {
    var world = new TestWorld();
    BlockEntityLedger ledger = Ledger(world);
    Charcoal(world, ledger, 1);
    TestPlayer ann = world.Player("ann", "Ann");
    TestPlayer bob = world.Player("bob", "Bob");
    ledger.AddHead(ann.Player, Part, 1);
    ledger.Enter(ann.Player);
    ledger.Take(ann.Player, 1);
    Claim(world, EnumWorldAccessResponse.LandClaimed);

    ledger.Complete(bob.Player, 1);
    ledger.Release(bob.Player, 1);
    ledger.Remove(bob.Player, 1);

    Assert.Equal(
      ["iiex-ledger-notworker", "iiex-ledger-notyours", "iiex-ledger-notyours"],
      Refusals(bob)
    );
    Assert.Equal("Ann", ledger.Book.Order(1)!.Taker);

    Claim(world, EnumWorldAccessResponse.Granted);
    ledger.Release(bob.Player, 1);
    Assert.Equal("", ledger.Book.Order(1)!.Taker);
    ledger.Remove(bob.Player, 1);
    Assert.Null(ledger.Book.Order(1));
  }

  private static readonly LedgerRequest[] Requests =
  [
    new()
    {
      Verb = LedgerVerb.AddHead,
      Key = Part,
      Count = 3,
    },
    new()
    {
      Verb = LedgerVerb.SetCount,
      Key = Part,
      Count = 4,
    },
    new()
    {
      Verb = LedgerVerb.Choose,
      Of = [Part],
      Takes = ["vice|"],
    },
    new()
    {
      Verb = LedgerVerb.SetText,
      Title = "T",
      Note = "N",
    },
    new() { Verb = LedgerVerb.Enter },
    new() { Verb = LedgerVerb.CopyToDraft, Number = 1 },
    new() { Verb = LedgerVerb.ClearDraft },
    new()
    {
      Verb = LedgerVerb.Tick,
      Number = 1,
      Key = "k",
    },
    new() { Verb = LedgerVerb.Take, Number = 1 },
    new() { Verb = LedgerVerb.Release, Number = 1 },
    new() { Verb = LedgerVerb.Complete, Number = 1 },
    new() { Verb = LedgerVerb.Remove, Number = 1 },
  ];

  private static void Send(
    BlockEntityLedger ledger,
    TestPlayer player,
    LedgerRequest request
  ) =>
    ledger.OnReceivedClientPacket(
      player.Player,
      BlockEntityLedger.PacketIdRequest,
      SerializerUtil.Serialize(request)
    );

  // Fails when two verbs are swapped in the switch, a verb is missing from it, or a field of the body is lost.
  [Fact]
  public void The_request_reaches_its_verb() {
    var world = new TestWorld();
    BlockEntityLedger ledger = Ledger(world);
    Charcoal(world, ledger, 1);
    TestPlayer ann = world.Player("ann", "Ann");
    var states = new List<string>();

    foreach (LedgerRequest request in Requests) {
      Send(ledger, ann, request);
      LedgerDraft? draft = ledger.Book.Draft("ann");
      LedgerOrder? order = ledger.Book.Order(1);
      states.Add(
        $"{request.Verb}: "
          + (
            draft == null
              ? "-"
              : $"{draft.Title}/{draft.Note}/{string.Join(",", draft.Heads.Select(h => $"{h.Count}"))}r{draft.Choices.Count}"
          )
          + (
            order == null
              ? " -"
              : $" {order.Title}/{order.Note} ticks {order.Ticks.Count} taker {order.Taker} done {order.Done}"
          )
      );
    }

    Assert.Equal(
      [
        "AddHead: //3r0 -",
        "SetCount: //4r0 -",
        "Choose: //4r1 -",
        "SetText: T/N/4r1 -",
        "Enter: - T/N ticks 0 taker  done False",
        "CopyToDraft: //4r1 T/N ticks 0 taker  done False",
        "ClearDraft: - T/N ticks 0 taker  done False",
        "Tick: - T/N ticks 1 taker  done False",
        "Take: - T/N ticks 1 taker Ann done False",
        "Release: - T/N ticks 1 taker  done False",
        "Complete: - T/N ticks 0 taker  done True",
        "Remove: - -",
      ],
      states
    );
    Assert.Equal(
      System.Enum.GetValues<LedgerVerb>().Order(),
      Requests.Select(r => r.Verb).Order()
    );
  }

  // Fails when a ledger whose book is not paid takes a request.
  [Fact]
  public void An_unbuilt_ledger_ignores_every_request() {
    var world = new TestWorld();
    BlockEntityLedger ledger = Ledger(world, built: false);
    ItemSlot medium = Charcoal(world, ledger, 1);
    TestPlayer ann = world.Player("ann", "Ann");

    foreach (LedgerRequest request in Requests) {
      Send(ledger, ann, request);
      Assert.Null(ledger.Book.Draft("ann"));
    }

    Assert.Equal(0, ledger.OpenCount + ledger.HistoryCount);
    Assert.Equal("", ledger.LastTitle);
    Assert.Equal(1, medium.StackSize);
  }

  // Fails when a change does not mark the ledger dirty: no client and no save would get it.
  [Fact]
  public void A_change_is_sent_and_an_ignored_request_is_not() {
    var world = new TestWorld();
    BlockEntityLedger ledger = Ledger(world);
    TestPlayer ann = world.Player("ann", "Ann");
    int Marks() =>
      world
        .World.BlockAccessor.ReceivedCalls()
        .Count(c =>
          c.GetMethodInfo().Name == nameof(IBlockAccessor.MarkBlockEntityDirty)
        );
    int before = Marks();

    ledger.SetCount(ann.Player, Part, 2);
    Assert.Equal(before, Marks());

    ledger.AddHead(ann.Player, Part, 2);
    Assert.Equal(before + 1, Marks());
  }

  // Fails when the book is not in the block entity's tree, or the window is not told of a tree on the client.
  [Theory]
  [InlineData(EnumAppSide.Client, 1)]
  [InlineData(EnumAppSide.Server, 0)]
  public void A_tree_brings_the_book_and_tells_the_window(
    EnumAppSide side,
    int raised
  ) {
    var world = new TestWorld();
    BlockEntityLedger ledger = Ledger(world);
    TestPlayer ann = world.Player("ann", "Ann");
    ledger.AddHead(ann.Player, Part, 2);
    var tree = new TreeAttribute();
    ledger.ToTreeAttributes(tree);
    ICoreAPI api =
      side == EnumAppSide.Client
        ? Substitute.For<ICoreClientAPI>()
        : Substitute.For<ICoreServerAPI>();
    api.Side.Returns(side);
    var read = new BlockEntityLedger {
      Pos = ledger.Pos,
      Block = ledger.Block,
      Api = api,
    };
    int told = 0;
    read.BookChanged += () => told++;

    read.FromTreeAttributes(tree, world.World);

    Assert.Equal(raised, told);
    Assert.Equal([new LedgerHead(Part, 2)], read.Book.Draft("ann")!.Heads);
  }
}
