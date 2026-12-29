using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Bills;
using ExpandedLib.Industry.Heat;
using IronIndustryExpanded.Items.Materials;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Structures.Furnaces.Cupola;

/// <summary>The melt of the Foundry's molten units in a bill: cast iron in the cupola, any other
/// metal in a crucible.</summary>
internal sealed class CupolaBill : IBillMelt {
  internal const string CastIron = "iiex:hearthmetal-castiron";
  internal const string Coke = "game:coke";
  internal const string Pig = "iiex:pig";
  private const string CrucibleCore = "iiex:furnace-cruciblecore-*-*";
  internal const string MoltenPrefix = "iiex:hearthmetal-";
  private const int IngotUnits = 100;

  internal static CupolaBill Shared { get; } = new();

  /// <summary>What a banded cupola takes on its courses beyond the cells of the drawing: the bands of the hearth
  /// part and of the top part's body, and the small bands of the chimney's two courses. The bands of the two laid
  /// courses are read off their cells.</summary>
  internal static IReadOnlyList<BillInput> Irons() =>
    [
      new("iiex:band", CupolaHearthLayout.IronCourses + 2),
      new("iiex:band-thin", 2),
    ];

  /// <summary>Coke items the cupola burns for one unit of metal charged, at a melt-speed factor of 1.</summary>
  internal static double CokeItemsPerUnit() =>
    1d
    / (
      IiexValues.CupolaMetalPerCarbonUnit
      * BlockEntityFurnaceCore.CarbonPerItem(Coke)
      * IiexValues.CupolaChargeMetalUnitsPerBlock
      / (IiexValues.ChargeItemsPerBand * ChargeColumn.BandsPerBlock)
    );

  /// <summary>Units of cast iron the cupola's hearth holds from its iron notch to the tuyeres, the slag's share
  /// left out.</summary>
  internal static int HearthPoolUnits =>
    BlockEntityCupolaFurnace.IronShare(
      IiexValues.HearthUnitsPerBand
        * (ChargeColumn.BandsPerBlock - IiexValues.HearthIronNotchBand)
    );

  public BillMeltResult Melt(
    IWorldAccessor world,
    string moltenCode,
    double units,
    IReadOnlyList<double> pours
  ) =>
    moltenCode == CastIron
      ? Cupola(units, pours)
      : Crucible(world, moltenCode, units);

  private static BillMeltResult Cupola(
    double units,
    IReadOnlyList<double> pours
  ) {
    double charged = Math.Ceiling(
      units
        * IiexValues.CupolaBlastMixPerMeltCycle
        / IiexValues.CupolaCastIronPerMeltCycle
    );
    double metalBoxes = Math.Ceiling(charged / ItemChargingBox.MetalMeasure);
    double pigs = Math.Ceiling(charged / ItemPig.PigUnits);
    double burned = charged * CokeItemsPerUnit();
    double cokeBoxes = Math.Max(
      1,
      Math.Ceiling(
        (burned + BlockEntityCupolaFurnace.BedCallItems)
          / ItemChargingBox.ItemMeasure
      )
    );
    List<BillNote> cast = [new("iiex:bill-units", [units])];
    if (pours.Any(p => p > HearthPoolUnits))
      cast.Add(new BillNote("iiex:bill-overpool", []));
    return new BillMeltResult(
      [
        Line(CastIron, units, cast),
        Line(
          Pig,
          charged,
          [new("iiex:bill-metal", [charged, metalBoxes, pigs])]
        ) with
        {
          For = [Pour(charged)],
        },
        Line(Coke, burned, [new("iiex:bill-coke", [burned, cokeBoxes])]) with
        {
          For = [Pour(burned)],
        },
      ],
      [
        new BillInput(Pig, pigs),
        new BillInput(Coke, cokeBoxes * ItemChargingBox.ItemMeasure),
      ]
    );
  }

  // A release without the crucible furnace core lists the ingot and no melting line.
  private static BillMeltResult Crucible(
    IWorldAccessor world,
    string moltenCode,
    double units
  ) {
    string ingot = "game:ingot-" + moltenCode[MoltenPrefix.Length..];
    BillLine[] work =
      world.SearchBlocks(new AssetLocation(CrucibleCore)).Length == 0
        ? []
        :
        [
          new BillLine(
            BillDepartment.Cupola,
            BillLineKind.Work,
            CrucibleCore,
            units,
            ingot,
            [new BillNote("iiex:bill-crucible", [units])]
          ),
        ];
    return new BillMeltResult(
      work,
      [new BillInput(ingot, Math.Ceiling(units / IngotUnits))]
    );
  }

  private static BillFor Pour(double count) =>
    new(BillDepartment.Cupola, BillLineKind.Work, CastIron, count);

  private static BillLine Line(
    string code,
    double count,
    IReadOnlyList<BillNote> notes
  ) => new(BillDepartment.Cupola, BillLineKind.Work, code, count, "", notes);
}
