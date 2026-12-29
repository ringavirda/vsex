using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ExpandedLib.Bills;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Crafting;
using IronIndustryExpanded.BlockStructures.Crafting.Gui;
using IronIndustryExpanded.BlockStructures.Crafting.Ledger;
using IronIndustryExpanded.BlockStructures.Furnaces;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The worker and the main thread of a <see cref="LedgerBills"/>, run at once or held.</summary>
internal sealed class HeldJobs {
  public readonly List<Action> Run = [];
  public readonly List<Action> Post = [];

  public bool Deferred { get; init; }

  /// <summary>Jobs given to the worker so far.</summary>
  public int Started { get; private set; }

  public LedgerBills Bills(WindowRig rig) =>
    new(
      rig.Api,
      job => {
        Started++;
        Take(job, Run);
      },
      job => Take(job, Post)
    );

  private void Take(Action job, List<Action> into) {
    if (Deferred)
      into.Add(job);
    else
      job();
  }

  public void Drain() {
    while (Run.Count + Post.Count > 0) {
      List<Action> now = [.. Run, .. Post];
      Run.Clear();
      Post.Clear();
      foreach (Action job in now)
        job();
    }
  }
}

/// <summary>The ledger window's reads of the bill engine: off the main thread, one at a time, each once, and
/// what a bill line adds to a draft.</summary>
[Collection(SharedIiex.Name)]
public class LedgerBillsTests(SharedIiex shared) {
  private IWorldAccessor World => shared.World.World;

  private IReadOnlyList<ItemStack> Products(string diagram) =>
    [
      .. DiagramCatalogue
        .Uses(World, World.GetItem(new AssetLocation(diagram)))
        .SelectMany(u => u.Products)
        .Select(row => row[0]),
    ];

  private ItemStack BearingProduct() =>
    Products("iiex:diagram-bearing-plain")
      .Single(p => StationListPane.RowText(p) == "Plain bearing");

  private LedgerHead[] Heads() =>
    [
      new(BearingProduct().Collectible.Code.ToString(), 2),
      new(
        Products("iiex:diagram-molten-canal")[0].Collectible.Code.ToString(),
        4
      ),
    ];

  private IReadOnlyList<(string Product, BillOption[] Options)> Switches() =>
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
          Bill.Expand(World, code, 1)
            .Select(line => BillText.Options(World, line, []))
            .Where(options => options.Count > 1)
            .Select(options => (code, options.ToArray()))
        ),
    ];

  // Fails when an option of a product's bill names a code, pattern or way the book would refuse: too long to be
  // kept, so the click is ignored and the line stays as it was.
  [Fact]
  public void No_option_of_a_product_passes_what_the_book_keeps() {
    (string Product, BillOption[] Options)[] switches = [.. Switches()];

    Assert.NotEmpty(switches);
    Assert.All(
      switches.SelectMany(s => s.Options).SelectMany(o => o.Choices),
      c => {
        Assert.InRange(c.Of.Length, 1, LedgerBook.MaxChoice);
        Assert.InRange(c.Take.Length, 0, LedgerBook.MaxChoice);
      }
    );
  }

  // Fails when two sources of one line read the same, so a player cannot tell which a click changes to, or when
  // no source of a line is the current one or two are.
  [Fact]
  public void Every_option_of_a_line_has_a_name_of_its_own() {
    foreach ((string product, BillOption[] options) in Switches()) {
      Assert.True(
        options.Select(o => o.Text).Distinct().Count() == options.Length,
        $"{product}: {string.Join(" | ", options.Select(o => o.Text))}"
      );
      Assert.Equal(1, options.Count(o => o.Current));
      Assert.All(options, o => Assert.NotEqual("", o.Text.Trim()));
    }
  }

  // Fails when the tooltip lists all eight lines, in their own order, or hides how many it left out.
  [Fact]
  public void A_lines_purpose_names_the_six_largest_and_counts_the_rest() {
    using WindowRig rig = WindowTestRig.Open(World, 1f, "en", null);
    string[] metals =
    [
      "iron",
      "copper",
      "tin",
      "zinc",
      "bismuth",
      "lead",
      "silver",
      "gold",
    ];
    BillLine line = new(
      BillDepartment.Stores,
      BillLineKind.Store,
      "game:ingot-iron",
      9,
      "",
      For:
      [
        .. metals.Select(
          (m, i) =>
            new BillFor(
              BillDepartment.Smithy,
              BillLineKind.Work,
              "game:ingot-" + m,
              i + 1
            )
        ),
      ]
    );

    string purpose = LedgerBills.Purpose(World, line);

    string[] shown =
    [
      .. metals
        .Reverse()
        .Take(6)
        .Select(
          (m, i) => $"{8 - i}x {BillText.Called(World, "game:ingot-" + m)}"
        ),
    ];
    Assert.Equal(
      Lang.Get(
        "iiex:ledger-for",
        string.Join(", ", shown) + " " + Lang.Get("iiex:ledger-formore", 2)
      ),
      purpose
    );
    Assert.Equal("", LedgerBills.Purpose(World, line with { For = null }));
    Assert.Equal("", LedgerBills.Purpose(World, null));
  }

  // Fails when a line counted in units reads its units as castings ("5300x Lathe Bed Section Casting"
  // for 2 ordered) or drops the number of castings the units are for.
  [Fact]
  public void A_melt_lines_purpose_gives_units_for_the_castings_ordered() {
    using WindowRig rig = WindowTestRig.Open(World, 1f, "en", null);
    IReadOnlyList<BillLine> bill = Bill.Expand(World, "iiex:castbedsection", 2);

    BillLine melt = Assert.Single(bill, l => l.Code == CupolaBill.CastIron);
    BillFor link = Assert.Single(melt.For!);
    Assert.Equal(2d, link.Crafts);
    string units = melt.Count.ToString("0.##", CultureInfo.InvariantCulture);
    Assert.Equal(
      $"Needed for: {units} u for 2x {BillText.Called(World, "iiex:castbedsection")}",
      LedgerBills.Purpose(World, melt)
    );
    Assert.Equal(
      Lang.Get(
        "iiex:ledger-for",
        Lang.Get(
          "iiex:ledger-forunits",
          units,
          "2x " + BillText.Called(World, "iiex:castbedsection")
        )
      ),
      LedgerBills.Purpose(World, melt)
    );
  }

  // Fails when the answer is returned before it is read, or never called back once it is.
  [Fact]
  public void A_read_answers_null_then_calls_back_on_the_main_thread() {
    using WindowRig rig = WindowTestRig.Open(World, 1f, "en", null);
    var jobs = new HeldJobs { Deferred = true };
    using LedgerBills bills = jobs.Bills(rig);
    string code = BearingProduct().Collectible.Code.ToString();
    int ready = 0;

    Assert.Null(bills.Made(code, () => ready++));
    Assert.Equal(1, jobs.Run.Count);
    Assert.Equal(0, jobs.Post.Count);
    Assert.Equal(0, ready);

    jobs.Drain();

    Assert.Equal(1, ready);
    Assert.True(bills.Made(code, () => ready++));
  }

  // Fails when a second code's read starts while the first is running: two reads of the engine at once.
  [Fact]
  public void Reads_run_one_at_a_time() {
    using WindowRig rig = WindowTestRig.Open(World, 1f, "en", null);
    var jobs = new HeldJobs { Deferred = true };
    using LedgerBills bills = jobs.Bills(rig);
    int ready = 0;

    bills.Made("game:ingot-iron", () => ready++);
    bills.Made("game:ingot-copper", () => ready++);
    bills.Made("game:ingot-iron", () => ready++);

    Assert.Equal(1, jobs.Run.Count);

    jobs.Run.ToList().ForEach(j => j());
    jobs.Run.Clear();
    Assert.Equal(0, jobs.Run.Count);
    jobs.Post.ToList().ForEach(j => j());
    jobs.Post.Clear();

    Assert.Equal(1, jobs.Run.Count);
    Assert.Equal(2, ready);
  }

  // Fails when a callback that asks again for what is still being read is called once for each time it asked: a
  // window that asks on every redraw then redraws itself over and over. Fails when two askers share one call.
  [Fact]
  public void One_asker_is_called_back_once_however_often_it_asked() {
    using WindowRig rig = WindowTestRig.Open(World, 1f, "en", null);
    var jobs = new HeldJobs { Deferred = true };
    using LedgerBills bills = jobs.Bills(rig);
    LedgerHead[] heads = Heads();
    int mine = 0;
    int other = 0;

    bills.Get(heads, [], Mine);
    bills.Get(heads, [], Mine);
    bills.Get(heads, [], () => other++);
    bills.Get(heads, [], Mine);
    jobs.Drain();

    Assert.Equal((1, 1), (mine, other));

    void Mine() => mine++;
  }

  // Fails when a result that arrives after Dispose is called back: the window it belonged to is gone.
  [Fact]
  public void Dispose_drops_what_is_pending() {
    using WindowRig rig = WindowTestRig.Open(World, 1f, "en", null);
    var jobs = new HeldJobs { Deferred = true };
    LedgerBills bills = jobs.Bills(rig);
    int ready = 0;
    bills.Made("game:ingot-iron", () => ready++);

    bills.Dispose();
    jobs.Drain();

    Assert.Equal(0, ready);
  }

  // Fails when the bill is read of other heads or counts, or its text above and below the blast furnace's
  // lines is not the handbook's.
  [Fact]
  public void A_bill_is_the_handbooks_text_of_the_same_products() {
    using WindowRig rig = WindowTestRig.Open(World, 1f, "en", null);
    using LedgerBills bills = new HeldJobs().Bills(rig);
    LedgerHead[] heads = Heads();

    LedgerBill bill = bills.Get(heads, [], () => { })!;

    Assert.Equal(
      BillText
        .Lines(
          rig.Api.World,
          Bill.Expand(
            rig.Api.World,
            [.. heads.Select(h => new BillHead(h.Code, h.Count))]
          )
        )
        .Select(l => l.Text),
      bill.Lines.Where(l => l.Department != BillDepartment.BlastFurnace)
        .Select(l => l.Text)
    );
    Assert.Equal(bill.Lines.Count, bill.Keys.Count);
    Assert.Equal(bill.Lines.Count, bill.Adds.Count);
    Assert.Equal(heads.Select(h => h.Code), bill.Ways.Keys);
    string[] keys = [.. bill.Keys.Where(k => k.Length > 0)];
    Assert.Equal(keys.Length, keys.Distinct().Count());
    Assert.All(
      bill.Lines.Zip(bill.Keys),
      l =>
        Assert.Equal(
          l.First.Line is { Kind: not BillLineKind.Byproduct },
          l.Second.Length > 0
        )
    );
  }

  // Fails when the same bill is expanded again, or a changed count or way is answered with the old bill.
  [Fact]
  public void A_bill_is_read_once_for_each_set_of_products() {
    using WindowRig rig = WindowTestRig.Open(World, 1f, "en", null);
    var jobs = new HeldJobs();
    using LedgerBills bills = jobs.Bills(rig);
    LedgerHead[] heads = Heads();

    LedgerBill first = bills.Get(heads, [], () => { })!;
    Assert.Same(first, bills.Get(Heads(), [], () => { }));
    Assert.Equal(1, jobs.Started);

    bills.Get([heads[0] with { Count = 3 }, heads[1]], [], () => { });
    Assert.Equal(2, jobs.Started);
    bills.Get(heads, [new BillChoice(heads[0].Code, "vice|")], () => { });
    Assert.Equal(3, jobs.Started);
  }

  // Fails when a line adds crafts instead of pieces, leaves the batch's surplus in, or a product, a store, a
  // byproduct, a cupola charge or the blast furnace's fuel adds anything.
  [Fact]
  public void A_line_adds_the_pieces_the_bill_needs_of_it() {
    using WindowRig rig = WindowTestRig.Open(World, 1f, "en", null);
    using LedgerBills bills = new HeldJobs().Bills(rig);
    LedgerHead[] heads = Heads();
    LedgerBill bill = bills.Get(heads, [], () => { })!;
    int batches = 0;

    for (int i = 0; i < bill.Lines.Count; i++) {
      BillLine? line = bill.Lines[i].Line;
      int adds = bill.Adds[i];
      if (
        line == null
        || line.Department
          is BillDepartment.Stores
            or BillDepartment.Cupola
            or BillDepartment.BlastFurnace
        || line.Kind == BillLineKind.Byproduct
        || heads.Any(h => h.Code == line.Code)
      ) {
        Assert.Equal(0, adds);
        continue;
      }
      if (adds == 0 || line.Kind != BillLineKind.Work)
        continue;
      IReadOnlyList<BillLine> alone = Bill.Expand(
        rig.Api.World,
        line.Code,
        adds
      );
      Assert.Equal(
        line.Count,
        alone
          .Single(l => l.Kind == BillLineKind.Work && l.Code == line.Code)
          .Count
      );
      Assert.Equal(
        line.Needed,
        alone
          .Single(l => l.Kind == BillLineKind.Work && l.Code == line.Code)
          .Needed
      );
      Assert.Equal(Math.Ceiling(line.Needed), adds);
      if (adds != line.Count)
        batches++;
    }

    Assert.True(batches > 0);
  }
}
