using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Bills;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Crafting.DesignTable;
using IronIndustryExpanded.Structures.Crafting.Ledger;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The ledger's book as pure state: drafts, orders, history, ticks, rights and the tree.</summary>
public class LedgerBookTests {
  private const string Ann = "uid-ann";
  private const string Bob = "uid-bob";
  private const string Cid = "uid-cid";

  private static LedgerBook Entered(int orders = 1) {
    var book = new LedgerBook();
    for (int i = 0; i < orders; i++) {
      book.AddHead(Ann, "iiex:part", 2);
      Assert.Equal(LedgerOutcome.Changed, book.Enter(Ann, "Ann", 3.5, true));
    }
    return book;
  }

  private static string Json(LedgerBook book) {
    var tree = new TreeAttribute();
    book.ToTree(tree);
    return tree.ToJsonToken();
  }

  // Fails when a draft takes any number of products (mutant: the MaxHeads test dropped), or a full one no longer adds to
  // a line it has.
  [Fact]
  public void A_draft_takes_no_product_past_its_limit() {
    var book = new LedgerBook();
    for (int i = 0; i < LedgerBook.MaxHeads; i++)
      Assert.Equal(LedgerOutcome.Changed, book.AddHead(Ann, "iiex:p" + i, 1));

    Assert.Equal(LedgerOutcome.ManyHeads, book.AddHead(Ann, "iiex:more", 1));
    Assert.Equal(LedgerOutcome.Changed, book.AddHead(Ann, "iiex:p0", 1));

    Assert.Equal(LedgerBook.MaxHeads, book.Draft(Ann)!.Heads.Count);
    Assert.Equal(2, book.Draft(Ann)!.Heads[0].Count);
  }

  // Fails when an order keeps keys of any length and number (mutant: the MaxTicked test dropped), or a full one can no
  // longer be unticked.
  [Fact]
  public void An_order_keeps_no_ticks_past_its_limit() {
    LedgerBook book = Entered();
    string half = new('a', LedgerBook.MaxTicked / 2);
    string rest = new('b', LedgerBook.MaxTicked / 2);
    Assert.Equal(
      LedgerOutcome.Ignored,
      book.Tick("Ann", 1, new string('c', LedgerBook.MaxTicked + 1))
    );
    Assert.Equal(LedgerOutcome.Changed, book.Tick("Ann", 1, half));
    Assert.Equal(LedgerOutcome.Changed, book.Tick("Ann", 1, rest));

    Assert.Equal(LedgerOutcome.Ignored, book.Tick("Ann", 1, "d"));
    Assert.Equal(LedgerOutcome.Changed, book.Tick("Ann", 1, half));

    Assert.Equal(rest, Assert.Single(book.Order(1)!.Ticks).Key);
  }

  #region Saving

  // Fails when a field of an order or a draft is not written, not read, or read into another.
  [Fact]
  public void An_order_survives_the_tree_round_trip_whole() {
    LedgerBook book = Entered(2);
    book.AddHead(Bob, "iiex:a", 3);
    book.AddHead(Bob, "iiex:b", 4);
    book.Choose(Bob, 0, [new BillChoice("iiex:b", "vice|iiex:c")]);
    book.SetText(Bob, "Bearings", "For the wheel");
    book.Enter(Bob, "Bob", 7.25, true);
    book.Take(Cid, "Cid", 3);
    book.Tick("Ann", 3, "head|iiex:a");
    book.Complete(Ann, "Ann", 1, 9.5);
    book.AddHead(Cid, "iiex:c", 5);
    book.SetText(Cid, "Mine", "later");
    var tree = new TreeAttribute();
    book.ToTree(tree);

    var read = new LedgerBook();
    read.AddHead(Ann, "iiex:stale", 1);
    read.FromTree(tree, null!);

    LedgerOrder order = read.Order(3)!;
    Assert.Equal(
      ("Bearings", "For the wheel", Bob, "Bob", Cid, "Cid", 7.25, false),
      (
        order.Title,
        order.Note,
        order.AuthorUid,
        order.Author,
        order.TakerUid,
        order.Taker,
        order.Entered,
        order.Done
      )
    );
    Assert.Equal(
      [new LedgerHead("iiex:a", 3), new LedgerHead("iiex:b", 4)],
      order.Heads
    );
    Assert.Equal("Ann", order.Ticks["head|iiex:a"]);
    LedgerOrder done = Assert.Single(read.History);
    Assert.Equal(
      (1, 9.5, "Ann"),
      (done.Number, done.Completed, done.CompletedBy)
    );
    Assert.Equal(4, read.Next);
    Assert.Equal("Mine", read.Draft(Cid)!.Title);
    Assert.Equal("later", read.Draft(Cid)!.Note);
    Assert.Equal([new LedgerHead("iiex:c", 5)], read.Draft(Cid)!.Heads);
    Assert.Null(read.Draft(Ann));
    Assert.Equal(Json(book), Json(read));
  }

  private static readonly BillChoice[] Picked =
  [
    new("iiex:a", "vice|iiex:c"),
    new("iiex:pipe-*", "iiex:pipe-riveted"),
  ];

  // Fails when a choice of an order is not written, or is read into another order or into a draft.
  [Fact]
  public void The_choices_of_an_order_and_of_a_draft_survive_the_tree() {
    var book = new LedgerBook();
    book.AddHead(Ann, "iiex:a", 1);
    book.Choose(Ann, 0, Picked);
    book.Enter(Ann, "Ann", 1, true);
    book.AddHead(Bob, "iiex:b", 1);
    book.Choose(Bob, 0, [Picked[1]]);
    var tree = new TreeAttribute();
    book.ToTree(tree);

    var read = new LedgerBook();
    read.FromTree(tree, null!);

    Assert.Equal(Picked, read.Order(1)!.Choices);
    Assert.Equal([Picked[1]], read.Draft(Bob)!.Choices);
  }

  // Fails when entering a draft drops its choices or leaves them in the draft that is cleared.
  [Fact]
  public void Entering_a_draft_gives_its_choices_to_the_order() {
    var book = new LedgerBook();
    book.AddHead(Ann, "iiex:a", 1);
    book.Choose(Ann, 0, Picked);

    book.Enter(Ann, "Ann", 1, true);

    Assert.Equal(Picked, Assert.Single(book.Open).Choices);
    Assert.Null(book.Draft(Ann));
  }

  // Fails when a copy to the draft leaves the order's choices behind, or keeps the copier's own.
  [Fact]
  public void Copying_an_order_carries_its_choices_and_drops_the_drafts() {
    var book = new LedgerBook();
    book.AddHead(Ann, "iiex:a", 1);
    book.Choose(Ann, 0, Picked);
    book.Enter(Ann, "Ann", 1, true);
    book.AddHead(Bob, "iiex:b", 1);
    book.Choose(Bob, 0, [new BillChoice("iiex:b", "lathe|iiex:d")]);

    book.CopyToDraft(Bob, 1);

    Assert.Equal(Picked, book.Draft(Bob)!.Choices);
  }

  // Fails when a choice too long to keep, a code left empty or the hundred and first is taken, or the hundredth
  // or a code of the longest length is refused, or a change that changes nothing is called one.
  [Fact]
  public void Choices_are_kept_to_their_caps() {
    var book = new LedgerBook();
    book.AddHead(Ann, "iiex:a", 1);
    string longest = new('x', LedgerBook.MaxChoice);

    Assert.Equal(
      LedgerOutcome.Ignored,
      book.Choose(Ann, 0, [new BillChoice(longest + "x", "w")])
    );
    Assert.Equal(
      LedgerOutcome.Ignored,
      book.Choose(Ann, 0, [new BillChoice("iiex:a", longest + "x")])
    );
    Assert.Equal(
      LedgerOutcome.Changed,
      book.Choose(Ann, 0, [new BillChoice(longest, longest)])
    );
    Assert.Equal(
      LedgerOutcome.Ignored,
      book.Choose(Ann, 0, [new BillChoice(longest, longest)])
    );
    BillChoice[] hundred =
    [
      .. Enumerable
        .Range(0, LedgerBook.MaxChoices)
        .Select(i => new BillChoice("iiex:c" + i, "w")),
    ];
    Assert.Equal(
      LedgerOutcome.Changed,
      book.Choose(Ann, 0, [new BillChoice(longest, "")])
    );
    Assert.Equal(LedgerOutcome.Changed, book.Choose(Ann, 0, hundred[1..]));
    Assert.Equal(LedgerOutcome.Changed, book.Choose(Ann, 0, hundred));
    Assert.Equal(
      LedgerOutcome.ManyChoices,
      book.Choose(Ann, 0, [new BillChoice("iiex:more", "w")])
    );
    Assert.Equal(LedgerBook.MaxChoices, book.Draft(Ann)!.Choices.Count);
    Assert.Equal(
      LedgerOutcome.Changed,
      book.Choose(Ann, 0, [new BillChoice("iiex:c0", "")])
    );
  }

  #endregion

  #region The draft

  // Fails when a second add of a code makes a second line, or the sum passes 999.
  [Fact]
  public void One_code_added_twice_is_one_head_line() {
    var book = new LedgerBook();
    book.AddHead(Ann, "iiex:a", 2);
    book.AddHead(Ann, "iiex:a", 3);
    Assert.Equal([new LedgerHead("iiex:a", 5)], book.Draft(Ann)!.Heads);

    book.AddHead(Ann, "iiex:a", 998);
    Assert.Equal(999, book.Draft(Ann)!.Heads[0].Count);
  }

  // Fails when a count outside 1 to 999 is added or set, or 0 does not take the line out.
  [Fact]
  public void Counts_stay_within_one_and_999_and_zero_removes() {
    var book = new LedgerBook();
    Assert.Equal(LedgerOutcome.Ignored, book.AddHead(Ann, "iiex:a", 0));
    Assert.Equal(LedgerOutcome.Ignored, book.AddHead(Ann, "iiex:a", 1000));
    Assert.Equal(LedgerOutcome.Changed, book.AddHead(Ann, "iiex:a", 999));
    Assert.Equal(LedgerOutcome.Ignored, book.SetCount(Ann, "iiex:a", 1000));
    Assert.Equal(LedgerOutcome.Ignored, book.SetCount(Ann, "iiex:a", -1));
    Assert.Equal(LedgerOutcome.Changed, book.SetCount(Ann, "iiex:a", 7));
    Assert.Equal(7, book.Draft(Ann)!.Heads[0].Count);
    Assert.Equal(
      LedgerOutcome.Ignored,
      book.Choose(Ann, 0, [new BillChoice("", "x")])
    );

    book.SetCount(Ann, "iiex:a", 0);

    Assert.Empty(book.Draft(Ann)!.Heads);
  }

  // Fails when the title or the note is not cut, or an empty text starts a draft.
  [Fact]
  public void Title_and_note_are_cut_at_40_and_200() {
    var book = new LedgerBook();
    Assert.Equal(LedgerOutcome.Ignored, book.SetText(Ann, "", ""));
    Assert.Null(book.Draft(Ann));

    book.SetText(Ann, new string('t', 41), new string('n', 201));

    Assert.Equal(new string('t', 40), book.Draft(Ann)!.Title);
    Assert.Equal(new string('n', 200), book.Draft(Ann)!.Note);
  }

  // Fails when drafts are kept under one name for all players.
  [Fact]
  public void Entering_clears_that_players_draft_and_no_others() {
    var book = new LedgerBook();
    book.AddHead(Ann, "iiex:a", 1);
    book.AddHead(Bob, "iiex:b", 2);

    book.Enter(Ann, "Ann", 0, true);

    Assert.Null(book.Draft(Ann));
    Assert.Equal([new LedgerHead("iiex:b", 2)], book.Draft(Bob)!.Heads);
    Assert.Equal([new LedgerHead("iiex:a", 1)], Assert.Single(book.Open).Heads);
  }

  // Fails when the copy goes to the author's draft, adds to the copier's, or takes his title.
  [Fact]
  public void Copying_fills_the_copiers_draft() {
    LedgerBook book = Entered();
    book.Complete(Ann, "Ann", 1, 4);
    book.AddHead(Bob, "iiex:other", 1);
    book.SetText(Bob, "Bob's", "");

    book.CopyToDraft(Bob, 1);

    Assert.Equal([new LedgerHead("iiex:part", 2)], book.Draft(Bob)!.Heads);
    Assert.Equal("Bob's", book.Draft(Bob)!.Title);
    Assert.Null(book.Draft(Ann));
    Assert.Single(book.History);
  }

  // Fails when a reminder's copy empties the draft.
  [Fact]
  public void An_order_without_products_copies_nothing() {
    var book = new LedgerBook();
    book.SetText(Ann, "Remember", "");
    book.Enter(Ann, "Ann", 0, true);
    book.AddHead(Ann, "iiex:a", 1);

    Assert.Equal(LedgerOutcome.Ignored, book.CopyToDraft(Ann, 1));

    Assert.Single(book.Draft(Ann)!.Heads);
  }

  #endregion

  #region Orders

  // Fails when a draft with only a title is refused, or one with only blanks is written.
  [Fact]
  public void A_title_alone_is_entered_and_blanks_are_not() {
    var book = new LedgerBook();
    book.SetText(Ann, "  ", " ");
    Assert.Equal(LedgerOutcome.Ignored, book.Enter(Ann, "Ann", 0, true));

    book.SetText(Ann, " Order coke ", "");
    Assert.Equal(LedgerOutcome.Changed, book.Enter(Ann, "Ann", 0, true));

    Assert.Equal("Order coke", Assert.Single(book.Open).Title);
  }

  // Fails when the medium is asked for before the full book, or a blank draft is refused aloud.
  [Fact]
  public void Enter_refuses_a_full_book_before_a_missing_medium() {
    LedgerBook book = Entered(30);
    Assert.Equal(LedgerOutcome.Ignored, book.Enter(Ann, "Ann", 0, false));

    book.AddHead(Ann, "iiex:a", 1);
    Assert.Equal(LedgerOutcome.Full, book.Enter(Ann, "Ann", 0, false));
    Assert.Equal(LedgerOutcome.Full, book.Enter(Ann, "Ann", 0, true));

    book.Remove(Ann, 1, false);
    Assert.Equal(LedgerOutcome.NoMedium, book.Enter(Ann, "Ann", 0, false));
    Assert.Equal(LedgerOutcome.Changed, book.Enter(Ann, "Ann", 0, true));
    Assert.Equal(31, book.Open[^1].Number);
  }

  // Fails when a second click does not untick, or the tick loses its name.
  [Fact]
  public void A_tick_toggles_and_keeps_its_name() {
    LedgerBook book = Entered();
    book.Tick("Bob", 1, "head|iiex:part");
    Assert.Equal("Bob", book.Order(1)!.Ticks["head|iiex:part"]);

    book.Tick("Ann", 1, "Bench|Work|iiex:part");
    book.Tick("Ann", 1, "head|iiex:part");

    Assert.Equal(["Bench|Work|iiex:part"], book.Order(1)!.Ticks.Keys);
    Assert.Equal(LedgerOutcome.Ignored, book.Tick("Ann", 1, ""));
  }

  // Fails when a taken order changes hands without a release.
  [Fact]
  public void One_player_has_an_order_at_a_time() {
    LedgerBook book = Entered();
    book.Take(Bob, "Bob", 1);

    Assert.Equal(LedgerOutcome.Ignored, book.Take(Cid, "Cid", 1));
    Assert.Equal("Bob", book.Order(1)!.Taker);

    book.Release(Bob, 1, false);
    Assert.Equal("", book.Order(1)!.Taker);
    Assert.Equal(LedgerOutcome.Ignored, book.Release(Bob, 1, true));
  }

  // Fails when completing leaves the order open, keeps the ticks, or forgets who and when.
  [Fact]
  public void Completing_moves_the_order_and_drops_its_ticks() {
    LedgerBook book = Entered(2);
    book.Tick("Ann", 1, "head|iiex:part");

    book.Complete(Ann, "Ann", 1, 12.25);

    Assert.Equal([2], book.Open.Select(o => o.Number));
    LedgerOrder done = Assert.Single(book.History);
    Assert.Equal(
      (1, "Ann", 12.25),
      (done.Number, done.CompletedBy, done.Completed)
    );
    Assert.Empty(done.Ticks);
  }

  // Fails when the history is unbounded, or drops the order just completed instead of the oldest.
  [Fact]
  public void The_51st_completed_order_drops_the_oldest() {
    var book = new LedgerBook();
    for (int i = 1; i <= 51; i++) {
      book.AddHead(Ann, "iiex:a", 1);
      book.Enter(Ann, "Ann", i, true);
      book.Complete(Ann, "Ann", i, i);
    }

    Assert.Equal(Enumerable.Range(2, 50), book.History.Select(o => o.Number));
  }

  // Fails when a completed order can still be worked on.
  [Fact]
  public void A_completed_order_is_only_copied_or_removed() {
    LedgerBook book = Entered();
    book.Take(Ann, "Ann", 1);
    book.Complete(Ann, "Ann", 1, 4);
    string before = Json(book);

    Assert.Equal(LedgerOutcome.Ignored, book.Tick("Ann", 1, "k"));
    Assert.Equal(LedgerOutcome.Ignored, book.Take(Bob, "Bob", 1));
    Assert.Equal(LedgerOutcome.Ignored, book.Release(Ann, 1, true));
    Assert.Equal(LedgerOutcome.Ignored, book.Complete(Ann, "Ann", 1, 5));
    Assert.Equal(before, Json(book));
    Assert.Equal(LedgerOutcome.Changed, book.Remove(Ann, 1, false));
    Assert.Empty(book.History);
  }

  // Fails when a request for an order removed a moment ago throws or changes anything.
  [Fact]
  public void A_verb_on_a_missing_number_does_nothing() {
    LedgerBook book = Entered();
    string before = Json(book);

    Assert.All(
      new[]
      {
        book.Tick("Ann", 9, "k"),
        book.Take(Ann, "Ann", 9),
        book.Release(Ann, 9, true),
        book.Complete(Ann, "Ann", 9, 1),
        book.Remove(Ann, 9, true),
        book.CopyToDraft(Ann, 9),
      },
      outcome => Assert.Equal(LedgerOutcome.Ignored, outcome)
    );
    Assert.Equal(before, Json(book));
  }

  #endregion

  #region Rights

  // Fails when a row of the rights table changes: Ann wrote the order, Bob took it, Cid did neither.
  [Theory]
  [InlineData(LedgerVerb.Release, Ann, false, true)]
  [InlineData(LedgerVerb.Release, Bob, false, true)]
  [InlineData(LedgerVerb.Release, Cid, false, false)]
  [InlineData(LedgerVerb.Release, Cid, true, true)]
  [InlineData(LedgerVerb.Complete, Ann, false, true)]
  [InlineData(LedgerVerb.Complete, Bob, false, true)]
  [InlineData(LedgerVerb.Complete, Cid, false, false)]
  [InlineData(LedgerVerb.Complete, Cid, true, false)]
  [InlineData(LedgerVerb.Remove, Ann, false, true)]
  [InlineData(LedgerVerb.Remove, Bob, false, false)]
  [InlineData(LedgerVerb.Remove, Cid, false, false)]
  [InlineData(LedgerVerb.Remove, Cid, true, true)]
  [InlineData(LedgerVerb.Tick, Cid, false, true)]
  [InlineData(LedgerVerb.Take, Cid, false, true)]
  [InlineData(LedgerVerb.CopyToDraft, Cid, false, true)]
  public void Rights_follow_the_author_the_taker_and_the_claim(
    LedgerVerb verb,
    string uid,
    bool hasBuild,
    bool may
  ) {
    LedgerBook book = Entered();
    book.Take(Bob, "Bob", 1);

    Assert.Equal(may, LedgerRights.May(verb, book.Order(1), uid, hasBuild));
  }

  #endregion
}

/// <summary>An order saved with a way by its number, read in the loaded world.</summary>
[Collection(SharedIiex.Name)]
public class LedgerBookRouteTests(SharedIiex shared) {
  private IWorldAccessor World => shared.World.World;

  private (string Code, int Number)[] Numbers(bool trusted) =>
    [
      .. World
        .Items.Where(i =>
          i?.Code is { Domain: "iiex" } code && code.Path.StartsWith("diagram-")
        )
        .SelectMany(i => DiagramCatalogue.Uses(World, i))
        .SelectMany(u => u.Products)
        .Select(row => row[0].Collectible.Code.ToString())
        .Distinct()
        .SelectMany(code =>
          Enumerable
            .Range(1, Math.Max(0, Bill.Routes(World, code).Count - 1))
            .Where(n => (Bill.RouteAt(World, code, n) != null) == trusted)
            .Select(n => (code, n))
        ),
    ];

  private LedgerBook Read(params (string Code, int Number)[] heads) {
    var book = new LedgerBook();
    foreach ((string code, _) in heads)
      book.AddHead("uid-ann", code, 1);
    book.Enter("uid-ann", "Ann", 1, true);
    var tree = new TreeAttribute();
    book.ToTree(tree);
    ITreeAttribute rows = tree.GetTreeAttribute("orders")
      .GetTreeAttribute("0")
      .GetTreeAttribute("heads");
    for (int i = 0; i < heads.Length; i++)
      rows.GetTreeAttribute(i.ToString()).SetInt("route", heads[i].Number);
    var read = new LedgerBook();
    read.FromTree(tree, World);
    return read;
  }

  // Fails when a number the ranking left in place is dropped, or a number beyond the ways is read as a way. The
  // ranking's own move of a way is proved by BillExpandTests: no product of this world has one.
  [Fact]
  public void A_number_is_read_as_its_way_only_where_it_can_be_trusted() {
    (string Code, int Number) kept = Numbers(true).First();
    (string Code, int Number) moved = (
      Numbers(true).First(n => n.Code != kept.Code).Code,
      99
    );

    LedgerBook read = Read(kept, moved);

    Assert.Equal(
      [
        new BillChoice(
          kept.Code,
          Bill.Routes(World, kept.Code)[kept.Number].Way
        ),
      ],
      read.Order(1)!.Choices
    );
    Assert.Equal(
      [new LedgerHead(kept.Code, 1), new LedgerHead(moved.Code, 1)],
      read.Order(1)!.Heads
    );
  }

  // Fails when the number is kept in what the book writes next.
  [Fact]
  public void The_number_is_gone_from_what_is_written_next() {
    (string Code, int Number) kept = Numbers(true).First();
    var tree = new TreeAttribute();

    Read(kept).ToTree(tree);

    Assert.DoesNotContain("route", tree.ToJsonToken());
  }
}
