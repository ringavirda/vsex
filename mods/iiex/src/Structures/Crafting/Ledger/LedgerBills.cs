using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ExpandedLib;
using ExpandedLib.Bills;
using IronIndustryExpanded.Compat;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace IronIndustryExpanded.Structures.Crafting.Ledger;

/// <summary>The bill of a draft's or an order's products, read and ready to show.</summary>
/// <param name="Lines">The headings and lines, in the handbook's own text, with the lines of the bloomery, the
/// puddling furnace and the blast furnace the handbook leaves out.</param>
/// <param name="Keys">For each line the key it is ticked by, <c>department|kind|code</c>; empty for a heading
/// and for a byproduct, which are not work.</param>
/// <param name="Adds">For each line how many of its code a click adds to the draft; 0 for a line that cannot
/// be ordered: headings, Stores, the bloomery, the furnaces, byproducts, the products themselves and codes nothing
/// makes.</param>
/// <param name="Options">For each line the sources it may be switched between; empty for a line with one
/// source.</param>
/// <param name="Ways">The ways to make each product, by its code; none for a code nothing makes.</param>
public sealed record LedgerBill(
  IReadOnlyList<BillTextLine> Lines,
  IReadOnlyList<string> Keys,
  IReadOnlyList<int> Adds,
  IReadOnlyList<IReadOnlyList<BillOption>> Options,
  IReadOnlyDictionary<string, IReadOnlyList<BillWay>> Ways
);

/// <summary>Reads from the bill engine for the ledger's window off the main thread, one read at a time, so
/// the window never waits for the engine's first read of a world. Used from the main thread only.</summary>
public sealed class LedgerBills : IDisposable {
  private const int MaxPurposes = 6;

  private readonly ICoreClientAPI _capi;
  private readonly Action<Action> _run;
  private readonly Action<Action> _post;
  private readonly Dictionary<string, object> _read = [];
  private readonly Dictionary<string, List<Action>> _waiting = [];
  private readonly Queue<(
    string Key,
    System.Func<IWorldAccessor, object> Read,
    object Failed
  )> _queue = new();
  private bool _running;
  private bool _disposed;

  /// <param name="capi">The client api whose world is read.</param>
  /// <param name="run">Starts a job on a worker thread; by default <c>TyronThreadPool.QueueTask</c>.</param>
  /// <param name="post">Hands a job back to the main thread; by default the client's
  /// <c>EnqueueMainThreadTask</c>.</param>
  public LedgerBills(
    ICoreClientAPI capi,
    Action<Action>? run = null,
    Action<Action>? post = null
  ) {
    _capi = capi;
    _run = run ?? (job => TyronThreadPool.QueueTask(job, "iiex.LedgerBills"));
    _post =
      post
      ?? (job => capi.Event.EnqueueMainThreadTask(job, "iiex.LedgerBills"));
  }

  /// <summary>Whether the bill engine knows a way to make a collectible.</summary>
  /// <param name="code">A full collectible code.</param>
  /// <param name="ready">Called once on the main thread when the answer is read, if this call returned
  /// null, however often the same callback asked; dropped by <see cref="Dispose"/>.</param>
  /// <returns>True when <c>Bill.Routes</c> has any maker, false when it has none, null until the read
  /// is done.</returns>
  public bool? Made(string code, Action ready) =>
    (bool?)Ask(
      "made " + code,
      world => Bill.Routes(world, code).Count > 0,
      false,
      ready
    );

  /// <summary>The one bill of several products, kept for as long as the window lives.</summary>
  /// <param name="heads">The products. One whose item is not loaded is listed as having no way to make
  /// it.</param>
  /// <param name="choices">What the bill takes in place of its defaults.</param>
  /// <param name="ready">Called once on the main thread when the bill is read, if this call returned null,
  /// however often the same callback asked; dropped by <see cref="Dispose"/>.</param>
  /// <returns>The bill, without lines when the engine failed on it, which is logged; null until the read is
  /// done and after <see cref="Dispose"/>.</returns>
  public LedgerBill? Get(
    IReadOnlyList<LedgerHead> heads,
    IReadOnlyList<BillChoice> choices,
    Action ready
  ) =>
    (LedgerBill?)Ask(
      "bill "
        + string.Join(
          " ",
          heads
            .Select(h => $"{h.Code}*{h.Count}")
            .Concat(choices.Select(c => $"{c.Of}@{c.Take}"))
        ),
      world => Read(world, heads, choices),
      new LedgerBill(
        [],
        [],
        [],
        [],
        new Dictionary<string, IReadOnlyList<BillWay>>()
      ),
      ready
    );

  private static LedgerBill Read(
    IWorldAccessor world,
    IReadOnlyList<LedgerHead> heads,
    IReadOnlyList<BillChoice> choices
  ) {
    Dictionary<string, IReadOnlyList<BillWay>> ways = heads.ToDictionary(
      h => h.Code,
      h => BillText.Ways(world, h.Code)
    );
    IReadOnlyList<BillLine> bill = BlastFurnaceBill.WithSmelt(
      BloomeryBill.WithIron(
        world,
        Bill.Expand(
          world,
          [.. heads.Select(h => new BillHead(h.Code, h.Count))],
          choices
        ),
        choices
      ),
      IronOreCompat.NamedOre(world.Api.ModLoader.IsModEnabled)
    );
    IReadOnlyList<BillTextLine> lines = BillText.Lines(world, bill);
    return new LedgerBill(
      lines,
      [.. lines.Select(l => Key(l.Line))],
      [
        .. lines.Select(l =>
          l.Line == null || ways.ContainsKey(l.Line.Code)
            ? 0
            : Adds(world, l.Line)
        ),
      ],
      [
        .. lines.Select(l =>
          l.Line == null
            ? []
            : BloomeryBill.Options(l.Line, choices)
              ?? BillText.Options(world, l.Line, choices)
        ),
      ],
      ways
    );
  }

  /// <summary>What a bill line is for, as a tooltip line: the lines that need it with what they take, the
  /// largest first, six at most and the count of the rest; before them what the ore line takes for ore.</summary>
  /// <param name="world">The world whose lang and collectibles name the lines.</param>
  /// <param name="line">A bill line, or null for a heading.</param>
  /// <returns>The text; empty for a heading and for a line nothing else needs.</returns>
  public static string Purpose(IWorldAccessor world, BillLine? line) {
    if (line?.For is not { Count: > 0 } links)
      return "";
    string hint = BloomeryBill.OreHint(line);
    BillFor[] shown =
    [
      .. links.OrderByDescending(l => l.Count).Take(MaxPurposes),
    ];
    string list = string.Join(
      ", ",
      shown.Select(l => {
        string stack = Lang.Get(
            ExlibLang.ConstructionInfoStack,
            (l.Crafts > 0 ? l.Crafts : l.Count).ToString(
              "0.##",
              CultureInfo.InvariantCulture
            ),
            BillText.Called(world, l.Code)
          )
          .Trim();
        return l.Crafts > 0
          ? Lang.Get(
            "iiex:ledger-forunits",
            l.Count.ToString("0.##", CultureInfo.InvariantCulture),
            stack
          )
          : stack;
      })
    );
    if (links.Count > shown.Length)
      list += " " + Lang.Get("iiex:ledger-formore", links.Count - shown.Length);
    string purpose = Lang.Get("iiex:ledger-for", list);
    return hint.Length == 0 ? purpose : hint + "\n" + purpose;
  }

  /// <summary>The key a product's own line of an order is ticked by.</summary>
  public static string HeadKey(string code) => "head|" + code;

  private static string Key(BillLine? line) =>
    line == null || line.Kind == BillLineKind.Byproduct
      ? ""
      : $"{line.Department}|{line.Kind}|{line.Code}";

  private static int Adds(IWorldAccessor world, BillLine line) {
    if (
      line.Department
        is BillDepartment.Stores
          or BillDepartment.Bloomery
          or BillDepartment.Puddling
          or BillDepartment.Cupola
      || line.Kind is not (BillLineKind.Work or BillLineKind.Kept)
      || line.Code.Contains('*')
    )
      return 0;
    var at = new AssetLocation(line.Code);
    if (world.GetItem(at) == null && world.GetBlock(at) == null)
      return 0;
    if (Bill.Routes(world, line.Code).Count == 0)
      return 0;
    if (line.Kind == BillLineKind.Kept)
      return 1;
    return Math.Clamp(
      (int)Math.Ceiling(line.Needed > 0 ? line.Needed : line.Pieces),
      1,
      LedgerBook.MaxCount
    );
  }

  private object? Ask(
    string key,
    System.Func<IWorldAccessor, object> read,
    object failed,
    Action ready
  ) {
    if (_disposed)
      return null;
    if (_read.TryGetValue(key, out object? answer))
      return answer;
    if (_waiting.TryGetValue(key, out List<Action>? callbacks)) {
      if (!callbacks.Contains(ready))
        callbacks.Add(ready);
    } else {
      _waiting[key] = [ready];
      _queue.Enqueue((key, read, failed));
      Pump();
    }
    return _read.GetValueOrDefault(key);
  }

  private void Pump() {
    if (_running || _queue.Count == 0)
      return;
    _running = true;
    var (key, read, failed) = _queue.Dequeue();
    IWorldAccessor world = _capi.World;
    _run(() => {
      object answer;
      try {
        answer = read(world);
      } catch (Exception e) {
        world.Logger.Error("Ledger: reading the {0} failed: {1}", key, e);
        answer = failed;
      }
      _post(() => Finish(key, answer));
    });
  }

  private void Finish(string key, object answer) {
    if (_disposed)
      return;
    _read[key] = answer;
    _running = false;
    List<Action> callbacks = _waiting[key];
    _waiting.Remove(key);
    foreach (Action ready in callbacks)
      ready();
    Pump();
  }

  /// <summary>Drops every pending read: nothing is called back after this.</summary>
  public void Dispose() {
    _disposed = true;
    _waiting.Clear();
    _queue.Clear();
  }
}
