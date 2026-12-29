using System;
using System.Collections.Generic;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.BeddingFloor;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Blower;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the iron and fuel a blast furnace makes and burns a game hour on the air the twin tubs deliver, against
/// the air re-rating's game table.</summary>
// Shares the furnace-config collection: the fuel and make factors are process-wide statics.
[Collection(FurnaceConfigCollection.Name)]
public class BlastMakeTests {
  private const string Coke = "game:coke";
  private const string Charcoal = "game:charcoal";
  private const float ChargeTemp = 20f;

  /// <summary>A game hour in machine seconds.</summary>
  private const float GameHour = 120f;

  private const int FuelUnits = 100_000;

  /// <summary>A furnace whose raceway slice reads the whole column, so a column laid as one working round melts at the ratio
  /// it was laid at whatever its depth.</summary>
  private sealed class WideSlice : BlockEntityBlastFurnaceCold {
    protected override int RacewayDepthUnits => 1_000_000;
  }

  /// <summary>Burden units a column lays over <paramref name="fuelUnits"/> of <paramref name="fuel"/> at the working round of
  /// <paramref name="stamp"/>: the burden items one fuel item's anchored fuel pays for, <c>1 / (fuel per unit x
  /// BfIronPerOreUnit x BurdenLaidItemsPerItem x ore share)</c>, two units an item.</summary>
  private static int WorkingBurdenUnits(
    string fuel,
    int fuelUnits,
    BurdenMix stamp
  ) {
    float fuelPerUnit =
      fuel == Coke
        ? IiexValues.BfFuelPerUnitCoke
        : IiexValues.BfFuelPerUnitCharcoal;
    float perItem =
      1f
      / (
        fuelPerUnit
        * IiexValues.BfIronPerOreUnit
        * IiexValues.BurdenLaidItemsPerItem
        * stamp.IronFrac
      );
    return (int)MathF.Round(fuelUnits / 2f * perItem * 2f);
  }

  /// <summary>A furnace whose single column holds fuel at the raceway under a stamped burden laid at its working round,
  /// taking the tubs' air at <paramref name="axleSpeed"/> as its blast.</summary>
  private static (
    BlockEntityBlastFurnaceCold Furnace,
    Dictionary<(int X, int Z), ChargeColumn> Handle
  ) Furnace(string fuel, float axleSpeed, BurdenMix? stamp = null) {
    var column = new ChargeColumn();
    BurdenMix laid = stamp ?? ColdBlastFurnaceScenes.Bed;
    column.Push(fuel, FuelUnits, ChargeTemp, default);
    column.Push(
      "iiex:burden",
      WorkingBurdenUnits(fuel, FuelUnits, laid),
      ChargeTemp,
      laid
    );
    var handle = new Dictionary<(int X, int Z), ChargeColumn> {
      [(0, 0)] = column,
    };

    var furnace = new WideSlice();
    float k =
      fuel == Coke
        ? IiexValues.BfBlastDemandKCoke
        : IiexValues.BfBlastDemandKCharcoal;
    float flow = BlastOperatingPoint.FlowM3s(
      k,
      BlockEntityTwinTubMPBlower.DeliveredPerSecond(axleSpeed) / 1000f,
      IiexValues.TwinTubBlowerCeilingKPa
    );
    ReflectionHelpers.SetField(
      furnace,
      "<BlastFlowLps>k__BackingField",
      flow * 1000f
    );
    return (furnace, handle);
  }

  /// <summary>Carbon the raceway wants in a game hour, in coke units.</summary>
  private static float CarbonPerHour(
    BlockEntityBlastFurnaceCold furnace,
    object handle
  ) =>
    (float)
      ReflectionHelpers.Invoke(
        furnace,
        "RacewayCarbonWanted",
        handle,
        GameHour
      )!;

  /// <summary>Iron the carbon wanted in a game hour renders: carbon x the burden units the raceway lays per carbon unit x the
  /// iron a burden unit of <paramref name="stamp"/> holds.</summary>
  private static float IronPerHour(
    BlockEntityBlastFurnaceCold furnace,
    object handle,
    BurdenMix stamp
  ) =>
    CarbonPerHour(furnace, handle)
    * (float)ReflectionHelpers.Invoke(furnace, "MeltBurdenPerCarbon", handle)!
    * (float)ReflectionHelpers.Invoke(furnace, "ProductPerUnit", stamp)!;

  /// <summary>On the tubs at 0.15, 0.3 and 0.45 of axle speed a charcoal furnace makes 0, 164.2 and 328.5 u of iron a game
  /// hour on 0, 0.99 and 1.97 items, a coke furnace 0, 132.9 and 265.9 u on 0, 0.52 and 1.03, each within 1 u of the game
  /// table's rounded figure. Fails with the two fuels' make factors swapped, or the air counted per game hour's 3600 s with
  /// no machine-second scale.</summary>
  [Theory]
  [InlineData(Charcoal, 0f, 0f, 0f, 0f)]
  [InlineData(
    Charcoal,
    BlockEntityTwinTubMPBlower.RatedSpeed / 2f,
    164.249f,
    164.3f,
    0.986f
  )]
  [InlineData(
    Charcoal,
    BlockEntityTwinTubMPBlower.RatedSpeed,
    328.498f,
    328.6f,
    1.971f
  )]
  [InlineData(Coke, 0f, 0f, 0f, 0f)]
  [InlineData(
    Coke,
    BlockEntityTwinTubMPBlower.RatedSpeed / 2f,
    132.9f,
    132.9f,
    0.516f
  )]
  [InlineData(
    Coke,
    BlockEntityTwinTubMPBlower.RatedSpeed,
    265.9f,
    265.9f,
    1.032f
  )]
  public void The_tubs_make_and_burn_the_game_tables_iron_and_fuel_a_game_hour(
    string fuel,
    float axleSpeed,
    float expectedIron,
    float tableIron,
    float expectedItems
  ) {
    var (furnace, handle) = Furnace(fuel, axleSpeed);

    float iron = IronPerHour(furnace, handle, ColdBlastFurnaceScenes.Bed);
    float items =
      CarbonPerHour(furnace, handle)
      / BlockEntityFurnaceCore.CarbonPerItem(fuel);

    Assert.Equal(expectedIron, iron, 1);
    Assert.InRange(iron, tableIron - 1f, tableIron + 1f);
    Assert.Equal(expectedItems, items, 2);
  }

  /// <summary>The make follows the air, not the ore in the burden: a lean stamp laid at its own working round is melted in more
  /// units for the same iron. Fails with the burden per carbon read off a fixed ore share, or the melt not reading the
  /// units laid.</summary>
  [Fact]
  public void A_leaner_burden_melts_more_units_for_the_same_iron() {
    var richStamp = new BurdenMix(0.95f, 0.05f, 0f);
    var leanStamp = new BurdenMix(0.60f, 0.40f, 0f);
    var rich = Furnace(Coke, BlockEntityTwinTubMPBlower.RatedSpeed, richStamp);
    var lean = Furnace(Coke, BlockEntityTwinTubMPBlower.RatedSpeed, leanStamp);

    Assert.Equal(265.9f, IronPerHour(rich.Furnace, rich.Handle, richStamp), 1);
    Assert.Equal(265.9f, IronPerHour(lean.Furnace, lean.Handle, leanStamp), 1);
    Assert.True(
      rich.Handle[(0, 0)].TotalUnits < lean.Handle[(0, 0)].TotalUnits
    );
  }

  private static ItemStack Stack(string code) =>
    new(new Item { Code = new AssetLocation(code) });

  /// <summary>A burden item is two charge units and 48.45 u of iron on the bed's stamp (25.5 x its ore share a unit); an item of
  /// another material stays one unit. Fails with <c>TakesFuelVolume</c> not reading the burden code, or <c>BurdenLaidItemsPerItem</c>
  /// left out of the product.</summary>
  [Fact]
  public void A_burden_item_is_two_charge_units_and_48_u_of_iron() {
    var furnace = new WideSlice();
    BurdenMix stamp = ColdBlastFurnaceScenes.Bed;

    Assert.Equal(2, furnace.ChargeUnitsOf(Stack("iiex:burden")));
    Assert.Equal(1, furnace.ChargeUnitsOf(Stack("game:ore-limonite")));

    float perUnit = (float)
      ReflectionHelpers.Invoke(furnace, "ProductPerUnit", stamp)!;
    Assert.Equal(25.5f * 0.95f, perUnit, 3);
    Assert.Equal(48.45f, perUnit * 2f, 2);
  }

  /// <summary>A raceway of half coke and half charcoal by carbon makes the mean of the two fuels' iron on the air.
  /// Fails with the make factor read off one fuel for the whole raceway.</summary>
  [Fact]
  public void A_mixed_raceway_makes_the_carbon_weighted_mean_of_the_two_fuels() {
    BurdenMix stamp = ColdBlastFurnaceScenes.Bed;
    var column = new ChargeColumn();
    column.Push(Coke, 70, ChargeTemp, default); // 70 x 0.5 and 250 x 0.14 of carbon: half each
    column.Push(Charcoal, 250, ChargeTemp, default);
    float carbon = 70f * 0.5f + 250f * 0.14f;
    float ironPerCarbon =
      (IiexValues.BfMakePerAirCharcoal + IiexValues.BfMakePerAirCoke)
      / (
        IiexValues.BfFuelPerUnitCharcoal
          * IiexValues.BfMakePerAirCharcoal
          * BlockEntityFurnaceCore.CarbonPerItem(Charcoal)
        + IiexValues.BfFuelPerUnitCoke
          * IiexValues.BfMakePerAirCoke
          * BlockEntityFurnaceCore.CarbonPerItem(Coke)
      );
    var probe = new WideSlice();
    float perUnit = (float)
      ReflectionHelpers.Invoke(probe, "ProductPerUnit", stamp)!;
    column.Push(
      "iiex:burden",
      (int)MathF.Round(carbon * ironPerCarbon / perUnit),
      ChargeTemp,
      stamp
    );
    var handle = new Dictionary<(int X, int Z), ChargeColumn> {
      [(0, 0)] = column,
    };
    var furnace = new WideSlice();
    ReflectionHelpers.SetField(furnace, "<BlastFlowLps>k__BackingField", 418f);

    float expected =
      0.418f
      * 3600f
      * (IiexValues.BfMakePerAirCharcoal + IiexValues.BfMakePerAirCoke)
      / 2f;
    Assert.Equal(expected, IronPerHour(furnace, handle, stamp), 0);
  }
}
