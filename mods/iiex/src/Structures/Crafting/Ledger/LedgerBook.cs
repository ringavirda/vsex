using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Bills;
using ExpandedLib.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace IronIndustryExpanded.Structures.Crafting.Ledger;

/// <summary>One product of a draft or an order.</summary>
/// <param name="Code">A full collectible code.</param>
/// <param name="Count">How many to make, 1 to <see cref="LedgerBook.MaxCount"/>.</param>
public sealed record LedgerHead(string Code, int Count);

/// <summary>The order a player is forming.</summary>
/// <param name="Title">The title, up to <see cref="LedgerBook.MaxTitle"/> characters.</param>
/// <param name="Note">The note, up to <see cref="LedgerBook.MaxNote"/> characters.</param>
/// <param name="Heads">The products, one entry a code.</param>
/// <param name="Choices">What its bill takes in place of the defaults, one entry a code or pattern.</param>
public sealed record LedgerDraft(
  string Title,
  string Note,
  IReadOnlyList<LedgerHead> Heads,
  IReadOnlyList<BillChoice> Choices
) {
  /// <summary>A draft with no text and no products.</summary>
  public static readonly LedgerDraft Empty = new("", "", [], []);

  /// <summary>Whether there is nothing in it to write into the book.</summary>
  public bool Blank =>
    Heads.Count == 0
    && string.IsNullOrWhiteSpace(Title)
    && string.IsNullOrWhiteSpace(Note);
}

/// <summary>An order written in the book, open or completed. A player is kept by uid and by the name he had.</summary>
public sealed record LedgerOrder {
  /// <summary>The order's number in its book, from 1.</summary>
  public int Number { get; init; }

  /// <summary>The title; empty for none.</summary>
  public string Title { get; init; } = "";

  /// <summary>The note; empty for none.</summary>
  public string Note { get; init; } = "";

  public string AuthorUid { get; init; } = "";
  public string Author { get; init; } = "";

  /// <summary>The uid of the player working on it; empty while nobody is.</summary>
  public string TakerUid { get; init; } = "";
  public string Taker { get; init; } = "";

  /// <summary>The calendar's total days when it was entered.</summary>
  public double Entered { get; init; }

  /// <summary>Whether it is in the history.</summary>
  public bool Done { get; init; }

  /// <summary>The calendar's total days when it was completed; 0 while open.</summary>
  public double Completed { get; init; }

  /// <summary>The name of the player who completed it; empty while open.</summary>
  public string CompletedBy { get; init; } = "";

  /// <summary>The products, one entry a code; empty for a reminder.</summary>
  public IReadOnlyList<LedgerHead> Heads { get; init; } = [];

  /// <summary>What its bill takes in place of the defaults, one entry a code or pattern.</summary>
  public IReadOnlyList<BillChoice> Choices { get; init; } = [];

  /// <summary>The name of the player who ticked each line, by the line's key; empty once completed.</summary>
  public IReadOnlyDictionary<string, string> Ticks { get; init; } =
    new Dictionary<string, string>();
}

/// <summary>What came of a request to the book.</summary>
public enum LedgerOutcome {
  /// <summary>Nothing to do: the order is gone, the draft is empty, or the state is already so.</summary>
  Ignored,

  /// <summary>The book changed.</summary>
  Changed,

  /// <summary>Refused: <see cref="LedgerBook.MaxOpen"/> orders are open.</summary>
  Full,

  /// <summary>Refused: there is no drawing medium to write with.</summary>
  NoMedium,

  /// <summary>Refused by <see cref="LedgerRights"/>.</summary>
  Denied,

  /// <summary>Refused: the draft has <see cref="LedgerBook.MaxHeads"/> products.</summary>
  ManyHeads,

  /// <summary>Refused: the order would hold over <see cref="LedgerBook.MaxChoices"/> choices.</summary>
  ManyChoices,
}

/// <summary>The ledger's orders, its history and each player's draft, as pure state: it holds no world and
/// takes the player, the day and his rights from the caller.</summary>
public sealed class LedgerBook : IPersistable {
  /// <summary>The most a product is ordered in.</summary>
  public const int MaxCount = 999;

  /// <summary>The characters a title and a note are cut at.</summary>
  public const int MaxTitle = 40;
  public const int MaxNote = 200;

  /// <summary>The open orders a book holds, and the completed ones it keeps, the latest.</summary>
  public const int MaxOpen = 30;
  public const int MaxHistory = 50;

  /// <summary>The choices a draft or an order holds, and the characters of one's code, pattern or way; more or
  /// longer ones are refused.</summary>
  public const int MaxChoices = 100;
  public const int MaxChoice = 2000;

  /// <summary>The products a draft holds; one more is refused.</summary>
  public const int MaxHeads = 100;

  /// <summary>The characters the keys of an order's ticked lines add up to; a tick past that is refused.</summary>
  public const int MaxTicked = 40_000;

  private readonly List<LedgerOrder> _orders = [];
  private readonly Dictionary<string, LedgerDraft> _drafts = [];

  /// <summary>The number the next order gets.</summary>
  public int Next { get; private set; } = 1;

  /// <summary>The open orders, in the order they were entered.</summary>
  public IReadOnlyList<LedgerOrder> Open => [.. _orders.Where(o => !o.Done)];

  /// <summary>The completed orders, in the order they were completed.</summary>
  public IReadOnlyList<LedgerOrder> History => [.. _orders.Where(o => o.Done)];

  /// <summary>An order by its number, open or completed; null when the book has none.</summary>
  public LedgerOrder? Order(int number) =>
    _orders.FirstOrDefault(o => o.Number == number);

  /// <summary>A player's draft; null when he has none, as after it was entered or cleared.</summary>
  public LedgerDraft? Draft(string uid) => _drafts.GetValueOrDefault(uid);

  #region The draft

  private LedgerDraft DraftOf(string uid) => Draft(uid) ?? LedgerDraft.Empty;

  /// <summary>Adds a product to a player's draft, to its line if the draft has the code.</summary>
  /// <param name="uid">The player.</param>
  /// <param name="code">A full collectible code.</param>
  /// <param name="count">1 to <see cref="MaxCount"/>, else nothing is added; the line's sum stops at that
  /// too.</param>
  /// <returns>ManyHeads for a new code past <see cref="MaxHeads"/>.</returns>
  public LedgerOutcome AddHead(string uid, string code, int count) {
    if (code.Length == 0 || count < 1 || count > MaxCount)
      return LedgerOutcome.Ignored;
    LedgerDraft draft = DraftOf(uid);
    LedgerHead? held = draft.Heads.FirstOrDefault(h => h.Code == code);
    if (held != null)
      return SetCount(uid, code, Math.Min(held.Count + count, MaxCount));
    if (draft.Heads.Count >= MaxHeads)
      return LedgerOutcome.ManyHeads;
    _drafts[uid] = draft with {
      Heads = [.. draft.Heads, new LedgerHead(code, count)],
    };
    return LedgerOutcome.Changed;
  }

  /// <summary>Sets the count of a product in a player's draft; 0 takes it out.</summary>
  public LedgerOutcome SetCount(string uid, string code, int count) =>
    count < 0 || count > MaxCount
      ? LedgerOutcome.Ignored
      : ChangeHead(
        uid,
        code,
        h => count == 0 ? null : h with { Count = count }
      );

  /// <summary>Sets what the bill of an open order or of a player's draft takes in place of its
  /// defaults.</summary>
  /// <param name="uid">The player.</param>
  /// <param name="number">The order; 0 for the player's draft.</param>
  /// <param name="choices">The choices, an empty <see cref="BillChoice.Take"/> for the default.</param>
  public LedgerOutcome Choose(
    string uid,
    int number,
    IReadOnlyList<BillChoice> choices
  ) {
    if (
      (number == 0 ? Draft(uid)?.Choices : Order(number)?.Choices)
      is not { } held
    )
      return LedgerOutcome.Ignored;
    Dictionary<string, string> chosen = held.ToDictionary(
      c => c.Of,
      c => c.Take
    );
    foreach (BillChoice choice in choices)
      if (
        choice.Of.Length is 0 or > MaxChoice
        || choice.Take.Length > MaxChoice
      )
        return LedgerOutcome.Ignored;
      else if (choice.Take.Length == 0)
        chosen.Remove(choice.Of);
      else
        chosen[choice.Of] = choice.Take;
    BillChoice[] changed =
    [
      .. chosen.Select(c => new BillChoice(c.Key, c.Value)),
    ];
    if (changed.Length > MaxChoices)
      return LedgerOutcome.ManyChoices;
    if (changed.SequenceEqual(held))
      return LedgerOutcome.Ignored;
    if (number != 0)
      return Change(number, order => order with { Choices = changed });
    _drafts[uid] = Draft(uid)! with { Choices = changed };
    return LedgerOutcome.Changed;
  }

  private LedgerOutcome ChangeHead(
    string uid,
    string code,
    System.Func<LedgerHead, LedgerHead?> change
  ) {
    if (Draft(uid) is not { } draft)
      return LedgerOutcome.Ignored;
    LedgerHead? held = draft.Heads.FirstOrDefault(h => h.Code == code);
    if (held == null)
      return LedgerOutcome.Ignored;
    LedgerHead? changed = change(held);
    if (changed == held)
      return LedgerOutcome.Ignored;
    LedgerHead[] heads =
    [
      .. draft.Heads.Select(h => h == held ? changed : h).OfType<LedgerHead>(),
    ];
    _drafts[uid] = draft with {
      Heads = heads,
      Choices = heads.Length == 0 ? [] : draft.Choices,
    };
    return LedgerOutcome.Changed;
  }

  /// <summary>Sets the title and note of a player's draft, cut at <see cref="MaxTitle"/> and
  /// <see cref="MaxNote"/>. Two empty texts start no draft.</summary>
  public LedgerOutcome SetText(string uid, string title, string note) {
    LedgerDraft draft = DraftOf(uid);
    LedgerDraft changed = draft with {
      Title = Cut(title, MaxTitle),
      Note = Cut(note, MaxNote),
    };
    if (changed == draft)
      return LedgerOutcome.Ignored;
    _drafts[uid] = changed;
    return LedgerOutcome.Changed;
  }

  private static string Cut(string text, int length) =>
    text.Length > length ? text[..length] : text;

  /// <summary>Drops a player's draft.</summary>
  public LedgerOutcome ClearDraft(string uid) =>
    _drafts.Remove(uid) ? LedgerOutcome.Changed : LedgerOutcome.Ignored;

  /// <summary>Replaces the products and choices of a player's draft with those of an order, open or
  /// completed; the draft's title and note stay. An order without products copies nothing.</summary>
  public LedgerOutcome CopyToDraft(string uid, int number) {
    if (Order(number) is not { Heads.Count: > 0 } order)
      return LedgerOutcome.Ignored;
    _drafts[uid] = DraftOf(uid) with {
      Heads = order.Heads,
      Choices = order.Choices,
    };
    return LedgerOutcome.Changed;
  }

  #endregion

  #region Orders

  /// <summary>Writes a player's draft into the book as an open order and drops the draft.</summary>
  /// <param name="uid">The player.</param>
  /// <param name="name">His name.</param>
  /// <param name="day">The calendar's total days.</param>
  /// <param name="hasMedium">Whether there is a drawing medium to write with; the caller takes it when the
  /// book changed.</param>
  /// <returns>Ignored for a blank draft, then Full, then NoMedium, else Changed.</returns>
  public LedgerOutcome Enter(
    string uid,
    string name,
    double day,
    bool hasMedium
  ) {
    LedgerDraft draft = DraftOf(uid);
    if (draft.Blank)
      return LedgerOutcome.Ignored;
    if (_orders.Count(o => !o.Done) >= MaxOpen)
      return LedgerOutcome.Full;
    if (!hasMedium)
      return LedgerOutcome.NoMedium;
    _orders.Add(
      new LedgerOrder {
        Number = Next++,
        Title = draft.Title.Trim(),
        Note = draft.Note.Trim(),
        AuthorUid = uid,
        Author = name,
        Entered = day,
        Heads = draft.Heads,
        Choices = draft.Choices,
      }
    );
    _drafts.Remove(uid);
    return LedgerOutcome.Changed;
  }

  /// <summary>Ticks a line of an open order in the player's name, or unticks it, whoever ticked it.</summary>
  /// <param name="name">The player's name.</param>
  /// <param name="number">The order.</param>
  /// <param name="key">The line's key.</param>
  /// <returns>Ignored for an empty key and for a new tick past <see cref="MaxTicked"/>.</returns>
  public LedgerOutcome Tick(string name, int number, string key) {
    if (
      key.Length == 0
      || (
        Order(number) is { } ticked
        && !ticked.Ticks.ContainsKey(key)
        && ticked.Ticks.Keys.Sum(k => k.Length) + key.Length > MaxTicked
      )
    )
      return LedgerOutcome.Ignored;
    return Change(
      number,
      order => {
        var ticks = new Dictionary<string, string>(order.Ticks);
        if (!ticks.Remove(key))
          ticks[key] = name;
        return order with { Ticks = ticks };
      }
    );
  }

  /// <summary>Marks an open order nobody has taken as taken by the player.</summary>
  public LedgerOutcome Take(string uid, string name, int number) =>
    Order(number) is { TakerUid.Length: 0 }
      ? Change(number, o => o with { TakerUid = uid, Taker = name })
      : LedgerOutcome.Ignored;

  /// <summary>Clears who has taken an open order.</summary>
  /// <param name="uid">The player who asks.</param>
  /// <param name="number">The order.</param>
  /// <param name="hasBuild">Whether he may build at the ledger.</param>
  public LedgerOutcome Release(string uid, int number, bool hasBuild) {
    if (Order(number) is not { Done: false, TakerUid.Length: > 0 } order)
      return LedgerOutcome.Ignored;
    if (!LedgerRights.May(LedgerVerb.Release, order, uid, hasBuild))
      return LedgerOutcome.Denied;
    return Change(number, o => o with { TakerUid = "", Taker = "" });
  }

  /// <summary>Moves an open order to the history, drops its ticks, and drops the oldest completed order past
  /// <see cref="MaxHistory"/>.</summary>
  /// <param name="uid">The player who asks.</param>
  /// <param name="name">His name.</param>
  /// <param name="number">The order.</param>
  /// <param name="day">The calendar's total days.</param>
  public LedgerOutcome Complete(string uid, string name, int number, double day) {
    if (Order(number) is not { Done: false } order)
      return LedgerOutcome.Ignored;
    if (!LedgerRights.May(LedgerVerb.Complete, order, uid, false))
      return LedgerOutcome.Denied;
    _orders.Remove(order);
    _orders.Add(
      order with {
        Done = true,
        Completed = day,
        CompletedBy = name,
        Ticks = new Dictionary<string, string>(),
      }
    );
    while (_orders.Count(o => o.Done) > MaxHistory)
      _orders.Remove(_orders.First(o => o.Done));
    return LedgerOutcome.Changed;
  }

  /// <summary>Deletes an order, open or completed.</summary>
  /// <param name="uid">The player who asks.</param>
  /// <param name="number">The order.</param>
  /// <param name="hasBuild">Whether he may build at the ledger.</param>
  public LedgerOutcome Remove(string uid, int number, bool hasBuild) {
    if (Order(number) is not { } order)
      return LedgerOutcome.Ignored;
    if (!LedgerRights.May(LedgerVerb.Remove, order, uid, hasBuild))
      return LedgerOutcome.Denied;
    _orders.Remove(order);
    return LedgerOutcome.Changed;
  }

  private LedgerOutcome Change(
    int number,
    System.Func<LedgerOrder, LedgerOrder> change
  ) {
    int at = _orders.FindIndex(o => o.Number == number && !o.Done);
    if (at < 0)
      return LedgerOutcome.Ignored;
    _orders[at] = change(_orders[at]);
    return LedgerOutcome.Changed;
  }

  #endregion

  #region Saving

  /// <summary>Whether there is nothing written in the book: no order, open or completed, and no draft with a
  /// text or a product.</summary>
  public bool IsBlank =>
    _orders.Count == 0 && _drafts.Values.All(draft => draft.Blank);

  /// <inheritdoc/>
  public void ToTree(ITreeAttribute tree) {
    tree.SetInt("next", Next);
    tree["orders"] = Rows(
      _orders,
      (row, order) => {
        row.SetInt("number", order.Number);
        row.SetString("title", order.Title);
        row.SetString("note", order.Note);
        row.SetString("authorUid", order.AuthorUid);
        row.SetString("author", order.Author);
        row.SetString("takerUid", order.TakerUid);
        row.SetString("taker", order.Taker);
        row.SetDouble("entered", order.Entered);
        row.SetBool("done", order.Done);
        row.SetDouble("completed", order.Completed);
        row.SetString("completedBy", order.CompletedBy);
        row["heads"] = HeadRows(order.Heads);
        row["choices"] = ChoiceRows(order.Choices);
        row["ticks"] = Rows(
          order.Ticks,
          (tick, entry) => {
            tick.SetString("key", entry.Key);
            tick.SetString("by", entry.Value);
          }
        );
      }
    );
    tree["drafts"] = Rows(
      _drafts,
      (row, entry) => {
        row.SetString("uid", entry.Key);
        row.SetString("title", entry.Value.Title);
        row.SetString("note", entry.Value.Note);
        row["heads"] = HeadRows(entry.Value.Heads);
        row["choices"] = ChoiceRows(entry.Value.Choices);
      }
    );
  }

  /// <inheritdoc/>
  /// <remarks>A product whose item is no longer loaded is kept. A way once saved by its number is read as the
  /// choice of that way in <paramref name="world"/>, or dropped for the default way where
  /// <see cref="Bill.RouteAt"/> cannot trust the number.</remarks>
  public void FromTree(ITreeAttribute tree, IWorldAccessor world) {
    Next = Math.Max(1, tree.GetInt("next"));
    _orders.Clear();
    foreach (ITreeAttribute row in Rows(tree, "orders"))
      _orders.Add(
        new LedgerOrder {
          Number = row.GetInt("number"),
          Title = row.GetString("title", ""),
          Note = row.GetString("note", ""),
          AuthorUid = row.GetString("authorUid", ""),
          Author = row.GetString("author", ""),
          TakerUid = row.GetString("takerUid", ""),
          Taker = row.GetString("taker", ""),
          Entered = row.GetDouble("entered"),
          Done = row.GetBool("done"),
          Completed = row.GetDouble("completed"),
          CompletedBy = row.GetString("completedBy", ""),
          Heads = Heads(row),
          Choices = Choices(row, world),
          Ticks = Rows(row, "ticks")
            .ToDictionary(t => t.GetString("key"), t => t.GetString("by", "")),
        }
      );
    _drafts.Clear();
    foreach (ITreeAttribute row in Rows(tree, "drafts"))
      _drafts[row.GetString("uid", "")] = new LedgerDraft(
        row.GetString("title", ""),
        row.GetString("note", ""),
        Heads(row),
        Choices(row, world)
      );
  }

  private static TreeAttribute Rows<T>(
    IEnumerable<T> entries,
    Action<TreeAttribute, T> write
  ) {
    var rows = new TreeAttribute();
    foreach (T entry in entries) {
      var row = new TreeAttribute();
      write(row, entry);
      rows[rows.Count.ToString()] = row;
    }
    return rows;
  }

  private static IEnumerable<ITreeAttribute> Rows(
    ITreeAttribute tree,
    string key
  ) {
    if (tree.GetTreeAttribute(key) is not { } rows)
      yield break;
    for (int i = 0; rows.GetTreeAttribute(i.ToString()) is { } row; i++)
      yield return row;
  }

  private static TreeAttribute HeadRows(IReadOnlyList<LedgerHead> heads) =>
    Rows(
      heads,
      (row, head) => {
        row.SetString("code", head.Code);
        row.SetInt("count", head.Count);
      }
    );

  private static IReadOnlyList<LedgerHead> Heads(ITreeAttribute row) =>
    [
      .. Rows(row, "heads")
        .Select(h => new LedgerHead(
          h.GetString("code", ""),
          h.GetInt("count", 1)
        )),
    ];

  private static TreeAttribute ChoiceRows(IReadOnlyList<BillChoice> choices) =>
    Rows(
      choices,
      (row, choice) => {
        row.SetString("of", choice.Of);
        row.SetString("take", choice.Take);
      }
    );

  private static IReadOnlyList<BillChoice> Choices(
    ITreeAttribute row,
    IWorldAccessor world
  ) =>
    [
      .. Rows(row, "choices")
        .Select(c => new BillChoice(
          c.GetString("of", ""),
          c.GetString("take", "")
        ))
        .Concat(
          Rows(row, "heads")
            .Where(h => h.GetInt("route") > 0)
            .SelectMany(h => Numbered(h, world))
        ),
    ];

  private static IEnumerable<BillChoice> Numbered(
    ITreeAttribute head,
    IWorldAccessor world
  ) {
    string code = head.GetString("code", "");
    return Bill.RouteAt(world, code, head.GetInt("route")) is { } way
      ? [new BillChoice(code, way.Way)]
      : [];
  }

  #endregion
}
