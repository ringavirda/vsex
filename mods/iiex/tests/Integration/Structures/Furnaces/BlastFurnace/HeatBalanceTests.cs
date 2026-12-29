using System.Linq;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.BeddingFloor;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Heating;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The furnace's dynamic heat balance, evaluated directly against a calibration table: a
/// cold blast furnace running a high-coke burden on unheated air, a hot blast furnace the same
/// machine with preheated blast.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class HeatBalanceTests {
  #region Harness

  /// <summary>A cold blast furnace carrying its real drawing.</summary>
  private static BlockEntityBlastFurnaceCold Furnace() {
    var world = new TestWorld();
    var be = new BlockEntityBlastFurnaceCold { Pos = new BlockPos(0, 16, 0) };
    world.Attach(be);
    FurnaceLayoutRig.OrientWithLayout(
      be,
      BlockColdBlastHearth.Definitions("iiex").First(),
      "iiex:furnace-coldblasthearth-n",
      "north"
    );
    ReflectionHelpers.Invoke(be, "CacheAttributes");
    return be;
  }

  /// <summary>A burden of a given coke fraction, carrying enough flux to grade as a real burden.</summary>
  private static BurdenMix Burden(float fuelFrac) =>
    new(1f - 0.05f - fuelFrac, 0.05f, fuelFrac);

  private static HeatBalance Balance(
    object be,
    float fuelFrac,
    float blastSupplyFrac,
    float blastTemp,
    int mixCount
  ) =>
    (HeatBalance)
      ReflectionHelpers.Invoke(
        be,
        "ComputeHeatBalance",
        Burden(fuelFrac),
        blastSupplyFrac,
        blastTemp,
        mixCount
      )!;

  /// <summary>A cold blast furnace loaded to capacity: 44 chargeable cells at 32 units each.</summary>
  private const int FullHearth = 1408;

  /// <summary>Ties the hand-written reference above to the furnace's own geometry.</summary>
  [Fact]
  public void The_calibration_reference_really_is_the_furnaces_capacity() {
    Assert.Equal(FullHearth, Denominator(Furnace()));
  }

  /// <summary>The furnace's own cold-charge denominator - what it counts as "full".</summary>
  private static int Denominator(BlockEntityBlastFurnaceCold be) =>
    (int)ReflectionHelpers.GetProperty(be, "ChargeCapacityUnits")!;

  /// <summary>A reheat furnace carrying its real drawing.</summary>
  private static BlockEntityHeatingFurnace Hearth() {
    var world = new TestWorld();
    var be = new BlockEntityHeatingFurnace { Pos = new BlockPos(0, 16, 0) };
    world.Attach(be);
    FurnaceLayoutRig.OrientWithLayout(
      be,
      BlockHeatingFurnaceCore.Definitions("iiex").First(),
      "iiex:furnace-heatingcore-tier1-n",
      "north"
    );
    ReflectionHelpers.Invoke(be, "CacheAttributes");
    return be;
  }

  /// <summary>The heat balance of a firebox: pure fuel, no blast, no preheat.</summary>
  private static HeatBalance FireboxBalance(object be, int units) =>
    (HeatBalance)
      ReflectionHelpers.Invoke(
        be,
        "ComputeHeatBalance",
        new BurdenMix(0f, 0f, units),
        0f,
        20f,
        units
      )!;

  #endregion

  #region The cold-charge denominator

  // The denominator rests on the shaft's geometric capacity; these two cases are the only ones that
  // see it. Every calibration row saturates the charge-loss clamp at `FullHearth`.

  /// <summary>A shaft at half its denominator runs exactly half the let-down share of <c>BfChargeLossFull</c>
  /// colder than one at full.</summary>
  // Fails when the loss falls with the stock (the fill-proportional term restored).
  [Fact]
  public void A_half_charged_hearth_pays_half_the_let_down_penalty() {
    BlockEntityBlastFurnaceCold be = Furnace();
    int full = Denominator(be);

    Assert.True(
      full >= 2,
      $"the denominator must be a real capacity for this case to mean anything; it was {full}"
    );

    float atFull = Balance(be, 0.20f, 1f, 20f, full).TProcess;
    float atHalf = Balance(be, 0.20f, 1f, 20f, full / 2).TProcess;

    Assert.Equal(
      -IiexValues.BfChargeLossFull * IiexValues.BfLetDownLossShare / 2f,
      atHalf - atFull,
      1
    );
  }

  /// <summary>The charge loss clamps: an over-charged hearth pays the full penalty and no
  /// more.</summary>
  [Fact]
  public void An_over_charged_hearth_pays_the_full_penalty_and_no_more() {
    BlockEntityBlastFurnaceCold be = Furnace();
    int full = Denominator(be);

    Assert.Equal(
      Balance(be, 0.20f, 1f, 20f, full).TProcess,
      Balance(be, 0.20f, 1f, 20f, full * 4).TProcess,
      1
    );

    // An empty hearth pays the whole let-down share, the other end of the same clamp.
    Assert.Equal(
      -IiexValues.BfChargeLossFull * IiexValues.BfLetDownLossShare,
      Balance(be, 0.20f, 1f, 20f, 0).TProcess
        - Balance(be, 0.20f, 1f, 20f, full).TProcess,
      1
    );
  }

  #endregion

  #region Calibration

  /// <summary>The settled temperature at a slice fraction of <c>x</c> times the coke reference. Fails with the heat law
  /// reading the old 0.20 reference, the wall loss not following the burn, or <c>x</c> 1.5, the working round, off 1577.5.</summary>
  [Theory]
  // x, blastSupplyFrac, blastTemp, expected T_process
  [InlineData(1.0f, 1f, 20f, 1420f)] // the reference round, cold blast
  [InlineData(1.0f, 1f, 950f, 1745.5f)] // the reference round, hot blast
  [InlineData(1.5f, 1f, 20f, 1577.5f)] // the working round, cold blast - melts
  [InlineData(0.5f, 1f, 20f, 1262.5f)] // a lean-coke round, cold blast - stalls
  [InlineData(0.5f, 1f, 950f, 1588f)] // a lean-coke round, hot blast - melts
  [InlineData(1.0f, 0f, 20f, 970f)] // blowers off, natural draught only - stalls
  public void The_heat_balance_settles_where_the_calibration_says(
    float x,
    float blastSupplyFrac,
    float blastTemp,
    float expected
  ) {
    HeatBalance hb = Balance(
      Furnace(),
      x * IiexValues.BfReferenceFuelFracCoke,
      blastSupplyFrac,
      blastTemp,
      FullHearth
    );

    Assert.Equal(expected, hb.TProcess, 1);
  }

  /// <summary>A blown shaft at 0.6 of its air, natural draught 0.3, settles exactly <c>120 / 0.6 - 120</c> = 80 C under the
  /// same shaft at full air: the wall loss is 120 C over the burn, and the coke gain takes no air factor. Fails with the
  /// wall loss fixed at 120 C, or with the air factor kept on a blown shaft's coke gain.</summary>
  [Fact]
  public void A_slower_burn_costs_the_blown_shaft_its_wall_loss_and_not_its_coke_gain() {
    float Settle(float supply) =>
      (
        (HeatBalance)
          ReflectionHelpers.Invoke(
            Furnace(),
            "ComputeHeatBalanceAt",
            Burden(IiexValues.BfReferenceFuelFracCoke),
            supply,
            20f,
            FullHearth,
            0.3f
          )!
      ).TProcess;

    Assert.Equal(80f, Settle(1f) - Settle(0.6f), 1);
  }

  #endregion

  #region Calibration - the reverberatory branch

  // Derived by hand from the same formula, not read off a run. The reheat furnace's drawing declares
  // two flue courses over a 5 m run: a 4 m stack.

  /// <summary>A reverberatory hearth's settled temperature at a full firebox.</summary>
  [Fact]
  public void The_reheat_settles_on_two_courses() {
    BlockEntityHeatingFurnace hearth = Hearth();
    int capacity = (int)
      ReflectionHelpers.GetProperty(hearth, "ChargeCapacityUnits")!;
    Assert.True(
      capacity > 0,
      "the hearth must own a firebox, or the charge-loss clamp saturates on nothing"
    );
    Assert.Equal(
      4f,
      (float)ReflectionHelpers.GetProperty(hearth, "StackHeightMetres")!
    );
    Assert.Equal(
      5f,
      (float)ReflectionHelpers.GetProperty(hearth, "FlueRunMetres")!
    );

    float heat = DraughtSettle.Settles(hearth, 4f);

    Assert.Equal(1015.3f, heat, 0.5f);
    Assert.Equal(
      870.3f,
      DraughtSettle.Settles(hearth, 4f, venting: true),
      0.5f
    );
    Assert.Equal(
      774.0f,
      DraughtSettle.Settles(hearth, 4f, damperOpen: false),
      0.5f
    );
  }

  /// <summary>The two loss terms, ChargeLoss and TransferLoss, are per-machine.</summary>
  [Fact]
  public void The_reverberatory_hearth_pays_a_bed_penalty_and_a_bridge_loss() {
    BlockEntityHeatingFurnace hearth = Hearth();
    int capacity = (int)
      ReflectionHelpers.GetProperty(hearth, "ChargeCapacityUnits")!;

    HeatBalance hb = FireboxBalance(hearth, capacity);

    Assert.Equal(IiexValues.FireboxChargeLossFull, hb.ChargeLoss, 1);
    Assert.Equal(IiexValues.ReverberatoryTransferLoss, hb.TransferLoss, 1);
    // The shaft pays neither of the reverberatory's terms; nothing here changed for it.
    Assert.Equal(
      0f,
      Balance(Furnace(), 0.20f, 1f, 20f, FullHearth).TransferLoss,
      1
    );
    Assert.Equal(
      IiexValues.BfChargeLossFull,
      Balance(Furnace(), 0.20f, 1f, 20f, FullHearth).ChargeLoss,
      1
    );
  }

  /// <summary>A reverberatory hearth never reaches iron's melting point on its drawn stack.</summary>
  [Fact]
  public void No_reverberatory_hearth_reaches_irons_melting_point_on_its_drawn_stack() {
    BlockEntityHeatingFurnace hearth = Hearth();
    float heat = DraughtSettle.Settles(
      hearth,
      (float)ReflectionHelpers.GetProperty(hearth, "StackHeightMetres")!
    );

    Assert.True(
      heat < IiexValues.BfIronMeltingPoint,
      $"the hearth settles at {heat} C, at or above iron's "
        + $"{IiexValues.BfIronMeltingPoint} C - the bridge loss has stopped doing its job"
    );
    Assert.True(
      heat > IiexValues.RollingTempC,
      $"the hearth settles at {heat} C, below the {IiexValues.RollingTempC} C the reheat "
        + "furnace works stock at - it would have nothing to do"
    );
  }

  #endregion

  #region The puddling furnace's chimney is load-bearing

  // Its own arithmetic, hand-derived like the rows above. Eleven metres of stack over a four metre run.

  /// <summary>A puddling furnace carrying its real drawing.</summary>
  private static BlockEntityPuddlingFurnace Puddling() {
    var world = new TestWorld();
    var be = new BlockEntityPuddlingFurnace { Pos = new BlockPos(0, 16, 0) };
    world.Attach(be);
    FurnaceLayoutRig.OrientWithLayout(
      be,
      BlockPuddlingHearth.Definitions("iiex").First(),
      "iiex:furnace-puddlinghearth-n",
      "north"
    );
    ReflectionHelpers.Invoke(be, "CacheAttributes");
    return be;
  }

  private static float Metres(object be) =>
    (float)ReflectionHelpers.GetProperty(be, "StackHeightMetres")!;

  [Fact]
  public void The_puddling_furnace_settles_at_the_top_on_its_drawn_stack() {
    BlockEntityPuddlingFurnace be = Puddling();

    Assert.Equal(11f, Metres(be));
    Assert.Equal(
      5f,
      (float)ReflectionHelpers.GetProperty(be, "FlueRunMetres")!
    );
    Assert.Equal(1470.8f, DraughtSettle.Settles(be, Metres(be)), 0.1f);
    Assert.True(
      DraughtSettle.Settles(be, Metres(be)) > IiexValues.PuddlingProcessTempC,
      "the drawn chimney must carry the furnace over its process temperature"
    );
    Assert.True(
      DraughtSettle.Settles(be, 2f) < IiexValues.PuddlingProcessTempC,
      "with a short stack the furnace must fall short, or the chimney is decoration"
    );
  }

  [Fact]
  public void A_shut_damper_holds_the_puddling_chamber_under_its_line() {
    BlockEntityPuddlingFurnace be = Puddling();

    float shut = DraughtSettle.Settles(be, Metres(be), damperOpen: false);

    Assert.Equal(982.9f, shut, 0.5f);
    Assert.True(
      shut < IiexValues.PuddlingProcessTempC,
      "a shut damper must stall the process - it is the furnace's one air control"
    );
  }

  [Fact]
  public void An_open_door_spills_the_pull() {
    BlockEntityPuddlingFurnace be = Puddling();

    float vented = DraughtSettle.Settles(be, Metres(be), venting: true);

    Assert.Equal(1201.5f, vented, 0.5f);
    Assert.True(
      vented < IiexValues.PuddlingProcessTempC,
      "the main door standing open must stall it too, or closing up costs the player nothing"
    );
  }

  // Fails when the open door's settle stops following the air's heat: a 45.2 C day leaves the uncapped draw 0.485 of
  // the fire's air and the chamber at 1175.6 C, where 20 C air settles it at 1201.5 C.
  [Theory]
  [InlineData(20f, 1201.5f)]
  [InlineData(45.2f, 1175.6f)]
  public void An_open_door_settles_lower_in_hotter_air(
    float ambientC,
    float settled
  ) {
    BlockEntityPuddlingFurnace be = Puddling();
    ReflectionHelpers.SetProperty(be, "_ambientTemp", ambientC);

    float vented = DraughtSettle.Settles(be, Metres(be), venting: true);

    Assert.Equal(settled, vented, 0.5f);
  }

  /// <summary>Air thinner for the cold: the same stack draws more mass at -10 C than at 35 C. Read off the shut
  /// damper's air factor, which is under the cap, so the mass shows.</summary>
  [Fact]
  public void Frost_draws_harder() {
    BlockEntityPuddlingFurnace be = Puddling();
    float firing = IiexValues.PuddlingFiringKgPerHour;
    float shut = IiexValues.StackDamperShutFactor;

    float MassAt(float ambientC) {
      ReflectionHelpers.SetProperty(be, "_ambientTemp", ambientC);
      float air = DraughtSettle.Natural(
        be,
        1470.8f,
        Metres(be),
        damperOpen: false
      );
      return air * firing / (IiexValues.FireboxTopAirFactor * shut);
    }

    Assert.Equal(101.2f, MassAt(-10f), 0.5f);
    Assert.Equal(92.0f, MassAt(35f), 0.5f);
    ReflectionHelpers.SetProperty(be, "_ambientTemp", -10f);
    Assert.Equal(1440.8f, DraughtSettle.Settles(be, Metres(be)), 0.5f);
  }

  /// <summary>The process temperature sits strictly between pig iron's melting point and
  /// iron's.</summary>
  [Fact]
  public void The_process_temperature_sits_between_pigs_melting_point_and_irons() {
    Assert.InRange(
      IiexValues.PuddlingProcessTempC,
      IiexValues.CupolaCastIronMeltingPoint,
      IiexValues.BfIronMeltingPoint
    );
    BlockEntityPuddlingFurnace be = Puddling();
    Assert.True(
      DraughtSettle.Settles(be, Metres(be)) < IiexValues.BfIronMeltingPoint,
      "a reverberatory furnace must not reach iron's melting point - the ball would melt"
    );
  }

  /// <summary>The puddling furnace's drawing declares the stack the arithmetic assumes.</summary>
  [Fact]
  public void The_puddling_furnaces_drawing_declares_the_stack_the_arithmetic_assumes() {
    BlockEntityPuddlingFurnace be = Puddling();

    Assert.Equal(11f, Metres(be));
    Assert.Equal(
      IiexValues.PuddlingProcessTempC,
      (float)ReflectionHelpers.GetProperty(be, "MeltingPoint")!
    );
  }

  #endregion

  #region Whether a burden melts

  private const string Coke = "game:coke";
  private const string Charcoal = "game:charcoal";

  /// <summary>The balance of a cold blast furnace whose raceway burns <paramref name="fuel"/> under a round of
  /// <paramref name="burdenPerFuelItem"/> burden items a fuel item: the slice carbon fraction, a fuel item counting its
  /// carbon and a burden item its two units.</summary>
  private static HeatBalance RoundBalance(
    string fuel,
    float burdenPerFuelItem,
    float blastTemp
  ) {
    BlockEntityBlastFurnaceCold be = Furnace();
    ReflectionHelpers.SetField(be, "_racewayCokeShare", fuel == Coke ? 1f : 0f);
    float carbon = BlockEntityFurnaceCore.CarbonPerItem(fuel);
    return Balance(
      be,
      carbon / (carbon + 2f * burdenPerFuelItem),
      1f,
      blastTemp,
      FullHearth
    );
  }

  /// <summary>Cold break-even at 6.79 burden items a coke item and 4.35 a charcoal item, the blast's 950 C moving it far past.
  /// Fails with one reference fraction for both fuels, or the heat law reading the old 0.20.</summary>
  [Theory]
  [InlineData(Coke, 5.32f, 20f, true)]
  [InlineData(Coke, 6.70f, 20f, true)]
  [InlineData(Coke, 6.90f, 20f, false)]
  [InlineData(Coke, 6.90f, 950f, true)]
  [InlineData(Charcoal, 3.44f, 20f, true)]
  [InlineData(Charcoal, 4.30f, 20f, true)]
  [InlineData(Charcoal, 4.40f, 20f, false)]
  [InlineData(Charcoal, 4.40f, 950f, true)]
  public void Whether_a_round_melts_follows_from_its_ratio_and_preheat(
    string fuel,
    float burdenPerFuelItem,
    float blastTemp,
    bool shouldMelt
  ) {
    HeatBalance hb = RoundBalance(fuel, burdenPerFuelItem, blastTemp);

    Assert.Equal(shouldMelt, hb.TProcess > IiexValues.BfIronMeltingPoint);
  }

  /// <summary>The fuel factor reaches its ceiling from 4.59 burden items a coke item and 2.99 a charcoal item.
  /// Fails with the reference of one fuel read for the other.</summary>
  [Theory]
  [InlineData(Coke, 4.55f, true)]
  [InlineData(Coke, 4.65f, false)]
  [InlineData(Charcoal, 2.95f, true)]
  [InlineData(Charcoal, 3.05f, false)]
  public void The_cap_is_reached_from_a_richer_round_per_fuel(
    string fuel,
    float burdenPerFuelItem,
    bool atCap
  ) {
    HeatBalance hb = RoundBalance(fuel, burdenPerFuelItem, 20f);

    Assert.Equal(atCap, hb.FuelFactor >= IiexValues.BfMaxFuelFactor - 0.0001f);
  }

  #endregion

  #region Contributors

  [Fact]
  public void Preheat_is_the_only_thing_hot_blast_changes() {
    HeatBalance cold = Balance(Furnace(), 0.20f, 1f, 20f, FullHearth);
    HeatBalance hot = Balance(Furnace(), 0.20f, 1f, 950f, FullHearth);

    Assert.Equal(0f, cold.PreheatGain, 3);
    Assert.False(cold.IsHotBlast);
    Assert.True(hot.IsHotBlast);
    // Same fuel, same air, same losses: the entire difference is the preheat term.
    Assert.Equal(cold.FuelFactor, hot.FuelFactor, 4);
    Assert.Equal(cold.AirFactor, hot.AirFactor, 4);
    Assert.Equal(cold.TLoss, hot.TLoss, 4);
    Assert.Equal(hot.TProcess - cold.TProcess, hot.PreheatGain, 2);
  }

  [Fact]
  public void Piling_in_coke_hits_the_ceiling_rather_than_running_away() {
    Assert.Equal(
      IiexValues.BfMaxFuelFactor,
      Balance(Furnace(), 0.95f, 1f, 20f, FullHearth).FuelFactor,
      3
    );
  }

  [Fact]
  public void The_coke_factor_floors_rather_than_going_negative() {
    // Sensitivity is raised here to drive the raw factor negative, testing the floor clamp.
    float original = IiexValues.BfCokeSensitivity;
    try {
      IiexValues.Edit(c => c.BfCokeSensitivity = 4f);
      Assert.Equal(
        IiexValues.BfMinFuelFactor,
        Balance(Furnace(), 0f, 1f, 20f, FullHearth).FuelFactor,
        3
      );
    } finally {
      IiexValues.Edit(c => c.BfCokeSensitivity = original);
    }
  }

  [Fact]
  public void An_empty_hearth_carries_the_whole_let_down_loss() {
    HeatBalance empty = Balance(Furnace(), 0.20f, 1f, 20f, 0);
    HeatBalance full = Balance(Furnace(), 0.20f, 1f, 20f, FullHearth);

    float letDown =
      IiexValues.BfChargeLossFull * (1f + IiexValues.BfLetDownLossShare);
    Assert.Equal(letDown, empty.ChargeLoss, 3);
    Assert.Equal(IiexValues.BfChargeLossFull, full.ChargeLoss, 3);
    Assert.Equal(IiexValues.BfRadiationLossBase + letDown, empty.TLoss, 3);
  }

  [Fact]
  public void Overfilling_the_hearth_does_not_keep_costing_heat() {
    HeatBalance full = Balance(Furnace(), 0.20f, 1f, 20f, FullHearth);
    HeatBalance overfull = Balance(Furnace(), 0.20f, 1f, 20f, FullHearth * 4);

    Assert.Equal(full.ChargeLoss, overfull.ChargeLoss, 3);
  }

  // Fails when the unstamped share reads the coke reference, or the default fuel fraction is not kept.
  [Fact]
  public void Unstamped_charge_reads_the_default_fuel_fraction_and_the_capped_factor() {
    // A charge with no composition (legacy blast mix) reads as the standard grade.
    HeatBalance legacy = (HeatBalance)
      ReflectionHelpers.Invoke(
        Furnace(),
        "ComputeHeatBalance",
        default(BurdenMix),
        1f,
        20f,
        FullHearth
      )!;

    Assert.Equal(IiexValues.BfDefaultFuelFrac, legacy.FuelFrac, 3);
    Assert.Equal(IiexValues.BfMaxFuelFactor, legacy.FuelFactor, 3);
  }

  [Fact]
  public void A_cold_day_costs_heat_but_a_hot_one_is_not_a_gift() {
    var be = Furnace();
    HeatBalance mild = Balance(be, 0.20f, 1f, 20f, FullHearth);

    ReflectionHelpers.SetProperty(be, "_ambientTemp", -10f);
    HeatBalance freezing = Balance(be, 0.20f, 1f, 20f, FullHearth);

    ReflectionHelpers.SetProperty(be, "_ambientTemp", 35f);
    HeatBalance summer = Balance(be, 0.20f, 1f, 20f, FullHearth);

    Assert.Equal(0f, mild.AmbientLoss, 3);
    Assert.Equal(
      30f * IiexValues.BfAmbientLossPerDegree,
      freezing.AmbientLoss,
      3
    );
    Assert.Equal(0f, summer.AmbientLoss, 3); // a warmer-than-reference day is not a gain
  }

  [Fact]
  public void The_process_temperature_never_falls_below_ambient() {
    var be = Furnace();
    ReflectionHelpers.SetProperty(be, "_ambientTemp", 30f);
    // No combustion, and a hearth packed with cold mass.
    IiexValues.Edit(c => c.BfCombustionBaseTemp = 0f);
    try {
      HeatBalance hb = Balance(be, 0f, 0f, 30f, FullHearth);
      Assert.Equal(30f, hb.TProcess, 3);
    } finally {
      IiexValues.Edit(c => c.BfCombustionBaseTemp = 950f);
    }
  }

  #endregion
}
