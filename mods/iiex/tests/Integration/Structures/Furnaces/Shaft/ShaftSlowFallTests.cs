using System;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A blown shaft's hearth takes a hotter flame at once and falls toward a cooler one on the bank curve's
/// law, so a short loss of air costs little heat.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class ShaftSlowFallTests {
  private const int Box = ItemChargingBox.ItemMeasure;

  private const int GameHour = 120;

  private const float Lean = 1500f;

  /// <summary>The fall from <see cref="Lean"/> after <paramref name="hours"/> game hours at ambient 20 C.</summary>
  private static float Fallen(float hours) {
    float rest = 20f + IiexValues.BankLeakLiftC;
    return rest
      + ((Lean - rest) * MathF.Exp(-hours / IiexValues.ShaftBankTauHours));
  }

  /// <summary>Blows a kept-full shaft for 90 game hours, the blower's rate read off <paramref name="blower"/> each
  /// second (0 stops it), and counts the seconds past the first ten hours in which a column is hung.</summary>
  private static int HungSeconds(System.Func<int, float> blower) {
    var rig = new ColdBlastFurnaceRig(
      charge: -1,
      burden: ColdBlastFurnaceScenes.Standard
    ).PressuriseBlast(blowerLps: 400f);
    rig.LayBedFromDoor();
    rig.LayDoorRound(Box, 5 * Box);
    rig.LayDoorRound(Box, 5 * Box);
    rig.BlowIn();

    int next = 0;
    int hung = 0;
    for (int t = 0; t < 90 * GameHour; t++) {
      HungZoneMeltTests.KeepFull(rig, ref next);
      float lps = blower(t);
      if (lps > 0f)
        rig.PressuriseBlast(blowerLps: lps).RunLive(1);
      else
        rig.CutBlast().RunLive(1);
      rig.DrainPool();
      if (t >= 10 * GameHour && rig.HungColumns > 0)
        hung++;
    }
    return hung;
  }

  /// <summary>Fails with the hearth taking a cooler flame at once while blast passes.</summary>
  [Fact]
  public void A_blower_stopped_three_seconds_every_five_hours_hangs_nothing() =>
    Assert.Equal(
      0,
      HungSeconds(t => t >= 20 * GameHour && t % (5 * GameHour) < 3 ? 0f : 400f)
    );

  /// <summary>Fails with the hearth taking a cooler flame at once while blast passes.</summary>
  [Fact]
  public void A_blast_wavering_thirty_percent_hangs_under_an_hour_in_thirty() {
    var random = new Random(7);
    float drift = 0f;

    int hung = HungSeconds(_ => {
      drift = Math.Clamp(
        drift + ((float)(random.NextDouble() - 0.5) * 0.4f),
        -1f,
        1f
      );
      return 400f * (1f + (0.3f * drift));
    });

    Assert.InRange(hung * 30, 0, 80 * GameHour);
  }

  /// <summary>A lit furnace charged past break-even on a weak blast, its flame under 1150 C and its hearth at
  /// <see cref="Lean"/>.</summary>
  private static ColdBlastFurnaceRig OverLean() {
    var rig = ColdBlastFurnaceScenes
      .PastBreakEvenBurden()
      .PressuriseBlast(blowerLps: 30f);
    rig.BlowIn().RunLive(2);
    ReflectionHelpers.SetProperty(rig.Core, "_internalTemp", Lean);
    return rig;
  }

  /// <summary>Fails with the hearth taking a cooler flame at once, or falling at the unblown rate.</summary>
  [Fact]
  public void A_far_too_lean_charge_falls_under_the_melt_line_in_a_quarter_hour() {
    var rig = OverLean().RunLive(1);
    Assert.InRange(rig.Heat.TProcess, 0f, 1150f);
    Assert.InRange(rig.Temp, Lean - 1f, Lean);

    rig.RunLive((GameHour / 4) - 1);
    Assert.InRange(rig.Temp, 1479f, 1482f);

    rig.RunLive((9 * GameHour / 2) - (GameHour / 4));
    Assert.Equal(Fallen(4.5f), rig.Temp, 1f);
    Assert.InRange(rig.Temp, 1190f, 1210f);
  }

  /// <summary>Fails with the fall restarted by a load, or the hearth taking the flame at once after one.</summary>
  [Fact]
  public void A_load_mid_fall_gives_the_temperature_the_ticks_give() {
    var ticked = OverLean().RunLive(3 * GameHour);
    var loaded = OverLean().RunLive(GameHour);
    var tree = new Vintagestory.API.Datastructures.TreeAttribute();
    loaded.Core.ToTreeAttributes(tree);
    loaded.Core.FromTreeAttributes(tree, loaded.Core.Api.World);

    loaded.RunLive(2 * GameHour);

    Assert.Equal(Fallen(3f), ticked.Temp, 1f);
    Assert.Equal(ticked.Temp, loaded.Temp, 0.1f);
  }

  /// <summary>Fails with a hearth under the melt point climbing again after it has made iron (mutant: the IronMade arm
  /// out of ApplyProcessTemperature's instant branch).</summary>
  [Fact]
  public void A_furnace_that_made_iron_takes_the_flame_at_once_after_a_long_stop() {
    var rig = ColdBlastFurnaceScenes
      .StandardBurden()
      .PressuriseBlast(blowerLps: 400f);
    Assert.True(rig.RunUntil(s => s.Core.IronMade, 2400) > 0);
    rig.CutBlast().RunLive(4 * GameHour);
    Assert.True(rig.Temp < IiexValues.BfIronMeltingPoint);

    rig.PressuriseBlast(blowerLps: 400f).RunLive(2);

    Assert.Equal(rig.Heat.TProcess, rig.Temp, 1f);
  }

  /// <summary>A furnace five seconds into its first heating.</summary>
  private static ColdBlastFurnaceRig NewFire() {
    var rig = ColdBlastFurnaceScenes
      .StandardBurden()
      .PressuriseBlast()
      .RunLive(5);
    Assert.True(rig.Temp < IiexValues.BankOutTemp);
    return rig;
  }

  /// <summary>Fails with a cold lit hearth going out on a tick without air (mutant: the airless hours out of
  /// DeriveState's banked test).</summary>
  [Fact]
  public void A_new_fire_outlives_a_minute_without_air_and_climbs_on() {
    var rig = NewFire();

    rig.CutBlast().RunLive(GameHour / 2);
    Assert.NotEqual(FurnaceState.Idle, rig.State);
    float left = rig.Temp;
    Assert.True(left < IiexValues.BankOutTemp);

    rig.PressuriseBlast().RunLive(GameHour / 2);
    Assert.NotEqual(FurnaceState.Idle, rig.State);
    Assert.True(rig.Temp > left);
  }

  /// <summary>Fails with the banked line giving a cold hearth its cooling time, 0.0 hours, while the hour without air
  /// runs (mutant: the within-the-hour arm out of AppendRunLines).</summary>
  [Fact]
  public void A_new_fire_in_a_gap_reads_out_within_the_hour() {
    var rig = NewFire();

    rig.CutBlast().RunLive(GameHour / 3);

    Assert.NotEqual(FurnaceState.Idle, rig.State);
    Assert.Equal(0f, rig.Core.BankedOutHours);
    Assert.Contains(IiexLang.BfInfoBankedHour, rig.CoreInfo());
  }

  /// <summary>Fails with a cold lit hearth never going out without air (mutant: the airless hours not counted on a
  /// tick) or going out late.</summary>
  [Fact]
  public void A_new_fire_goes_out_after_a_game_hour_without_air() {
    var rig = NewFire();

    rig.CutBlast().RunLive(GameHour - 5);
    Assert.NotEqual(FurnaceState.Idle, rig.State);

    rig.RunLive(10);
    Assert.Equal(FurnaceState.Idle, rig.State);
    Assert.Equal(OutCause.Banked, rig.Core.LastOut);
  }

  /// <summary>Fails with the gaps added up across the air between them (mutant: the count not reset by a blown
  /// tick).</summary>
  [Fact]
  public void A_tick_with_air_starts_the_hour_without_it_again() {
    var rig = NewFire();

    rig.CutBlast().RunLive(3 * GameHour / 4);
    rig.PressuriseBlast().RunLive(2);
    rig.CutBlast().RunLive(3 * GameHour / 4);

    Assert.True(rig.Temp < IiexValues.BankOutTemp);
    Assert.NotEqual(FurnaceState.Idle, rig.State);
  }

  /// <summary>Lit from a hot chamber's line with no blower on the main: fails with the furnace staying lit, the reason
  /// not named, or the last fire's airless hour carried into the next (mutant: no reset in TryLightFromTap).</summary>
  [Fact]
  public void A_fire_no_blower_feeds_goes_out_after_the_hour_and_says_why() {
    var rig = new ColdBlastFurnaceRig(
      charge: -1,
      burden: ColdBlastFurnaceScenes.Standard
    ).LayBlowInRounds(2);
    ReflectionHelpers.SetField(rig.Core, "_blastPassing", true);
    rig.BlowIn();

    rig.RunLive(GameHour - 5);
    Assert.NotEqual(FurnaceState.Idle, rig.State);
    rig.RunLive(10);
    Assert.Equal(FurnaceState.Idle, rig.State);
    Assert.Equal(OutCause.Banked, rig.Core.LastOut);
    Assert.Contains("game:ingameerror-iiex-tapnoblast", rig.CoreInfo());

    ReflectionHelpers.SetField(rig.Core, "_blastPassing", true);
    Assert.True(rig.Core.TryLightFromTap(rig.Core.Pos));
    rig.RunLive(GameHour / 2);
    Assert.NotEqual(FurnaceState.Idle, rig.State);
  }

  /// <summary>Fails with the hearth taking a cooler flame at once while any air passes, or with an unblown lit
  /// hearth cooling at <see cref="IiexConfig.ShaftCoolRatePerHour"/> instead of on the bank curve.</summary>
  [Fact]
  public void Blowers_run_down_to_nothing_leave_no_step_in_the_heat() {
    var rig = ColdBlastFurnaceScenes
      .StandardBurden()
      .PressuriseBlast(blowerLps: 400f);
    Assert.True(rig.RunUntil(s => s.State == FurnaceState.Melting, 1200) > 0);

    float last = rig.Temp;
    float trickle = 0f;
    float largest = 0f;
    float rise = 0f;
    void Read(ColdBlastFurnaceRig r) {
      largest = Math.Max(largest, last - r.Temp);
      rise = Math.Max(rise, r.Temp - last);
      last = r.Temp;
    }
    foreach (float lps in new[] { 200f, 100f, 50f, 20f, 3f })
      rig.PressuriseBlast(blowerLps: lps).RunLive(GameHour / 2, Read);
    trickle = rig.Core.BlastFlowLps;
    rig.CutBlast().RunLive(GameHour, Read);

    Assert.InRange(trickle, 1f, 6f);
    Assert.Equal(0f, rig.Core.BlastFlowLps);
    Assert.True(rig.Core.EmbersBanked);
    Assert.InRange(rise, 0f, 0.01f);
    Assert.InRange(largest, 0.1f, 1f);
  }
}
