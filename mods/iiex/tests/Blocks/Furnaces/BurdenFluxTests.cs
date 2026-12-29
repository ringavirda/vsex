using System;
using System.Linq;
using System.Text;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins what a bed off its lime costs a blast furnace in hearth heat, iron and slag, how the board grades it, and
/// that the cupola and an unstamped charge pay none of it.</summary>
// Shares the furnace-config collection: the cost figures and the bands are process-wide statics.
[Collection(FurnaceConfigCollection.Name)]
public class BurdenFluxTests {
  private const string Coke = "game:coke";
  private const string Charcoal = "game:charcoal";
  private const string BurdenCode = "iiex:burden";
  private const float Cold = 20f;
  private const float Hot = 1600f;
  private const int FuelPerColumn = 8;
  private const int BurdenPerColumn = 16;

  private static BurdenMix Stamp(float flux) => new(1f - flux, flux, 0f);

  /// <summary>A furnace with one round of <paramref name="fuel"/> and burden in every column, never blown in.</summary>
  private static ColdBlastFurnaceRig Charged(
    string fuel,
    BurdenMix stamp,
    float burdenTemp = Cold,
    BurdenMix? upper = null
  ) {
    var scene = new ColdBlastFurnaceRig(charge: -1).PressuriseBlast();
    foreach (var (x, z) in scene.ColumnKeys) {
      ChargeColumn column = scene.Core.ChargeColumnAt(x, z)!;
      column.Push(fuel, FuelPerColumn, Cold, default, 1);
      column.Push(BurdenCode, BurdenPerColumn, burdenTemp, stamp, 1);
      if (upper is { } above) {
        column.Push(fuel, FuelPerColumn, Cold, default, 2);
        column.Push(BurdenCode, BurdenPerColumn, Cold, above, 2);
      }
    }
    return scene;
  }

  private static HeatBalance Ticked(ColdBlastFurnaceRig scene) {
    scene.BlowIn().RunLive(1);
    return (HeatBalance)
      ReflectionHelpers.GetField(scene.Core, "_lastHeatBalance")!;
  }

  private static float FluxHeat(object furnace, bool meltingZone) =>
    (float)ReflectionHelpers.Invoke(furnace, "FluxHeatLoss", meltingZone)!;

  private static float PerUnit(object furnace, string of, BurdenMix mix) =>
    (float)ReflectionHelpers.Invoke(furnace, of, mix)!;

  private static BlockEntityBlastFurnaceCold Bare(float cokeShare) {
    var furnace = new BlockEntityBlastFurnaceCold();
    ReflectionHelpers.SetField(furnace, "_racewayCokeShare", cokeShare);
    return furnace;
  }

  private static T WithConfig<T>(Action<IiexConfig> change, Func<T> read) {
    var profiles = IiexValues.BurdenProfiles;
    float heat = IiexValues.BfFluxHeatCost;
    float lost = IiexValues.BfFluxIronLost;
    try {
      IiexValues.Edit(change);
      return read();
    } finally {
      IiexValues.Edit(c => {
        c.BurdenProfiles = profiles;
        c.BfFluxHeatCost = heat;
        c.BfFluxIronLost = lost;
      });
    }
  }

  // Fails when the tick's balance takes no flux term, the coke edges are not read (16 % on coke pays 75 C) or the square
  // is dropped (1.5 % pays 150 C).
  [Theory]
  [InlineData(Charcoal, 0.05f, 0f)]
  [InlineData(Coke, 0.05f, 0f)]
  [InlineData(Charcoal, 0.025f, 8.333f)]
  [InlineData(Charcoal, 0.015f, 75f)]
  [InlineData(Charcoal, 0.16f, 75f)]
  [InlineData(Coke, 0.16f, 0f)]
  [InlineData(Charcoal, 0f, 300f)]
  [InlineData(Coke, 0f, 300f)]
  public void The_tick_takes_the_flux_heat_off_the_hearth(
    string fuel,
    float flux,
    float cost
  ) {
    HeatBalance free = WithConfig(
      c => c.BfFluxHeatCost = 0f,
      () => Ticked(Charged(fuel, Stamp(flux)))
    );
    HeatBalance paid = Ticked(Charged(fuel, Stamp(flux)));

    Assert.Equal(cost, paid.ChargeLoss - free.ChargeLoss, 2);
    Assert.Equal(cost, paid.TLoss - free.TLoss, 2);
    Assert.Equal(cost, free.TProcess - paid.TProcess, 2);
  }

  // Fails when the tick reads the whole shaft in place of the melting zone.
  [Fact]
  public void The_tick_reads_the_lime_of_the_melting_zone_alone() {
    var unlimedBelow = Charged(Charcoal, Stamp(0f), upper: Stamp(0.05f));
    var unlimedAbove = Charged(Charcoal, Stamp(0.05f), upper: Stamp(0f));
    Ticked(unlimedBelow);
    Ticked(unlimedAbove);

    Assert.Equal(300f, FluxHeat(unlimedBelow.Core, true), 2);
    Assert.Equal(0f, FluxHeat(unlimedAbove.Core, true), 2);
    // The whole charge, half unlimed: 2.5 % flux on charcoal.
    Assert.Equal(8.333f, FluxHeat(unlimedBelow.Core, false), 2);
  }

  // Fails when the charge verdict takes no flux term.
  [Fact]
  public void The_charge_verdict_forecasts_the_flux_heat() {
    static string Verdict(float flux) {
      var scene = Charged(Coke, Stamp(flux));
      ReflectionHelpers.Invoke(scene.Core, "OnProductionTick", 1f);
      var sb = new StringBuilder();
      ReflectionHelpers.Invoke(scene.Core, "AppendChargeVerdict", sb);
      return sb.ToString();
    }

    Assert.Contains("bf-info-chargemelts", Verdict(0.05f));
    Assert.Contains("bf-info-chargechills", Verdict(0f));
  }

  // Fails when the loss takes the hearth under the air around it (mutant: the floor dropped from Chill).
  [Fact]
  public void The_flux_heat_never_chills_the_hearth_under_the_ambient() {
    var balance = (HeatBalance)
      ReflectionHelpers.Invoke(
        Bare(0f),
        "ComputeHeatBalance",
        new BurdenMix(0.96f, 0f, 0.04f),
        1f,
        Cold,
        1408
      )!;

    Assert.Equal(Cold, BurdenFlux.Chill(balance, 5000f, Cold).TProcess);
  }

  // Fails when the client reads the coke edges on a charcoal charge (mutant: FluxCokeShare returns the tick's field).
  [Fact]
  public void The_client_grades_the_bands_by_its_own_fuel() {
    // A second round, so charcoal still stands in the zone once the first has burnt.
    var scene = Charged(Charcoal, Stamp(0.015f), upper: Stamp(0.015f));
    // The twin's world drops a band whose code names no item.
    scene.World.RegisterItem(Charcoal, 0f);
    Ticked(scene);
    var core = (BlockEntityShaftFurnace)scene.Core;
    var twin = (BlockEntityShaftFurnace)
      ClientTwin.Stand(scene.World, core)[0].Twin;

    Assert.Equal(core.ChargedProductUnits, twin.ChargedProductUnits);
    Assert.Equal(75f, FluxHeat(twin, false), 2);
  }

  // Fails when iron lost is left out, lost over the band, or not sent to the slag; when lime over the band makes no slag
  // (16 % charcoal), lime under it takes slag off (1.5 %), or the slag ignores the coke edges (16 % coke).
  [Theory]
  [InlineData(0f, 0.05f, 48.45f, 10.767f)]
  [InlineData(1f, 0.05f, 48.45f, 26.917f)]
  [InlineData(0f, 0.015f, 46.467f, 14.930f)]
  [InlineData(0f, 0f, 35.7f, 26.633f)]
  [InlineData(0f, 0.16f, 42.84f, 12.24f)]
  [InlineData(1f, 0.16f, 42.84f, 23.8f)]
  [InlineData(1f, 0.40f, 30.6f, 34f)]
  public void A_melted_item_loses_iron_to_the_slag_under_the_band(
    float cokeShare,
    float flux,
    float iron,
    float slag
  ) {
    var furnace = Bare(cokeShare);
    var column = new ChargeColumn();
    column.Push(BurdenCode, 2000, Hot, Stamp(flux));
    object[] melt = [column, 2000, 2000, 0f, 0f];

    ReflectionHelpers.Invoke(furnace, "MeltBurden", melt);

    // 1000 burden items of two charge units.
    Assert.Equal(iron, (float)melt[3] / 1000f, 2);
    Assert.Equal(slag, (float)melt[4] / 1000f, 2);
  }

  // Fails when the running furnace's melt does not move the lost iron into the pooled slag.
  [Fact]
  public void The_hearth_pools_the_lost_iron_as_slag() {
    (int Iron, int Slag) Pooled() {
      var scene = Charged(Charcoal, Stamp(0f), burdenTemp: Hot);
      scene.BlowIn();
      ReflectionHelpers.SetProperty(scene.Core, "_internalTemp", Hot);
      scene.RunLive(120);
      return (scene.Core.Pool.LiquidIronUnits, scene.Core.Pool.LiquidSlagUnits);
    }
    var free = WithConfig(
      c => {
        c.BfFluxIronLost = 0f;
        c.BfFluxHeatCost = 0f;
      },
      Pooled
    );
    var paid = WithConfig(c => c.BfFluxHeatCost = 0f, Pooled);

    Assert.True(free.Iron > 0, "the scene should melt");
    Assert.Equal(0.7f, paid.Iron / (float)free.Iron, 2);
    Assert.InRange(
      paid.Slag - free.Slag,
      free.Iron - paid.Iron - 2,
      free.Iron - paid.Iron + 2
    );
  }

  // Fails when the heat cost leaves 163 to 325 C: no lime melts on the richest cold round, or sets the hearth's iron on
  // the weakest blast.
  [Theory]
  [InlineData(0f, 472f, 0.0391f)]
  [InlineData(1f, 620f, 0.0859f)]
  public void No_lime_chills_any_cold_round_and_leaves_the_iron_liquid(
    float cokeShare,
    float needLps,
    float workingFuelFrac
  ) {
    var furnace = Bare(cokeShare);
    float lost = BurdenFlux.HeatLoss(
      [new ChargeSegment(BurdenCode, 2, Cold, Stamp(0f))],
      cokeShare
    );
    float Settles(float fuelFrac, float supply) =>
      (
        (HeatBalance)
          ReflectionHelpers.Invoke(
            furnace,
            "ComputeHeatBalance",
            new BurdenMix(1f - fuelFrac, 0f, fuelFrac),
            supply,
            Cold,
            1408
          )!
      ).TProcess - lost;

    Assert.True(Settles(0.5f, 1f) < IiexValues.BfIronMeltingPoint);
    Assert.True(Settles(workingFuelFrac, 334f / needLps) > 1150f);
  }

  // Fails when a hot blast that finds the heat does not also lose the iron (mutant: ProductPerUnit keeps it all).
  [Fact]
  public void A_950_degree_blast_melts_a_bed_with_no_lime_at_35_u_an_item() {
    var furnace = Bare(0f);
    var balance = (HeatBalance)
      ReflectionHelpers.Invoke(
        furnace,
        "ComputeHeatBalance",
        new BurdenMix(0.96f, 0f, 0.04f),
        1f,
        950f,
        1408
      )!;

    Assert.True(balance.TProcess - 300f > IiexValues.BfIronMeltingPoint);
    Assert.Equal(35.7f, 2f * PerUnit(furnace, "ProductPerUnit", Stamp(0f)), 2);
  }

  // Fails when the band is read before the stamp (mutant: HasBurden left out of OffBand), which charges an unstamped
  // load the whole of both costs.
  [Fact]
  public void Unstamped_burden_pays_nothing_for_its_lime() {
    (float Iron, float Lost, float Heat, float Stamped) Read() {
      var furnace = Bare(0f);
      var scene = Charged(Charcoal, default);
      Ticked(scene);
      return (
        2f * PerUnit(furnace, "ProductPerUnit", default),
        PerUnit(furnace, "SlaggedIronPerUnit", default),
        FluxHeat(scene.Core, true),
        BurdenFlux.OffBand(Stamp(0.0625f), 0f)
      );
    }

    var usual = Read();
    // A band over the 6.25 % the furnace assumes for an unstamped charge.
    var limier = WithConfig(
      c => c.BurdenProfiles = [new() { Key = "standard", MinFlux = 0.1f }],
      Read
    );

    Assert.Equal((38.25f, 0f, 0f, 0f), usual);
    Assert.Equal((38.25f, 0f, 0f), (limier.Iron, limier.Lost, limier.Heat));
    Assert.True(limier.Stamped > 0f);
  }

  // Fails when a list without coke edges does not fall back to the charcoal ones, or one without a standard entry costs.
  [Fact]
  public void The_band_is_the_standard_entrys_edges() {
    var charcoalOnly = WithConfig(
      c =>
        c.BurdenProfiles = [
          new()
          {
            Key = "standard",
            MinFlux = 0.03f,
            MaxFlux = 0.08f,
          },
        ],
      () => BurdenFlux.OffBand(Stamp(0.16f), 1f)
    );
    var unnamed = WithConfig(
      c => c.BurdenProfiles = [new() { Key = "rich", MinFlux = 0.5f }],
      () =>
        (BurdenFlux.OffBand(Stamp(0f), 0f), BurdenFlux.IronLost(Stamp(0f), 0f))
    );

    Assert.Equal(0.25f, charcoalOnly, 4);
    Assert.Equal((0f, 0f), unnamed);
    // Half coke: the edges blend to 3.75 % and 14 %.
    Assert.Equal(0.25f, BurdenFlux.OffBand(Stamp(0.01875f), 0.5f), 4);
    Assert.Equal(0.25f, BurdenFlux.OffBand(Stamp(0.28f), 0.5f), 4);
  }

  // Fails when the board reads the whole shaft in place of the melting zone.
  [Theory]
  [InlineData(0f, 0.05f, "underfluxed")]
  [InlineData(0.05f, 0f, "standard")]
  public void The_board_grades_the_melting_zone(
    float zone,
    float above,
    string grade
  ) {
    var scene = Charged(Charcoal, Stamp(zone), upper: Stamp(above));

    Assert.Equal("iiex:burden-profile-" + grade, scene.Core.BurdenGradeKey);
  }

  // Fails when the board's bands are not blended by the fuel of the zone (16 % on coke reads over-fluxed).
  [Theory]
  [InlineData(Charcoal, "overfluxed")]
  [InlineData(Coke, "standard")]
  public void The_board_grades_by_the_band_of_the_zones_fuel(
    string fuel,
    string grade
  ) {
    var scene = Charged(fuel, Stamp(0.16f));

    Assert.Equal("iiex:burden-profile-" + grade, scene.Core.BurdenGradeKey);
  }

  // Fails when an all-fuel zone grades no burden (the fallback left out), or grades a round other than the oldest that
  // holds some.
  [Fact]
  public void The_board_grades_the_first_burden_over_a_bed_of_fuel() {
    var scene = new ColdBlastFurnaceRig(charge: -1);
    foreach (var (x, z) in scene.ColumnKeys) {
      ChargeColumn column = scene.Core.ChargeColumnAt(x, z)!;
      column.Push(Charcoal, FuelPerColumn, Cold, default, 1);
      column.Push(Charcoal, FuelPerColumn, Cold, default, 2);
      column.Push(BurdenCode, BurdenPerColumn, Cold, Stamp(0.05f), 2);
      column.Push(Charcoal, FuelPerColumn, Cold, default, 3);
      column.Push(BurdenCode, BurdenPerColumn, Cold, Stamp(0f), 3);
    }

    Assert.Equal("iiex:burden-profile-standard", scene.Core.BurdenGradeKey);
  }

  // Fails when the cupola's board reads its raceway (mutant: the ReadsMeltingZone guard dropped from BurdenGradeKey).
  [Fact]
  public void The_cupolas_board_grades_the_whole_charge() {
    var scene = new CupolaRig(charge: -1);
    foreach (var (x, z) in scene.Furnace.ShaftColumns.Keys.ToList())
      scene
        .Furnace.ChargeColumnAt(x, z)!
        .Push(BurdenCode, BurdenPerColumn, Cold, Stamp(0f), 1);
    ReflectionHelpers.SetField(scene.Furnace, "_chargeMix", Stamp(0.05f));

    Assert.Equal("iiex:burden-profile-standard", scene.Furnace.BurdenGradeKey);
  }

  // Fails when the cupola reads the term (mutant: the ReadsMeltingZone guard dropped from FluxHeatLoss or
  // SlaggedIronPerUnit).
  [Fact]
  public void The_cupola_never_reads_the_flux() {
    var scene = new CupolaRig(charge: -1);
    foreach (var (x, z) in scene.Furnace.ShaftColumns.Keys.ToList()) {
      ChargeColumn column = scene.Furnace.ChargeColumnAt(x, z)!;
      column.Push(Coke, FuelPerColumn, Cold, default, 1);
      column.Push(BurdenCode, BurdenPerColumn, Cold, Stamp(0f), 1);
    }
    Assert.NotEmpty(scene.Furnace.ShaftColumns);

    Assert.Equal(0f, FluxHeat(scene.Furnace, true));
    Assert.Equal(0f, FluxHeat(scene.Furnace, false));
    Assert.Equal(0f, PerUnit(scene.Furnace, "SlaggedIronPerUnit", Stamp(0f)));
  }
}
