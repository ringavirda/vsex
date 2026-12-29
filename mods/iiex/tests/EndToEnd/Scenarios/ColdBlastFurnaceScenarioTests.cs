using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Materials;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.BlockStructures.Products.BlockEntities;
using IronIndustryExpanded.BlockStructures.Products.Blocks;
using IronIndustryExpanded.Items;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Drives the cold blast furnace end to end through <see cref="ColdBlastFurnaceScenes"/>: charge, ignition, melt, tap and extinguish, on the real production tick.</summary>
// Reader of the furnace-config collection: must not run while HeatBalanceTests holds BfCombustionBaseTemp or BfCokeSensitivity off their shipped values.
[Collection(FurnaceConfigCollection.Name)]
public sealed class ColdBlastFurnaceScenarioTests : IDisposable {
  private readonly RigScope _rigs = new();

  public void Dispose() => _rigs.Dispose();

  /// <summary>Ceiling in seconds for a cold furnace to blow in and reach the melt line, with slack; use with <see cref="ColdBlastFurnaceRig.RunUntil"/>, never as a fixed wait.</summary>
  private const int CampaignSeconds = 900;

  /// <summary>Ceiling in seconds for "run it until the fire dies", with slack; use with <see cref="ColdBlastFurnaceRig.RunUntil"/>, never sampled at a fixed offset.</summary>
  private const int BurnoutSeconds = 12000;

  #region The whole process, emergent

  [Fact]
  public void Charge_light_melt_tap_yields_pig_and_slag_into_their_canals() {
    // 30 % coke clears the ~23.9 % cold break-even.
    var scene = ColdBlastFurnaceScenes.Complete();

    // It starts built, cold, idle and untouched - the structure completed itself.
    Assert.True(
      scene.Core.StructureComplete,
      "the furnace should have completed its own structure"
    );
    Assert.Equal(FurnaceState.Idle, scene.State);

    // Waited on the product, not on the state; entering Melting and melting are different moments.
    Assert.True(
      scene.RunUntil(s => s.MoltenIron > 0f, CampaignSeconds) > 0,
      "a coke-rich cold furnace should render pig within a campaign"
    );

    Assert.Equal(FurnaceState.Melting, scene.State);
    Assert.True(
      scene.Temp > IiexValues.BfIronMeltingPoint,
      $"a coke-rich cold furnace should settle above the melt line, was {scene.Temp} C"
    );
    Assert.True(scene.MoltenIron > 0f, "the furnace should have made pig");
    Assert.True(scene.MoltenSlag > 0f, "and slag alongside it");
    // Cold really is cold: the hearth's heat comes from the coke, not the blast.
    Assert.Equal(0f, scene.Heat.PreheatGain, 1);

    // Both taps are opened through the production right-click, not by poking the block entity.
    Assert.True(scene.OpenIronTap(), "the iron tap should open over its canal");
    Assert.True(scene.OpenSlagTap(), "the slag tap should open over its canal");

    scene.RunLive(30);

    Assert.True(
      scene.IronCanalUnits > 0,
      "pig should have reached the canal start"
    );
    // The slag stands under the cinder notch, so its tap has nothing to pour yet.
    Assert.True(
      scene.Core.Pool.TopBand(scene.Core.PoolCells.Count)
        < IiexValues.HearthSlagSpoutBand
    );
    Assert.Equal(0, scene.SlagCanalUnits);
    // The blast furnace makes pig iron, not plain iron - plain iron is a Bessemer over-blow product.
    Assert.Contains("pigiron", scene.IronCanalMetal);
    Assert.DoesNotContain("ingot-iron", scene.IronCanalMetal);
  }

  // Fails when a melted coke band renders slag at any ratio but the shipped 1.8 : 1 of iron to slag.
  [Fact]
  public void A_coke_heat_renders_slag_at_the_period_ratio_of_its_iron() {
    var scene = ColdBlastFurnaceScenes.Complete();

    Assert.True(
      scene.RunUntil(s => s.MoltenIron >= 400f, CampaignSeconds) > 0,
      "a coke-rich cold furnace should pool 400 units of pig within a campaign"
    );

    Assert.Equal(1.8f, scene.MoltenIron / scene.MoltenSlag, 1);
  }

  // Fails when a melted charcoal band renders slag at coke's 1.8 : 1 instead of its own 4.5 : 1 of iron to slag.
  [Fact]
  public void A_charcoal_heat_renders_slag_at_charcoals_ratio_of_its_iron() {
    // The charcoal rig's flame stays under the melt line at the shipped base temperature, so it is lifted to melt.
    float original = IiexValues.BfCombustionBaseTemp;
    try {
      IiexValues.Edit(c => c.BfCombustionBaseTemp = original + 250f);
      var scene = CharcoalShaft();

      Assert.True(
        scene.RunUntil(s => s.MoltenIron >= 400f, CampaignSeconds) > 0,
        "a charcoal shaft should pool 400 units of pig within a campaign"
      );

      Assert.Equal(4.5f, scene.MoltenIron / scene.MoltenSlag, 1);
    } finally {
      IiexValues.Edit(c => c.BfCombustionBaseTemp = original);
    }
  }

  #endregion

  #region Firing

  /// <summary>A full shaft with no carbon at the raceway never lights, even though its burden stamp still reads 30% coke.</summary>
  [Fact]
  public void A_full_shaft_with_no_coke_at_its_raceway_never_lights() {
    var noFuel = ColdBlastFurnaceScenes.NoCokeAtTheRaceway();
    Assert.True(noFuel.Core.StructureComplete);

    // The scene's own premises: not empty, not under-built.
    Assert.Equal(noFuel.ShaftCapacityUnits, noFuel.ColumnUnits);
    Assert.Equal(0, noFuel.CokeUnits);
    Assert.True(
      noFuel.ChargedMix.FuelFrac > 0f,
      "the burden must still be STAMPED with coke, or this cannot tell a band read from a stamp read"
    );

    // Watched continuously, not sampled at the end: a furnace that lit and went out reads Idle again by the last tick.
    bool everLit = false;
    noFuel.RunLive(120, s => everLit |= s.State != FurnaceState.Idle);

    Assert.False(
      everLit,
      "a shaft with no carbon in it should never catch at all"
    );
    Assert.Equal(FurnaceState.Idle, noFuel.State);

    // The control: the same burden laid as real rounds catches on its first tick.
    var lit = ColdBlastFurnaceScenes.Complete();
    Assert.True(lit.CokeUnits > 0);
    lit.RunLive(2);
    Assert.Equal(FurnaceState.Firing, lit.State);
  }

  /// <summary>A shaft piled entirely into one column of nine never lights, however much it holds.</summary>
  [Fact]
  public void A_shaft_piled_into_ONE_column_never_lights_however_much_is_in_it() {
    var tower = ColdBlastFurnaceScenes.OneTallColumn();

    Assert.True(tower.Core.StructureComplete);
    // The premise: the shaft is genuinely well charged, stated against its own capacity.
    Assert.True(
      tower.ColumnUnits > tower.ShaftCapacityUnits / 4,
      $"the scene must stand a substantial charge, or it proves nothing; "
        + $"{tower.ColumnUnits} of {tower.ShaftCapacityUnits}"
    );

    // Watched continuously, not sampled: a furnace that lit and went out reads Idle at the end anyway.
    bool everLit = false;
    tower.RunLive(120, s => everLit |= s.State != FurnaceState.Idle);

    Assert.False(
      everLit,
      "a shaft with eight empty columns should never catch"
    );

    // The control: the same total, spread into a complete course, lights at once.
    var course = ColdBlastFurnaceScenes.Complete(charge: tower.ColumnUnits);
    course.RunLive(2);
    Assert.Equal(FurnaceState.Firing, course.State);
  }

  /// <summary>Cutting the blast stops the melt without extinguishing the furnace: no iron is made after the cut and its zone smoulders its carbon.</summary>
  [Fact]
  public void Cutting_the_blast_stops_the_melt_and_the_zone_smoulders() {
    var scene = ColdBlastFurnaceScenes.Complete();
    Assert.True(
      scene.RunUntil(s => s.State == FurnaceState.Melting, CampaignSeconds) > 0,
      "the furnace should have reached Melting on blast"
    );
    Assert.True(
      scene.RunUntil(s => s.MoltenIron > 0f, BurnoutSeconds) > 0,
      "it should have banked real pig before the blast goes"
    );

    scene.CutBlast();
    scene.RunLive(2);
    Assert.Equal(0f, scene.Core.BlastFlowLps);
    float pool = scene.MoltenIron;
    float taken = CarbonTaken(scene);
    scene.RunLive(1200);

    Assert.NotEqual(FurnaceState.Idle, scene.State);
    Assert.Equal(pool, scene.MoltenIron, 3);
    Assert.True(
      CarbonTaken(scene) > taken,
      "a banked zone should smoulder its carbon"
    );
  }

  #endregion

  #region Melting

  /// <summary>A melting furnace's bath occupies the whole y=1 course while its burden stands from y=2 up, in separate cells.</summary>
  [Fact]
  public void A_melting_furnace_stands_its_bath_under_its_burden_not_in_it() {
    var scene = ColdBlastFurnaceScenes.Complete();
    Assert.True(
      scene.RunUntil(s => s.MoltenIron > 0f, CampaignSeconds) > 0,
      "the furnace should have melted something"
    );

    // The bath: the whole crucible course, and none of it a charge pile.
    foreach (int x in new[] { -1, 0, 1 }) {
      Assert.Equal(
        "iiex:hearthmetal-pigiron",
        scene.BlockAtLocal(x, 1, 0).Code?.ToString()
      );
      Assert.Null(scene.PileAtLocal(x, 1, 0));
    }

    // The burden: still standing, its lowest block on the shaft's own floor, not the crucible.
    Assert.True(
      scene.ColumnUnits > 0,
      "a melting furnace should still have burden standing in its shaft"
    );
    Assert.NotNull(scene.PileAtLocal(0, 2, 0));

    // The column reaches down into the crucible course: its floor cell is the bath's.
    Assert.NotNull(
      scene.Core.ChargeColumnAt(scene.Structure.Cell(0, 1, 0), out int index)
    );
    Assert.Equal(0, index);
  }

  /// <summary>The tally board's round, one coke box to five burden boxes, melts on a tub blower's air with the charging shutter left up.</summary>
  // Fails when the open shutter costs the hearth its melting heat (mutant: BfOpenDoorTopLoss back to 100).
  [Fact]
  public void The_boards_round_melts_on_a_tub_blower_with_the_shutter_up() {
    var scene = new ColdBlastFurnaceRig(
      charge: 0,
      burden: ColdBlastFurnaceScenes.Round(5f)
    )
      .PressuriseBlast(blowerLps: IiexValues.TwinTubBlowerOutputPerSecond)
      .BlowIn();
    if (!scene.Hopper.IsOpen)
      scene.Hopper.Toggle();
    Assert.True(scene.Core.ChargeDoorOpen);

    Assert.True(
      scene.RunUntil(s => s.MoltenIron > 0f, CampaignSeconds) > 0,
      $"the round should render pig with the shutter up; the hearth holds {scene.Temp} C"
    );
    Assert.True(scene.Core.ChargeDoorOpen);
  }

  /// <summary>A round of 8 burden items a coke item, past the 6.79 break-even, lights and holds on cold blast at about 1471 C (1492 C less the 21 C of ambient and transfer loss) against the 1482 C melt line, and never melts.</summary>
  [Fact]
  public void A_round_past_break_even_lights_holds_and_never_melts() {
    var stalled = ColdBlastFurnaceScenes.PastBreakEvenBurden();

    Assert.True(
      stalled.RunUntil(s => s.State == FurnaceState.Firing, 30) > 0,
      "a standard burden should still LIGHT - it is the melt it never reaches"
    );

    // Watched every second: a furnace that crossed the melt line and fell back reads Firing at the end regardless.
    float taken = CarbonTaken(stalled);
    float hottest = 0f;
    bool everMelted = false;
    stalled.RunLive(
      3600,
      s => {
        hottest = Math.Max(hottest, s.Temp);
        everMelted |= s.State == FurnaceState.Melting;
      }
    );

    Assert.False(
      everMelted,
      "a standard burden must never reach Melting on cold blast"
    );
    Assert.True(
      hottest < IiexValues.BfIronMeltingPoint,
      $"a standard burden should hold below the melt line, peaked at {hottest} C"
    );
    Assert.Equal(0f, stalled.MoltenIron, 3);
    Assert.Equal(0f, stalled.MoltenSlag, 3);

    // A hold, not a spent campaign: every column hangs and smoulders its zone carbon at the banked rate, which leaves the charge salvageable.
    Assert.Equal(stalled.ColumnKeys.Count, stalled.HungColumns);
    Assert.True(CarbonTaken(stalled) > taken);
    stalled.PutOut();
    Assert.Equal(FurnaceState.Idle, stalled.State);
    Assert.True(stalled.ColumnUnits > 0);

    // Read on a fresh scene still in the stall; the one above has already gone out.
    var naming = ColdBlastFurnaceScenes.PastBreakEvenBurden();
    Assert.True(naming.RunUntil(s => s.State == FurnaceState.Firing, 30) > 0);
    naming.RunLive(1200);
    Assert.Equal(naming.Heat.TProcess, naming.Temp, 1); // arrived at the balance, not still climbing
    Assert.True(
      Math.Abs(naming.Temp - 1471.5f) < 5f,
      $"8:1 chills at {naming.Temp} C against 1471.5 C"
    );
    using (WindowRig lang = CupolaInfoTests.EnglishRig())
      Assert.Contains("; Under the ", naming.CoreInfo());

    // The control: the same rig with coke-rich burden crosses into Melting in the same window.
    var melting = ColdBlastFurnaceScenes.Complete();
    Assert.True(
      melting.RunUntil(s => s.State == FurnaceState.Melting, CampaignSeconds)
        > 0
    );
    Assert.Equal(FurnaceState.Melting, melting.State);
  }

  /// <summary>Recharging a firing furnace at half its carbon extends its campaign past an unrecharged control.</summary>
  [Fact]
  public void Refilling_a_firing_furnace_extends_the_campaign() {
    var refilled = ColdBlastFurnaceScenes.Complete();
    var control = ColdBlastFurnaceScenes.Complete();

    Assert.True(
      refilled.RunUntil(s => s.State == FurnaceState.Melting, CampaignSeconds)
        > 0
    );
    Assert.True(
      control.RunUntil(s => s.State == FurnaceState.Melting, CampaignSeconds)
        > 0
    );

    int charged = refilled.CokeUnits;
    int half = charged / 2;
    Assert.True(
      half > 0,
      "the scene must carry real carbon, or there is nothing to halve"
    );

    // Burn until roughly half the carbon is gone.
    Assert.True(
      refilled.RunUntil(s => s.CokeUnits <= half, BurnoutSeconds) > 0
    );
    Assert.True(control.RunUntil(s => s.CokeUnits <= half, BurnoutSeconds) > 0);
    Assert.NotEqual(FurnaceState.Idle, refilled.State);
    Assert.NotEqual(FurnaceState.Idle, control.State);

    // The one difference: the player charges again.
    refilled.Recharge(refilled.ShaftCapacityUnits);

    // The recharge must be visible to the furnace, not merely present in the world.
    refilled.RunLive(1);
    Assert.True(
      refilled.CokeUnits > half,
      $"the recharge should show up in the carbon the furnace can reach; still {refilled.CokeUnits}"
    );

    // The window is the control's own life, not a constant.
    int controlLived = control.RunUntil(
      s => s.State == FurnaceState.Idle,
      BurnoutSeconds
    );
    Assert.True(
      controlLived > 0,
      "the un-refilled furnace should run out of carbon and go out"
    );
    Assert.True(
      control.CokeUnits <= ColdBlastFurnaceRig.UnitsPerFuelItem,
      $"the control should have burned its carbon down to at most the one item burn-out salvages; {control.CokeUnits} u stand"
    );

    bool everWentOut = false;
    refilled.RunLive(
      controlLived,
      s => everWentOut |= s.State == FurnaceState.Idle
    );

    Assert.False(
      everWentOut,
      "a recharged furnace should not go out while the control burned out"
    );
    Assert.True(refilled.CokeUnits > 0, "and it still has carbon left to burn");
    Assert.True(
      refilled.MoltenIron > 0f,
      "and it kept making pig the whole way"
    );

    // The recharge sits on top of the column: the furnace reads Firing until burden descends to the raceway.
    float moltenBefore = refilled.MoltenIron;
    Assert.True(
      refilled.RunUntil(s => s.State == FurnaceState.Melting, BurnoutSeconds)
        > 0,
      "the recharged furnace should reach Melting once its burden descends"
    );
    float moltenAtMelting = refilled.DrainPool();
    // The recharged burden warms down to the raceway first; iron renders a few minutes after Melting.
    Assert.True(
      refilled.RunUntil(s => s.MoltenIron > 0f, 300) > 0,
      $"the campaign should resume after Melting; {moltenAtMelting} of {moltenBefore} before"
    );
  }

  /// <summary>A furnace whose burden has melted out with coke left reads Firing, and Melting again once burden is charged.</summary>
  [Fact]
  public void A_furnace_out_of_burden_fires_until_burden_is_charged_again() {
    var scene = ColdBlastFurnaceScenes.Complete(charge: 3 * 256);
    Assert.True(
      scene.RunUntil(s => s.State == FurnaceState.Melting, CampaignSeconds) > 0
    );

    Assert.True(
      scene.RunUntil(s => s.BurdenUnits <= 0, BurnoutSeconds) > 0,
      "the burden should melt through"
    );
    scene.RunLive(1);
    Assert.True(scene.CokeUnits > 0, "coke must be left at the raceway");
    Assert.Equal(FurnaceState.Firing, scene.State);

    scene.Recharge(scene.ShaftCapacityUnits);
    Assert.True(
      scene.RunUntil(s => s.State == FurnaceState.Melting, CampaignSeconds) > 0,
      "burden at the raceway should bring the furnace back to Melting"
    );
  }

  #endregion

  #region Tapping

  [Fact]
  public void A_full_canal_backs_the_pour_up_and_the_pool_stops_draining() {
    var scene = ColdBlastFurnaceScenes.StandardBurden();
    Assert.True(
      scene.RunUntil(s => s.State == FurnaceState.Melting, CampaignSeconds) > 0
    );
    Assert.True(scene.OpenIronTap());

    // The runout fills to its own capacity and stops accepting.
    Assert.True(
      scene.RunUntil(s => s.IronCanalUnits >= s.IronCanalCapacity, 400) > 0,
      "the open tap should fill the canal start to capacity"
    );
    Assert.Equal(scene.IronCanalCapacity, scene.IronCanalUnits);

    // With the runout brim-full the pour is refused; the pool is held, not silently swallowed.
    float pooled = scene.MoltenIron;
    // Iron renders when a coke unit burns, about one a minute.
    int grew = scene.RunUntil(s => s.MoltenIron > pooled, 120);

    Assert.Equal(scene.IronCanalCapacity, scene.IronCanalUnits);
    Assert.True(
      grew > 0,
      $"a backed-up tap must not eat the pool; {scene.MoltenIron} vs {pooled}"
    );

    // The control: clearing the runout makes the very next tick pour again.
    scene.IronCanal.DrainMetal(scene.IronCanalCapacity);
    Assert.Equal(0, scene.IronCanalUnits);
    scene.RunLive(1);
    Assert.True(
      scene.IronCanalUnits > 0,
      "with the runout clear the same tap should pour again"
    );
  }

  /// <summary>Pins the tap's per-tick drain rate: <c>Ceiling(min(TapDrainPerTick, MoltenIron) * TapIronStackFactor)</c>, 100 at the shipped values.</summary>
  [Fact]
  public void A_freshly_opened_tap_drains_exactly_one_ticks_worth_not_a_hidden_ceiling() {
    var scene = ColdBlastFurnaceScenes.Complete();
    Assert.True(
      scene.RunUntil(s => s.MoltenIron > 200f, CampaignSeconds) > 0,
      "need a pool well past a single tick's cap before measuring one tick's drain"
    );

    Assert.True(scene.OpenIronTap(), "the iron tap should open over its canal");
    Assert.Equal(0, scene.IronCanalUnits); // nothing has drained yet - the tap was closed

    scene.RunLive(1);

    Assert.Equal(100, scene.IronCanalUnits);
  }

  #endregion

  /// <summary>A line holding barely over ambient and a trickle of air does not turn the furnace away: it takes what
  /// arrives and reads <c>K Q^2</c>. Fails with a pressure threshold on the draw (the furnace takes no air at a line
  /// under it) or the reading not following the flow taken.</summary>
  [Fact]
  public void A_weak_blast_is_taken_whole_and_read_as_K_Q_squared() {
    var scene = ColdBlastFurnaceScenes
      .Complete(charge: 0)
      .PressuriseBlast(pressure: 1.0513f, blowerLps: 120f);

    Assert.True(scene.RunUntil(s => s.State != FurnaceState.Idle, 30) > 0);
    scene.RunLive(10);

    float flow = scene.Core.BlastFlowLps;
    Assert.True(flow > 0f, "a weak blast must still be drawn on");
    Assert.True(
      flow <= 120f + 0.5f,
      $"the furnace took {flow} L/s of a 120 L/s blast"
    );
    Assert.Equal(
      IiexValues.BfBlastDemandKCoke * (flow / 1000f) * (flow / 1000f),
      scene.Core.BlastPressureKPa,
      3
    );
  }

  /// <summary>A charcoal raceway reads charcoal's resistance and need, a coke one coke's. Fails with the fuel
  /// weighting dropped (both read coke's).</summary>
  [Fact]
  public void The_fuel_at_the_raceway_picks_the_furnaces_resistance() {
    var coke = ColdBlastFurnaceScenes.Complete(charge: -1);
    var charcoal = CharcoalShaft();

    float cokeK = Resistance(coke);
    float charcoalK = Resistance(charcoal);

    Assert.Equal(IiexValues.BfBlastDemandKCoke, cokeK, 3);
    Assert.Equal(IiexValues.BfBlastDemandKCharcoal, charcoalK, 3);
  }

  /// <summary>A flame past the tightening point raises the furnace's resistance by one <c>K</c> for every <c>BfTightSpanC</c> over it, and one under it leaves <c>K</c> alone.
  /// Fails with the tightening dropped (K stays coke's at 1849 C) or started below the point (K rises at 1700 C).</summary>
  [Fact]
  public void A_flame_past_the_tightening_point_raises_the_blast_resistance() {
    var scene = ColdBlastFurnaceScenes.Complete(charge: -1);
    float point = IiexValues.BfIronMeltingPoint + IiexValues.BfTightMarginC;

    ReflectionHelpers.SetProperty(scene.Core, "_internalTemp", point - 50f);
    Assert.Equal(IiexValues.BfBlastDemandKCoke, Resistance(scene), 3);

    ReflectionHelpers.SetProperty(scene.Core, "_internalTemp", point + 100f);
    Assert.Equal(
      IiexValues.BfBlastDemandKCoke * (1f + 100f / IiexValues.BfTightSpanC),
      Resistance(scene),
      3
    );
  }

  /// <summary>With one of the two tuyeres fed the gauge reads <c>K (n / m)^2 Q^2</c>, four times what the same flow reads on both.
  /// Fails with the reading taking <c>K</c> whole whatever the tuyeres fed.</summary>
  [Fact]
  public void One_tuyere_fed_reads_four_times_the_gauge_of_both() {
    float Gauge(bool oneFed) {
      var scene = ColdBlastFurnaceScenes
        .Complete(charge: 0)
        .PressuriseBlast(blowerLps: 100f);
      if (oneFed)
        scene.FeedFirstTuyereOnly();
      Assert.True(scene.RunUntil(s => s.State != FurnaceState.Idle, 30) > 0);
      scene.RunLive(10);
      float flow = scene.Core.BlastFlowLps;
      Assert.True(flow > 0f, "the blast must be drawn on");
      return scene.Core.BlastPressureKPa / (flow * flow);
    }

    Assert.Equal(4f, Gauge(oneFed: true) / Gauge(oneFed: false), 2);
  }

  /// <summary>Two tuyeres on one main both draw every tick at the operating point: the lesser of what the blowers offer and the furnace's
  /// capacity at their ceiling, <c>sqrt(p_ceiling / K)</c>, the furnace reading <c>K Q^2</c> over ambient with the main's loss on top. Its two pipes hold 3 L over the
  /// atmosphere at 5.2 kPa, so the 800 L/s row takes the capacity only as a throughflow.
  /// Fails with the flow drawn from the main's pool (the 800 L/s row takes 3 L/s), with the offer counted as the litres the pool had headroom
  /// for, and with the capacity read at the gauge after the blowers instead of their ceiling.</summary>
  [Theory]
  [InlineData(30f, 14f)]
  [InlineData(800f, 1.0513f)]
  public void Two_tuyeres_on_one_main_take_the_lesser_of_offer_and_capacity(
    float blowerLps,
    float ceilingAtm
  ) {
    var scene = ColdBlastFurnaceScenes
      .Complete(charge: 0)
      .JoinTuyereMains()
      .PressuriseBlast(pressure: ceilingAtm, blowerLps: blowerLps);
    Assert.True(scene.RunUntil(s => s.State != FurnaceState.Idle, 30) > 0);
    scene.RunLive(20);

    scene.RunLive(
      10,
      s => {
        float k = Resistance(s);
        float expected = Math.Min(
          blowerLps,
          BlastOperatingPoint.CapacityM3s(
            k,
            BlastOperatingPoint.GaugeKPa(ceilingAtm)
          ) * 1000f
        );
        float flow = s.Core.BlastFlowLps;
        Assert.Equal(expected, flow, 0.02f * expected);
        float gauge = BlastOperatingPoint.PressureKPa(k, flow / 1000f);
        Assert.Equal(gauge, s.Core.BlastPressureKPa, 3);
        float loss = BlastOperatingPoint.MainLossKPa(
          BlastMainDraw.MainResistance(s.Main, s.World.Accessor, s.NowMs),
          flow / 1000f
        );
        Assert.Equal(
          1f + (gauge + loss) / BlastOperatingPoint.AtmosphereKPa,
          s.MainAtm,
          4
        );
      }
    );
  }

  private static float Resistance(ColdBlastFurnaceRig scene) =>
    (float)
      ReflectionHelpers.Invoke(
        scene.Core,
        "BlastDemandK",
        ReflectionHelpers.Invoke(scene.Core, "CollectCharge")!
      )!;

  #region Tick order

  // World time in ms the tick-order scenes start their clocks at.
  private const long ClockStart = 1_000_000;

  // Free air in L/s the blower stand-in offers in the tick-order scenes, under the joined main's capacity.
  private const float OrderLps = 200f;

  /// <summary>A lit furnace with both tuyeres on one main, ready for a blower stand-in.</summary>
  private static ColdBlastFurnaceRig OrderScene() {
    var scene = ColdBlastFurnaceScenes
      .Complete(charge: 0)
      .JoinTuyereMains()
      .PressuriseBlast(blowerLps: OrderLps);
    Assert.True(scene.RunUntil(s => s.State != FurnaceState.Idle, 30) > 0);
    return scene;
  }

  /// <summary>Runs a schedule of blower ticks (span in s) and furnace ticks (no span) in the order given.</summary>
  /// <returns>The flow and gauge after each furnace tick, and the back-pressure each blower tick blows against.</returns>
  private static (
    List<float> flows,
    List<float> gauges,
    List<float> backs
  ) RunOrder(IEnumerable<(long ms, float? span)> schedule) {
    var scene = OrderScene();
    var flows = new List<float>();
    var gauges = new List<float>();
    var backs = new List<float>();
    foreach (var (ms, span) in schedule) {
      if (span is { } seconds) {
        backs.Add(scene.BackPressureAt(ms));
        scene.StrokeAt(ms, OrderLps, seconds);
      } else {
        scene.TickAt(ms);
        flows.Add(scene.Core.BlastFlowLps);
        gauges.Add(scene.Core.BlastPressureKPa);
      }
    }
    return (flows, gauges, backs);
  }

  /// <summary>The same offers give the same air and the same gauges whether the blower ticks between the furnace's ticks, on
  /// them, or drifts across them: past a tick (one furnace tick with no new offer) and back (one with two). Fails with the
  /// offer read as the counted litres alone (the crossing ticks read 0 and twice the blast) and with the blower reading the
  /// pool its own last stroke filled (the ceiling after two strokes in a row).</summary>
  [Fact]
  public void The_same_offers_in_any_tick_order_draw_the_same_air_at_the_same_gauge() {
    const int seconds = 16;
    var alternate = new List<(long, float?)>();
    var coincide = new List<(long, float?)>();
    var cross = new List<(long, float?)>();
    long lastStroke = ClockStart - 1010;
    for (int i = 0; i < seconds; i++) {
      long tick = ClockStart + 1000L * i;
      alternate.Add((tick + 300, 1f));
      alternate.Add((tick + 800, null));
      coincide.Add((tick, null));
      coincide.Add((tick, 1f));
      long stroke = tick + (i is >= 6 and < 12 ? 10 : -10);
      cross.Add((stroke, (stroke - lastStroke) / 1000f));
      cross.Add((tick, null));
      lastStroke = stroke;
    }
    cross.Sort((a, b) => a.Item1.CompareTo(b.Item1));

    var orders = new[]
    {
      ("alternate", RunOrder(alternate)),
      ("coincide", RunOrder(coincide)),
      ("cross", RunOrder(cross)),
    };
    float steadyGauge = orders[0].Item2.gauges[seconds - 1];
    Assert.True(steadyGauge > 0f, "the furnace must read a blast gauge");
    float drawn = orders[0].Item2.flows.Skip(2).Sum();
    foreach (var (name, (flows, gauges, backs)) in orders) {
      for (int i = 2; i < seconds; i++) {
        Assert.True(
          Math.Abs(flows[i] - OrderLps) <= 0.05f * OrderLps,
          $"{name}: tick {i} drew {flows[i]} L/s of a {OrderLps} L/s offer"
        );
        Assert.True(
          Math.Abs(gauges[i] - steadyGauge) <= 0.1f * steadyGauge,
          $"{name}: tick {i} read {gauges[i]} kPa against {steadyGauge}"
        );
      }
      for (int i = 3; i < seconds; i++)
        Assert.True(
          Math.Abs(backs[i] - steadyGauge) <= 0.1f * steadyGauge,
          $"{name}: blower tick {i} blew against {backs[i]} kPa, the furnace read {steadyGauge}"
        );
      Assert.Equal(drawn, flows.Skip(2).Sum(), 0.02f * drawn);
    }
  }

  /// <summary>A blower that stops is read as the rest of its last stroke at the furnace's next tick and stopped after it, the
  /// main left at what it holds, and a restart reads the elapsed share of its first stroke and then the whole blast. Fails
  /// with a stopped blower's offer not recorded (the old stroke goes on being read), with the drained main's gauge not
  /// recorded (the blower reads the old blast), and with the rest of the last stroke dropped or read twice (the stop reads
  /// nothing or the restart reads half as much blast again).</summary>
  [Fact]
  public void A_stopped_blower_is_read_stopped_at_the_next_tick_and_whole_when_it_restarts() {
    var scene = OrderScene();
    long t = ClockStart;
    for (int i = 0; i < 4; i++, t += 1000)
      scene.StrokeAt(t + 300, OrderLps).TickAt(t + 800);
    float steadyGauge = scene.Core.BlastPressureKPa;

    scene.StrokeAt(t + 300, 0f).TickAt(t + 800);
    Assert.Equal(OrderLps / 2f, scene.Core.BlastFlowLps, 0.05f * OrderLps);
    t += 1000;
    scene.StrokeAt(t + 300, 0f).TickAt(t + 800);
    Assert.True(
      scene.Core.BlastFlowLps < 0.05f * OrderLps,
      $"a stopped blower still blew {scene.Core.BlastFlowLps} L/s"
    );
    Assert.True(
      scene.BackPressureAt(t + 1300) < 0.5f * steadyGauge,
      $"the restarting blower blows against {scene.BackPressureAt(t + 1300)} kPa"
    );

    t += 1000;
    scene.StrokeAt(t + 300, OrderLps).TickAt(t + 800);
    Assert.Equal(OrderLps / 2f, scene.Core.BlastFlowLps, 0.05f * OrderLps);
    t += 1000;
    scene.StrokeAt(t + 300, OrderLps).TickAt(t + 800);
    Assert.Equal(OrderLps, scene.Core.BlastFlowLps, 0.05f * OrderLps);
  }

  /// <summary>Two furnace ticks between two strokes, and two strokes between two furnace ticks, each read the offer once:
  /// no tick reads 0 and none reads two strokes. Fails with the rest of each stroke not subtracted (a stroke is read whole
  /// at the first tick after it).</summary>
  [Fact]
  public void Crossed_ticks_read_no_gap_and_no_double() {
    var twoDraws = new List<(long, float?)>();
    var twoBlows = new List<(long, float?)>();
    for (int i = 0; i < 16; i++) {
      long tick = ClockStart + 1000L * i;
      if (i % 2 == 0)
        twoDraws.Add((tick + 500, 2f));
      twoDraws.Add((tick, null));
      twoBlows.Add((tick - 500, 0.5f));
      twoBlows.Add((tick, 0.5f));
      twoBlows.Add((tick, null));
    }
    twoDraws.Sort((a, b) => a.Item1.CompareTo(b.Item1));
    twoBlows.Sort((a, b) => a.Item1.CompareTo(b.Item1));

    foreach (
      var (name, (flows, _, _)) in new[]
      {
        ("two draws", RunOrder(twoDraws)),
        ("two blows", RunOrder(twoBlows)),
      }
    )
      for (int i = 3; i < flows.Count; i++)
        Assert.True(
          Math.Abs(flows[i] - OrderLps) <= 0.1f * OrderLps,
          $"{name}: tick {i} drew {flows[i]} L/s of a {OrderLps} L/s offer"
        );
  }

  /// <summary>A blower that no longer ticks at all is drawn on to the end of the span its last offer covered and no further.
  /// Fails with the stroke read past that span (the furnace blows on forever).</summary>
  [Fact]
  public void A_blower_that_no_longer_ticks_is_drawn_on_to_the_end_of_its_last_span() {
    var scene = OrderScene();
    long t = ClockStart;
    for (int i = 0; i < 4; i++, t += 1000)
      scene.StrokeAt(t + 300, OrderLps).TickAt(t + 800);

    scene.TickAt(t + 800);
    Assert.Equal(OrderLps / 2f, scene.Core.BlastFlowLps, 0.05f * OrderLps);
    scene.TickAt(t + 1800);
    Assert.True(
      scene.Core.BlastFlowLps < 0.05f * OrderLps,
      $"a blower gone a second past its span still blew {scene.Core.BlastFlowLps} L/s"
    );
  }

  /// <summary>A blower reads the gauge the furnace settled its main at for two seconds of it, and the main's own pool once
  /// the furnace has not settled it for longer. Fails with the settle read however old (the blower of a cold furnace reads
  /// its last blast) and with the pool read at once (the second stroke reads the ceiling).</summary>
  [Fact]
  public void A_blower_reads_the_furnace_s_settle_for_two_seconds_then_the_pool() {
    var scene = OrderScene();
    long t = ClockStart;
    for (int i = 0; i < 4; i++, t += 1000)
      scene.StrokeAt(t + 300, OrderLps).TickAt(t + 800);
    float steadyGauge = scene.Core.BlastPressureKPa;
    scene.StrokeAt(t + 300, OrderLps);
    float poolGauge = BlastOperatingPoint.GaugeKPa(scene.MainAtm);
    Assert.True(poolGauge > 2f * steadyGauge, "the stroke fills the main");

    Assert.Equal(
      steadyGauge,
      scene.BackPressureAt(t - 200 + 2000),
      0.1f * steadyGauge
    );
    Assert.Equal(poolGauge, scene.BackPressureAt(t - 200 + 2001), 3);
  }

  #endregion

  #region Breach

  /// <summary>A breached lit furnace falls to open-air temperature, hangs and holds its charge, still lit; <c>OnStructureLost</c> must not take the choke path through <c>Extinguish()</c>.</summary>
  [Fact]
  public void A_breached_lit_furnace_holds_its_charge_still_lit_and_makes_nothing() {
    var scene = ColdBlastFurnaceScenes.Complete();
    Assert.True(
      scene.RunUntil(s => s.MoltenIron > 0f, CampaignSeconds) > 0,
      "the furnace should be melting before its wall comes out"
    );

    scene.Breach();
    scene.RunLive(5);
    Assert.False(
      scene.Core.StructureComplete,
      "the breach should be visible to the furnace"
    );

    float taken = CarbonTaken(scene);
    float made = scene.MoltenIron;
    scene.RunLive(4 * HourSeconds);

    // Still alight, and smouldering under the cold flame.
    Assert.NotEqual(FurnaceState.Idle, scene.State);
    Assert.True(CarbonTaken(scene) > taken);

    // ...and running on natural draught alone, well below the melt line.
    Assert.True(
      scene.Temp < IiexValues.BfIronMeltingPoint,
      $"a breach is open to the air, so it should fall to natural draught; was {scene.Temp} C"
    );
    Assert.Equal(made, scene.MoltenIron, 3);
  }

  [Fact]
  public void A_breached_IDLE_furnace_stays_idle_and_cannot_be_lit_through_the_hole() {
    // Staged on a permanently-incomplete scene, not by breaching a complete one; the structure monitor
    // only re-runs every few seconds.
    var scene = ColdBlastFurnaceScenes.Incomplete();
    Assert.False(scene.Core.StructureComplete);
    Assert.Equal(FurnaceState.Idle, scene.State);

    scene.RunLive(120);

    Assert.Equal(FurnaceState.Idle, scene.State);
    Assert.Equal(0f, scene.MoltenIron, 3);
  }

  #endregion

  #region Extinguish

  [Fact]
  public void The_pool_freezes_onto_the_hearth_rather_than_vanishing() {
    var scene = ColdBlastFurnaceScenes.Complete();
    Assert.True(
      scene.RunUntil(s => s.MoltenIron > 0f, CampaignSeconds) > 0,
      "the furnace should have made pig before it is put out"
    );

    // Runs the campaign out with the taps shut, recording the pool as of the last lit tick.
    float pooled = 0f;
    Assert.True(
      scene.RunUntil(
        s => s.State == FurnaceState.Idle,
        BurnoutSeconds,
        s => {
          if (s.State != FurnaceState.Idle)
            pooled = s.MoltenIron;
        }
      ) > 0,
      "a furnace should go out when its carbon is gone"
    );
    Assert.True(pooled > 0f);

    // The pool freezes across the crucible course as solid iron, three cells wide.
    var crucible = new[] { (-1, 1, 0), (0, 1, 0), (1, 1, 0) };
    foreach (var (x, y, z) in crucible)
      Assert.Equal(
        "iiex:hearthmetal-pigiron",
        scene.BlockAtLocal(x, y, z).Code?.ToString()
      );

    // The frozen pool is the cells' own contents; every unit liquid at shutdown still stands on the
    // crucible floor.
    Assert.Equal(pooled, scene.MoltenIron, 3);
  }

  [Fact]
  public void Burnt_out_charge_comes_back_as_salvage_richer_in_coke_at_the_top() {
    // Ore and flux survive verbatim; only the coke burns out, by height. Run on the standard burden,
    // which never melts.
    var scene = ColdBlastFurnaceScenes.PastBreakEvenBurden();
    Assert.True(
      scene.RunUntil(s => s.State == FurnaceState.Firing, 30) > 0,
      "the furnace should have lit"
    );

    // Chilled and put out with the blowers left running; the whole shaft stands to be salvaged.
    scene.RunLive(60);
    Assert.Equal(scene.ColumnKeys.Count, scene.HungColumns);
    scene.PutOut();
    Assert.Equal(FurnaceState.Idle, scene.State);

    // Both piles are still charge piles, burned out but not destroyed or slagged.
    Assert.Equal(
      "iiex:furnace-chargepile",
      scene.BlockAtLocal(0, 2, 0).Code?.ToString()
    );
    Assert.Equal(
      "iiex:furnace-chargepile",
      scene.BlockAtLocal(0, scene.TopPileOfColumn(0, 0), 0).Code?.ToString()
    );
    Assert.NotNull(scene.PileAtLocal(0, 2, 0));
    Assert.NotNull(scene.PileAtLocal(0, scene.TopPileOfColumn(0, 0), 0));

    int topCell = scene.TopPileOfColumn(0, 0);
    int topFuelCell = scene.TopFuelCellOfColumn(0, 0);
    BurdenMix bottom = scene.SalvageAtLocal(0, 2, 0); // level with the tuyeres
    BurdenMix top = scene.SalvageAtLocal(0, topCell, 0); // highest cell still holding charge

    // The salvage is real: ore and flux come back untouched at both ends of the column.
    Assert.Equal(ColdBlastFurnaceScenes.Bed.Iron, bottom.Iron, 3);
    Assert.Equal(ColdBlastFurnaceScenes.Bed.Iron, top.Iron, 3);
    Assert.Equal(ColdBlastFurnaceScenes.Bed.Flux, bottom.Flux, 3);
    Assert.Equal(ColdBlastFurnaceScenes.Bed.Flux, top.Flux, 3);

    // The gradient is in the coke bands, the burden's own stamp carrying no fuel.
    int bottomFuel = scene.FuelUnitsAtLocal(0, 2, 0);
    int topFuel = scene.FuelUnitsAtLocal(0, topFuelCell, 0);
    Assert.True(
      topFuel > bottomFuel,
      $"the top of the shaft should keep more coke than the bottom; top {topFuel} vs bottom {bottomFuel}"
    );
    Assert.Equal(0, bottomFuel); // BfBurnoutFuelRetainedBottom is 0
  }

  /// <summary>Burn-out is applied once: salvage left unread for twenty minutes does not decay further.</summary>
  [Fact]
  public void A_furnace_left_alone_after_it_goes_out_keeps_burning_its_own_salvage() {
    var scene = ColdBlastFurnaceScenes.PastBreakEvenBurden();
    Assert.True(scene.RunUntil(s => s.State == FurnaceState.Firing, 30) > 0);
    scene.RunLive(60);
    scene.PutOut();
    Assert.Equal(FurnaceState.Idle, scene.State);

    // The salvage the player is owed, read on the tick the fire died.
    int topCell = scene.TopFuelCellOfColumn(0, 0);
    int owed = scene.FuelUnitsAtLocal(0, topCell, 0);
    Assert.True(owed > 0, "the top of the column should keep some coke");
    int cokeLeft = scene.CokeUnits;

    // Nobody comes back for the column for another twenty minutes.
    scene.RunLive(1200);

    Assert.Equal(FurnaceState.Idle, scene.State);
    Assert.Equal(owed, scene.FuelUnitsAtLocal(0, topCell, 0));
    // The coke bands stay untouched too; BfBurnoutFuelRetainedBottom is 0, leaving the raceway with none.
    Assert.Equal(cokeLeft, scene.CokeUnits);
  }

  #endregion

  #region Charcoal salvage

  // Everything above lays coke; charcoal is priced at 0.28 of coke's carbon per unit (CarbonPerUnit), and these
  // cases cannot pass on a coke-only machine.

  /// <summary>The geometric twin of <see cref="ColdBlastFurnaceScenes.StandardBurden"/>, laid in charcoal at the working round's layout.</summary>
  private static ColdBlastFurnaceRig CharcoalShaft() =>
    ColdBlastFurnaceScenes
      .Complete(charge: -1, fuelFrac: ColdBlastFurnaceScenes.Standard.FuelFrac)
      .ChargeWithFuel(ColdBlastFurnaceRig.CharcoalCode);

  /// <summary>A charcoal furnace that went out cannot re-derive itself alight off its own salvage.</summary>
  [Fact]
  public void A_charcoal_furnace_that_went_out_cannot_relight_off_its_own_salvage() {
    var scene = CharcoalShaft();

    // The scene's own premises: real fuel bands, not coke.
    Assert.True(
      scene.FuelBandUnits > 0,
      "the shaft must actually hold fuel bands"
    );
    Assert.Equal(scene.FuelBandUnits * 0.14f, scene.CarbonUnits, 3); // charcoal's carbon per unit, against a coke item's 1 over its 2 units

    Assert.True(
      scene.RunUntil(s => s.State == FurnaceState.Firing, 30) > 0,
      "a complete raceway course of charcoal should LIGHT - it is the melt it never reaches"
    );
    scene.RunLive(60);
    Assert.Equal(scene.ColumnKeys.Count, scene.HungColumns);
    scene.PutOut();
    Assert.Equal(FurnaceState.Idle, scene.State);

    // The salvage is real: charcoal survives up the shaft, where the blast never reached.
    Assert.True(
      scene.FuelBandUnits > 0,
      "the top of the column should keep some charcoal, or there is no salvage to speak of"
    );
    // ...and none of it is left in front of a tuyere, on any column - which is the gate.
    foreach (ChargeColumn column in scene.Core.ShaftColumns.Values)
      Assert.False(
        column.Segments.Count > 0
          && BlockEntityFurnaceCore.IsFuelCode(column.Segments[0].Material),
        "burnt-out charge must leave no carbon at the raceway of any column"
      );

    int fuel = scene.FuelBandUnits;
    float carbon = scene.CarbonUnits;

    // Nobody comes back for the column for another twenty minutes.
    bool everLit = false;
    scene.RunLive(1200, s => everLit |= s.State != FurnaceState.Idle);

    Assert.False(
      everLit,
      "a dead charcoal furnace must never re-derive itself alight"
    );
    Assert.Equal(FurnaceState.Idle, scene.State);
    Assert.Equal(fuel, scene.FuelBandUnits); // the bands are untouched, which the stamp alone cannot say
    Assert.Equal(carbon, scene.CarbonUnits, 3);
  }

  /// <summary>Charcoal salvage keeps its ore and flux on the same height gradient as coke's.</summary>
  [Fact]
  public void Charcoal_salvage_keeps_its_ore_and_flux_on_the_same_gradient_as_cokes() {
    var scene = CharcoalShaft();
    Assert.True(
      scene.RunUntil(s => s.State == FurnaceState.Firing, 30) > 0,
      "the furnace should have lit"
    );
    scene.RunLive(60);
    Assert.Equal(scene.ColumnKeys.Count, scene.HungColumns);
    scene.PutOut();
    Assert.Equal(FurnaceState.Idle, scene.State);

    // Still charge piles, at both ends of the column - burned out, not destroyed and not slagged.
    Assert.NotNull(scene.PileAtLocal(0, 2, 0));
    Assert.NotNull(scene.PileAtLocal(0, scene.TopPileOfColumn(0, 0), 0));

    BurdenMix charged = scene.ChargedMix;
    BurdenMix bottom = scene.SalvageAtLocal(0, 2, 0); // level with the tuyeres
    BurdenMix top = scene.SalvageAtLocal(0, scene.TopPileOfColumn(0, 0), 0); // highest cell still holding charge

    Assert.Equal(ColdBlastFurnaceScenes.Bed.Iron, bottom.Iron, 3);
    Assert.Equal(ColdBlastFurnaceScenes.Bed.Iron, top.Iron, 3);
    Assert.Equal(ColdBlastFurnaceScenes.Bed.Flux, bottom.Flux, 3);
    Assert.Equal(ColdBlastFurnaceScenes.Bed.Flux, top.Flux, 3);

    Assert.True(
      scene.KeptAtSomeCellOf(0, 0, top.Fuel / charged.Fuel),
      $"the top's kept share {top.Fuel / charged.Fuel} should be the burn-out share of a cell of the column"
    );
    Assert.Equal(
      charged.Fuel * IiexValues.BfBurnoutFuelRetainedBottom,
      bottom.Fuel,
      4
    );
  }

  #endregion

  #region Charcoal is a trade, not an alias

  // These cases prove charcoal is priced, not merely surviving; the ratio is read off the registry, never
  // off CarbonPerUnit.

  /// <summary>The carbon one charge unit of <paramref name="code"/> carries, in coke units, recomputed from the registry.</summary>
  private static float CarbonOf(string code) =>
    MaterialRoleRegistry.ValueOf(Roles.Fuel, new AssetLocation(code))
    / IiexValues.BfFuelCarbonReference
    / ColdBlastFurnaceRig.UnitsPerFuelItem;

  /// <summary>A complete, blown cold furnace charged to the brim with real rounds of <paramref name="fuel"/> at <paramref name="fuelFrac"/> by volume.</summary>
  private static ColdBlastFurnaceRig Rounds(
    string fuel,
    float fuelFrac = 0.30f
  ) =>
    ColdBlastFurnaceScenes
      .Complete(charge: -1, fuelFrac: fuelFrac)
      .ChargeWithFuel(fuel);

  /// <summary>Two identical furnaces differing only in fuel burn each fuel's own items a unit of air: the charcoal one more items, carrying carbon at the registry's value.</summary>
  [Fact]
  public void Charcoal_burns_at_its_own_carbon_value_not_cokes() {
    var coke = Rounds(ColdBlastFurnaceRig.CokeCode);
    var charcoal = Rounds(ColdBlastFurnaceRig.CharcoalCode);

    float ratio =
      CarbonOf(ColdBlastFurnaceRig.CokeCode)
      / CarbonOf(ColdBlastFurnaceRig.CharcoalCode);
    Assert.True(
      ratio > 1f,
      "the registry must price coke above charcoal, or this claims nothing"
    );

    // The premise: the same volume of fuel stands in both shafts, carrying different carbon.
    Assert.True(coke.FuelBandUnits > 0, "the coke shaft must hold fuel bands");
    Assert.Equal(coke.FuelBandUnits, charcoal.FuelBandUnits);
    Assert.Equal(coke.CarbonUnits / ratio, charcoal.CarbonUnits, 2);

    // Let both settle out of their first tick, then measure a steady burn.
    const int settle = 20;
    const int window = 4800;
    coke.RunLive(settle);
    charcoal.RunLive(settle);

    int cokeBandsBefore = coke.FuelBandUnits;
    int charcoalBandsBefore = charcoal.FuelBandUnits;
    float cokeCarbonBefore = coke.CarbonUnits;
    float charcoalCarbonBefore = charcoal.CarbonUnits;

    coke.RunLive(window);
    charcoal.RunLive(window);

    // Both still burning, or the window has outrun one of them and the deltas are not comparable.
    Assert.NotEqual(FurnaceState.Idle, coke.State);
    Assert.NotEqual(FurnaceState.Idle, charcoal.State);

    int cokeBands = cokeBandsBefore - coke.FuelBandUnits;
    int charcoalBands = charcoalBandsBefore - charcoal.FuelBandUnits;
    float cokeCarbon = cokeCarbonBefore - coke.CarbonUnits;
    float charcoalCarbon = charcoalCarbonBefore - charcoal.CarbonUnits;
    Assert.True(
      cokeBands > 0,
      "the coke furnace should have burned something in the window"
    );

    // The blast is the throttle and burns each fuel at its own items a unit of air.
    float expectedRatio =
      (IiexValues.BfFuelPerUnitCharcoal * IiexValues.BfMakePerAirCharcoal)
      / (IiexValues.BfFuelPerUnitCoke * IiexValues.BfMakePerAirCoke);
    float expectedBands = cokeBands * expectedRatio;
    Assert.True(
      Math.Abs(charcoalBands - expectedBands)
        <= expectedBands * 0.05f + 3f * coke.ColumnKeys.Count,
      $"charcoal should burn {expectedRatio}x coke's items on the same air; "
        + $"expected ~{expectedBands} u, burned {charcoalBands} against coke's {cokeBands}"
    );
    Assert.Equal(
      charcoalCarbon,
      charcoalBands * CarbonOf(ColdBlastFurnaceRig.CharcoalCode),
      1
    );
  }

  /// <summary>Same geometry and fuel volume, differing only in fuel: the coke twin clears the melt line and the charcoal twin settles ~200 C under it.</summary>
  [Fact]
  public void A_charcoal_charge_at_the_same_band_fraction_runs_COOLER_than_a_coke_one() {
    // 5.5 burden items a fuel item: past charcoal's 4.35 break-even, inside coke's 6.79.
    float fuelFrac = ColdBlastFurnaceScenes.Round(5.5f).FuelFrac;
    var coke = Rounds(ColdBlastFurnaceRig.CokeCode, fuelFrac);
    var charcoal = Rounds(ColdBlastFurnaceRig.CharcoalCode, fuelFrac);

    float cokeFactor = 0f;
    float cokeTemp = 0f;
    bool cokeMelted = false;
    int lit = coke.RunUntil(
      s => s.State == FurnaceState.Melting,
      CampaignSeconds,
      s => {
        cokeFactor = Math.Max(cokeFactor, s.Heat.FuelFactor);
        cokeTemp = Math.Max(cokeTemp, s.Temp);
        cokeMelted |= s.State == FurnaceState.Melting;
      }
    );
    Assert.True(
      lit > 0,
      "the coke twin must reach Melting, or there is nothing to be cooler than"
    );

    // The charcoal twin gets the whole campaign window, more time than the coke one needed.
    float charcoalFactor = 0f;
    float charcoalTemp = 0f;
    bool charcoalMelted = false;
    charcoal.RunLive(
      CampaignSeconds,
      s => {
        charcoalFactor = Math.Max(charcoalFactor, s.Heat.FuelFactor);
        charcoalTemp = Math.Max(charcoalTemp, s.Temp);
        charcoalMelted |= s.State == FurnaceState.Melting;
      }
    );

    Assert.True(
      charcoalFactor < cokeFactor,
      $"a charcoal round must burn leaner than a coke one at the same volume; "
        + $"charcoal {charcoalFactor} vs coke {cokeFactor}"
    );
    Assert.True(
      charcoalTemp < cokeTemp,
      $"and therefore cooler; charcoal peaked at {charcoalTemp} C, coke at {cokeTemp} C"
    );

    // ...and the difference straddles the melt line, making it a trade, not a nuance.
    Assert.True(
      cokeTemp > IiexValues.BfIronMeltingPoint,
      $"the coke twin should cross the melt line; peaked at {cokeTemp} C"
    );
    Assert.True(
      charcoalTemp < IiexValues.BfIronMeltingPoint,
      $"the charcoal twin should never reach it; peaked at {charcoalTemp} C"
    );
    Assert.True(cokeMelted);
    Assert.False(
      charcoalMelted,
      "a charcoal round of 5.5 burden items an item must not melt on cold blast"
    );
    Assert.Equal(0f, charcoal.MoltenIron, 3);
  }

  /// <summary>A shaft needs carbon at its raceway, not coke specifically: a course laid entirely in charcoal catches on its first tick.</summary>
  [Fact]
  public void A_shaft_whose_only_raceway_fuel_is_CHARCOAL_still_lights() {
    var scene = Rounds(ColdBlastFurnaceRig.CharcoalCode);
    Assert.True(scene.Core.StructureComplete);

    Assert.True(
      scene.FuelBandUnits > 0,
      "the shaft must actually hold fuel bands"
    );
    Assert.Equal(
      scene.FuelBandUnits * CarbonOf(ColdBlastFurnaceRig.CharcoalCode),
      scene.CarbonUnits,
      2
    );

    Assert.True(
      scene.RunUntil(s => s.State == FurnaceState.Firing, 5) > 0,
      "a complete raceway course of charcoal should light at once"
    );
    // ...and it is genuinely burning it, not sitting lit on a stale reading; a column's charcoal unit burns about every ten minutes.
    float carbon = scene.CarbonUnits;
    Assert.True(
      scene.RunUntil(s => s.CarbonUnits < carbon, 3600) > 0,
      $"a lit charcoal shaft should be spending its carbon; {scene.CarbonUnits} vs {carbon}"
    );
  }

  /// <summary>A shaft charged in raw anthracite, neither burden nor fuel, never catches.</summary>
  [Fact]
  public void A_raceway_of_a_non_fuel_that_is_not_burden_never_lights() {
    const string anthracite = "game:ore-anthracite";
    Assert.False(
      BlockEntityFurnaceCore.IsFuelCode(anthracite),
      "raw coal must not carry the fuel role, or this scene is testing nothing"
    );
    Assert.False(Burden.IsCode(anthracite), "...and it is not burden either");

    var scene = ColdBlastFurnaceScenes
      .Complete(charge: -1)
      .ChargeWithFuel(anthracite);
    Assert.True(scene.Core.StructureComplete);
    Assert.True(scene.ColumnUnits > 0, "the shaft must actually be charged");
    Assert.Equal(0, scene.FuelBandUnits); // nothing in it is fuel, on the production predicate
    Assert.Equal(0f, scene.CarbonUnits, 3);

    // Watched continuously: a furnace that lit and went out reads Idle again by the end anyway.
    bool everLit = false;
    scene.RunLive(120, s => everLit |= s.State != FurnaceState.Idle);

    Assert.False(
      everLit,
      "a raceway of a role-less material should never catch"
    );
    Assert.Equal(FurnaceState.Idle, scene.State);

    // The control: the identical scene laid with charcoal, also not coke, catches on its first tick.
    var lit = Rounds(ColdBlastFurnaceRig.CharcoalCode);
    lit.RunLive(2);
    Assert.Equal(FurnaceState.Firing, lit.State);
  }

  /// <summary>Charcoal at a richer 45% course by volume clears the melt line and produces pig on cold blast.</summary>
  [Fact]
  public void Charcoal_still_makes_a_viable_campaign_on_a_richer_course() {
    // 0.45 by volume; a 0.40 course peaks at 1469 C, under the melt line, on the air-following burn.
    var scene = Rounds(ColdBlastFurnaceRig.CharcoalCode, fuelFrac: 0.45f);

    Assert.True(
      scene.RunUntil(s => s.MoltenIron > 0f, CampaignSeconds) > 0,
      "a charcoal furnace on a rich enough course should render pig within a campaign"
    );

    Assert.Equal(FurnaceState.Melting, scene.State);
    Assert.True(
      scene.Heat.TProcess > IiexValues.BfIronMeltingPoint,
      $"the balance itself should clear the melt line; T_process was {scene.Heat.TProcess} C"
    );
    Assert.True(scene.MoltenIron > 0f, "it should have made pig");
    Assert.True(scene.MoltenSlag > 0f, "and slag alongside it");
    Assert.Equal(0f, scene.Heat.PreheatGain, 1); // still cold blast - the charge did all of it

    // Melted on charcoal, priced as charcoal, not aliased to coke.
    Assert.True(
      scene.CarbonUnits < scene.FuelBandUnits,
      $"the fuel standing in this shaft must be worth less than coke per unit; "
        + $"{scene.CarbonUnits} carbon in {scene.FuelBandUnits} u of bands"
    );

    // It really does drain: viable means a campaign, not a puddle.
    Assert.True(scene.OpenIronTap(), "the iron tap should open over its canal");
    scene.RunLive(30);
    Assert.True(
      scene.IronCanalUnits > 0,
      "pig should have reached the canal start"
    );
    Assert.Contains("pigiron", scene.IronCanalMetal);
  }

  #endregion

  #region Thick rounds

  private const float FullShaftUnits = 1408f;

  private const float ChargeLossAtFull = 310f;

  /// <summary>One second of a blown-in shaft, read around the tick: the melting zone's round, its burden over carbon, the stock and coke before it, the state, hung count and flame after it, and what the pool gave.</summary>
  private sealed record BlowInTick(
    int Zone,
    float Ratio,
    int StockBefore,
    int CokeBefore,
    int Oldest,
    FurnaceState State,
    int Hung,
    float Temp,
    float Flow,
    int CokeAfter,
    int Iron
  );

  private static List<BlowInTick> RunToIdle(ColdBlastFurnaceRig s) {
    var ticks = new List<BlowInTick>();
    for (int i = 0; i < 40000; i++) {
      int zone = s.Core.MeltingZoneRound;
      float ratio =
        s.Core.ZoneCarbonUnits > 0f
          ? s.Core.ZoneBurdenUnits / s.Core.ZoneCarbonUnits
          : 0f;
      int stock = s.ColumnUnits;
      int coke = s.CokeUnits;
      int oldest = s.OldestRound;
      s.RunLive(1);
      ticks.Add(
        new BlowInTick(
          zone,
          ratio,
          stock,
          coke,
          oldest,
          s.State,
          s.HungColumns,
          s.Temp,
          s.Core.BlastFlowLps,
          s.CokeUnits,
          s.DrainPool()
        )
      );
      if (s.State == FurnaceState.Idle)
        break;
    }
    return ticks;
  }

  private static ColdBlastFurnaceRig ThickFill(
    float blowerLps,
    int coke,
    int burden,
    out HashSet<int> whole
  ) {
    var s = new ColdBlastFurnaceRig(
      charge: -1,
      burden: ColdBlastFurnaceScenes.Standard
    )
      .PressuriseBlast(blowerLps: blowerLps)
      .LayBlowInRounds(2);
    s.FillFromDoor(coke, burden);
    var rounds = new HashSet<int>();
    foreach (int r in s.Rounds)
      if (s.UnitsOfRound(r) == (2 * coke, 2 * burden))
        rounds.Add(r);
    whole = rounds;
    s.BlowIn();
    return s;
  }

  private static float FlameOnStock(float flameAtFull, int stock) =>
    flameAtFull
    - ChargeLossAtFull
      * IiexValues.BfLetDownLossShare
      * (FullShaftUnits - stock)
      / FullShaftUnits;

  private static void AssertWholeRounds(
    List<BlowInTick> ticks,
    HashSet<int> whole,
    int coke,
    int burden,
    float flameAtFull,
    float ironPerCoke
  ) {
    Assert.True(whole.Count >= 3, $"only {whole.Count} whole rounds were laid");
    foreach (int round in whole.Order()) {
      var run = ticks.Where(t => t.Zone == round).ToList();
      Assert.NotEmpty(run);

      Assert.All(
        run,
        t => {
          Assert.Equal(FurnaceState.Melting, t.State);
          Assert.Equal(0, t.Hung);
        }
      );

      // A flame above the stock's is the held fall still running down from the round before.
      for (int i = 0; i < run.Count; i++) {
        var t = run[i];
        float want = FlameOnStock(flameAtFull, t.StockBefore);
        bool falling = t.Temp > want && (i == 0 || run[i - 1].Temp > t.Temp);
        Assert.True(
          Math.Abs(t.Temp - want) < 1f || falling,
          $"round {round}: flame {t.Temp} against {want} on a stock of {t.StockBefore}"
        );
      }

      float laid = 2f * burden / coke;
      foreach (var t in new[] { run[0], run[run.Count / 2], run[^1] })
        Assert.True(
          Math.Abs(t.Ratio - laid) <= laid * 0.01f,
          $"round {round}: zone ratio {t.Ratio} against {laid} as laid"
        );

      int iron = run.Sum(t => t.Iron);
      Assert.True(
        Math.Abs(iron - ironPerCoke * coke) <= ironPerCoke * coke * 0.05f,
        $"round {round}: {iron} u of iron against {ironPerCoke * coke}"
      );

      float flow = run.Sum(t => t.Flow) / 1000f;
      float expectedBurn =
        flow * 30f * IiexValues.BfFuelPerUnitCoke * IiexValues.BfMakePerAirCoke;
      float burned =
        (run[0].CokeBefore - run[^1].CokeAfter)
        / (float)ColdBlastFurnaceRig.UnitsPerFuelItem;
      Assert.True(
        Math.Abs(burned - expectedBurn) <= expectedBurn * 0.05f,
        $"round {round}: burned {burned} coke items against {expectedBurn} at the air's rate"
      );

      var next = ticks.FirstOrDefault(t => t.Zone > round);
      if (next is not null)
        Assert.True(
          next.Oldest >= next.Zone,
          $"round {round} left a band standing as round {next.Zone} became the zone"
        );
    }
  }

  /// <summary>Whole door rounds of 25 / 128 and 12 / 61 burn and melt as one steady run on cold blast: Melting and no hung column on every tick, the flame the page's at the full shaft and falling with the let-down loss as the stock falls, the zone at its laid ratio at its start, middle and end, 248 u of iron a coke item, the coke burned at the air's rate, no band of a round left once the next is the zone.
  /// Fails with any of the zone reads going back to the slice, the rotating even share of the burn, or the melt keyed to <c>MeltSpeedFactor</c>.</summary>
  [Theory]
  [InlineData(420f, 25, 128, 1537.2f)]
  [InlineData(584f, 25, 128, 1586.9f)]
  [InlineData(420f, 12, 61, 1540.4f)]
  public void Thick_door_rounds_melt_every_tick_at_their_laid_ratio(
    float lps,
    int coke,
    int burden,
    float flameAtFull
  ) {
    var s = ThickFill(lps, coke, burden, out var whole);
    var ticks = RunToIdle(s);

    AssertWholeRounds(ticks, whole, coke, burden, flameAtFull, 248.06f);
  }

  /// <summary>A furnace whose blast falls under the natural draught's share of its need burns at the blast's rate alone: the draught adds no burn.
  /// Fails with the burn floored at the draught's share of the need, or the draught's air blended into it.</summary>
  [Fact]
  public void A_blast_under_the_draught_burns_at_the_blasts_rate_alone() {
    var s = ColdBlastFurnaceScenes.StandardBurden();
    Assert.True(
      s.RunUntil(x => x.State == FurnaceState.Melting, CampaignSeconds) > 0
    );
    float Wanted() =>
      (float)
        ReflectionHelpers.Invoke(
          s.Core,
          "RacewayCarbonWanted",
          ReflectionHelpers.Invoke(s.Core, "CollectCharge")!,
          1f
        )!;
    float blown = Wanted();
    float blownFlow = s.Core.BlastFlowLps;

    s.PressuriseBlast(blowerLps: 200f);
    s.RunLive(5);
    float height = (float)
      ReflectionHelpers.GetProperty(s.Core, "StackHeightMetres")!;
    Assert.Equal(0f, height);
    float floor =
      DraughtSettle.Natural(s.Core, 1400f, height) * IiexValues.BfBlastNeedCoke;
    Assert.Equal(
      IiexValues.BfNaturalDraughtFactor * IiexValues.BfBlastNeedCoke,
      floor,
      4
    );
    Assert.True(
      s.Core.BlastFlowLps < floor,
      $"the blast {s.Core.BlastFlowLps} L/s must stand under the draught's {floor} L/s"
    );

    Assert.Equal(s.Core.BlastFlowLps / blownFlow, Wanted() / blown, 3);
  }

  /// <summary>Coke the banked shaft has taken so far, in charge units: the units burned out of the columns plus the burn the columns still owe.</summary>
  private static float CarbonTaken(ColdBlastFurnaceRig s) =>
    -s.CarbonUnits
    + (
      (Dictionary<(int X, int Z), float>)
        ReflectionHelpers.GetField(s.Core, "_carbonCarry")!
    ).Values.Sum();

  private static void Circulate(ColdBlastFurnaceRig s, float dt) =>
    ReflectionHelpers.Invoke(
      s.Core,
      "CirculateGas",
      ReflectionHelpers.Invoke(s.Core, "CollectCharge")!,
      dt
    );

  /// <summary>A lit shaft whose blast is cut burns coke at its air need times the leak share.
  /// Fails with the share 0 (no burn), 1 (the full need burns) or the damper-shut factor in its place.</summary>
  [Fact]
  public void A_banked_shaft_burns_coke_at_the_leak_rate() {
    var s = ColdBlastFurnaceScenes.StandardBurden();
    Assert.True(
      s.RunUntil(x => x.State == FurnaceState.Melting, CampaignSeconds) > 0
    );
    s.CutBlast();
    s.RunLive(60);
    Assert.Equal(0f, s.Core.BlastFlowLps);

    float before = CarbonTaken(s);
    const int seconds = 20;
    for (int i = 0; i < seconds; i++)
      Circulate(s, 1f);

    object charge = ReflectionHelpers.Invoke(s.Core, "CollectCharge")!;
    float need = (float)
      ReflectionHelpers.Invoke(s.Core, "BlastNeedLps", charge)!;
    float perSecond = (float)
      ReflectionHelpers.Invoke(s.Core, "CarbonForAir", charge, need, 1f)!;
    float expected = perSecond * IiexValues.BankLeakFrac * seconds;
    float burned = CarbonTaken(s) - before;
    Assert.True(
      Math.Abs(burned - expected) <= expected * 0.05f,
      $"{burned} carbon taken in {seconds} s against {expected} at the leak rate"
    );
  }

  private static float BurnFrac(ColdBlastFurnaceRig s) =>
    (float)ReflectionHelpers.GetField(s.Core, "_lastBurnFrac")!;

  /// <summary>The share of full-blast burn the furnace publishes for the chimney: most of it under blast, a thin share
  /// banked, none once the fire is out.
  /// Fails with the blown figure floored or constant, the banked figure floored to the blown one, or the out furnace
  /// keeping its last figure.</summary>
  [Fact]
  public void The_burn_the_chimney_reads_follows_the_carbon_burned() {
    var s = ColdBlastFurnaceScenes.StandardBurden();
    Assert.True(
      s.RunUntil(x => x.State == FurnaceState.Melting, CampaignSeconds) > 0
    );
    s.RunLive(30);
    float blown = BurnFrac(s);

    s.CutBlast();
    s.RunLive(10);
    float banked = BurnFrac(s);

    ReflectionHelpers.Invoke(s.Core, "Extinguish");
    s.RunLive(3);
    float extinguished = BurnFrac(s);

    Assert.True(
      blown is >= 0.9f and <= 1f && banked is >= 0.001f && banked <= blown / 4f,
      $"blown {blown}, banked {banked}"
    );
    Assert.Equal(0f, extinguished);
  }

  /// <summary>A breached shaft whose blast is gone keeps burning at its stack's draught share, not the sealed bank's leak.
  /// Fails with the breached shaft taking the leak share or the damper-shut factor.</summary>
  [Fact]
  public void A_breached_shaft_burns_coke_at_the_breach_draught_rate() {
    var s = ColdBlastFurnaceScenes.StandardBurden();
    Assert.True(
      s.RunUntil(x => x.State == FurnaceState.Melting, CampaignSeconds) > 0
    );
    s.Breach();
    s.RunLive(60);
    Assert.False(s.Core.StructureComplete);

    float before = CarbonTaken(s);
    const int seconds = 20;
    for (int i = 0; i < seconds; i++)
      Circulate(s, 1f);

    object charge = ReflectionHelpers.Invoke(s.Core, "CollectCharge")!;
    float need = (float)
      ReflectionHelpers.Invoke(s.Core, "BlastNeedLps", charge)!;
    float perSecond = (float)
      ReflectionHelpers.Invoke(s.Core, "CarbonForAir", charge, need, 1f)!;
    float expected = perSecond * IiexValues.BreachDraughtFrac * seconds;
    float burned = CarbonTaken(s) - before;
    Assert.True(
      Math.Abs(burned - expected) <= expected * 0.05f,
      $"{burned} carbon taken in {seconds} s against {expected} at the breach draught rate"
    );
  }

  /// <summary>A banked shaft whose burden is not hung burns coke and plans no melt, so renders no iron.
  /// Fails with the banked burn driving the melt plan.</summary>
  [Fact]
  public void A_banked_shaft_makes_no_iron() {
    var s = ColdBlastFurnaceScenes.StandardBurden();
    Assert.True(
      s.RunUntil(x => x.State == FurnaceState.Melting, CampaignSeconds) > 0
    );
    s.CutBlast();
    s.RunLive(60);
    Assert.Equal(0f, s.Core.BlastFlowLps);

    float before = CarbonTaken(s);
    Circulate(s, 1f);

    Assert.True(
      CarbonTaken(s) > before,
      "the banked shaft should have burned coke"
    );
    var plan = (System.Collections.IDictionary)
      ReflectionHelpers.GetField(s.Core, "_meltPlan")!;
    Assert.Empty(plan);
  }

  /// <summary>A lit shaft that is breached, so its blast is gone and no bank curve reads it, never rises across two hundred ticks from a hearth well under its draught's target.
  /// Fails with the snap to the target restored on the blastless path.</summary>
  [Fact]
  public void A_lit_shaft_with_no_blast_never_rises() {
    var s = ColdBlastFurnaceScenes.StandardBurden();
    Assert.True(
      s.RunUntil(x => x.State == FurnaceState.Melting, CampaignSeconds) > 0
    );
    s.CutBlast().Breach();
    s.RunLive(5);
    ReflectionHelpers.SetProperty(s.Core, "_internalTemp", 700f);
    Assert.False(s.Core.BlastPassing);

    float highest = 0f;
    s.RunLive(200, x => highest = Math.Max(highest, x.Temp));

    Assert.NotEqual(FurnaceState.Idle, s.State);
    Assert.True(
      highest <= 700.5f,
      $"the blastless chamber rose to {highest} C from 700 C"
    );
  }

  /// <summary>A breached shaft with every column hung, run across a zone end, reads no more fuel at any tick than at the tick before. A probe of the zone-end read; the empty-mix and held reads are pinned by the empty-mix test.</summary>
  [Fact]
  public void A_smouldering_shaft_never_reads_more_fuel_across_a_zone_end() {
    var s = ColdBlastFurnaceScenes.StandardBurden();
    Assert.True(
      s.RunUntil(x => x.State == FurnaceState.Melting, CampaignSeconds) > 0
    );
    s.CutBlast().Breach();
    Assert.True(
      s.RunUntil(x => x.HungColumns == x.ColumnKeys.Count, 1800) > 0,
      "every column should hang"
    );

    float previous = s.Heat.FuelFrac;
    int zoneEnds = 0;
    float rise = 0f;
    s.RunLive(
      14400,
      x => {
        if (x.State == FurnaceState.Idle)
          return;
        float now = x.Heat.FuelFrac;
        if ((bool)ReflectionHelpers.GetField(x.Core, "_zoneEndsThisTick")!) {
          zoneEnds++;
          rise = Math.Max(rise, now - previous);
        }
        previous = now;
      }
    );

    Assert.True(zoneEnds > 0, "the run should cross a zone end");
    Assert.True(rise <= 0.0001f, $"the fuel read rose by {rise} at a zone end");
  }

  /// <summary>A lit shaft's empty mix reads no fuel rather than the default fraction, and with no blast its fuel read stays at the last tick's while a blown read follows the mix.
  /// Fails with the empty mix reading the default fraction, or the no-blast read not held at the last tick's.</summary>
  [Fact]
  public void A_lit_shaft_with_an_empty_mix_or_no_blast_reads_no_more_fuel_than_it_did() {
    var s = ColdBlastFurnaceScenes.StandardBurden();
    Assert.True(
      s.RunUntil(x => x.State == FurnaceState.Melting, CampaignSeconds) > 0
    );
    int count = s.ShaftUnits;
    var rich = new BurdenMix(0.5f, 0f, 0.5f);

    float FuelFracAt(BurdenMix mix, float supply) =>
      (
        (HeatBalance)
          ReflectionHelpers.Invoke(
            s.Core,
            "ComputeHeatBalanceAt",
            mix,
            supply,
            20f,
            count,
            0.2f
          )!
      ).FuelFrac;

    Assert.Equal(0f, FuelFracAt(default, 0.5f));

    ReflectionHelpers.SetField(s.Core, "_lastTickFuelFrac", 0.02f);
    Assert.Equal(0.02f, FuelFracAt(rich, 0f), 4);
    Assert.Equal(0.5f, FuelFracAt(rich, 0.5f), 4);
  }

  /// <summary>The heat a shaft's balance makes at 5% of its need lies between the figures at no blast and at the full blast, the coke gain blending over the 10% floor.
  /// Fails with the blend a step at any blast above zero (the 5% figure equals the full one).</summary>
  [Fact]
  public void A_starved_blast_blends_the_coke_gain_between_banked_and_blown() {
    var s = ColdBlastFurnaceScenes.StandardBurden();
    Assert.True(
      s.RunUntil(x => x.State == FurnaceState.Melting, CampaignSeconds) > 0
    );
    BurdenMix mix = s.RacewayMix;
    int count = s.ShaftUnits;
    float natural = 0.2f;

    float HeatInAt(float supply) =>
      (
        (HeatBalance)
          ReflectionHelpers.Invoke(
            s.Core,
            "ComputeHeatBalanceAt",
            mix,
            supply,
            20f,
            count,
            natural
          )!
      ).TIn;

    float banked = HeatInAt(0f);
    float starved = HeatInAt(0.05f);
    float floor = HeatInAt(IiexValues.BfStarvationSupplyFrac);
    float blown = HeatInAt(1f);

    Assert.True(
      banked < starved,
      $"{banked} C banked against {starved} C starved"
    );
    Assert.True(
      starved < blown,
      $"{starved} C starved against {blown} C blown"
    );
    Assert.Equal(blown, floor, 1);
  }

  private const int HourSeconds = (int)GameTime.MachineSecondsPerHour;

  /// <summary>Runs <paramref name="seconds"/> of production ticks, <paramref name="stepSeconds"/> a call, on a furnace with no blast.</summary>
  private static void Stand(ColdBlastFurnaceRig s, int seconds, int stepSeconds) {
    for (int done = 0; done < seconds; done += stepSeconds)
      ReflectionHelpers.Invoke(s.Core, "OnProductionTick", (float)stepSeconds);
  }

  /// <summary>A melting furnace cut off from its blast, its hearth set to 1780 C, the blast stood still.</summary>
  private static ColdBlastFurnaceRig BankedAt1780() {
    var s = ColdBlastFurnaceScenes.StandardBurden();
    Assert.True(
      s.RunUntil(x => x.State == FurnaceState.Melting, CampaignSeconds) > 0
    );
    s.RunLive(60);
    s.CutBlast();
    s.RunLive(2);
    Assert.Equal(0f, s.Core.BlastFlowLps);
    ReflectionHelpers.SetProperty(s.Core, "_internalTemp", 1780f);
    return s;
  }

  /// <summary>The share of the shaft's carbon at the cut that <paramref name="s"/> has burned since <paramref name="takenAtCut"/>.</summary>
  private static float BurnedShare(
    ColdBlastFurnaceRig s,
    float takenAtCut,
    float carbonAtCut
  ) => (CarbonTaken(s) - takenAtCut) / carbonAtCut;

  /// <summary>A banked, lit furnace 12 game hours after the cut stands at 960-995 C, still lit, its columns holding charge.
  /// Fails with the bank's time constant halved (about 640 C).</summary>
  [Fact]
  public void A_banked_furnace_half_a_day_on_is_lit_and_still_hot() {
    var s = BankedAt1780();

    Stand(s, 12 * HourSeconds, 60);

    Assert.NotEqual(FurnaceState.Idle, s.State);
    Assert.True(s.Core.BlownIn);
    Assert.InRange(s.Temp, 960f, 995f);
    Assert.True(s.ColumnUnits > 0, "the columns should still hold charge");
  }

  /// <summary>A banked furnace a day on stands at 540-580 C, still lit, having leak-burned a fraction of a percent of the shaft's carbon.
  /// Fails with the leak off (no carbon burned) or the bank's time constant halved (out).</summary>
  [Fact]
  public void A_banked_furnace_a_day_on_is_still_lit_and_has_burned_a_little() {
    var s = BankedAt1780();
    float taken = CarbonTaken(s);
    float carbon = s.CarbonUnits;

    Stand(s, 24 * HourSeconds, 60);

    Assert.NotEqual(FurnaceState.Idle, s.State);
    Assert.True(s.Core.BlownIn);
    Assert.InRange(s.Temp, 540f, 580f);
    Assert.InRange(BurnedShare(s, taken, carbon), 0.0005f, 0.005f);
  }

  /// <summary>A banked furnace 36 game hours on is out: Idle, not blown in, its hearth 280-340 C, its charge left in the columns; then it falls on the same curve to ambient.
  /// Fails with the out check removed (still lit), the charge burned out on going out, or the out fall linear.</summary>
  [Fact]
  public void A_banked_furnace_a_day_and_a_half_on_is_out_and_keeps_its_charge() {
    var s = BankedAt1780();
    float carbon = s.CarbonUnits;

    Stand(s, 36 * HourSeconds, 60);

    Assert.Equal(FurnaceState.Idle, s.State);
    Assert.False(s.Core.BlownIn);
    Assert.InRange(s.Temp, 280f, 340f);
    Assert.True(s.ColumnUnits > 0, "the charge should stand in the columns");
    Assert.True(
      s.CarbonUnits > carbon * 0.98f,
      "the fuel should stand unburned in the columns"
    );

    float out0 = s.Temp;
    Stand(s, 30 * HourSeconds, 60);
    Assert.Equal(
      20f + (out0 - 20f) * MathF.Exp(-30f / IiexValues.ShaftBankTauHours),
      s.Temp,
      1f
    );
  }

  /// <summary>A furnace banked at 1780 C that has had one tick, so its bank curve stands anchored at the cut.</summary>
  private static ColdBlastFurnaceRig BankedAndRead() {
    var s = BankedAt1780();
    Stand(s, 1, 1);
    return s;
  }

  /// <summary>Sleeps <paramref name="hours"/> calendar hours on <paramref name="s"/> with no blast and runs two production ticks, the second deriving the state the first's reading leaves.</summary>
  private static void Sleep(ColdBlastFurnaceRig s, double hours) {
    s.World.AdvanceHours(hours);
    Stand(s, 2, 1);
  }

  /// <summary>The bank curve's hearth temperature <paramref name="hours"/> after a cut at 1780 C: the lit curve toward ambient plus the lift until it falls under the out line, ambient alone after.</summary>
  internal static float BankClosedForm(double hours) {
    double tau = IiexValues.ShaftBankTauHours;
    double resting = 20.0 + IiexValues.BankLeakLiftC;
    double crossing =
      tau * Math.Log((1780.0 - resting) / (IiexValues.BankOutTemp - resting));
    return (float)(
      hours <= crossing
        ? resting + ((1780.0 - resting) * Math.Exp(-hours / tau))
        : 20.0
          + (
            (IiexValues.BankOutTemp - 20.0)
            * Math.Exp(-(hours - crossing) / tau)
          )
    );
  }

  /// <summary>A banked furnace left 48 calendar hours on one tick reads the closed form, is out with its charge standing, and its pool stands at the hearth's temperature.
  /// Fails with the bank's clock counting the tick's seconds only, or the curve past the out line keeping the lift.</summary>
  [Fact]
  public void A_banked_furnace_after_a_two_day_gap_is_on_the_curve() {
    var s = BankedAndRead();
    Assert.True(s.MoltenIron > 0f, "the furnace should have a pool");
    float carbon = s.CarbonUnits;

    Sleep(s, 48);

    Assert.Equal(BankClosedForm(48), s.Temp, 1f);
    Assert.Equal(FurnaceState.Idle, s.State);
    Assert.False(s.Core.BlownIn);
    Assert.True(s.ColumnUnits > 0, "the charge should stand in the columns");
    Assert.True(s.CarbonUnits > carbon * 0.98f);
    Assert.All(
      s.Core.Pool.Segments,
      seg => Assert.Equal(s.Temp, seg.Temperature, 1f)
    );
  }

  /// <summary>A banked furnace left a week on one tick is cold: ambient, out, its bands under the hearth.
  /// Fails with the bank freezing at its first twelve hours.</summary>
  [Fact]
  public void A_banked_furnace_after_a_week_is_cold() {
    var s = BankedAndRead();

    Sleep(s, 7 * 24);

    Assert.Equal(BankClosedForm(7 * 24), s.Temp, 0.5f);
    Assert.Equal(20f, s.Temp);
    Assert.Equal(FurnaceState.Idle, s.State);
    foreach (ChargeColumn column in ChargedColumns(s))
      foreach (ChargeSegment segment in column.Segments)
        Assert.True(segment.Temperature <= s.Temp + 0.01f);
  }

  /// <summary>A gap taken in two sleeps, with a tick between, lands where one sleep of the same length does.
  /// Fails with a read that restarts the curve at each tick.</summary>
  [Fact]
  public void A_sleep_in_two_parts_is_the_sleep_whole() {
    var split = BankedAndRead();
    var whole = BankedAndRead();

    Sleep(split, 10);
    Sleep(split, 14);
    Sleep(whole, 24);

    Assert.Equal(whole.Temp, split.Temp, 0.5f);
    Assert.Equal(BankClosedForm(24), whole.Temp, 1f);
  }

  /// <summary>Bands at 1000 C under a banked hearth, slept 48 hours, stand between ambient and the slowest band's closed form.
  /// Fails with the bands cooled by the tick's seconds only.</summary>
  [Fact]
  public void A_two_day_gap_cools_the_bands_on_their_curves() {
    var s = BankedAndRead();
    foreach (ChargeColumn column in ChargedColumns(s))
      column.Rewrite(1, (segment, _) => segment with { Temperature = 1000f });

    Sleep(s, 48);

    float slowest =
      20f + (980f * MathF.Exp(-48f / IiexValues.ShaftBankTauHours));
    foreach (ChargeColumn column in ChargedColumns(s))
      foreach (ChargeSegment segment in column.Segments)
        Assert.InRange(segment.Temperature, 20f, slowest + 1f);
  }

  /// <summary>A banked furnace slept 20 hours stands lit on the curve, and given its blast back fires and rises from there.
  /// Fails with the bank read only on the tick's seconds (the hearth stays near 1780 C, over the curve).</summary>
  [Fact]
  public void A_lit_furnace_slept_a_day_stands_on_the_curve_and_takes_its_blast_back() {
    var s = BankedAndRead();
    Sleep(s, 20);
    float reading = BankClosedForm(20);
    Assert.NotEqual(FurnaceState.Idle, s.State);
    Assert.Equal(reading, s.Temp, 1f);

    s.PressuriseBlast();
    s.RunLive(5);

    Assert.NotEqual(FurnaceState.Idle, s.State);
    Assert.True(s.Temp > reading, "the restored blast should raise the hearth");
  }

  /// <summary>A banked furnace whose bank curve is saved, forgotten and loaded again, then slept 20 hours, stands on the curve from the cut.
  /// Fails with the anchor's clock left out of the saved tree (the hearth anchors anew and holds).</summary>
  [Fact]
  public void A_saved_bank_curve_keeps_its_cut() {
    var s = BankedAndRead();
    var tree = new TreeAttribute();
    s.Core.ToTreeAttributes(tree);
    var forgotten = (TreeAttribute)tree.Clone();
    forgotten.RemoveAttribute("bank");
    s.Core.FromTreeAttributes(forgotten, s.Core.Api.World);
    s.Core.FromTreeAttributes(tree, s.Core.Api.World);

    Sleep(s, 20);

    Assert.Equal(BankClosedForm(20), s.Temp, 1f);
  }

  /// <summary>A banked furnace whose raceway burns out of carbon while its curve stands anchored at the lift falls toward ambient from the hour it runs out, not toward the lift.
  /// Fails with the lift read only when the curve is anchored (the hearth keeps cooling toward 20 C plus the lift).</summary>
  [Fact]
  public void A_bank_whose_raceway_runs_out_of_carbon_loses_its_lift() {
    var s = BankedAndRead();
    foreach (ChargeColumn column in ChargedColumns(s))
      column.Rewrite(
        1,
        (segment, _) =>
          BlockEntityFurnaceCore.IsFuelCode(segment.Material)
            ? segment with {
              Material = "game:rock-granite",
            }
            : segment
      );

    Sleep(s, 20);

    float toAmbient =
      20f + (1760f * MathF.Exp(-20f / IiexValues.ShaftBankTauHours));
    Assert.Equal(toAmbient, s.Temp, 1f);
  }

  /// <summary>An out furnace's bands keep cooling after the fire is out: bands set to 250 C under an out hearth read under 200 C twelve game hours on.
  /// Fails with the out path leaving the bands as they stand.</summary>
  [Fact]
  public void An_out_furnace_keeps_cooling_its_bands() {
    var s = BankedAt1780();
    Stand(s, 36 * HourSeconds, 60);
    Assert.Equal(FurnaceState.Idle, s.State);
    foreach (ChargeColumn column in ChargedColumns(s))
      column.Rewrite(1, (segment, _) => segment with { Temperature = 250f });

    Stand(s, 12 * HourSeconds, 60);

    foreach (ChargeColumn column in ChargedColumns(s))
      foreach (ChargeSegment segment in column.Segments)
        Assert.True(segment.Temperature < 200f, $"band {segment.Temperature} C");
  }

  /// <summary>A banked hearth's fall is the same stepped by the second or taken in one day's tick.
  /// Fails with a linear step in place of the exponential.</summary>
  [Fact]
  public void A_banked_day_is_the_same_stepped_by_the_second_or_in_one_tick() {
    var stepped = BankedAt1780();
    var whole = BankedAt1780();

    Stand(stepped, 24 * HourSeconds, 1);
    Stand(whole, 24 * HourSeconds, 24 * HourSeconds);

    Assert.Equal(stepped.Temp, whole.Temp, 0.5f);
    Assert.InRange(whole.Temp, 540f, 580f);
  }

  /// <summary>A banked furnace given its blast back 3, 6 or 12 game hours on, still lit, takes it up again: the hearth stays over the melt line, melting follows and iron pools again.
  /// Fails with the blast-back never deriving Melting.</summary>
  [Theory]
  [InlineData(3)]
  [InlineData(6)]
  [InlineData(12)]
  public void A_banked_furnace_given_its_blast_back_resumes_melting(int hours) {
    var s = BankedAt1780();
    Stand(s, hours * HourSeconds, 60);
    Assert.NotEqual(FurnaceState.Idle, s.State);

    float pool = s.MoltenIron;
    s.PressuriseBlast();
    s.RunLive(5);
    Assert.NotEqual(FurnaceState.Idle, s.State);
    Assert.True(
      s.RunUntil(x => x.State == FurnaceState.Melting, CampaignSeconds) > 0,
      "the restored blast should pick the furnace up"
    );
    Assert.True(
      s.RunUntil(x => x.MoltenIron > pool, CampaignSeconds) > 0,
      "and melt again"
    );
  }

  /// <summary>A banked furnace given its blast back 12 game hours on, under the melt line, stays lit and its hearth rises toward the flame.
  /// Fails with a blast-back refused until a relight.</summary>
  [Fact]
  public void A_banked_furnace_given_its_blast_back_at_half_a_day_fires_and_rises() {
    var s = BankedAt1780();
    Stand(s, 12 * HourSeconds, 60);
    Assert.NotEqual(FurnaceState.Idle, s.State);
    Assert.True(s.Temp < IiexValues.BfIronMeltingPoint);
    float cold = s.Temp;

    s.PressuriseBlast();
    s.RunLive(5);

    Assert.Equal(FurnaceState.Firing, s.State);
    Assert.True(s.Core.BlownIn);
    Assert.True(s.Temp > cold, "the restored blast should raise the hearth");
  }

  /// <summary>A banked furnace whose hearth stands over the melt line reads Firing, not Melting, blown in still.
  /// Fails with the blast test out of the state derivation (Melting with no air).</summary>
  [Fact]
  public void A_banked_furnace_over_the_melt_line_reads_Firing() {
    var s = BankedAt1780();

    Stand(s, 60, 60);

    Assert.True(s.Temp > IiexValues.BfIronMeltingPoint);
    Assert.Equal(FurnaceState.Firing, s.State);
    Assert.True(s.Core.BlownIn);
  }

  private static List<ChargeColumn> ChargedColumns(ColdBlastFurnaceRig s) =>
    [.. s.Core.ShaftColumns.Values.Where(c => c.TotalUnits > 0)];

  /// <summary>A working shaft ten minutes into its melt stands at flame heat at the tuyeres and 200-500 C at the stockline, in every column
  /// taller than three charge blocks.
  /// Fails with the top heat sink off (the whole stack at flame heat).</summary>
  [Fact]
  public void A_working_shaft_reads_flame_at_the_tuyeres_and_a_few_hundred_degrees_at_the_stockline() {
    var s = new ColdBlastFurnaceRig(
      charge: -1,
      burden: ColdBlastFurnaceScenes.Standard
    )
      .PressuriseBlast(blowerLps: 418f)
      .LayBlowInRounds(2);
    s.FillFromDoor(25, 100);
    s.BlowIn();
    s.RunLive(600);

    Assert.Equal(FurnaceState.Melting, s.State);
    int tall = ChargeColumn.MinBandsForTopSink * s.Core.ChargeUnitsPerBlock;
    List<ChargeColumn> columns =
    [
      .. ChargedColumns(s).Where(c => c.TotalUnits > tall),
    ];
    Assert.NotEmpty(columns);
    foreach (ChargeColumn column in columns) {
      Assert.InRange(column.Segments[0].Temperature, 1500f, 1700f);
      Assert.InRange(column.Segments[^1].Temperature, 200f, 500f);
    }
  }

  /// <summary>Six game hours into a bank the stockline band of every column stands well under its lowest band, both cooled from one temperature.
  /// Fails with one time constant for every band.</summary>
  [Fact]
  public void A_bank_cools_the_stockline_band_before_the_tuyere_band() {
    var s = BankedAt1780();
    foreach (ChargeColumn column in ChargedColumns(s))
      column.Rewrite(1, (segment, _) => segment with { Temperature = 1000f });

    Stand(s, 6 * HourSeconds, 60);

    foreach (ChargeColumn column in ChargedColumns(s)) {
      float low = column.Segments[0].Temperature;
      float high = column.Segments[^1].Temperature;
      Assert.True(low < 1000f, $"lowest band {low} C did not cool");
      Assert.True(high < low - 50f, $"stockline {high} C, lowest band {low} C");
    }
  }

  /// <summary>A band hotter than the hearth falls to the hearth's temperature at once and no band reads over it.
  /// Fails with the hearth cap removed.</summary>
  [Fact]
  public void A_banked_band_never_stands_over_the_hearth() {
    var s = BankedAt1780();
    foreach (ChargeColumn column in ChargedColumns(s))
      column.Rewrite(1, (segment, _) => segment with { Temperature = 1700f });
    ReflectionHelpers.SetProperty(s.Core, "_internalTemp", 1200f);

    Stand(s, 60, 60);

    float hearth = s.Temp;
    foreach (ChargeColumn column in ChargedColumns(s))
      foreach (ChargeSegment segment in column.Segments)
        Assert.True(
          segment.Temperature <= hearth + 0.01f,
          $"band {segment.Temperature} C over hearth {hearth} C"
        );
  }

  /// <summary>The melting point of the pool's first layer stack, in degrees C.</summary>
  private static float PoolMeltingPoint(ColdBlastFurnaceRig s) {
    var layers = (System.Collections.IEnumerable)
      ReflectionHelpers.GetField(s.Core, "_layerStacks")!;
    foreach (object layer in layers) {
      var stack = (ItemStack?)
        layer.GetType().GetField("Item2")!.GetValue(layer);
      if (stack != null)
        return MoltenMetal.MeltingPointOf(s.World.World, stack);
    }
    throw new InvalidOperationException("the pool holds no stack");
  }

  /// <summary>A banked pool stays liquid while the hearth stands over its melting point and sets once the hearth is under it.
  /// Fails with a lit pool held at the larger of its own and the hearth's heat (never sets).</summary>
  [Fact]
  public void A_banked_pool_sets_as_the_hearth_crosses_its_melting_point() {
    var s = BankedAt1780();
    Assert.True(s.MoltenIron > 0f, "the furnace should have a pool");
    Stand(s, 60, 60);
    float melting = PoolMeltingPoint(s);
    ReflectionHelpers.SetProperty(s.Core, "_internalTemp", melting + 100f);

    Stand(s, 60, 60);
    Assert.True(s.Temp > melting);
    Assert.Contains(
      s.Core.Pool.Segments,
      seg => seg.Material == PoolMaterial.Iron && !seg.Set
    );

    Stand(s, 12 * HourSeconds, 60);
    Assert.True(s.Temp < melting);
    Assert.All(s.Core.Pool.Segments, seg => Assert.True(seg.Set));
  }

  /// <summary>A set pool in a furnace under blast melts back with the chamber over its melting point.
  /// Fails with a blown furnace's layer held at the lower of its own and the chamber's heat (set for good).</summary>
  [Fact]
  public void A_set_pool_melts_back_under_blast() {
    var s = ColdBlastFurnaceScenes.StandardBurden();
    Assert.True(
      s.RunUntil(x => x.State == FurnaceState.Melting, CampaignSeconds) > 0
    );
    s.RunLive(60);
    Assert.True(s.MoltenIron > 0f, "the furnace should have a pool");
    s.Core.Pool.SetAll();
    for (int i = 0; i < s.Core.Pool.Segments.Count; i++)
      s.Core.Pool.SetSegmentTemperature(i, 900f);

    s.RunLive(2);

    Assert.True(s.Core.BlastFlowLps > 0f);
    Assert.All(s.Core.Pool.Segments, seg => Assert.False(seg.Set));
  }

  /// <summary>A blast of 10 L/s drops a working furnace's flame under pig iron's melting point, and its pool stays liquid through 15 s of it with the hearth under that point too; full blast brings the pool back to the hearth.
  /// Fails with a lit layer dropped to the hearth's heat at once.</summary>
  [Fact]
  public void A_pool_stays_liquid_through_a_dip_in_the_blast() {
    var s = ColdBlastFurnaceScenes.StandardBurden();
    Assert.True(
      s.RunUntil(x => x.State == FurnaceState.Melting, CampaignSeconds) > 0
    );
    s.RunLive(60);
    Assert.True(s.MoltenIron > 0f, "the furnace should have a pool");
    float melting = PoolMeltingPoint(s);

    ReflectionHelpers.SetProperty(s.Core, "_internalTemp", melting - 50f);
    s.PressuriseBlast(blowerLps: 10f)
      .RunLive(
        15,
        x => Assert.All(x.Core.Pool.Segments, seg => Assert.False(seg.Set))
      );
    Assert.True(s.Core.BlastFlowLps > 0f);
    Assert.True(s.Heat.TProcess < melting, "the flame did not dip");
    Assert.True(s.Temp < melting, $"hearth {s.Temp} C did not dip");

    s.PressuriseBlast().RunLive(15);
    Assert.All(
      s.Core.Pool.Segments,
      seg => Assert.Equal(s.Temp, seg.Temperature, 1f)
    );
  }

  /// <summary>A pool stands at its hearth's temperature after a night slept beside a banked furnace.
  /// Fails with the pool cooled for the tick's hours alone.</summary>
  [Fact]
  public void A_banked_pool_follows_its_hearth_through_a_night() {
    var s = BankedAndRead();
    Assert.True(s.MoltenIron > 0f, "the furnace should have a pool");

    Sleep(s, 8);

    Assert.NotEqual(FurnaceState.Idle, s.State);
    Assert.All(
      s.Core.Pool.Segments,
      seg => Assert.Equal(s.Temp, seg.Temperature, 1f)
    );
  }

  /// <summary>A breached furnace's set pool stays set with the hearth over its melting point.
  /// Fails with a breached furnace's pool read as a lit one's.</summary>
  [Fact]
  public void A_set_pool_stays_set_in_a_breached_furnace() {
    var s = BankedAt1780();
    Assert.True(s.MoltenIron > 0f, "the furnace should have a pool");
    s.Breach();
    s.RunLive(5);
    Assert.False(s.Core.StructureComplete);
    Assert.NotEqual(FurnaceState.Idle, s.State);
    float melting = PoolMeltingPoint(s);
    s.Core.Pool.SetAll();
    for (int i = 0; i < s.Core.Pool.Segments.Count; i++)
      s.Core.Pool.SetSegmentTemperature(i, 900f);

    Stand(s, 1, 1);

    Assert.True(s.Temp > melting);
    Assert.All(s.Core.Pool.Segments, seg => Assert.True(seg.Set));
  }

  /// <summary>A lit, breached furnace's pool layer hotter than its hearth falls to the hearth's temperature and none reads over it.
  /// Fails with a breached furnace's layer held over its hearth.</summary>
  [Fact]
  public void A_lit_breached_pool_never_stands_over_the_hearth() {
    var s = BankedAt1780();
    Assert.True(s.MoltenIron > 0f, "the furnace should have a pool");
    s.Breach();
    s.RunLive(5);
    Assert.False(s.Core.StructureComplete);
    Assert.NotEqual(FurnaceState.Idle, s.State);
    s.Core.Pool.SetSegmentTemperature(0, s.Temp + 400f);

    Stand(s, 60, 60);

    Assert.All(
      s.Core.Pool.Segments,
      seg => Assert.True(seg.Temperature <= s.Temp + 0.01f)
    );
  }

  /// <summary>An out furnace's pool follows its hearth down: an hour on it reads the hearth's temperature.
  /// Fails with the out pool left on its own cooldown.</summary>
  [Fact]
  public void An_out_pool_cools_with_the_hearth() {
    var s = BankedAt1780();
    Assert.True(s.MoltenIron > 0f, "the furnace should have a pool");
    ReflectionHelpers.SetProperty(s.Core, "_internalTemp", 1400f);
    Stand(s, 60, 60);
    ReflectionHelpers.Invoke(s.Core, "Extinguish");
    Assert.Equal(FurnaceState.Idle, s.State);

    Stand(s, HourSeconds, 60);

    Assert.All(
      s.Core.Pool.Segments,
      seg => Assert.Equal(s.Temp, seg.Temperature, 1f)
    );
  }

  /// <summary>A lit banked furnace draws no ember glow on its fuel bands and a blown one does.
  /// Fails with the bank test out of the pile's snapshot.</summary>
  [Fact]
  public void A_banked_furnace_draws_its_fuel_bands_without_embers() {
    var s = ColdBlastFurnaceScenes.StandardBurden();
    Assert.True(
      s.RunUntil(x => x.State == FurnaceState.Melting, CampaignSeconds) > 0
    );
    s.RunLive(60);
    var (x, z) = s.ColumnKeys[0];
    int y = s.TopFuelCellOfColumn(x, z);
    BlockEntityChargePile pile = s.PileAtLocal(x, y, z)!;
    ChargeColumn column = s.Core.ShaftColumns[(x, z)];
    column.Rewrite(1, (segment, _) => segment with { Temperature = 1400f });
    s.Core.SyncChargeBlocks();
    Assert.Contains(
      pile.RenderSlabs,
      slab => BlockChargePile.DrawsAsEmbers(slab)
    );

    s.CutBlast();
    s.RunLive(2);
    Assert.Equal(0f, s.Core.BlastFlowLps);
    Assert.True(s.Core.EmbersBanked);
    column.Rewrite(1, (segment, _) => segment with { Temperature = 1400f });
    s.Core.SyncChargeBlocks();

    Assert.DoesNotContain(
      pile.RenderSlabs,
      slab => BlockChargePile.DrawsAsEmbers(slab)
    );
    Assert.Contains(
      pile.RenderSlabs,
      slab => BlockEntityFurnaceCore.IsFuelCode(slab.Material)
    );
  }

  /// <summary>A breached furnace under blast takes no blast flow and burns at the natural draught's rate.
  /// Fails with the breach leaving the blast flow standing.</summary>
  [Fact]
  public void A_breached_furnace_burns_at_the_draught_not_the_blast() {
    var s = ColdBlastFurnaceScenes.StandardBurden();
    Assert.True(
      s.RunUntil(x => x.State == FurnaceState.Melting, CampaignSeconds) > 0
    );
    Assert.True(s.Core.BlastFlowLps > 0f);

    s.Breach();
    s.RunLive(3);
    Assert.False(s.Core.StructureComplete);
    Assert.Equal(0f, s.Core.BlastFlowLps);
    object charge = ReflectionHelpers.Invoke(s.Core, "CollectCharge")!;
    Assert.Equal(
      0f,
      (float)
        ReflectionHelpers.Invoke(s.Core, "RacewayCarbonWanted", charge, 1f)!
    );
  }

  /// <summary>Digging a pile of a breached, still hot shaft returns the unburned charge as a plain stack: the dig carries no heat.
  /// Fails with the stack stamped with the band's temperature.</summary>
  [Fact]
  public void Digging_a_breached_hot_shaft_returns_the_charge_plain() {
    var s = ColdBlastFurnaceScenes.StandardBurden();
    Assert.True(
      s.RunUntil(x => x.State == FurnaceState.Melting, CampaignSeconds) > 0
    );
    s.Breach();
    s.RunLive(30);
    Assert.False(s.Core.StructureComplete);
    Assert.NotEqual(FurnaceState.Idle, s.State);

    var (x, z) = s.ColumnKeys[0];
    int y = s.TopFuelCellOfColumn(x, z);
    Assert.True(y > 0, "the breached shaft should still hold fuel");
    var dug = s.PileAtLocal(x, y, z)!.TryDig();

    Assert.NotNull(dug);
    Assert.True(dug.StackSize > 0);
    float heat = dug.Collectible.GetTemperature(s.World.World, dug);
    Assert.True(heat < 100f, $"the dug stack read {heat} C");
  }

  private static IPlayer ShovelPlayer(
    ColdBlastFurnaceRig s,
    EnumGameMode mode = EnumGameMode.Survival
  ) {
    Item shovel = s.World.RegisterItem("game:shovel-iron");
    shovel.Tool = EnumTool.Shovel;
    var player = Substitute.For<IPlayer>();
    var inventory = Substitute.For<IPlayerInventoryManager>();
    inventory.ActiveHotbarSlot.Returns(new DummySlot(new ItemStack(shovel, 1)));
    player.InventoryManager.Returns(inventory);
    player.WorldData.CurrentGameMode.Returns(mode);
    return player;
  }

  private static int Spawned(ColdBlastFurnaceRig s) => s.World.Spawns.Count;

  /// <summary>A shovel on a pool window digs the crucible charge under it, one band a dig, as a pile does.
  /// Fails with the window dig refused: nothing spawns and the column keeps its units.</summary>
  [Fact]
  public void A_shovel_on_a_pool_window_digs_the_crucible_charge_band_by_band() {
    var s = ColdBlastFurnaceScenes.Complete();
    Assert.True(
      s.RunUntil(x => x.MoltenIron > 0f, CampaignSeconds) > 0,
      "the furnace should have made pig"
    );

    BlockPos cell = s.Structure.Cell(0, 1, 0);
    var window = (BlockHearthMetal)s.World.GetBlock(cell);
    ChargeColumn column = s.Core.ChargeColumnAt(cell, out _)!;
    int before = column.TotalUnits;
    Assert.True(before > 0, "the crucible column should hold charge");
    IPlayer player = ShovelPlayer(s);

    window.OnBlockBroken(s.World.World, cell, player);
    int afterOne = column.TotalUnits;
    window.OnBlockBroken(s.World.World, cell, player);
    int afterTwo = column.TotalUnits;

    Assert.True(afterOne < before, $"{before} then {afterOne}");
    Assert.True(afterTwo < afterOne, $"{afterOne} then {afterTwo}");
    Assert.Equal(2, Spawned(s));
  }

  /// <summary>Breaking the furnace's core takes the pool windows with it, a liquid pool included.
  /// Fails with the windows left standing as orphans.</summary>
  [Fact]
  public void A_hearth_with_a_liquid_pool_leaves_no_window_when_it_breaks() {
    var s = ColdBlastFurnaceScenes.Complete();
    Assert.True(
      s.RunUntil(x => x.MoltenIron > 0f, CampaignSeconds) > 0,
      "the furnace should have made pig"
    );
    foreach (int x in new[] { -1, 0, 1 })
      Assert.Equal(
        "iiex:hearthmetal-pigiron",
        s.BlockAtLocal(x, 1, 0).Code?.ToString()
      );

    s.Core.OnBlockRemoved();

    foreach (int x in new[] { -1, 0, 1 })
      Assert.NotEqual(
        "iiex:hearthmetal-pigiron",
        s.BlockAtLocal(x, 1, 0).Code?.ToString()
      );
  }

  /// <summary>A creative player breaking a charged furnace gets no drop: the break spawns no item.
  /// Fails with the charge dropped for a creative break.</summary>
  [Fact]
  public void A_creative_break_of_a_charged_furnace_spawns_nothing() {
    var s = ColdBlastFurnaceScenes.StandardBurden();
    Assert.True(
      s.RunUntil(x => x.State == FurnaceState.Melting, CampaignSeconds) > 0
    );
    IPlayer player = ShovelPlayer(s, EnumGameMode.Creative);

    s.Core.OnBlockBroken(player);

    Assert.Equal(0, Spawned(s));
  }

  /// <summary>A fill that ends on a coke load goes Firing once the last burden melts, burns that coke at the air's rate with no iron, then goes Idle.
  /// Fails with the coke-only zone read as no zone (Idle at once) or its coke carried past the air's rate.</summary>
  [Fact]
  public void A_fill_ending_on_coke_fires_it_off_makes_no_iron_and_goes_Idle() {
    var s = ThickFill(420f, 25, 128, out _);
    int tailRound = s.Rounds[^1];
    Assert.Equal(0, s.UnitsOfRound(tailRound).Burden);
    int tailUnits = s.UnitsOfRound(tailRound).Fuel;
    Assert.True(tailUnits > 0);

    var ticks = RunToIdle(s);
    var tail = ticks.Where(t => t.Zone == tailRound).ToList();

    Assert.True(tail.Count > 100);
    Assert.All(tail, t => Assert.Equal(FurnaceState.Firing, t.State));
    Assert.Equal(0, tail.Sum(t => t.Iron));
    Assert.Equal(FurnaceState.Idle, ticks[^1].State);

    float expectedBurn =
      tail.Sum(t => t.Flow)
      / 1000f
      * 30f
      * IiexValues.BfFuelPerUnitCoke
      * IiexValues.BfMakePerAirCoke;
    float burned = tailUnits / (float)ColdBlastFurnaceRig.UnitsPerFuelItem;
    Assert.True(
      Math.Abs(burned - expectedBurn) <= expectedBurn * 0.05f + 0.5f,
      $"the tail's {burned} coke items took {expectedBurn} at the air's rate"
    );
  }

  /// <summary>A 4:1 round runs at the 1.25 fuel-factor cap, its flame the cap's less the air's radiation and the stock's loss, and makes 193.8 u of iron a coke item.
  /// Fails with the cap read off the slice or the burden melted at the wrong share.</summary>
  [Fact]
  public void A_four_to_one_round_runs_at_the_flame_cap_and_makes_193_8_a_coke_item() {
    var s = ThickFill(334f, 25, 100, out var whole);
    int capacity = s.ShaftCapacityUnits;
    var ticks = RunToIdle(s);

    Assert.True(whole.Count >= 3);
    foreach (int round in whole) {
      var run = ticks.Where(t => t.Zone == round).ToList();
      Assert.All(run, t => Assert.Equal(FurnaceState.Melting, t.State));
      Assert.All(
        run,
        t => {
          float expected =
            IiexValues.BfCombustionBaseTemp
            + IiexValues.BfCombustionCokeGain * IiexValues.BfMaxFuelFactor
            - IiexValues.BfRadiationLossBase
              / (334f / IiexValues.BfBlastNeedCoke)
            - IiexValues.BfChargeLossFull
              * (
                1f
                + IiexValues.BfLetDownLossShare
                  * (1f - Math.Min(1f, (float)t.StockBefore / capacity))
              );
          Assert.True(
            Math.Abs(t.Temp - expected) < 3f,
            $"flame {t.Temp} against {expected}"
          );
        }
      );
      int iron = run.Sum(t => t.Iron);
      Assert.True(
        Math.Abs(iron - 193.8f * 25) <= 193.8f * 25 * 0.05f,
        $"round {round}: {iron} u of iron"
      );
    }
  }

  /// <summary>128 burden on 20 coke between working rounds on 334 L/s chills the zone: Firing, every zone column holding burden hung, its carbon smouldering down and no iron made over hours; on 584 L/s the same fill melts that round.
  /// Fails with a hung zone that burns nothing or burns at the blast's rate, a hang count off the zone's columns, or the round melting on the weaker blast.</summary>
  [Fact]
  public void A_lean_round_between_working_rounds_holds_on_334_and_melts_on_584() {
    static ColdBlastFurnaceRig Fill(float lps) {
      var s = new ColdBlastFurnaceRig(
        charge: -1,
        burden: ColdBlastFurnaceScenes.Standard
      )
        .PressuriseBlast(blowerLps: lps)
        .LayBlowInRounds(2);
      Assert.True(s.LayDoorRound(20, 128));
      Assert.True(s.FillFromDoor(25, 128) >= 3);
      return s.BlowIn();
    }

    var held = Fill(334f);
    int lean = held.Rounds.First(r => held.UnitsOfRound(r) == (40, 256));
    Assert.Equal((40, 256), held.UnitsOfRound(lean));
    Assert.True(
      held.RunUntil(
        s => s.Core.MeltingZoneRound == lean,
        20000,
        s => {
          Assert.NotEqual(FurnaceState.Idle, s.State);
          s.DrainPool();
        }
      ) > 0
    );
    Assert.True(
      held.RunUntil(
        s => s.State == FurnaceState.Firing,
        3000,
        s => s.DrainPool()
      ) > 0
    );
    Assert.Equal(lean, held.Core.MeltingZoneRound);
    held.RunLive(1);
    float taken = CarbonTaken(held);
    held.DrainPool();
    for (int hour = 0; hour < 5; hour++) {
      held.RunLive(120);
      Assert.Equal(FurnaceState.Firing, held.State);
      Assert.True(held.ZoneColumnsHoldingBurden > 0);
      Assert.Equal(held.ZoneColumnsHoldingBurden, held.HungColumns);
      Assert.True(CarbonTaken(held) > taken);
      taken = CarbonTaken(held);
      Assert.Equal(0f, held.MoltenIron, 3);
    }

    var melted = Fill(584f);
    var ticks = new List<(int Zone, FurnaceState State, int Hung, int Iron)>();
    Assert.True(
      melted.RunUntil(
        s => s.Core.MeltingZoneRound > lean,
        20000,
        s =>
          ticks.Add(
            (s.Core.MeltingZoneRound, s.State, s.HungColumns, s.DrainPool())
          )
      ) > 0
    );
    var run = ticks.Where(t => t.Zone == lean).ToList();
    Assert.NotEmpty(run);
    Assert.All(run, t => Assert.Equal(FurnaceState.Melting, t.State));
    Assert.All(run, t => Assert.Equal(0, t.Hung));
    Assert.True(run.Sum(t => t.Iron) > 128 * 40);
  }

  #endregion
}
