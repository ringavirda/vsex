using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The status lines the puddling hearth, its firebox and its chimney top print, state by state.</summary>
public class PuddlingBlockInfoTests {
  private static long _clock;

  private static string Info(
    BlockEntityPuddlingFurnace furnace,
    bool board = false
  ) {
    _clock += 10000L;
    furnace.Api.World.ElapsedMilliseconds.Returns(_clock);
    IPlayer? looker = null;
    if (board) {
      looker = Substitute.For<IPlayer>();
      looker.CurrentBlockSelection.Returns(
        new BlockSelection {
          Position = furnace.Pos.Copy(),
          SelectionBoxId = BlockPuddlingHearth.BoardControl,
        }
      );
    }
    var sb = new StringBuilder();
    furnace.GetBlockInfo(looker!, sb);
    return sb.ToString();
  }

  private static (BlockEntityPuddlingFurnace furnace, StructureRig rig) Lit(
    float temp,
    FurnaceState state = FurnaceState.Firing
  ) {
    TestLang.Init();
    var (furnace, rig) = FireboxTickTests.LoadedPuddler();
    FurnaceClock.RunHours(furnace, FurnaceClock.Second);
    Assert.True(furnace.Lit);
    ReflectionHelpers.SetField(furnace, "_state", state);
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", temp);
    return (furnace, rig);
  }

  private static void Unbuild(BlockEntity furnace) {
    var construction = new ExRightClickConstruction {
      Stages = [new ExConstructionStage(), new ExConstructionStage()],
      CurrentCompletedStage = 0,
    };
    var rcc = new ExRightClickConstructable(furnace) { Api = furnace.Api };
    ReflectionHelpers.SetField(rcc, "rcc", construction);
    ReflectionHelpers.SetField(
      furnace,
      "Behaviors",
      new List<BlockEntityBehavior> { rcc }
    );
  }

  // Fails when a heat-balance, burden, melt-progress or transfer line, the draught or the work rate comes back on
  // the hearth, or the chamber, working-heat and state lines go missing at heat.
  [Fact]
  public void A_hearth_at_working_heat_prints_the_state_and_the_chamber() {
    var (furnace, _) = Lit(1450f, FurnaceState.Melting);

    string info = Info(furnace);

    Assert.Contains("bf-info-state", info);
    Assert.Contains("bf-info-chamber", info);
    Assert.Contains("puddling-heatok", info);
    foreach (
      string dropped in new[]
      {
        "bf-info-heatin",
        "bf-info-heatloss",
        "bf-info-nodraught",
        "bf-info-burdengrade",
        "bf-info-meltingin",
        "bf-info-transferloss",
        "bf-info-meltrate",
        "puddling-heatunder",
        "bf-info-draught",
        "puddling-workrate",
      }
    )
      Assert.DoesNotContain(dropped, info);
  }

  // Fails when the under-heat line falls back to the melt-line key or the at-heat line shows beneath working heat.
  [Fact]
  public void A_hearth_under_working_heat_says_so_in_its_own_words() {
    var (furnace, _) = Lit(900f);

    string info = Info(furnace);

    Assert.Contains("puddling-heatunder", info);
    Assert.DoesNotContain("puddling-heatok", info);
    Assert.DoesNotContain("bf-info-heatstall", info);
  }

  // Fails when the idle path prints the shaft furnace's temperature key in place of the chamber's.
  [Fact]
  public void A_warm_idle_hearth_reads_its_chamber() {
    TestLang.Init();
    var (furnace, _) = FireboxTickTests.LoadedPuddler();
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", 600f);
    ReflectionHelpers.SetProperty(furnace, "_ambientTemp", 20f);

    string info = Info(furnace);

    Assert.Contains("bf-info-chamber", info);
    Assert.DoesNotContain("bf-info-temp", info);
  }

  // Fails when a tree that lands inside the second the text is kept leaves the old charge on the hearth beside the live
  // board (mutant: FromTreeAttributes keeps _cachedInfoText).
  [Fact]
  public void A_sync_rebuilds_the_kept_text() {
    TestLang.Init();
    var (furnace, rig) = FireboxTickTests.LoadedPuddler();
    FireboxTickTests.ChargedBed(rig, furnace);
    string before = Info(furnace);
    Assert.Contains("puddlinghearth-charge", before);
    var tree = new TreeAttribute();
    furnace.ToTreeAttributes(tree);
    tree.SetFloat("meltProgress", 0.2f);

    furnace.FromTreeAttributes(tree, rig.World.World);
    var sb = new StringBuilder();
    furnace.GetBlockInfo(null!, sb);

    Assert.Contains("puddling-softening", sb.ToString());
  }

  // Fails when the charge's line or the softening pigs' drops the heat (mutant: AppendCharge without the append), or
  // the heat stays on once the bath has formed.
  [Fact]
  public void A_laid_charge_reads_its_own_heat_until_the_bath() {
    TestLang.Init();
    var (furnace, rig) = FireboxTickTests.LoadedPuddler();
    PuddlingHearth bed = FireboxTickTests.ChargedBed(rig, furnace);
    const string heat = "iiex:puddlinghearth-chargeheat";
    Assert.Contains("iiex:puddlinghearth-charge" + heat, Info(furnace));
    Assert.False(bed.MeltDown(0.2f));
    Assert.Contains("iiex:puddling-softening" + heat, Info(furnace));

    Assert.True(bed.MeltDown(1f));

    Assert.DoesNotContain("puddlinghearth-chargeheat", Info(furnace));
  }

  // Fails when a fettled bed with no metal reads a charge's heat (mutant: AppendCharge without the ChargeUnits test).
  [Fact]
  public void A_fettled_bed_with_no_metal_reads_no_charge_heat() {
    TestLang.Init();
    var (furnace, _) = FireboxTickTests.LoadedPuddler();
    Assert.True(furnace.Hearth.TryFettle());

    string info = Info(furnace);

    Assert.Contains("puddlinghearth-charge", info);
    Assert.DoesNotContain("puddlinghearth-chargeheat", info);
  }

  // Fails when the melt-down's condition is printed as a tool again, short or on the board.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void The_melt_down_says_its_condition_on_a_line_of_its_own(bool full) {
    TestLang.Init();
    var sb = new StringBuilder();

    PuddlingHeatBoard.Append(sb, PuddlingHeatBoard.Step.MeltDown, full);

    string[] lines = sb.ToString().TrimEnd().Split('\n');
    Assert.Single(
      lines,
      l =>
        l.Trim().EndsWith("puddlingboard-wait-meltdown")
        && !l.Contains("sequenceboard-tool")
        && !l.Contains("puddlingboard-next")
    );
    Assert.DoesNotContain(lines, l => l.Contains("puddlingboard-next"));
  }

  // Fails when the bath lines print only while the fire is lit: a cooling bath under an idle hearth goes unread.
  [Fact]
  public void A_bath_is_read_with_the_fire_out() {
    TestLang.Init();
    var (furnace, rig) = FireboxTickTests.LoadedPuddler();
    PuddlingHearth bed = FireboxTickTests.ChargedBed(rig, furnace);
    Assert.True(bed.MeltDown(1f));
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", 1300f);
    Assert.Equal(FurnaceState.Idle, furnace.State);

    string info = Info(furnace);

    Assert.Contains("puddling-boilrising", info);
    Assert.DoesNotContain("bf-info-state", info);
  }

  // Fails when the charge line is held back by something other than a standing bath, or shown over one.
  [Fact]
  public void The_charge_line_shows_until_a_bath_stands() {
    TestLang.Init();
    var (furnace, rig) = FireboxTickTests.LoadedPuddler();
    PuddlingHearth bed = FireboxTickTests.ChargedBed(rig, furnace);

    Assert.Contains("puddlinghearth-charge", Info(furnace));

    Assert.True(bed.MeltDown(1f));
    string bathed = Info(furnace);

    Assert.DoesNotContain("puddlinghearth-charge", bathed);
  }

  // Fails when the cinder line prints before the tap step, or not at it.
  [Fact]
  public void The_cinder_line_waits_for_the_tap_step() {
    TestLang.Init();
    var (furnace, _) = FireboxTickTests.LoadedPuddler();

    Assert.DoesNotContain("puddlingtap-cinder", Info(furnace));

    PuddlingTapTests.WorkedOut(furnace.Hearth);
    string cinder = Info(furnace);
    Assert.Contains("puddlingtap-cinder", cinder);
    Assert.DoesNotContain("puddlingtap-noladle", cinder);
    Assert.DoesNotContain("puddlinghearth-tapstate", cinder);
  }

  // Fails when a hearth state prints more than six lines.
  [Theory]
  [InlineData(900f)]
  [InlineData(1450f)]
  public void A_lit_hearth_prints_within_six_lines(float temp) {
    var (furnace, rig) = Lit(temp, FurnaceState.Melting);
    PuddlingHearth bed = FireboxTickTests.ChargedBed(rig, furnace);
    Assert.True(Lines(Info(furnace)) <= 6);

    Assert.True(bed.MeltDown(1f));
    Assert.True(Lines(Info(furnace)) <= 6);
  }

  // Fails when the tap step prints more than six lines.
  [Fact]
  public void A_worked_out_hearth_prints_within_six_lines() {
    var (furnace, _) = Lit(1450f, FurnaceState.Melting);
    PuddlingTapTests.WorkedOut(furnace.Hearth);

    Assert.True(Lines(Info(furnace)) <= 6);
  }

  private static int Lines(string info) =>
    info.Split('\n', System.StringSplitOptions.RemoveEmptyEntries).Length;

  // Fails when the firebox part stops printing the work rate while the charge melts, or the chimney top the draught.
  [Fact]
  public void The_firebox_and_chimney_top_carry_the_work_rate_and_the_draught() {
    var (furnace, _) = Lit(900f, FurnaceState.Melting);
    var damper = new BlockEntityPuddlingTop();
    ReflectionHelpers.SetProperty(damper, "IsOpen", true);
    ReflectionHelpers.SetField(furnace, "<Cap>k__BackingField", damper);

    var fire = new StringBuilder();
    furnace.AppendFireInfo(fire);
    Assert.Contains("puddling-workrate", fire.ToString());

    var top = new StringBuilder();
    furnace.AppendDraughtInfo(top);
    Assert.Contains("bf-info-draught", top.ToString());
  }

  // Fails when the unbuilt hearth prints its charge, tap, ladle or casing lines under the stage lines, or drops
  // the construction lines.
  [Fact]
  public void An_unbuilt_hearth_prints_only_the_stage_lines() {
    TestLang.Init();
    var (furnace, rig) = FireboxTickTests.LoadedPuddler();
    FireboxTickTests.ChargedBed(rig, furnace);
    string built = Info(furnace);
    Assert.Contains("puddlinghearth-charge", built);
    Unbuild(furnace);

    string info = Info(furnace);

    Assert.Contains("construction-info-unfinished", info);
    foreach (
      string key in new[]
      {
        "puddlinghearth-charge",
        "puddlingtap-cinder",
        "puddlingtap-noladle",
        "puddling-casingunfinished",
        "puddling-boil",
        "puddling-balls",
      }
    )
      Assert.DoesNotContain(key, info);
  }

  // Fails when the firebox names its fuel on a second line in any state (mutant: AppendFireInfo prints the fuel again
  // under working heat), or on none.
  [Theory]
  [InlineData(900f, false)]
  [InlineData(900f, true)]
  [InlineData(1450f, false)]
  [InlineData(1450f, true)]
  public void The_firebox_names_its_fuel_on_one_line(float temp, bool melting) {
    var (furnace, _) = Lit(
      temp,
      melting ? FurnaceState.Melting : FurnaceState.Firing
    );
    var damper = new BlockEntityPuddlingTop();
    ReflectionHelpers.SetProperty(damper, "IsOpen", true);
    ReflectionHelpers.SetField(furnace, "<Cap>k__BackingField", damper);

    string[] fuel =
    [
      .. Info(furnace.FirePart!)
        .Split('\n')
        .Where(l => l.Contains("fuel") && !l.Contains("hours")),
    ];

    Assert.Contains("iiex:firebox-fuel", Assert.Single(fuel));
  }

  // Fails when the damper prints its state while its stages are unbuilt, or stops printing it once built.
  [Fact]
  public void A_chimney_top_prints_its_damper_only_when_built() {
    TestLang.Init();
    var world = new TestWorld();
    var damper = new BlockEntityPuddlingTop {
      Pos = new BlockPos(0, 16, 0),
      Block = TestBlocks.Configure(new Block(), "iiex:puddlingtop", 9000),
    };
    world.Attach(damper);
    ReflectionHelpers.SetProperty(damper, "IsOpen", true);

    var built = new StringBuilder();
    damper.GetBlockInfo(null!, built);
    Assert.Contains("chimneycap-state", built.ToString());

    Unbuild(damper);
    var unbuilt = new StringBuilder();
    damper.GetBlockInfo(null!, unbuilt);
    Assert.DoesNotContain("chimneycap-state", unbuilt.ToString());
  }

  private static void AssertBoardAt(string info, string step, string? tool) {
    string[] lines = info.Split('\n');
    string marked = Assert.Single(
      lines,
      l => l.Contains("sequenceboard-current")
    );
    Assert.Contains("puddlingboard-" + step, marked);
    Assert.Equal(tool != null, marked.Contains("sequenceboard-tool"));
    if (tool != null)
      Assert.Contains("puddlingboard-tool-" + tool, marked);
    Assert.Equal(
      step == "rakeout" ? 11 : 10,
      lines.Count(l =>
        l.Contains("puddlingboard-")
        && !l.Contains("-title")
        && !l.Contains("-wait-")
      )
    );
  }

  // Fails when a bare bed does not read the fettle step, with the fettle tool named on it alone.
  [Fact]
  public void The_board_marks_fettling_for_a_bare_bed() {
    TestLang.Init();
    var (furnace, _) = FireboxTickTests.LoadedPuddler();

    AssertBoardAt(Info(furnace, board: true), "fettle", "fettle");
  }

  // Fails when a fettled bed short of a full charge does not read the charge step.
  [Fact]
  public void The_board_marks_charging_for_a_fettled_bed_short_of_pigs() {
    TestLang.Init();
    var (furnace, _) = FireboxTickTests.LoadedPuddler();
    Assert.True(furnace.Hearth.TryFettle());
    Assert.True(furnace.Hearth.TryChargePig(0));

    AssertBoardAt(Info(furnace, board: true), "charge", "charge");
  }

  // Fails when a fully charged bed under an unlit fire does not read the light step.
  [Fact]
  public void The_board_marks_lighting_for_a_charged_bed_under_a_cold_fire() {
    TestLang.Init();
    var (furnace, rig) = FireboxTickTests.LoadedPuddler();
    FireboxTickTests.ChargedBed(rig, furnace);
    FireboxTickTests.PutFlag(furnace, false);

    AssertBoardAt(Info(furnace, board: true), "light", "light");
  }

  // Fails when a charged bed under a lit fire reads any step but the melt down.
  [Fact]
  public void The_board_marks_the_melt_down_for_a_charged_bed_under_a_lit_fire() {
    var (furnace, rig) = Lit(1450f, FurnaceState.Melting);
    FireboxTickTests.ChargedBed(rig, furnace);

    AssertBoardAt(Info(furnace, board: true), "meltdown", null);
  }

  // Fails when a half-melted charge reads a step before the melt down once the fire has gone out.
  [Fact]
  public void The_board_keeps_the_melt_down_for_a_half_melted_charge_with_the_fire_out() {
    TestLang.Init();
    var (furnace, rig) = FireboxTickTests.LoadedPuddler();
    PuddlingHearth bed = FireboxTickTests.ChargedBed(rig, furnace);
    Assert.False(bed.MeltDown(0.5f));
    FireboxTickTests.PutFlag(furnace, false);

    AssertBoardAt(Info(furnace, board: true), "meltdown", null);
  }

  // Fails when a bath whose carbon is above the boil's drop reads any step but the boil.
  [Fact]
  public void The_board_marks_the_boil_for_a_fresh_bath() {
    TestLang.Init();
    var (furnace, rig) = FireboxTickTests.LoadedPuddler();
    Assert.True(FireboxTickTests.ChargedBed(rig, furnace).MeltDown(1f));

    AssertBoardAt(Info(furnace, board: true), "boil", "rabble");
  }

  // Fails when a bath boiled down below the drop but not to nature reads any step but coming to nature.
  [Fact]
  public void The_board_marks_coming_to_nature_for_a_bath_boiled_low() {
    TestLang.Init();
    var (furnace, rig) = FireboxTickTests.LoadedPuddler();
    PuddlingHearth bed = FireboxTickTests.ChargedBed(rig, furnace);
    Assert.True(bed.MeltDown(1f));
    ReflectionHelpers.SetField(
      bed,
      "_carbon",
      PuddlingHearthLayout.BoilDroppingCarbon / 2f
    );

    AssertBoardAt(Info(furnace, board: true), "nature", "rabble");
  }

  // Fails when a bath at nature with iron left to gather reads any step but the rabble.
  [Fact]
  public void The_board_marks_rabbling_for_a_bath_at_nature_with_iron_in_it() {
    TestLang.Init();
    var (furnace, rig) = FireboxTickTests.LoadedPuddler();
    PuddlingHearth bed = FireboxTickTests.ChargedBed(rig, furnace);
    Assert.True(bed.MeltDown(1f));
    PuddlingBoil.ToNature(bed);
    Assert.True(bed.BallsRemaining > 0);
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", 1450f);
    ReflectionHelpers.SetField(
      furnace,
      "<Cap>k__BackingField",
      new BlockEntityPuddlingTop()
    );

    AssertBoardAt(Info(furnace, board: true), "rabble", "rabble");
  }

  // Fails when a bath with every ball gathered and one still on the bed reads any step but the draw.
  [Fact]
  public void The_board_marks_drawing_for_a_gathered_ball_on_the_bed() {
    TestLang.Init();
    var (furnace, rig) = FireboxTickTests.LoadedPuddler();
    PuddlingHearth bed = FireboxTickTests.ChargedBed(rig, furnace);
    Assert.True(bed.MeltDown(1f));
    PuddlingBoil.ToNature(bed);
    while (bed.BallsRemaining > 0)
      Assert.True(bed.TryRabble());
    Assert.True(bed.BallsOnBed > 0);

    AssertBoardAt(Info(furnace, board: true), "draw", "draw");
  }

  // Fails when a worked-out bath with its balls drawn reads any step but the tap.
  [Fact]
  public void The_board_marks_the_tap_for_a_worked_out_bath() {
    TestLang.Init();
    var (furnace, _) = FireboxTickTests.LoadedPuddler();
    PuddlingTapTests.WorkedOut(furnace.Hearth);

    AssertBoardAt(Info(furnace, board: true), "tap", "tap");
  }

  // Fails when a frozen bath reads any step but the break-out, or the break-out line shows under any other step.
  [Fact]
  public void The_board_marks_the_rake_out_for_a_frozen_bath_and_shows_it_for_no_other() {
    TestLang.Init();
    var (furnace, rig) = FireboxTickTests.LoadedPuddler();
    PuddlingHearth bed = FireboxTickTests.ChargedBed(rig, furnace);
    Assert.True(bed.MeltDown(1f));
    Assert.DoesNotContain("puddlingboard-rakeout", Info(furnace, board: true));
    bed.FreezeBath();

    AssertBoardAt(Info(furnace, board: true), "rakeout", "rakeout");
  }

  // Fails when a box other than the board prints the whole sequence, a step with no tool line, or a marked step
  // other than the one the bed stands at.
  [Fact]
  public void Any_other_box_prints_the_current_step_and_its_tool_only() {
    TestLang.Init();
    var (furnace, rig) = FireboxTickTests.LoadedPuddler();
    Assert.True(FireboxTickTests.ChargedBed(rig, furnace).MeltDown(1f));

    string[] lines = Info(furnace).Split('\n');

    string step = Assert.Single(lines, l => l.Contains("puddlingboard-boil"));
    Assert.Contains("sequenceboard-current", step);
    Assert.Single(lines, l => l.Contains("puddlingboard-next"));
    Assert.DoesNotContain(lines, l => l.Contains("puddlingboard-title"));
    Assert.Single(lines, l => l.Contains("sequenceboard-current"));
    Assert.DoesNotContain(lines, l => l.Contains("sequenceboard-step"));
  }

  private static (
    BlockEntityPuddlingFirebox part,
    BlockEntityPuddlingFurnace furnace
  ) Firebox() {
    TestLang.Init();
    var (furnace, _) = FireboxTickTests.LoadedPuddler();
    BlockEntityPuddlingFirebox part = furnace
      .FireboxCells.Select(c =>
        BlockEntityStructureFiller.PrincipalEntityAt<BlockEntityPuddlingFirebox>(
          furnace.Api.World,
          c
        )
      )
      .OfType<BlockEntityPuddlingFirebox>()
      .First();
    return (part, furnace);
  }

  private static string Info(BlockEntityPuddlingFirebox part) {
    var sb = new StringBuilder();
    part.GetBlockInfo(null!, sb);
    return sb.ToString();
  }

  // Fails when a lit furnace's firebox stops saying the fire burns, or a laid fire in an idle one stops saying
  // unlit.
  [Fact]
  public void The_firebox_says_whether_its_fire_burns_or_is_laid() {
    var (part, furnace) = Firebox();

    string laid = Info(part);
    Assert.Contains("firebox-fuel", laid);
    Assert.Contains("firebox-fire-unlit", laid);
    Assert.DoesNotContain("firebox-fire-burning", laid);

    FurnaceClock.RunHours(furnace, FurnaceClock.Second);
    Assert.True(furnace.Lit);

    string burning = Info(part);
    Assert.Contains("firebox-fire-burning", burning);
    Assert.DoesNotContain("firebox-fire-unlit", burning);
  }
}
