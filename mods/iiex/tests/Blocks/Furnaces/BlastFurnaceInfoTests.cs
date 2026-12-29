using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cold blast furnace hearth's block info: the blast line only when there is none, no burden grade, and the
/// make in units an hour in place of the melt-rate factor.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class BlastFurnaceInfoTests {
  private const float GameHour = 120f;

  private static ColdBlastFurnaceRig MeltingWithIron() {
    var scene = ColdBlastFurnaceScenes.Complete();
    Assert.True(
      scene.RunUntil(s => s.State == FurnaceState.Melting, 900) > 0,
      "the furnace should have reached Melting"
    );
    ReflectionHelpers.SetField(scene.Core, "<IronMade>k__BackingField", true);
    return scene;
  }

  // Fails when a cold blast prints a line (mutant: BlastCold keyed to the hot-blast line, or the empty-key guard in
  // HeatBalanceHud.AppendLedger removed) or the hearth names a burden grade (mutant: the grade line restored).
  [Fact]
  public void A_blown_hearth_prints_no_blast_line_and_no_burden_grade() {
    string info = MeltingWithIron().CoreInfo();

    Assert.DoesNotContain("bf-info-blast", info);
    Assert.DoesNotContain("bf-info-nodraught", info);
    Assert.DoesNotContain("bf-info-burdengrade", info);
    Assert.DoesNotContain(
      info.TrimEnd().Split('\n'),
      line => line.Trim().Length == 0
    );
  }

  // Fails when a hearth the blast no longer reaches drops its banked line (mutant: the banked branch of AppendRunLines
  // removed).
  [Fact]
  public void A_hearth_without_blast_says_so() {
    var scene = MeltingWithIron();
    scene.CutBlast().RunLive(30);

    Assert.Contains(IiexLang.BfInfoBanked, scene.CoreInfo());
  }

  // Fails when the melting furnace's top reads the melt-rate factor (mutant: AppendRateInfo not overridden), or its make
  // is off the blast's carbon times the zone's product per carbon (mutant: MakePerHour without either term).
  [Fact]
  public void A_melting_furnace_reads_its_make_in_units_an_hour_on_its_top() {
    var scene = MeltingWithIron();
    var board = new System.Text.StringBuilder();
    scene.CoreInfo();
    scene.Hopper.GetBlockInfo(scene.World.Player().Player, board);

    Assert.Contains("bf-info-makerate", board.ToString());
    Assert.DoesNotContain("bf-info-meltrate", board.ToString());
    Assert.DoesNotContain("bf-info-meltrate", scene.CoreInfo());

    var core = (BlockEntityShaftFurnace)scene.Core;
    // Whole fuel units come off in steps, so the window is long and the band 15%.
    ReflectionHelpers.SetField(
      core,
      "<BlastMeanLps>k__BackingField",
      core.BlastFlowLps
    );
    float perHour = core.MakePerHour;
    Assert.True(perHour > 0f, "the scene should be burning laid burden");

    object handle = ReflectionHelpers.Invoke(core, "CollectCharge")!;
    float blownPerHour = (float)
      ReflectionHelpers.Invoke(core, "RacewayCarbonWanted", handle, GameHour)!;
    float carbonBefore = core.ShaftCarbonUnits;
    int ironBefore = core.Pool.LiquidIronUnits;
    scene.RunLive(1200);
    float burned = carbonBefore - core.ShaftCarbonUnits;

    float expected = burned / blownPerHour * perHour;
    Assert.True(
      expected > 100f,
      $"the window should make iron, not {expected}"
    );
    Assert.InRange(
      core.Pool.LiquidIronUnits - ironBefore,
      expected * 0.85f,
      expected * 1.15f
    );
  }

  // Fails when the make reads the air of the last tick alone (mutant: MakePerHour reads BlastFlowLps), which swings it with
  // a blower that alternates between two rates every two ticks.
  [Fact]
  public void Air_alternating_between_two_rates_reads_one_steady_make() {
    const long start = 1_000_000;
    var scene = ColdBlastFurnaceScenes
      .Complete()
      .JoinTuyereMains()
      .PressuriseBlast(blowerLps: 300f);
    ReflectionHelpers.SetField(scene.Core, "<IronMade>k__BackingField", true);
    Assert.True(
      scene.RunUntil(s => s.State == FurnaceState.Melting, 900) > 0,
      "the furnace should have reached Melting"
    );
    ReflectionHelpers.SetField(
      scene.Core,
      "<BlastMeanLps>k__BackingField",
      200f
    );
    var core = (BlockEntityShaftFurnace)scene.Core;

    var makes = new List<float>();
    for (int i = 0; i < 40; i++) {
      long t = start + 1000L * i;
      scene.StrokeAt(t + 300, i % 4 < 2 ? 100f : 300f).TickAt(t + 800);
      if (i >= 4)
        makes.Add(core.MakePerHour);
    }

    Assert.True(makes.Min() > 0f, "the furnace should make iron");
    Assert.True(
      makes.Max() - makes.Min() <= 0.1f * makes.Average(),
      $"the make swung from {makes.Min()} to {makes.Max()}"
    );
  }

  // Fails when a hung hearth still claims the make of the columns it cannot melt (mutant: IsHungAt skipped in MakePerHour).
  [Fact]
  public void A_hearth_with_every_column_hung_makes_nothing() {
    var scene = ColdBlastFurnaceScenes.Complete(charge: -1);
    foreach (var key in scene.ColumnKeys)
      scene.LayCourseInto(
        key.X,
        key.Z,
        2,
        14,
        rounds: 8,
        burdenTemp: 900f,
        crucible: false
      );
    scene.PressuriseBlast().RunLive(2);

    Assert.Equal(0f, ((BlockEntityShaftFurnace)scene.Core).MakePerHour);
  }

  // Fails when the blast flow stays off the tree (mutant: the Persist on BlastFlowLps dropped), which leaves the make
  // line of the client's block info at 0.
  [Fact]
  public void The_client_reads_the_make_the_server_states() {
    var scene = MeltingWithIron();
    var core = (BlockEntityShaftFurnace)scene.Core;
    float server = core.MakePerHour;
    Assert.True(server > 0f, "the server should make iron");

    var twin = (BlockEntityShaftFurnace)
      ClientTwin.Stand(scene.World, core)[0].Twin;

    Assert.Equal(core.BlastFlowLps, twin.BlastFlowLps);
    Assert.Equal(core.BlastMeanLps, twin.BlastMeanLps);
    Assert.Equal(server, twin.MakePerHour, 1);
  }

  // A melting furnace cut off from its blast with its hearth at 1780 C and one tick read, so the bank curve stands anchored.
  private static ColdBlastFurnaceRig Banked() {
    var scene = ColdBlastFurnaceScenes.StandardBurden();
    Assert.True(
      scene.RunUntil(s => s.State == FurnaceState.Melting, 900) > 0,
      "the furnace should have reached Melting"
    );
    scene.RunLive(60);
    scene.CutBlast();
    scene.RunLive(2);
    ReflectionHelpers.SetProperty(scene.Core, "_internalTemp", 1780f);
    ReflectionHelpers.Invoke(scene.Core, "OnProductionTick", 1f);
    return scene;
  }

  // Fails when the out time leaves the curve (mutant: BankOutHoursFrom as (from - BankOutTemp) / 150) or goes unstated
  // (mutant: all within the hour), the rate drops the leak's lift, or it names starved air (mutant: no AppendAirInfo).
  [Fact]
  public void A_banked_hearth_names_its_cooling_rate_and_the_hours_the_curve_takes_to_put_it_out() {
    var scene = Banked();
    var core = (BlockEntityShaftFurnace)scene.Core;
    float temp = scene.Temp;

    float outHours = core.BankedOutHours;

    Assert.True(core.EmbersBanked);
    Assert.Equal(
      ColdBlastFurnaceScenarioTests.BankClosedForm(outHours),
      IiexValues.BankOutTemp,
      1f
    );
    Assert.Equal(
      (temp - 20f - IiexValues.BankLeakLiftC) / IiexValues.ShaftBankTauHours,
      core.BankedCoolingRatePerHour,
      0.01f
    );
    string info = scene.CoreInfo();
    Assert.True(outHours > 1f);
    Assert.Contains("bf-info-banked", info);
    Assert.DoesNotContain(IiexLang.BfInfoBankedHour, info);
    Assert.DoesNotContain("bf-info-airstarved", info);
  }

  // Fails when a hearth about to cool under the out temperature states that time, though its hour without air can run
  // longer (mutant: the within-the-hour arm taken only at 0 hours).
  [Fact]
  public void A_banked_hearth_under_an_hour_from_cold_reads_out_within_the_hour() {
    var scene = Banked();
    var core = (BlockEntityShaftFurnace)scene.Core;
    ReflectionHelpers.SetProperty(
      scene.Core,
      "_internalTemp",
      IiexValues.BankOutTemp + 1f
    );

    Assert.InRange(core.BankedOutHours, 0.001f, 0.999f);
    Assert.Contains(IiexLang.BfInfoBankedHour, scene.CoreInfo());
  }

  // Fails when the client cannot read the bank (mutant: the bank's lift left out of the tree), so its out time differs from the server's.
  [Fact]
  public void The_client_reads_the_banked_out_time_the_server_states() {
    var scene = Banked();
    var core = (BlockEntityShaftFurnace)scene.Core;

    var twin = (BlockEntityShaftFurnace)
      ClientTwin.Stand(scene.World, core)[0].Twin;

    Assert.True(core.BankedOutHours > 0f);
    Assert.Equal(core.BankedOutHours, twin.BankedOutHours, 1);
    Assert.Equal(
      core.BankedCoolingRatePerHour,
      twin.BankedCoolingRatePerHour,
      2
    );
  }

  // Fails when a weak blast reads banked (mutant: EmbersBanked true while a blast arrives), which hides the starved air.
  [Fact]
  public void A_lit_hearth_with_a_weak_blast_still_reads_starved_not_banked() {
    var scene = Banked();
    ReflectionHelpers.SetField(scene.Core, "<BlastFlowLps>k__BackingField", 5f);
    ReflectionHelpers.SetField(scene.Core, "_airStarved", true);

    string info = scene.CoreInfo();

    Assert.Contains("bf-info-airstarved", info);
    Assert.DoesNotContain("bf-info-banked", info);
  }

  // Fails when an out hearth names the rate it cools at again (mutant: the rate line back after the temperature), or
  // loses its cooling temperature.
  [Fact]
  public void An_out_hearth_reads_its_cooling_temperature_and_no_rate() {
    var scene = Banked();
    var core = (BlockEntityShaftFurnace)scene.Core;
    for (int i = 0; i < 36 * 60 && scene.State != FurnaceState.Idle; i++)
      ReflectionHelpers.Invoke(core, "OnProductionTick", 60f);
    Assert.Equal(FurnaceState.Idle, scene.State);

    string info = scene.CoreInfo();

    Assert.Contains("bf-info-cooling", info);
    Assert.DoesNotContain("bf-info-banked", info);
    Assert.DoesNotContain("bf-info-heat", info);
  }

  // Fails when the hover of a breached lit furnace loses its state and temperature (mutant: the early return after the
  // incomplete line), or an out one loses its cooling line.
  [Fact]
  public void A_breached_furnace_keeps_its_state_and_temperature_in_the_hover() {
    var scene = Banked();
    scene.Breach().RunLive(scene.Core.CompletionTickMs / 1000);
    Assert.False(scene.Core.StructureComplete);
    Assert.NotEqual(FurnaceState.Idle, scene.State);

    string lit = scene.CoreInfo();

    Assert.Contains("bf-info-incomplete", lit);
    Assert.Contains("bf-info-state", lit);
    Assert.Contains("bf-info-temp", lit);

    ReflectionHelpers.SetField(scene.Core, "_state", FurnaceState.Idle);
    string cooling = scene.CoreInfo();

    Assert.Contains("bf-info-incomplete", cooling);
    Assert.Contains("bf-info-cooling", cooling);
    Assert.DoesNotContain("bf-info-state", cooling);

    ReflectionHelpers.SetProperty(scene.Core, "_internalTemp", 20f);
    ReflectionHelpers.SetProperty(scene.Core, "_ambientTemp", 20f);
    string cold = scene.CoreInfo();

    Assert.Contains("bf-info-incomplete", cold);
    Assert.DoesNotContain("bf-info-cooling", cold);
    Assert.DoesNotContain("bf-info-temp", cold);
  }

  private static string SlagInfo(BlockEntityShaftFurnace core) =>
    FurnaceInfo.Read(core, (FurnaceTapHole)core.TapAt(core.SlagTapPos!)!);

  // Fails when the ready line shows without slag over the notch (mutant: the condition dropped), is missing over it
  // (mutant: LiquidSlagAbove read against the iron notch band), or the slag line carries a capacity again (en lang).
  [Fact]
  public void Slag_standing_over_the_notch_reads_ready_and_under_it_does_not() {
    var scene = MeltingWithIron();
    var core = (BlockEntityShaftFurnace)scene.Core;
    int cells = core.PoolCells.Count;
    core.Pool.AddLiquid(PoolMaterial.Slag, 3 * cells * 640, 1500f);

    Assert.Contains("bf-info-moltenslag", SlagInfo(core));
    Assert.DoesNotContain("bf-info-slagready", SlagInfo(core));

    core.Pool.AddLiquid(PoolMaterial.Slag, 12 * cells * 640, 1500f);

    Assert.Contains("bf-info-slagready", SlagInfo(core));
  }

  // Fails when a language's pool lines differ in form (mutant: the capacity placeholder back on the slag line in one file).
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void The_iron_slag_and_cast_iron_lines_share_one_form(string language) {
    JObject lang = JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "lang", language + ".json")
      )
    );

    foreach (string key in new[] { "bf-info-moltenslag" }) {
      string line = (string)lang[key]!;
      Assert.Contains("{0:F0}", line);
      Assert.DoesNotContain("{1", line);
    }

    string hearth = (string)lang["bf-info-hearth"]!;
    Assert.Contains("{0:F0}", hearth);
    Assert.Contains("{1:F0}", hearth);
    Assert.DoesNotContain("{2", hearth);
  }
}
