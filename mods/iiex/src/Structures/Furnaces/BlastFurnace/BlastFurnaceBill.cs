using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Bills;
using IronIndustryExpanded.Items.Materials;
using IronIndustryExpanded.Structures.BeddingFloor;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Puddling;

namespace IronIndustryExpanded.Structures.Furnaces.BlastFurnace;

/// <summary>The blast furnace's part of an order: the pigs a bill takes from Stores followed down to burden,
/// crushed ore, crushed limestone and fuel. The handbook's Bill does not carry it.</summary>
internal static class BlastFurnaceBill {
  internal const string Burden = "iiex:burden";
  internal const string CrushedLimestone =
    "iiex:" + CrushedLimestoneItemDefinitions.Code;
  private const string BeddingFloor = "iiex:ore-beddingfloor-*";

  /// <summary>The bill with the blast furnace's lines before its Stores: the burden that holds the pigs'
  /// iron, the unroasted crushed iron ore and limestone the bedding floor cuts it from with nothing over, and the
  /// fuel that burden melts with. The pigs stay in Stores, and what the furnace takes is not summed
  /// there.</summary>
  /// <param name="bill">An expanded bill, its lines in department order.</param>
  /// <param name="ore">The crushed iron ore item the ore line names.</param>
  /// <returns><paramref name="bill"/> itself when its Stores hold no pigs.</returns>
  internal static IReadOnlyList<BillLine> WithSmelt(
    IReadOnlyList<BillLine> bill,
    string ore = FettleItemDefinitions.CrushedOre
  ) {
    double pigs = Math.Ceiling(
      bill.Where(l =>
          l.Department == BillDepartment.Stores && l.Code == CupolaBill.Pig
        )
        .Sum(l => l.Count)
    );
    return pigs > 0
      ? [.. bill.Concat(Smelt(pigs, ore)).OrderBy(l => l.Department)]
      : bill;
  }

  private static IEnumerable<BillLine> Smelt(double pigs, string oreCode) {
    (double burden, double ore, double flux) = Bed(pigs * ItemPig.PigUnits);
    double iron = ore * IronPerOre;
    BillFor pigLine = new(
      BillDepartment.Stores,
      BillLineKind.Store,
      CupolaBill.Pig,
      pigs
    );
    BillFor burdenLine = new(
      BillDepartment.BlastFurnace,
      BillLineKind.MadeBy,
      Burden,
      burden
    );
    return
    [
      Line(BillLineKind.MadeBy, Burden, burden, BeddingFloor) with
      {
        For = [pigLine with { Count = burden }],
      },
      Line(BillLineKind.Store, oreCode, ore) with
      {
        For = [burdenLine with { Count = ore }],
      },
      Line(BillLineKind.Store, CrushedLimestone, flux) with
      {
        For = [burdenLine with { Count = flux }],
      },
      Line(BillLineKind.Work, CupolaBill.Coke, 1) with
      {
        For = [pigLine with { Count = 1 }],
        Notes =
        [
          new(
            "iiex:bill-smeltfuel",
            [
              Math.Ceiling(iron * IiexValues.BfFuelPerUnitCoke),
              Math.Ceiling(iron * IiexValues.BfFuelPerUnitCharcoal),
            ]
          ),
        ],
      },
    ];
  }

  private static double IronPerOre =>
    Math.Max(0.01, IiexValues.BfIronPerOreUnit);

  // The fewest whole burden items whose ore, beside the flux nearest the standard share, holds the iron: the
  // floor hands back what lies under its last whole item.
  private static (double Burden, double Ore, double Flux) Bed(double iron) {
    double perBurden = Math.Max(1, IiexValues.BurdenLaidItemsPerItem);
    double needed = Math.Ceiling(iron / IronPerOre);
    for (double burden = Math.Ceiling(needed / perBurden); ; burden++) {
      double laid = burden * perBurden;
      double flux = Math.Round(laid * IiexValues.BfDefaultFluxFrac);
      if (laid - flux >= needed)
        return (burden, laid - flux, flux);
    }
  }

  private static BillLine Line(
    BillLineKind kind,
    string code,
    double count,
    string text = ""
  ) => new(BillDepartment.BlastFurnace, kind, code, count, text);
}
