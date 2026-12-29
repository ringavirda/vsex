using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Bills;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Crafting.Gui;
using IronIndustryExpanded.BlockStructures.Crafting.Ledger;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.OreProcessing;
using IronIndustryExpanded.Items;
using NSubstitute;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The blast furnace's lines of an order, read through the ledger's own bill.</summary>
[Collection(SharedIiex.Name)]
public class BlastFurnaceBillTests(SharedIiex shared) {
  private const string CastBlock = "iiex:castbearingblock";

  private IWorldAccessor World => shared.World.World;

  private LedgerBill Order(string code, int count) {
    using WindowRig rig = WindowTestRig.Open(World, 1f, "en", null);
    using LedgerBills bills = new HeldJobs().Bills(rig);
    return bills.Get([new LedgerHead(code, count)], [], () => { })!;
  }

  private static BillLine[] Furnace(LedgerBill bill) =>
    [
      .. bill
        .Lines.Where(l => l.Department == BillDepartment.BlastFurnace)
        .Select(l => l.Line)
        .OfType<BillLine>(),
    ];

  // The count of each line, and for the fuel its coke then its charcoal.
  private static (string Code, double Count)[] Read(BillLine[] lines) =>
    [
      .. lines.SelectMany(l =>
        l.Notes == null
          ? [(l.Code, l.Count)]
          : l.Notes.Single().Figures.Select(f => (l.Code, f))
      ),
    ];

  // Fails when the flux share is left out, coke and charcoal trade places, or the fuel is the pigs' and not
  // the burden's: at 2 pigs the charcoal is then 1.
  [Theory]
  [InlineData(1, 2, 11, 1, 1, 1)]
  [InlineData(2, 4, 23, 1, 1, 2)]
  [InlineData(6, 10, 57, 3, 2, 3)]
  [InlineData(31, 48, 274, 14, 10, 14)]
  public void Pigs_go_down_to_ore_limestone_and_fuel(
    int pigs,
    double burden,
    double ore,
    double limestone,
    double coke,
    double charcoal
  ) {
    Assert.Equal(
      [
        ("iiex:burden", burden),
        ("game:crushed-iron", ore),
        ("iiex:crushed-limestone", limestone),
        ("game:coke", coke),
        ("game:coke", charcoal),
      ],
      Read(Furnace(Order("iiex:pig", pigs)))
    );
  }

  // Fails when the ledger's bill names vanilla's crushed iron beside a mod whose own ore is the one taken.
  [Fact]
  public void The_ledger_names_the_ore_of_the_loaded_ore_mod() {
    using WindowRig rig = WindowTestRig.Open(World, 1f, "en", null);
    // The world holds none of the mod's items.
    var log = new RecordingLogger();
    log.Expect(
      EnumLogType.Warning,
      "'em:crushed-ore-hematite' matches no collectible"
    );
    rig.Api.World.Logger.Returns(log);
    shared.World.Mods.Add("em", "1.0.0");
    try {
      using LedgerBills bills = new HeldJobs().Bills(rig);
      LedgerBill bill = bills.Get(
        [new LedgerHead("iiex:pig", 1)],
        [],
        () => { }
      )!;

      Assert.Equal("em:crushed-ore-hematite", Furnace(bill)[1].Code);
    } finally {
      shared.World.Mods.Without("em");
    }
  }

  private static (string Code, double Count)[] Smelt(int pigs) =>
    Read([
      .. BlastFurnaceBill
        .WithSmelt([
          new BillLine(
            BillDepartment.Stores,
            BillLineKind.Store,
            "iiex:pig",
            pigs,
            ""
          ),
        ])
        .Where(l => l.Department == BillDepartment.BlastFurnace),
    ]);

  // Fails when the smelt's lines carry no links: the burden and fuel for the pigs, the ore and flux for the burden.
  [Fact]
  public void The_smelts_lines_are_for_the_pigs_and_the_burden() {
    BillLine[] smelt =
    [
      .. BlastFurnaceBill
        .WithSmelt([
          new BillLine(
            BillDepartment.Stores,
            BillLineKind.Store,
            "iiex:pig",
            3,
            ""
          ),
        ])
        .Where(l => l.Department == BillDepartment.BlastFurnace),
    ];

    Assert.Equal(
      [
        ("iiex:burden", "iiex:pig"),
        ("game:crushed-iron", "iiex:burden"),
        ("iiex:crushed-limestone", "iiex:burden"),
        ("game:coke", "iiex:pig"),
      ],
      smelt.Select(l => (l.Code, Assert.Single(l.For!).Code))
    );
    BillLine ore = Assert.Single(smelt, l => l.Code == "game:crushed-iron");
    Assert.Equal(ore.Count, ore.For![0].Count);
  }

  // Fails when the cupola's pigs and coke are not for its cast iron, or the cast iron for no pouring line.
  [Fact]
  public void The_cupolas_pigs_and_coke_are_for_its_cast_iron() {
    BillMeltResult melt = CupolaBill.Shared.Melt(
      World,
      CupolaBill.CastIron,
      1000,
      [1000]
    );

    BillLine pig = Assert.Single(melt.Lines, l => l.Code == CupolaBill.Pig);
    BillLine coke = Assert.Single(melt.Lines, l => l.Code == CupolaBill.Coke);
    Assert.Equal(CupolaBill.CastIron, Assert.Single(pig.For!).Code);
    Assert.Equal(pig.Count, pig.For![0].Count);
    Assert.Equal(CupolaBill.CastIron, Assert.Single(coke.For!).Code);
    Assert.Null(
      Assert.Single(melt.Lines, l => l.Code == CupolaBill.CastIron).For
    );
  }

  // Lays the ore and flux on bedding floors, each filled with whole burden items, digs them out and melts the
  // burden at the furnace's own yield.
  private static (int Burden, int Iron, string[] Grades) Smelted(
    int ore,
    int flux
  ) {
    var furnace = new BlockEntityBlastFurnaceCold();
    int full = BeddingBed.Capacity - BeddingBed.Capacity % LaidPerBurden;
    int units = ChargeColumn.FuelUnitsPerItem(
      IiexValues.ChargeItemsPerBand * ChargeColumn.BandsPerBlock
    );
    int burden = 0;
    float iron = 0;
    var grades = new HashSet<string>();
    while (ore + flux > 0) {
      int load = Math.Min(full, ore + flux);
      int lime = (int)Math.Round((double)flux * load / (ore + flux));
      var bed = new BeddingBed();
      Assert.Equal(
        load,
        bed.Lay("game:crushed-iron", BedRole.Ore, load - lime)
          + bed.Lay("iiex:crushed-limestone", BedRole.Flux, lime)
      );
      ore -= load - lime;
      flux -= lime;
      while (bed.Dig() is { } dig) {
        burden += dig.Units;
        iron +=
          dig.Units
          * units
          * (float)
            ReflectionHelpers.Invoke(furnace, "ProductPerUnit", dig.Mix)!;
        grades.Add(Burden.ProfileLangKey(dig.Mix));
      }
    }
    return (burden, (int)iron, [.. grades]);
  }

  private static int LaidPerBurden => IiexValues.BurdenLaidItemsPerItem;

  public static TheoryData<int> Orders =>
    [.. Enumerable.Range(1, 60), 302, 999, 2500];

  // Fails when the ore and limestone listed, laid, dug and smelted, hold less iron than the pigs ordered, one
  // ore item fewer still holds it, or the floor hands out another burden than the line says.
  [Theory]
  [MemberData(nameof(Orders))]
  public void The_listed_ore_gives_every_pig_and_one_fewer_does_not(int pigs) {
    (string Code, double Count)[] lines = Smelt(pigs);
    int ore = (int)lines[1].Count;
    int flux = (int)lines[2].Count;

    var (burden, iron, grades) = Smelted(ore, flux);

    Assert.Equal(lines[0].Count, burden);
    Assert.True(iron / ItemPig.PigUnits >= pigs, $"{iron} u for {pigs} pigs");
    // Twelve laid items are the least that hold a pig, and one of them limestone is a twelfth.
    Assert.Equal(
      [
        pigs == 1
          ? "iiex:burden-profile-overfluxed"
          : "iiex:burden-profile-standard",
      ],
      grades
    );
    Assert.True(Smelted(ore - 1, flux).Iron / ItemPig.PigUnits < pigs);
  }

  // Fails when the fuel is read off another rate than the working round's, which lays the 31 pigs' burden.
  [Fact]
  public void The_coke_is_the_working_rounds() {
    (string Code, double Count)[] lines = Smelt(31);

    Assert.Equal(
      Math.Ceiling(
        lines[0].Count / ColdBlastFurnaceScenes.WorkingBurdenPerCokeItem
      ),
      lines[3].Count
    );
  }

  // Fails when a cast part's pigs are not followed down, its pigs leave Stores, or its figures are not those of
  // an order for the pigs alone. Fails too when the furnace stands after Stores.
  [Fact]
  public void A_cast_part_goes_down_as_its_pigs_do() {
    LedgerBill part = Order(CastBlock, 20);
    BillLine pigs = part
      .Lines.Select(l => l.Line)
      .OfType<BillLine>()
      .Single(l =>
        l.Department == BillDepartment.Stores && l.Code == "iiex:pig"
      );

    Assert.True(pigs.Count > 1);
    Assert.Equal(
      Read(Furnace(Order("iiex:pig", (int)pigs.Count))),
      Read(Furnace(part))
    );
    Assert.Equal(
      [
        BillDepartment.Cupola,
        BillDepartment.BlastFurnace,
        BillDepartment.Stores,
      ],
      part.Lines.Select(l => l.Department)
        .Distinct()
        .Where(d => d is >= BillDepartment.Cupola and <= BillDepartment.Stores)
    );
  }

  // Fails when wrought iron is read as pigs: its ingots are vanilla's and stay in Stores.
  [Fact]
  public void A_wrought_iron_part_stays_at_its_ingots() {
    LedgerBill bill = Order("iiex:" + ViceItemDefinitions.FixedLegCode, 8);

    Assert.Contains(
      bill.Lines,
      l =>
        l.Department == BillDepartment.Stores
        && l.Line?.Code == "game:ingot-iron"
    );
    Assert.Empty(Furnace(bill));
  }

  // Fails when a furnace line adds to the draft, or shares its tick with the same item of another department:
  // coke stands under the cupola, the blast furnace and Stores.
  [Fact]
  public void The_furnaces_lines_are_ticked_apart_and_add_nothing() {
    LedgerBill bill = Order(CastBlock, 20);
    int[] rows =
    [
      .. Enumerable
        .Range(0, bill.Lines.Count)
        .Where(i => bill.Lines[i].Department == BillDepartment.BlastFurnace),
    ];

    Assert.Equal(5, rows.Length);
    Assert.All(rows, i => Assert.Equal(0, bill.Adds[i]));
    string[] keys = [.. bill.Keys.Where(k => k.Length > 0)];
    Assert.Equal(keys.Length, keys.Distinct().Count());
    Assert.Equal(3, keys.Count(k => k.EndsWith("|game:coke")));
  }
}
