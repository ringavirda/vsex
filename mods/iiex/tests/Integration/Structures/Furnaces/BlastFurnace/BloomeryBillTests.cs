using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Bills;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Crafting.Ledger;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using Vintagestory.API.Common;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The wrought iron of an order, read through the ledger's own bill with the game's own iron plans
/// loaded beside iiex's.</summary>
[Collection(SharedIiex.Name)]
public sealed class BloomeryBillTests : IDisposable {
  private readonly IWorldAccessor _world;
  private readonly GameIronPlans _plans;

  public BloomeryBillTests(SharedIiex shared) {
    _world = shared.World.World;
    _plans = new GameIronPlans(_world);
  }

  public void Dispose() => _plans.Dispose();

  private const string Ann = "uid-ann";
  private const string Vice = "iiex:crafting-workbench-n";
  private const string ColdBlast =
    "iiex:furnace-coldblasthearth-n,iiex:furnace-coldblasttop-n";
  private const string Lathe = "iiex:forming-lathe-n";
  private const string Plate = "game:metalplate-iron";
  private const string Nails = "game:metalnailsandstrips-iron";
  private const string Ingot = "game:ingot-iron";

  private static readonly BillChoice[] Puddled =
  [
    new(BloomeryBill.Bloom, BloomeryBill.Ball),
  ];

  private sealed record Ordered(LedgerBill Bill, string[] Tips) {
    public IEnumerable<(BillLine Line, string Tip)> In(
      BillDepartment department
    ) =>
      Bill
        .Lines.Select((l, i) => (l.Line, Tip: Tips[i]))
        .Where(l => l.Line?.Department == department)
        .Select(l => (l.Line!, l.Tip));

    public BillLine Line(BillDepartment department, string code) =>
      In(department).Single(l => l.Line.Code == code).Line;

    public string Project() =>
      string.Join(
        "\n",
        Bill.Lines.Select(
            (l, i) =>
              string.Join(
                "|",
                l.Department,
                l.Text,
                Bill.Keys[i],
                Bill.Adds[i],
                Tips[i],
                string.Join(
                  ",",
                  Bill.Options[i]
                    .Select(o =>
                      o.Text
                      + o.Current
                      + string.Join(
                        "+",
                        o.Choices.Select(c => c.Of + ">" + c.Take)
                      )
                    )
                )
              )
          )
          .Append(string.Join(",", Bill.Ways.Keys))
      );
  }

  private Ordered Order(
    IReadOnlyList<BillChoice> choices,
    params (string Code, int Count)[] heads
  ) => Order([.. heads.Select(h => new LedgerHead(h.Code, h.Count))], choices);

  private Ordered Order(
    IReadOnlyList<LedgerHead> heads,
    IReadOnlyList<BillChoice> choices
  ) {
    using WindowRig rig = WindowTestRig.Open(_world, 1f, "en", null);
    using LedgerBills bills = new HeldJobs().Bills(rig);
    LedgerBill bill = bills.Get(heads, choices, () => { })!;
    return new Ordered(
      bill,
      [.. bill.Lines.Select(l => LedgerBills.Purpose(_world, l.Line))]
    );
  }

  private Ordered Order(string codes, IReadOnlyList<BillChoice> choices) =>
    Order([.. codes.Split(',').Select(c => new LedgerHead(c, 1))], choices);

  private static double[] Bloomery(Ordered order) =>
    [
      order.Line(BillDepartment.Bloomery, BloomeryBill.Bloom).Count,
      .. order
        .In(BillDepartment.Bloomery)
        .Single(l => l.Line.Notes != null)
        .Line.Notes!.Single()
        .Figures.Take(2),
      order.Line(BillDepartment.Bloomery, BloomeryBill.Charcoal).Count,
    ];

  private static double[] Puddling(Ordered order) =>
    [
      .. order
        .Line(BillDepartment.Puddling, BloomeryBill.Ball)
        .Notes!.Single()
        .Figures,
      order.Line(BillDepartment.Puddling, BloomeryBill.Fettle).Count,
      .. order
        .Line(BillDepartment.Puddling, CupolaBill.Coke)
        .Notes!.Single()
        .Figures,
    ];

  private BillLine[] WithIron(
    bool puddled,
    params (string Code, double Count)[] stores
  ) =>
    [
      .. BloomeryBill.WithIron(
        _world,
        [
          .. stores.Select(s => new BillLine(
            BillDepartment.Stores,
            BillLineKind.Store,
            s.Code,
            s.Count,
            ""
          )),
        ],
        puddled ? Puddled : []
      ),
    ];

  // Fails when a choice stays behind after the switch back, the puddled bill keeps its bloomery, or any line, key,
  // click, option, tip or way of the first bill differs after the book has taken the choice and dropped it.
  [Fact]
  public void The_switch_to_puddling_and_back_gives_the_first_bill() {
    var book = new LedgerBook();
    Assert.Equal(
      LedgerOutcome.Changed,
      book.AddHead(Ann, "iiex:furnace-coldblasthearth-n", 1)
    );
    book.AddHead(Ann, "iiex:furnace-coldblasttop-n", 1);
    Ordered first = Order(book.Draft(Ann)!.Heads, book.Draft(Ann)!.Choices);
    IReadOnlyList<BillOption> options = first.Bill.Options[
      first
        .Bill.Lines.ToList()
        .FindIndex(l => l.Line?.Code == BloomeryBill.Bloom)
    ];
    Assert.True(options[0].Current);
    Assert.Equal(Puddled, options[1].Choices);

    Assert.Equal(
      LedgerOutcome.Changed,
      book.Choose(Ann, 0, options[1].Choices)
    );
    Ordered puddled = Order(book.Draft(Ann)!.Heads, book.Draft(Ann)!.Choices);
    Assert.Empty(puddled.In(BillDepartment.Bloomery));
    IReadOnlyList<BillOption> back = puddled.Bill.Options[
      puddled
        .Bill.Lines.ToList()
        .FindIndex(l => l.Line?.Code == BloomeryBill.Ball)
    ];
    Assert.True(back[1].Current);

    Assert.Equal(LedgerOutcome.Changed, book.Choose(Ann, 0, back[0].Choices));
    Ordered again = Order(book.Draft(Ann)!.Heads, book.Draft(Ann)!.Choices);

    Assert.Empty(book.Draft(Ann)!.Choices);
    Assert.Equal(first.Project(), again.Project());
    Assert.NotEqual(first.Project(), puddled.Project());
  }

  // Fails when the ore, the charcoal or the units of a bloom, the balls, pigs, heats, fettle or fuel of a puddling,
  // or the group a bill is read into, change: each row is worked out from the iron the bill keeps in Stores.
  [Theory]
  [InlineData(Vice, 2, 200, 40, 2, 4, 3, 1, 4, 2, 4)]
  [InlineData(ColdBlast, 62, 6200, 1240, 62, 124, 83, 21, 84, 30, 83)]
  [InlineData(Lathe, 43, 4300, 860, 43, 86, 58, 15, 60, 22, 60)]
  public void A_bill_reads_its_iron_as_blooms_or_as_balls(
    string heads,
    double blooms,
    double units,
    double ore,
    double charcoal,
    double balls,
    double pigs,
    double heats,
    double fettle,
    double coke,
    double fuelCharcoal
  ) {
    Ordered bloomery = Order(heads, []);
    Assert.Equal([blooms, units, ore, charcoal], Bloomery(bloomery));
    Assert.Empty(bloomery.In(BillDepartment.Puddling));

    Ordered puddled = Order(heads, Puddled);
    Assert.Equal(
      [balls, pigs, heats, fettle, coke, fuelCharcoal],
      Puddling(puddled)
    );
    Assert.Empty(puddled.In(BillDepartment.Bloomery));
  }

  // Fails when a plate is read as other than 2 blooms, from the plan's ingots, or as other than 4 balls, the
  // bloom pile that is flattened to it, or its own line leaves Stores.
  [Fact]
  public void A_plate_is_two_blooms_or_four_balls() {
    Ordered bloomery = Order([], (Plate, 1));
    Assert.Equal(
      2,
      bloomery.Line(BillDepartment.Bloomery, BloomeryBill.Bloom).Count
    );
    Assert.Equal(1, bloomery.Line(BillDepartment.Stores, Plate).Count);

    Ordered puddled = Order(Puddled, (Plate, 1));
    Assert.Equal(
      [4, 3, 1],
      puddled
        .Line(BillDepartment.Puddling, BloomeryBill.Ball)
        .Notes!.Single()
        .Figures
    );
    Assert.Equal(1, puddled.Line(BillDepartment.Stores, Plate).Count);
  }

  // Fails when the nails are read from the plan that takes the most blooms: 9 nails are 3 crafts of 4 from 1
  // ingot, not 2 of 8 from 2.
  [Fact]
  public void Nine_nails_are_three_blooms_by_the_plan_that_takes_the_fewest() {
    Assert.Equal(
      3,
      Order([], (Nails, 9))
        .Line(BillDepartment.Bloomery, BloomeryBill.Bloom)
        .Count
    );
    Assert.Equal(
      6,
      Order(Puddled, (Nails, 9))
        .Line(BillDepartment.Puddling, BloomeryBill.Ball)
        .Count
    );
  }

  // Fails when a heat that is not full charges its balls' pigs rounded down or a whole heat of them: 4 balls
  // are 3 pigs, 8 are 6 and 12 are two full heats of 4.
  [Theory]
  [InlineData(1, 4, 3, 1)]
  [InlineData(2, 8, 6, 2)]
  [InlineData(3, 12, 8, 2)]
  public void A_part_heat_charges_the_pigs_its_balls_take(
    int plates,
    double balls,
    double pigs,
    double heats
  ) {
    Ordered order = Order(Puddled, (Plate, plates));

    Assert.Equal(
      [balls, pigs, heats],
      order
        .Line(BillDepartment.Puddling, BloomeryBill.Ball)
        .Notes!.Single()
        .Figures
    );
    Assert.Equal(pigs, order.Line(BillDepartment.Stores, CupolaBill.Pig).Count);
  }

  // Fails when the pigs of the puddling make a line of their own in Stores or replace the pigs already there:
  // the lathe's cupola charges 377 pigs and the heats 58 more.
  [Fact]
  public void The_pigs_join_the_Stores_line_that_is_there() {
    Ordered bloomery = Order(Lathe, []);
    Ordered puddled = Order(Lathe, Puddled);

    BillLine pigs = puddled
      .In(BillDepartment.Stores)
      .Select(l => l.Line)
      .Single(l => l.Code == CupolaBill.Pig);
    Assert.Equal(
      377,
      bloomery.Line(BillDepartment.Stores, CupolaBill.Pig).Count
    );
    Assert.Equal(435, pigs.Count);
    Assert.Equal([377, 58], pigs.For!.Select(f => f.Count));
  }

  // Fails when a ball the bill asks for is left in Stores, is moved to the bloomery, or offers a switch with no
  // iron to switch: the bill of a bloom pile reads 4 balls from 3 pigs whichever the choice.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_ball_the_bill_asks_for_is_always_puddled(bool puddled) {
    Ordered order = Order(
      puddled ? Puddled : [],
      (Shingling.BloomPile4Code, 1)
    );

    Assert.Equal(
      [4, 3, 1],
      order
        .Line(BillDepartment.Puddling, BloomeryBill.Ball)
        .Notes!.Single()
        .Figures
    );
    Assert.Empty(order.In(BillDepartment.Bloomery));
    Assert.DoesNotContain(
      order.In(BillDepartment.Stores),
      l => l.Line.Code == BloomeryBill.Ball
    );
    Assert.Empty(
      order.Bill.Options[
        order
          .Bill.Lines.ToList()
          .FindIndex(l => l.Line?.Code == BloomeryBill.Ball)
      ]
    );
  }

  // Fails when asked-for balls and iron share a furnace: 3 balls and 2 ingots are 3 balls puddled and 2 blooms
  // smelted, not 5 of either.
  [Fact]
  public void Asked_for_balls_and_bloomery_iron_are_read_apart() {
    BillLine[] lines = WithIron(false, (BloomeryBill.Ball, 3), (Ingot, 2));

    Assert.Equal(
      [
        (BillDepartment.Bloomery, BloomeryBill.Bloom, 2d),
        (BillDepartment.Puddling, BloomeryBill.Ball, 3d),
      ],
      lines
        .Where(l => l.Code is BloomeryBill.Bloom or BloomeryBill.Ball)
        .Select(l => (l.Department, l.Code, l.Count))
    );
    Assert.DoesNotContain(
      lines,
      l => l.Department == BillDepartment.Stores && l.Code == BloomeryBill.Ball
    );
    Assert.Null(
      BloomeryBill.Options(lines.Single(l => l.Code == BloomeryBill.Ball), [])
    );

    BillLine[] puddled = WithIron(true, (BloomeryBill.Ball, 3), (Ingot, 2));

    Assert.Equal(
      [3d + 2 * 2],
      puddled.Where(l => l.Code == BloomeryBill.Ball).Select(l => l.Count)
    );
    Assert.NotNull(
      BloomeryBill.Options(
        puddled.Single(l => l.Code == BloomeryBill.Ball),
        Puddled
      )
    );
  }

  // Fails when a bill with no iron in Stores is rebuilt, or given a group: it is the same list either way.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_bill_without_iron_is_returned_as_it_is(bool puddled) {
    BillLine[] bill =
    [
      new(BillDepartment.Stores, BillLineKind.Store, "game:flint", 3, ""),
      new(BillDepartment.Stores, BillLineKind.Store, "game:plank-oak", 1, ""),
    ];

    Assert.Same(
      bill,
      BloomeryBill.WithIron(_world, bill, puddled ? Puddled : [])
    );
  }

  // Fails when the ore line's tooltip is left out or names the wrong figures: 20 nuggets make a bloom, 5 u each.
  [Fact]
  public void The_ore_line_tooltip_tells_what_the_ores_make() {
    Ordered order = Order(Vice, []);

    Assert.Equal(
      "You can use nuggets or crushed ore of any iron mineral, but only one kind in each firing. 20 make a bloom, at 5 u each.\nNeeded for: 200x Iron bloom",
      order.In(BillDepartment.Bloomery).Single(l => l.Line.Notes != null).Tip
    );
  }
}
