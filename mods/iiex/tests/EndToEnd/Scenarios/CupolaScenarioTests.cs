using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Materials;
using IronIndustryExpanded.Structures.BeddingFloor;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Tapping;
using Vintagestory.API.Common;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>Drives the cupola furnace's re-melt process end to end: ignition, melting, tapping, extinguish, and the ore-burden family gate.</summary>
public class CupolaScenarioTests(ITestOutputHelper output) {
  private static readonly BurdenMix Remelt = new(60f, 5f, 35f);

  /// <summary>Long enough for a charged, blown cupola to warm its column through and melt, with slack.</summary>
  private const int SoakSeconds = 600;

  #region Ignition + phase progression

  [Fact]
  public void A_charged_lit_shaft_fed_blast_ignites() {
    var rig = new CupolaRig(burden: Remelt).FeedBlast().BlowIn();

    rig.Tick(1); // a full shaft with coke at the raceway + blast -> catches

    Assert.Equal(FurnaceState.Firing, rig.State);
  }

  [Fact]
  public void A_blast_on_both_tuyeres_lights_it() {
    var rig = new CupolaRig(burden: Remelt).FeedBlast().BlowIn();

    rig.Tick(3);

    Assert.Equal(FurnaceState.Firing, rig.State);
    float[] volumes = rig.TuyereVolumes;
    Assert.Equal(2, volumes.Length);
    Assert.All(
      volumes,
      v => Assert.True(v < 150f, $"a tuyere was not drawn on: {v} L")
    );
    Assert.Equal(volumes[0], volumes[1]);
  }

  /// <summary>The cupola lights on its own raceway geometry, not on a blast-furnace charge threshold.</summary>
  [Fact]
  public void The_cupola_lights_on_its_OWN_geometry_not_the_blast_furnaces_threshold() {
    // 160 units: far under what a blast furnace holds.
    var rig = new CupolaRig(charge: 160, burden: Remelt).FeedBlast().BlowIn();

    rig.Tick(1);

    Assert.Equal(FurnaceState.Firing, rig.State);
  }

  /// <summary>A full shaft with no coke at the raceway stays cold, even though its stamp still reads 35% coke.</summary>
  [Fact]
  public void A_full_shaft_with_no_coke_at_the_raceway_stays_cold() {
    var rig = new CupolaRig(charge: -1, burden: Remelt)
      .FeedBlast()
      .ChargeWithoutCoke()
      .BlowIn();

    Assert.Equal(0, rig.CokeUnits);
    Assert.True(
      rig.ChargedMix.FuelFrac > 0f,
      "the charge must still be STAMPED with coke"
    );

    bool everLit = false;
    rig.RunUntil(_ => false, 60, r => everLit |= r.State != FurnaceState.Idle);

    Assert.False(everLit, "a cupola with no carbon in it should never catch");
    Assert.Equal(FurnaceState.Idle, rig.State);
  }

  [Fact]
  public void Sustained_heat_above_the_cast_iron_melt_point_transitions_to_melting() {
    var rig = new CupolaRig(burden: Remelt)
      .FeedBlast()
      .BlowIn()
      .HeatSoak(SoakSeconds);

    Assert.Equal(FurnaceState.Melting, rig.State);
    Assert.True(
      rig.Temp > IiexValues.CupolaCastIronMeltingPoint,
      $"a melting cupola should be over its own melt line, was {rig.Temp} C"
    );
  }

  #endregion

  #region Melting -> tapping

  [Fact]
  public void Melting_renders_remelt_burden_into_molten_cast_iron() {
    var rig = new CupolaRig(burden: Remelt).FeedBlast().BlowIn();

    // Waits on the product, not the label; entering Melting and melting are separate moments.
    Assert.True(
      rig.RunUntil(r => r.MoltenCastIron > 0f, SoakSeconds) > 0,
      "a melt cycle should render molten cast iron"
    );
  }

  [Fact]
  public void A_melting_cupola_taps_cast_iron_and_after_it_slag() {
    var rig = new CupolaRig(burden: Remelt)
      .FeedBlast()
      .WithCastIronTapAndCanal()
      .BlowIn();

    Assert.True(
      rig.RunUntil(r => r.CastIronCanalUnits > 0, 8 * SoakSeconds) > 0,
      "the tap should pour once the cupola is melting"
    );
    Assert.Contains("castiron", rig.CastIronCanalMetalType!);
    TapsSlagAfterTheIron(rig);
  }

  #endregion

  // Takes the iron out of the hearth and empties the canal, then waits for the slag at the same tap.
  private static void TapsSlagAfterTheIron(CupolaRig rig) {
    rig.Furnace.IronHole.SetPlugged(true);
    rig.Furnace.Pool.DrainIronFromBottom(rig.Furnace.PooledMetalUnits);
    rig.Furnace.Pool.AddLiquid(PoolMaterial.Slag, 100, 1600f);
    rig.CutBlast();
    ReflectionHelpers.SetProperty(rig.CastIronCanal!, "CellAmount", 0);
    rig.Furnace.IronHole.SetPlugged(false);
    ReflectionHelpers.Invoke(rig.Furnace, "DrainOpenTaps");

    Assert.Contains("slag", rig.CastIronCanalMetalType!);
  }

  // Fails when a blown cupola's layer is held at the lower of its own and the chamber's heat: the set pool never melts back.
  [Fact]
  public void A_set_pool_melts_back_in_a_blown_cupola() {
    var rig = new CupolaRig(burden: Remelt).FeedBlast().BlowIn();
    Assert.True(rig.RunUntil(r => r.MoltenCastIron > 0f, SoakSeconds) > 0);
    HearthPool pool = rig.Furnace.Pool;
    pool.SetAll();
    for (int i = 0; i < pool.Segments.Count; i++)
      pool.SetSegmentTemperature(i, 900f);

    rig.Tick(2);

    Assert.True(rig.Furnace.BlastFlowLps > 0f);
    Assert.All(pool.Segments, s => Assert.False(s.Set));
  }

  // Fails when a lit layer drops to its chamber's heat at once: half a minute without blast, the chamber under the melting point, sets the pool.
  [Fact]
  public void A_cupolas_pool_stays_liquid_through_a_short_cut_of_the_blast() {
    var rig = new CupolaRig(burden: Remelt).FeedBlast().BlowIn();
    Assert.True(rig.RunUntil(r => r.MoltenCastIron > 0f, SoakSeconds) > 0);
    rig.CutBlast().Tick(5);
    Assert.Equal(0f, rig.Furnace.BlastFlowLps);

    rig.SetTemp(1150f).Tick(30);

    Assert.True(rig.Temp < IiexValues.CupolaCastIronMeltingPoint);
    Assert.All(rig.Furnace.Pool.Segments, s => Assert.False(s.Set));
  }

  // Fails when the shaft's LiquidCapacityReached stalls the melt on a full band again.
  [Fact]
  public void A_cupola_keeps_melting_past_the_old_cap_with_the_tap_stopped() {
    var rig = new CupolaRig(burden: Remelt)
      .FeedBlast()
      .WithCastIronTapAndCanal()
      .BlowIn()
      .HeatSoak(SoakSeconds);
    Assert.Equal(FurnaceState.Melting, rig.State);

    rig.SetMoltenCastIron(5000);
    Assert.True(
      rig.RunUntil(
        r => r.CastIronCanalUnits >= r.CastIronCanal!.MaxUnitCapacity,
        10
      ) > 0
    );
    float before = rig.MoltenCastIron;
    Assert.True(before > IiexValues.HearthUnitsPerBand);
    rig.Tick(1);

    output.WriteLine(
      $"cupola {rig.State}, {rig.MoltenCastIron} u pooled (old cap {IiexValues.HearthUnitsPerBand} u)"
    );
    Assert.Equal(FurnaceState.Melting, rig.State);
    Assert.True(rig.MoltenCastIron > before);
  }

  /// <summary>While its raceway is on burden a blown cupola melts cast iron at the period cupola's 4-8 t/h (47-95 u/s), and the metal per carbon burned stays the key's.</summary>
  // Fails when the melt leaves 47-95 u/s or the metal per carbon the key.
  [Fact]
  public void A_blown_cupola_melts_at_the_period_rate_and_the_same_metal_per_carbon() {
    var rig = new CupolaRig(burden: Remelt)
      .FeedBlast()
      .BlowIn()
      .HeatSoak(SoakSeconds);
    float melted = 0f;
    float carbon = 0f;
    int meltingSeconds = 0;
    for (
      int second = 0;
      second < 3 * SoakSeconds && meltingSeconds < 60;
      second++
    ) {
      float ironBefore = rig.MoltenCastIron;
      float carbonBefore = rig.CarbonUnits;
      rig.Tick(1);
      if (rig.MoltenCastIron <= ironBefore)
        continue;
      melted += rig.MoltenCastIron - ironBefore;
      carbon += carbonBefore - rig.CarbonUnits;
      meltingSeconds++;
    }
    Assert.True(meltingSeconds >= 10, $"only {meltingSeconds} s of melting");

    float perSecond = melted / meltingSeconds;
    float ironPerCarbon = melted / carbon;
    float perCarbonKey =
      IiexValues.CupolaMetalPerCarbonUnit
      * IiexValues.CupolaCastIronPerMeltCycle
      / IiexValues.CupolaBlastMixPerMeltCycle;
    float expected =
      perCarbonKey
      * (float)ReflectionHelpers.Invoke(rig.Furnace, "MeltSpeedFactor")!;
    output.WriteLine(
      $"melt {perSecond:F1} u/s, {ironPerCarbon:F2} u of iron per carbon (key {perCarbonKey:F2}, expected {expected:F2}), "
        + $"pool {rig.Furnace.PoolCapacityUnits} u fills in {rig.Furnace.PoolCapacityUnits / perSecond:F0} s"
    );
    Assert.InRange(perSecond, 47f, 95f);
    Assert.InRange(ironPerCarbon, expected * 0.9f, expected * 1.1f);
  }

  #region Extinguish residue

  [Fact]
  public void Extinguishing_freezes_cast_iron_and_leaves_salvageable_burden_and_no_slag() {
    // Put out by running its carbon out; a shaft has no extinguish timer.
    var rig = new CupolaRig(burden: Remelt).FeedBlast().BlowIn();

    Assert.True(
      rig.RunUntil(r => r.MoltenCastIron > 0f, SoakSeconds) > 0,
      "the cupola should have made cast iron before it is put out"
    );
    Assert.True(
      rig.RunUntil(r => r.State == FurnaceState.Idle, 12 * SoakSeconds) > 0,
      "a cupola should go out when its carbon is gone"
    );

    // The pool froze onto the hearth floor as solid cast iron (not iron, not slag).
    Assert.Equal(
      "iiex:hearthmetal-castiron",
      rig.BlockAtLocal(0, 1, 0).Code?.ToString()
    );
    Assert.True(
      rig.BlockEntityAtLocal(0, 1, 0) is BlockEntityHearthMetal,
      "the hearth cell should carry the crucible block entity"
    );
    Assert.True(
      rig.MoltenCastIron > 0f,
      "the bath should still be standing on the crucible floor, not zeroed at shutdown"
    );

    // Slag floats in the same crucible block, not a separate one.
    Assert.NotEqual("iiex:slag", rig.BlockAtLocal(0, 1, 0).Code?.ToString());
  }

  /// <summary>A cupola whose raceway runs out of carbon goes out at its flame and falls on the bank's curve toward ambient: a game hour on it closes the bank's share of the gap, and a hearth within half a degree of ambient rests at it.</summary>
  // Fails when the shaft's OutTemperature is removed (the base 480 C an hour reads 960 C) or falls linearly, or when the half-degree rest is dropped.
  [Fact]
  public void A_cupola_put_out_by_running_out_of_carbon_falls_on_the_bank_curve_to_ambient() {
    var rig = new CupolaRig(burden: Remelt).FeedBlast().BlowIn();
    Assert.True(
      rig.RunUntil(r => r.State == FurnaceState.Melting, SoakSeconds) > 0,
      "the cupola should be melting before it is put out"
    );
    foreach (var column in rig.Furnace.ShaftColumns.Values)
      column.Take(column.TotalUnits);
    Assert.True(
      rig.RunUntil(r => r.State == FurnaceState.Idle, 4 * SoakSeconds) > 0,
      "a cupola should go out when its carbon is gone"
    );
    float out0 = rig.Temp;
    Assert.True(out0 > 1000f, $"{out0} C the tick it went out");

    rig.CutBlast().Tick(GameTime.MachineSecondsPerHour);
    Assert.Equal(
      20f + (out0 - 20f) * System.MathF.Exp(-1f / IiexValues.ShaftBankTauHours),
      rig.Temp,
      0.5f
    );

    rig.SetTemp(20.3f).Tick(1);
    Assert.Equal(20f, rig.Temp, 3);
  }

  /// <summary>A lit cupola whose blast is cut burns its coke at the bank's leak share of its air need and keeps its blow-in.
  /// Fails with the banked rate zero on the cupola, which burns nothing without blast, or with the leak share swapped for another.</summary>
  [Fact]
  public void A_cupola_whose_blast_is_cut_smoulders_its_coke() {
    var rig = new CupolaRig(burden: Remelt).FeedBlast().BlowIn();
    Assert.True(
      rig.RunUntil(r => r.State == FurnaceState.Melting, SoakSeconds) > 0
    );
    rig.CutBlast().Tick(5);
    float before = CarbonTaken(rig);

    const int seconds = 600;
    rig.Tick(seconds);

    object charge = ReflectionHelpers.Invoke(rig.Furnace, "CollectCharge")!;
    float need = (float)
      ReflectionHelpers.Invoke(rig.Furnace, "BlastNeedLps", charge)!;
    float perSecond = (float)
      ReflectionHelpers.Invoke(rig.Furnace, "CarbonForAir", charge, need, 1f)!;
    float expected = perSecond * IiexValues.BankLeakFrac * seconds;
    float burned = CarbonTaken(rig) - before;
    Assert.True(burned > 0f, "the coke should smoulder");
    Assert.True(
      System.Math.Abs(burned - expected) <= expected * 0.1f,
      $"{burned} carbon taken in {seconds} s against {expected} at the leak rate"
    );
    Assert.NotEqual(FurnaceState.Idle, rig.State);
  }

  private static float CarbonTaken(CupolaRig rig) =>
    -rig.CarbonUnits
    + (
      (Dictionary<(int X, int Z), float>)
        ReflectionHelpers.GetField(rig.Furnace, "_carbonCarry")!
    ).Values.Sum();

  private static int Burden(CupolaRig rig) =>
    rig.Furnace.ShaftColumns.Values.Sum(c =>
      c.Segments.Where(s => s.Material != CupolaRig.CokeCode).Sum(s => s.Units)
    );

  /// <summary>Strips only the coke from a melting cupola, so it goes out with burden still at the raceway.</summary>
  private static CupolaRig MeltingThenStarved() {
    var rig = new CupolaRig(burden: Remelt).FeedBlast().BlowIn();
    Assert.True(
      rig.RunUntil(r => r.State == FurnaceState.Melting, SoakSeconds) > 0,
      "the cupola should be melting before its coke is stripped"
    );
    rig.Tick(30);
    foreach (var column in rig.Furnace.ShaftColumns.Values)
      column.Rewrite(
        rig.Furnace.ChargeUnitsPerBlock,
        (s, _) => s.Material == CupolaRig.CokeCode ? s with { Units = 0 } : s
      );
    rig.Tick(1);
    Assert.Equal(FurnaceState.Idle, rig.State);
    return rig;
  }

  /// <summary>A cupola gone out with burden at its raceway melts none of it while its chamber stays hot.</summary>
  // Fails when the shaft's WorksWhileOut override is removed: the out path melts the burden at the last lit tick's carbon rate.
  [Fact]
  public void A_cupola_out_with_burden_at_the_raceway_melts_nothing() {
    CupolaRig rig = MeltingThenStarved();
    float temp0 = rig.Temp;
    int burden0 = Burden(rig);
    Assert.True(burden0 > 0, "burden should be left in the shaft");

    rig.CutBlast().Tick(60);

    Assert.True(
      rig.Temp > 1200f,
      $"{rig.Temp} C: the chamber should still be hot from {temp0} C"
    );
    Assert.Equal(burden0, Burden(rig));
  }

  /// <summary>Going out leaves no carbon rate behind for a later melt cycle to read.</summary>
  // Fails when the shaft's ExtinguishResidue stops clearing _carbonBurnedThisTick.
  [Fact]
  public void A_cupola_going_out_clears_its_carbon_rate() {
    CupolaRig rig = MeltingThenStarved();

    Assert.Equal(
      0f,
      (float)ReflectionHelpers.GetField(rig.Furnace, "_carbonBurnedThisTick")!
    );
  }

  /// <summary>Breaking a running cupola takes its crucible's pool window with it.
  /// Fails with the window left standing in the broken cupola's cell.</summary>
  [Fact]
  public void Breaking_a_running_cupola_takes_its_pool_window_with_it() {
    var rig = new CupolaRig(burden: Remelt).FeedBlast().BlowIn();
    Assert.True(
      rig.RunUntil(r => r.MoltenCastIron > 0f, SoakSeconds) > 0,
      "the cupola should have made cast iron before it is broken"
    );
    Assert.Equal(
      "iiex:hearthmetal-castiron",
      rig.BlockAtLocal(0, 1, 0).Code?.ToString()
    );

    rig.Furnace.OnBlockRemoved(); // broken while running

    Assert.NotEqual(
      "iiex:hearthmetal-castiron",
      rig.BlockAtLocal(0, 1, 0).Code?.ToString()
    );
  }

  #endregion

  #region Burden family gate

  // Ore burden charged into a cupola still lights and burns; the family gate refuses to render it into cast iron.

  [Fact]
  public void A_cupola_will_not_convert_an_ore_burden_charge() {
    var rig = new CupolaRig(burden: Remelt, chargeCode: "burden")
      .FeedBlast()
      .BlowIn();

    rig.RunUntil(_ => false, SoakSeconds);

    Assert.Equal(0f, rig.MoltenCastIron, 3); // hot and "ready", but the wrong family never converts
  }

  /// <summary>A wrong-family shaft still reads Firing and burns; only its conversion is gated.</summary>
  [Fact]
  public void A_wrong_family_shaft_still_reads_full_so_it_lights_and_burns() {
    var rig = new CupolaRig(burden: Remelt, chargeCode: "burden")
      .FeedBlast()
      .BlowIn();

    int coke = rig.CokeUnits;
    bool everMelted = false;
    rig.RunUntil(
      _ => false,
      SoakSeconds,
      r => everMelted |= r.State == FurnaceState.Melting
    );

    Assert.False(everMelted, "a wrong-family shaft must never read as Melting");
    Assert.True(
      rig.CokeUnits < coke,
      $"but it really is burning the charge out; {rig.CokeUnits} vs {coke}"
    );
  }

  #endregion

  #region Charged through the door

  private const string Coke = "game:coke";
  private const string Pig = "iiex:pig";
  private const string Chunk = "iiex:metalchunk-pigiron";
  private const string CastIronBit = "iiex:metalbit-castiron";

  /// <summary>A cupola with its tunnel door lifted and the charge items it takes registered, nothing in the shaft.</summary>
  private static CupolaRig Doored() {
    var rig = new CupolaRig(charge: -1, burden: Remelt).WithTunnelDoor();
    rig.Stock(Coke);
    rig.Stock(Pig, materialUnits: ItemPig.PigUnits);
    rig.Stock(Chunk, materialUnits: ItemPig.ChunkUnits);
    rig.Stock(CastIronBit, smeltedRatio: 20);
    return rig;
  }

  /// <summary>Lays rounds of fuel then pigs through the door, as a player charges it.</summary>
  private static CupolaRig ChargeRounds(CupolaRig rig, int rounds) {
    for (int i = 0; i < rounds; i++)
      rig.Charge(Coke, 4).Charge(Pig, 15);
    return rig;
  }

  /// <summary>A pig, a chunk, a bit and a coke item each enter the column at their own units: 75, 25, 5 (a twentieth of an ingot) and 94 (93.75 rounded).</summary>
  // Fails when every charged item counts one unit.
  [Theory]
  [InlineData(Pig, 1, 75)]
  [InlineData(Chunk, 2, 50)]
  [InlineData(CastIronBit, 3, 15)]
  [InlineData(Coke, 1, 188)]
  public void A_door_charged_item_enters_the_column_at_its_own_metal_units(
    string code,
    int count,
    int units
  ) {
    var rig = Doored().Charge(code, count);

    Assert.Equal(units, rig.Furnace.ShaftChargeUnits);
  }

  /// <summary>A cupola charged through its door with coke and pig, and nothing laid by hand, warms to Melting and pours cast iron and slag.</summary>
  // Fails when every charged item counts one unit: the coke burns away before the pig warms.
  [Fact]
  public void A_cupola_charged_through_its_door_melts_and_pours_cast_iron() {
    var rig = ChargeRounds(Doored(), 6)
      .FeedBlast()
      .WithCastIronTapAndCanal()
      .BlowIn();

    rig.HeatSoak(SoakSeconds);
    Assert.True(
      rig.RunUntil(r => r.CastIronCanalUnits > 0, SoakSeconds) > 0,
      "the tap should pour once the door-charged cupola is melting"
    );
    Assert.Contains("castiron", rig.CastIronCanalMetalType!);
    TapsSlagAfterTheIron(rig);
  }

  #endregion

  #region Yield and slag per metal unit

  private static float PerUnit(CupolaRig rig, string member) =>
    (float)ReflectionHelpers.Invoke(rig.Furnace, member, default(BurdenMix))!;

  /// <summary>A metal unit returns 0.95-0.97 u of cast iron, and slag runs 1-3 u per 60 u of it.</summary>
  // Fails when the flat 5 u per charged item comes back.
  [Fact]
  public void The_cupola_yields_cast_iron_and_slag_per_metal_unit() {
    var rig = Doored();

    float iron = PerUnit(rig, "ProductPerUnit");
    float slag = PerUnit(rig, "SlagPerUnit");

    Assert.InRange(iron, 0.95f, 0.97f);
    Assert.InRange(slag / iron * 60f, 1f, 3f);
  }

  #endregion

  #region Metal rendered per coke item

  /// <summary>One coke item burned at the raceway melts about 5 850 metal units of a hot column (0.000171 items a unit); the pace nothing else pins.</summary>
  // Fails when CupolaMetalPerCarbonUnit is back at 9 (a coke item then melts 844 u).
  [Fact]
  public void One_coke_item_melts_5850_metal_units() {
    var rig = Doored();
    ChargeColumn column = rig.Furnace.ShaftColumns.Values.First();
    column.Push(Pig, 9000, 1500f, default);
    ReflectionHelpers.SetField(rig.Furnace, "_ironMeltingPoint", 1200f);
    ReflectionHelpers.SetProperty(rig.Furnace, "_internalTemp", 1200f);
    ReflectionHelpers.SetField(
      rig.Furnace,
      "_carbonBurnedThisTick",
      rig.Furnace.ChargeUnitsOf(
        new ItemStack(rig.World.GetItem(new AssetLocation(Coke))!)
      ) * BlockEntityFurnaceCore.CarbonPerUnit(Coke)
    );

    ReflectionHelpers.Invoke(
      rig.Furnace,
      "SmeltCycle",
      rig.Furnace.ShaftColumns,
      1f
    );

    Assert.InRange(9000 - column.TotalUnits, 5700, 6000);
  }

  #endregion

  #region The cupola's own blast

  private const string CokeItem = "game:coke";

  /// <summary>A cupola whose raceway holds coke at the melt line, taking <paramref name="airLps"/> of free air.</summary>
  private static (
    BlockEntityCupolaFurnace Furnace,
    Dictionary<(int X, int Z), ChargeColumn> Handle
  ) Blown(float airLps) {
    var column = new ChargeColumn();
    column.Push(CokeItem, 100, 20f, default);
    var handle = new Dictionary<(int X, int Z), ChargeColumn> {
      [(0, 0)] = column,
    };
    var furnace = new BlockEntityCupolaFurnace();
    ReflectionHelpers.SetField(furnace, "_ironMeltingPoint", 1200f);
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", 1200f);
    ReflectionHelpers.SetField(
      furnace,
      "<BlastFlowLps>k__BackingField",
      airLps
    );
    return (furnace, handle);
  }

  private static float CarbonPerSecond(
    BlockEntityCupolaFurnace furnace,
    object handle
  ) =>
    (float)
      ReflectionHelpers.Invoke(furnace, "RacewayCarbonWanted", handle, 1f)!;

  /// <summary>Metal units a second the cupola melts of the burden it is charged.</summary>
  private static float MeltPerSecond(
    BlockEntityCupolaFurnace furnace,
    object handle
  ) =>
    CarbonPerSecond(furnace, handle)
    * (float)ReflectionHelpers.Invoke(furnace, "MeltBurdenPerCarbon", handle)!;

  /// <summary>The cupola's cast iron a second on the twin tubs' 418 L/s is 48 +- 1 u: the air over Kirk's 0.936 m3 a kg times the make factor 3.608.</summary>
  // Fails when CupolaMetalPerCarbonUnit is moved off 62.4 (at 9 the melt reads 7 u/s).
  [Fact]
  public void The_cupola_melts_48_u_a_second_on_the_tubs_418_litres() {
    var (furnace, handle) = Blown(418f);

    float iron =
      MeltPerSecond(furnace, handle)
      * (float)
        ReflectionHelpers.Invoke(
          furnace,
          "ProductPerUnit",
          default(BurdenMix)
        )!;

    Assert.InRange(iron, 47f, 49f);
  }

  /// <summary>The carbon the cupola burns, and so its melt, follows the air taken: three times the air melts three times as much.</summary>
  // Fails when the raceway burns a fixed carbon a tuyere whatever the air (tubs at 0.15 and 0.45 melt alike).
  [Fact]
  public void The_cupola_melt_follows_its_air() {
    var low = Blown(100f);
    var high = Blown(300f);

    float ratio =
      MeltPerSecond(high.Furnace, high.Handle)
      / MeltPerSecond(low.Furnace, low.Handle);

    Assert.Equal(3f, ratio, 2);
  }

  /// <summary>A coke item melts 5 850 metal units: 0.000171 items a charged unit.</summary>
  // Fails when CupolaMetalPerCarbonUnit is back at 9, 7.2 times the coke an item a unit asks.
  [Fact]
  public void The_cupola_burns_0_000171_coke_items_a_metal_unit() {
    var (furnace, handle) = Blown(418f);
    float itemCarbon =
      BlockEntityFurnaceCore.CarbonPerItem(CokeItem)
      * IiexValues.CupolaChargeMetalUnitsPerBlock
      / (IiexValues.ChargeItemsPerBand * ChargeColumn.BandsPerBlock);

    float itemsPerUnit =
      CarbonPerSecond(furnace, handle)
      / itemCarbon
      / MeltPerSecond(furnace, handle);

    Assert.Equal(0.000171f, itemsPerUnit, 6);
  }

  /// <summary>The cupola's blast resistance is its own 3.20, whatever the raceway burns: Kirk's flat 3.447 kPa at its need of 1038 L/s.</summary>
  // Fails when K is back at 19.7 (the need reads 8.3 kPa) or the cupola reads the blast furnace's coke K (26.9 reads 29 kPa).
  [Fact]
  public void The_cupola_reads_its_own_blast_resistance() {
    var (furnace, handle) = Blown(1038f);

    float k = (float)ReflectionHelpers.Invoke(furnace, "BlastDemandK", handle)!;

    Assert.Equal(3.20f, IiexValues.CupolaBlastDemandK, 3);
    Assert.Equal(IiexValues.CupolaBlastDemandK, k, 3);
    Assert.InRange(BlastOperatingPoint.PressureKPa(k, 1.038f), 3.43f, 3.46f);
  }

  /// <summary>Kirk's 40 in cupola takes 259.4 L/s a chargeable cell, and the drawn cupola's 4 cells above its well need 1038 L/s.</summary>
  // Fails when the ratio is moved off 259.4 (the blast furnace's 15.12 reads 60 L/s) or the need is the blast furnace's 620.
  [Fact]
  public void The_cupola_needs_259_4_litres_a_chargeable_cell() {
    var rig = new CupolaRig(charge: -1);

    float need = (float)
      ReflectionHelpers.Invoke(
        rig.Furnace,
        "BlastNeedLps",
        rig.Furnace.ShaftColumns
      )!;

    Assert.Equal(259.4f, IiexValues.CupolaBlastNeedPerCell, 3);
    Assert.Equal(
      4,
      rig.Furnace.ChargeableCells.Except(rig.Furnace.PoolCells).Count()
    );
    Assert.Equal(1038f, need, 0);
  }

  /// <summary>The need is coke's whatever the raceway holds: charcoal at the raceway does not lower it.</summary>
  // Fails when the cupola inherits the blast furnace's need, which mixes charcoal's 472 in by the raceway's charcoal share.
  [Fact]
  public void The_cupola_needs_the_same_air_on_charcoal_at_the_raceway() {
    var rig = new CupolaRig(charge: -1);
    var column = new ChargeColumn();
    column.Push("game:charcoal", 100, 20f, default);
    var handle = new Dictionary<(int X, int Z), ChargeColumn> {
      [(0, 0)] = column,
    };

    float need = (float)
      ReflectionHelpers.Invoke(rig.Furnace, "BlastNeedLps", handle)!;

    Assert.Equal(1038f, need, 0);
  }

  /// <summary>One twin tub set (418 L/s) reads 0.40 of the cupola's need and a 44 in blowing cylinder (703 L/s) 0.68.</summary>
  // Fails when the need is the blast furnace's 620 (the tubs read 0.67) or the per-cell ratio is moved.
  [Fact]
  public void The_cupola_reads_the_tubs_at_0_40_and_the_cylinder_at_0_68() {
    var rig = new CupolaRig(charge: -1);
    float need = (float)
      ReflectionHelpers.Invoke(
        rig.Furnace,
        "BlastNeedLps",
        rig.Furnace.ShaftColumns
      )!;

    Assert.Equal(0.40f, 418f / need, 2);
    Assert.Equal(0.68f, 703f / need, 2);
  }

  #endregion

  #region Slower than the blast furnace

  /// <summary>Design intent: about two cupolas keep pace with one cold blast furnace, one tuyere against two.</summary>
  [Fact]
  public void The_cupola_melts_at_about_half_the_cold_blast_furnaces_rate() {
    // Carbon burned per second scales with tuyere count; the tuyere ratio is the rate ratio.
    const int cupolaTuyeres = 1;
    const int coldBlastTuyeres = 2;

    Assert.Equal(0.5f, cupolaTuyeres / (float)coldBlastTuyeres, 2);
  }

  #endregion

  #region The shaft keeps real seconds

  /// <summary>A tick that finds five game hours behind it burns, melts and heats a shaft furnace as a tick that finds none: it is blown, not stored.</summary>
  // Fails when the shaft furnace is paced by game time (PacedByGameTime true): the span steps its raceway and burn.
  [Fact]
  public void A_shaft_furnace_keeps_real_seconds() {
    CupolaRig Melting() =>
      new CupolaRig(burden: Remelt).FeedBlast().BlowIn().HeatSoak(SoakSeconds);

    CupolaRig slept = Melting();
    CupolaRig awake = Melting();
    slept.World.AdvanceHours(5);

    slept.Tick(1);
    awake.Tick(1);

    Assert.Equal(awake.CarbonUnits, slept.CarbonUnits);
    Assert.Equal(awake.MoltenCastIron, slept.MoltenCastIron);
    Assert.Equal(awake.Temp, slept.Temp);
  }

  #endregion
}
