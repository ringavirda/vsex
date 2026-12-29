using System.Collections.Generic;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Materials;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins how a shaft reads and spends carbon across a column holding more than one fuel.</summary>
// Shares the furnace-config collection: BfFuelCarbonReference and ChargeItemsPerBand are process-wide statics.
[Collection(FurnaceConfigCollection.Name)]
public class FuelCarbonWeightTests {
  #region Harness

  private const string Coke = "game:coke";
  private const string Charcoal = "game:charcoal";
  private const string BurdenCode = "iiex:burden";

  /// <summary>Temperature, in degrees C, every charge in these cases is laid at.</summary>
  private const float ChargeTemp = 20f;

  /// <summary>Margin added to a spend to clear <c>BurnCarbon</c>'s integer truncation at the boundary.</summary>
  private const float Nudge = 0.0001f;

  /// <summary>Charge units one fuel item takes in an ore shaft: 1/16 m3 against a burden item's 1/32.</summary>
  private const int UnitsPerFuelItem = 2;

  /// <summary>The carbon one charge unit of <paramref name="code"/> carries, in coke units.</summary>
  private static float CarbonOf(string code) =>
    MaterialRoleRegistry.ValueOf(Roles.Fuel, new AssetLocation(code))
    / IiexValues.BfFuelCarbonReference
    / UnitsPerFuelItem;

  /// <summary>A column holding <paramref name="bands"/> bottom-first, index 0 at the raceway end.</summary>
  private static ChargeColumn Column(
    params (string Material, int Units, BurdenMix Mix)[] bands
  ) {
    var column = new ChargeColumn();
    foreach (var (material, units, mix) in bands)
      column.Push(material, units, ChargeTemp, mix);
    return column;
  }

  /// <summary>Units of <paramref name="material"/> left standing in <paramref name="column"/>.</summary>
  private static int UnitsOf(ChargeColumn column, string material) {
    int units = 0;
    foreach (ChargeSegment segment in column.Segments)
      if (segment.Material == material)
        units += segment.Units;
    return units;
  }

  /// <summary>Invokes the shaft's per-column raceway spend over the whole column, with no world, structure or clock.</summary>
  private static float Burn(
    BlockEntityShaftFurnace furnace,
    ChargeColumn column,
    float want
  ) =>
    (float)
      ReflectionHelpers.Invoke(
        furnace,
        "BurnCarbon",
        column,
        column.TotalUnits,
        want
      )!;

  private static Dictionary<(int X, int Z), ChargeColumn> Shaft(
    ChargeColumn column
  ) => new() { [(0, 0)] = column };

  #endregion

  #region What a mixed column reads as

  /// <summary>A column holding two fuels reads its carbon-weighted average, not a band count.</summary>
  [Fact]
  public void A_column_of_MIXED_fuels_reads_the_carbon_weighted_average() {
    float coke = CarbonOf(Coke);
    float charcoal = CarbonOf(Charcoal);
    Assert.True(
      coke > charcoal,
      "the registry must price the two fuels differently, or this case claims nothing"
    );

    var stamp = new BurdenMix(0.65f, 0.05f, 0.30f);
    ChargeColumn column = Column(
      (Coke, 6, default),
      (Charcoal, 8, default),
      (BurdenCode, 18, stamp)
    );
    var handle = Shaft(column);
    var furnace = new BlockEntityBlastFurnaceCold();

    float carbon = (6 * coke) + (8 * charcoal);
    float ore = 18 * stamp.IronFrac;
    float flux = 18 * stamp.FluxFrac;
    float expected = carbon / (carbon + ore + flux);

    var raceway = (BurdenMix)
      ReflectionHelpers.Invoke(
        furnace,
        "CombustionMix",
        handle,
        default(BurdenMix)
      )!;
    Assert.Equal(expected, raceway.FuelFrac, 4);

    object?[] args = [handle, false, default(BurdenMix), 0];
    int total = (int)ReflectionHelpers.Invoke(furnace, "ReadChargeMix", args)!;
    var shaft = (BurdenMix)args[2]!;
    Assert.Equal(32, total);
    Assert.Equal(expected, shaft.FuelFrac, 4);

    float bandCounted = (6 + 8) / (float)(6 + 8 + ore + flux);
    Assert.NotEqual(bandCounted, raceway.FuelFrac, 4);
  }

  #endregion

  #region What one budget buys across a fuel boundary

  /// <summary>One carbon budget spans a coke course and a charcoal one, priced per segment, in both charge orders.</summary>
  [Fact]
  public void One_budget_over_two_fuels_spends_each_at_its_own_value() {
    float coke = CarbonOf(Coke);
    float charcoal = CarbonOf(Charcoal);
    Assert.True(
      coke > charcoal,
      "the registry must price the two fuels differently, or this case claims nothing"
    );

    var furnace = new BlockEntityBlastFurnaceCold();

    ChargeColumn cokeOnTop = Column((Charcoal, 4, default), (Coke, 4, default));
    float wantCokeOnTop = (4 * charcoal) + (2 * coke);
    float spentCokeOnTop = Burn(furnace, cokeOnTop, wantCokeOnTop + Nudge);

    Assert.Equal(wantCokeOnTop, spentCokeOnTop, 3);
    Assert.Equal(0, UnitsOf(cokeOnTop, Charcoal));
    Assert.Equal(2, UnitsOf(cokeOnTop, Coke));

    ChargeColumn charcoalOnTop = Column(
      (Coke, 4, default),
      (Charcoal, 4, default)
    );
    float wantCharcoalOnTop = (4 * coke) + (2 * charcoal);
    float spentCharcoalOnTop = Burn(
      furnace,
      charcoalOnTop,
      wantCharcoalOnTop + Nudge
    );

    Assert.Equal(wantCharcoalOnTop, spentCharcoalOnTop, 3);
    Assert.Equal(0, UnitsOf(charcoalOnTop, Coke));
    Assert.Equal(2, UnitsOf(charcoalOnTop, Charcoal));

    Assert.NotEqual(wantCokeOnTop, wantCharcoalOnTop, 3);
  }

  #endregion
}
