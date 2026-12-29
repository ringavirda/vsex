using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib;
using ExpandedLib.Bills;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Crafting.DesignTable;
using IronIndustryExpanded.Text.Sources;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The Bill section of the plain bearing's handbook page.</summary>
[Collection(ItemViewsCollection.Name)]
public class BillHandbookTests : IClassFixture<BillHandbookTests.Recipes> {
  private const string Bearing = "iiex:bearing-plain";
  private const string CastBlock = "iiex:castbearingblock";
  private const string BushBlank = "iiex:bushblank-brass";
  private const string ViceBench = "iiex:crafting-workbench-n";
  private const string Diagram = "iiex:diagram-bearing-plain";

  public sealed class Recipes : IDisposable {
    public TestWorld World { get; } = CraftWalkGuards.LoadWithRecipes();

    private readonly IDisposable _lang = RealLang.Use("en");

    public Recipes() => World.ReceiveRecipes();

    public void Dispose() {
      _lang.Dispose();
      World.Dispose();
      ItemViewsCollection.Reseed();
    }
  }

  private readonly TestWorld _world;

  public BillHandbookTests(Recipes recipes) => _world = recipes.World;

  private string Name(string code) {
    var at = new AssetLocation(code);
    CollectibleObject made =
      (CollectibleObject?)_world.World.GetItem(at)
      ?? _world.World.GetBlock(at)
      ?? throw new InvalidOperationException($"{code} is not loaded.");
    return new ItemStack(made).GetName();
  }

  private string[] Section(string code = Bearing) {
    var at = new AssetLocation(code);
    string[] page = HandbookText.Lines(
      _world.ClientApi,
      new ItemStack(
        (CollectibleObject?)_world.World.GetItem(at)
          ?? _world.World.GetBlock(at)
      )
    );
    int heading = Array.IndexOf(page, Lang.Get(ExlibLang.HandbookBill));
    Assert.True(heading >= 0, string.Join(" | ", page));
    return page[heading..];
  }

  private string[] SectionOf(string code) {
    var at = new AssetLocation(code);
    CollectibleObject made =
      (CollectibleObject?)_world.World.GetItem(at) ?? _world.World.GetBlock(at);
    var section = (HandbookSection)
      typeof(HandbookSection)
        .Assembly.GetType("ExpandedLib.Helpers.HandbookBill")!
        .GetMethod("Section")!
        .Invoke(null, [_world.World, made])!;
    return
    [
      Lang.Get(section.HeadingKey),
      .. section.Lines.Select(line =>
        string.Concat(
          line.Select(p =>
            p switch
            {
              TextPart t => t.Text,
              StackPart st => st.Text,
              _ => "",
            }
          )
        )
      ),
    ];
  }

  private static string[] Department(string[] section, string heading) {
    int at = Array.IndexOf(section, heading);
    Assert.True(at >= 0, $"no {heading} in\n{string.Join("\n", section)}");
    return
    [
      .. section
        .Skip(at + 1)
        .TakeWhile(l =>
          !new[]
          {
            ExlibLang.BillDeptErecting,
            ExlibLang.BillDeptBench,
            ExlibLang.BillDeptMachineshop,
            ExlibLang.BillDeptMill,
            ExlibLang.BillDeptSmithy,
            ExlibLang.BillDeptFoundry,
            ExlibLang.BillDeptCupola,
            ExlibLang.BillDeptBlastfurnace,
            ExlibLang.BillDeptStores,
            ExlibLang.BillDeptKept,
          }
            .Select(k => Lang.Get(k))
            .Contains(l)
        ),
    ];
  }

  // Fails when a client's tool, Consume false and no IsTool, is read as used up: the core box of a cast pipe is
  // then made once a pipe, and the handbook builds the core out of it.
  [Fact]
  public void A_core_box_is_needed_once_and_is_no_part_of_its_core() {
    BillLine[] boxes =
    [
      .. Bill.Expand(_world.World, "iiex:pipe-cast-straight-ns", 8)
        .Where(l => l.Code.Contains("corebox")),
    ];

    Assert.Equal(BillLineKind.Kept, Assert.Single(boxes).Kind);
    Assert.DoesNotContain(
      new GridBuildTextSource().Edges(_world.World),
      e => e.Input.Contains("corebox")
    );
  }

  // Fails when the bench craft loses its station or its diagram: the plain bearing's Bench line is
  // not at the Vice Bench, or the diagram is not listed as needed once.
  [Fact]
  public void The_bearing_is_made_at_the_vice_bench_from_its_diagram() {
    string[] section = Section();

    Assert.Contains(
      Department(section, Lang.Get(ExlibLang.BillDeptBench)),
      l => l.Contains(Name(Bearing)) && l.Contains(Name(ViceBench))
    );
    Assert.Contains(
      Department(section, Lang.Get(ExlibLang.BillDeptKept)),
      l => l.Contains(Name(Diagram))
    );
  }

  // Fails when the Foundry is dropped from the section: the cast bearing block and the brass bush
  // blank have no pour line. The pours and the pieces a pour are the loaded pattern's.
  [Fact]
  public void The_cast_bearing_block_and_the_brass_blank_are_poured() {
    string[] foundry = Department(
      Section(),
      Lang.Get(ExlibLang.BillDeptFoundry)
    );

    foreach (string code in new[] { CastBlock, BushBlank }) {
      MoldSpec spec = _world
        .World.Collectibles.Where(c => CastingPatterns.IsPattern(c))
        .SelectMany(c => CastingWork.SpecsOf(c))
        .First(s => s.Output.Code.ToString() == code);
      BillLine line = Bill.Expand(_world.World, Bearing, 1)
        .Single(l => l.Kind == BillLineKind.Work && l.Code == code);
      Assert.Contains(
        foundry,
        l =>
          l.Contains(Name(code))
          && l.Contains(
            Lang.Get(
              "iiex:bill-pours",
              line.Count.ToString(),
              spec.Pieces.ToString(),
              Name(line.Text)
            )
          )
      );
    }
  }

  // Fails when a pour count prints as "1 pours": the brass bush blank is one pour, the lathe's
  // half sole plates are three.
  [Fact]
  public void A_single_pour_is_not_plural() {
    string[] foundry = Department(
      Section(),
      Lang.Get(ExlibLang.BillDeptFoundry)
    );

    Assert.Contains(foundry, l => l.Contains("1 pour of "));
    Assert.DoesNotContain(foundry, l => l.Contains("1 pours"));
    Assert.Equal(
      "3 pours of 2 in the Floor Flask",
      Lang.Get("iiex:bill-pours", "3", "2", "Floor Flask")
    );
  }

  // Fails when the frame is not registered (no office table line and 4 planks short of legs), a declaration wins over
  // the stages (the department is not Erecting), or a stage's cost is dropped.
  [Theory]
  [InlineData("iiex:crafting-ledger-n", 8, 2, 1)]
  [InlineData("iiex:crafting-designtable-n", 9, 3, 0)]
  public void A_table_is_billed_through_the_office_table(
    string code,
    int planks,
    int nails,
    int books
  ) {
    IReadOnlyList<BillLine> bill = Bill.Expand(_world.World, code, 1);
    double Count(string of) =>
      bill.Where(l => l.Kind != BillLineKind.Work && l.Code.Contains(of))
        .Sum(l => l.Count);

    Assert.All(
      new[] { code, "iiex:crafting-officetable-n" },
      made =>
        Assert.Equal(
          BillDepartment.Erecting,
          Assert.Single(bill, l => l.Code == made).Department
        )
    );
    Assert.Equal(planks, Count("game:plank-"));
    Assert.Equal(nails, Count("game:metalnailsandstrips-"));
    Assert.Equal(books, Count("game:book-normal-"));
  }

  // Fails when what the office table or the ledger makes is not declared.
  [Theory]
  [InlineData("iiex:crafting-designtable-n", "game:metalnailsandstrips-")]
  [InlineData("iiex:crafting-ledger-n", "book-normal-")]
  [InlineData("iiex:orderbook", "game:charcoal")]
  public void What_a_table_makes_is_declared(string code, string input) =>
    Assert.Contains(
      Bill.Routes(_world.World, code),
      way =>
        way.Inputs.Any(i => i.Code.Contains(input))
        && way.Department != BillDepartment.Erecting
    );

  // Fails when either frame registration is left out of the mod's start.
  [Theory]
  [InlineData("iiex:crafting-ledger-n")]
  [InlineData("iiex:crafting-designtable-n")]
  public void Created_by_of_a_table_names_the_office_table(string code) =>
    Assert.Contains(
      new ConstructionTextSource().Edges(_world.World),
      e => e.Output == code && e.Input == "iiex:crafting-officetable-n"
    );

  // Fails when a smithing line prints its site as the bare key or leaves the hammer out of what is
  // needed once: the forged lever is made at the Anvil.
  [Fact]
  public void A_smithing_line_names_the_anvil_and_the_hammer_is_needed_once() {
    string[] section = SectionOf("iiex:lever");

    string[] smithy = Department(section, Lang.Get(ExlibLang.BillDeptSmithy));
    Assert.Contains(
      smithy,
      l => l.Contains(", " + Lang.Get(ExlibLang.BillAnvil))
    );
    Assert.DoesNotContain(smithy, l => l.Contains(", anvil"));
    Assert.Contains(
      Department(section, Lang.Get(ExlibLang.BillDeptKept)),
      l => l.Contains("ammer")
    );
  }

  // Fails when the cupola top asks fire or refractory brick again, two of its Stores lines read the same, or a brick
  // paid with an iron is a line of its own.
  [Fact]
  public void The_cupola_top_asks_one_kind_of_brick() {
    string[] section = SectionOf("iiex:furnace-cupolatop-n");
    string[] stores =
    [
      .. Department(section, Lang.Get(ExlibLang.BillDeptStores))
        .Select(l => l[(l.IndexOf(' ') + 1)..]),
    ];

    Assert.Equal(["Brick, any kind"], stores.Where(l => l.Contains("rick")));
    Assert.Equal(stores.Distinct(), stores);
    Assert.DoesNotContain(section, l => l.Contains("Hooped"));
  }

  // Fails when a tool or a raw material any kind of which will do is named after its first kind, or says "any
  // kind" of a name that says it already. The Twin Tub Blower takes boards, loose stones and a hammer.
  [Fact]
  public void The_blower_names_what_any_kind_of_will_do_plainly() {
    string[] section = SectionOf("iiex:furnace-twintubblower-n");
    string[] stores = Department(section, Lang.Get(ExlibLang.BillDeptStores));

    Assert.Contains(stores, l => l.EndsWith("x Board"));
    Assert.Contains(stores, l => l.EndsWith("x Stone"));
    Assert.Contains(
      "Hammer",
      Department(section, Lang.Get(ExlibLang.BillDeptKept))
    );
  }

  // Fails when a block turned by its orientation variant loses its frame: the blower turned east reads no boards or
  // nails.
  [Theory]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void A_blower_turned_any_way_reads_the_north_ones_stores(string turn) {
    string[] north = Department(
      SectionOf("iiex:furnace-twintubblower-n"),
      Lang.Get(ExlibLang.BillDeptStores)
    );

    Assert.Equal(
      north,
      Department(
        SectionOf("iiex:furnace-twintubblower-" + turn),
        Lang.Get(ExlibLang.BillDeptStores)
      )
    );
    Assert.Contains(north, l => l.EndsWith("x Board"));
    Assert.Contains(north, l => l.Contains("ail"));
  }

  // Fails when the page of a cast part or of a pig goes on from pigs to their ore, as the ledger does.
  [Theory]
  [InlineData(Bearing)]
  [InlineData("iiex:pig")]
  public void A_page_stops_at_pigs(string code) {
    string[] section = SectionOf(code);

    Assert.Contains(
      Department(section, Lang.Get(ExlibLang.BillDeptStores)),
      l => l.Contains(Name("iiex:pig"))
    );
    Assert.DoesNotContain(Lang.Get(ExlibLang.BillDeptBlastfurnace), section);
    Assert.DoesNotContain(section, l => l.Contains(Name("iiex:burden")));
  }

  // What a product takes that a cupola melts, with the stations and the tools of its bill and of theirs.
  private string[] CastNeeds(string product) {
    IWorldAccessor world = _world.World;
    var seen = new HashSet<string> { product };
    var queue = new Queue<string>(seen);
    var cast = new List<string>();
    while (queue.TryDequeue(out string? code)) {
      IReadOnlyList<BillLine> bill = Bill.Expand(world, code, 1);
      if (bill.Any(l => l.Department == BillDepartment.Cupola))
        cast.Add(code);
      foreach (
        string need in bill.Where(l => l.Kind == BillLineKind.Kept)
          .Select(l => l.Code)
          .Concat(bill.Select(l => BillSources.BlockOf(l.Text)))
      )
        if (
          need.StartsWith("iiex:")
          && BillText.Stacks(world, need).FirstOrDefault() is { } made
          && seen.Add(made.Collectible.Code.ToString())
        )
          queue.Enqueue(made.Collectible.Code.ToString());
    }
    return [.. cast];
  }

  // Fails when a default way leads past its stage, as a bolt cut on the Bolt Cutter or a band bent on the
  // Rough Cast Anvil does: what the first blast furnace and all before it takes needs no cast iron.
  [Theory]
  [InlineData("iiex:diagram-molten-canal")]
  [InlineData("iiex:diagram-ore-beddingfloor")]
  [InlineData("iiex:diagram-furnace-twintubblower")]
  [InlineData("iiex:diagram-furnace-blast")]
  [InlineData("iiex:crafting-designtable-n")]
  [InlineData("iiex:crafting-workbench-n")]
  [InlineData("iiex:crafting-ledger-n")]
  public void Nothing_made_before_the_first_iron_needs_cast_iron(string code) {
    string[] products = _world.World.GetItem(new AssetLocation(code))
      is { } diagram
      ?
      [
        .. DiagramCatalogue
          .Uses(_world.World, diagram)
          .SelectMany(u => u.Products)
          .Select(row => row[0].Collectible.Code.ToString())
          .Distinct(),
      ]
      : [code];

    Assert.NotEmpty(products);
    Assert.All(
      products,
      p => {
        Assert.NotEmpty(Bill.Routes(_world.World, p));
        Assert.Empty(CastNeeds(p));
      }
    );
  }

  // Fails when a part of the puddling furnace, which is itself of castings, is made by default at a station of
  // cast iron though an earlier one makes it too.
  [Fact]
  public void The_puddling_furnace_is_worked_at_the_earliest_stations() {
    bool IsCast(string station) =>
      BillSources.BlockOf(station) is var block
      && block.StartsWith("iiex:")
      && CastNeeds(
        BillText.Stacks(_world.World, block)[0].Collectible.Code.ToString()
      ).Length > 0;
    BillLine[] work =
    [
      .. Bill.Expand(_world.World, "iiex:furnace-puddlinghearth-n", 1)
        .Where(l => l.Kind == BillLineKind.Work && l.Text.Length > 0),
    ];

    Assert.Contains(work, l => l.Code == "iiex:bolt");
    Assert.Contains(work, l => l.Code == "iiex:hoop-thin");
    Assert.All(
      work.Where(l => IsCast(l.Text)),
      l =>
        Assert.All(
          Bill.Routes(_world.World, l.Code)
            .Where(way => way.Department != BillDepartment.Stores),
          way => Assert.True(IsCast(way.Station), $"{l.Code}: {way.Station}")
        )
    );
  }

  // Fails when the Cupola lines are left out or take the units of another bill: each Cupola line
  // reads the phrases of the bill's own line.
  [Fact]
  public void The_cupola_lines_follow_the_bills_cast_iron() {
    string[] cupola = Department(Section(), Lang.Get(ExlibLang.BillDeptCupola));
    BillLine[] lines =
    [
      .. Bill.Expand(_world.World, Bearing, 1)
        .Where(l => l.Department == BillDepartment.Cupola),
    ];

    Assert.NotEmpty(lines);
    Assert.Equal(lines.Length, cupola.Length);
    foreach (BillLine line in lines)
      foreach (BillNote note in line.Notes!)
        Assert.Contains(
          cupola,
          l =>
            l.Contains(
              Lang.Get(
                note.Key,
                [
                  .. note.Figures.Select(f =>
                  f.ToString(
                    "0.##",
                    System.Globalization.CultureInfo.InvariantCulture
                  )
                ),
                line.Text.Length > 0 ? Name(line.Text) : "",
                ]
              )
            )
        );
  }
}
