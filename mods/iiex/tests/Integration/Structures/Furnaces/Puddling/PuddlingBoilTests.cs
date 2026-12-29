using System;
using System.Linq;
using System.Text;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.PuddlingBoil;

namespace IronIndustryExpanded.Tests;

/// <summary>The puddling bath's melt, boil, stir and waste as modeled rates, with the figures of the plan's boil model.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class PuddlingBoilTests {
  #region Harness

  private static PuddlingHearth FormedBed(int pigs = 4) {
    PuddlingHearth bed = PuddlingBed.Bare();
    Assert.True(bed.TryFettle());
    for (int n = 0; n < pigs; n++)
      Assert.True(bed.TryChargePig(n % PuddlingHearthLayout.Rows));
    Assert.True(bed.MeltDown(1f));
    return bed;
  }

  private static PuddlingHearth ChargedBed() {
    PuddlingHearth bed = PuddlingBed.Bare();
    Assert.True(bed.TryFettle());
    for (int n = 0; n < PuddlingHearthLayout.PigCapacity; n++)
      Assert.True(bed.TryChargePig(n % PuddlingHearthLayout.Rows));
    return bed;
  }

  private static double MeltSteps(float heat) => MeltSteps(ChargedBed(), heat);

  private static double MeltSteps(PuddlingHearth bed, float heat) {
    int steps = 0;
    while (!bed.HasBath && steps < 1000) {
      bed.Work(Step, heat);
      steps++;
    }
    return steps * (double)Step;
  }

  private static void WithConfig(Action<IiexConfig> edit, Action body) {
    var saved = new IiexConfig {
      PuddlingPace = IiexValues.PuddlingPace,
      PuddlingStirHoldHours = IiexValues.PuddlingStirHoldHours,
      PuddlingBoilHours = IiexValues.PuddlingBoilHours,
      PuddlingBoilHoursUnworked = IiexValues.PuddlingBoilHoursUnworked,
      PuddlingBoilWastePerHour = IiexValues.PuddlingBoilWastePerHour,
      PuddlingNatureWastePerHour = IiexValues.PuddlingNatureWastePerHour,
    };
    IiexValues.Edit(edit);
    try {
      body();
    } finally {
      IiexValues.Edit(c => {
        c.PuddlingPace = saved.PuddlingPace;
        c.PuddlingStirHoldHours = saved.PuddlingStirHoldHours;
        c.PuddlingBoilHours = saved.PuddlingBoilHours;
        c.PuddlingBoilHoursUnworked = saved.PuddlingBoilHoursUnworked;
        c.PuddlingBoilWastePerHour = saved.PuddlingBoilWastePerHour;
        c.PuddlingNatureWastePerHour = saved.PuddlingNatureWastePerHour;
      });
    }
  }

  #endregion

  #region The melt

  // Fails when the melt key is read as 1.0, or the heat factor is left out of the melt: 0.198 h at 1470.8 C reads 0.25 h.
  [Fact]
  public void Melt_takes_a_quarter_hour_at_the_working_heat() {
    Assert.Equal(0.25, MeltSteps(1f), 1.01 * Step);
    Assert.Equal(0.25 / WorkingHeat, MeltSteps(WorkingHeat), 1.01 * Step);
    Assert.Equal(0.198, MeltSteps(WorkingHeat), 0.01);
  }

  // Fails when the heat factor is left out of the melt: the heat runs 102.0 s in place of 95.7 s.
  [Fact]
  public void A_worked_heat_of_four_pigs_runs_ninety_six_seconds() {
    PuddlingHearth bed = ChargedBed();

    double meltSec = MeltSteps(bed, WorkingHeat) * 120;
    Result r = Run(bed, Every(7), shutAtNature: true);

    Assert.Equal(6, r.Balls);
    Assert.Equal(95.7, meltSec + r.NatureSec + 5 * 3, 2.0);
  }

  #endregion

  #region The boil

  // Fails when a stroke leaves stirAge as it was: the bath settles and burns, 5 balls.
  [Fact]
  public void Worked_boil_gives_six_balls() {
    PuddlingHearth bed = FormedBed();

    Result r = Run(bed, Every(7), shutAtNature: true);

    Assert.Equal(0.474, r.NatureSec / 120, 0.01);
    Assert.Equal(6, r.Balls);
    Assert.Equal(0, r.Lost);
    Assert.Equal(75, r.CinderUnits);
  }

  // Fails when PuddlingBoilHoursUnworked is read as PuddlingBoilHours: the bath left alone boils as fast as one worked.
  [Fact]
  public void Stirring_speeds_the_boil() {
    PuddlingHearth bed = FormedBed();

    Result r = Run(bed, Array.Empty<double>());

    Assert.Equal(0.61, r.NatureSec / 120, 0.02);
  }

  // Fails when the hold is 0.07 h: a stroke every 9 s lets the bath settle and burn.
  [Fact]
  public void Stroke_inside_the_hold_loses_nothing() {
    PuddlingHearth bed = FormedBed();

    Result r = Run(bed, Every(9), shutAtNature: true);

    Assert.Equal(0, r.Lost);
    Assert.Equal(6, r.Balls);
  }

  // Fails when stirAge begins at the hold as the bath forms: a first stroke 9 s later finds it burning.
  [Fact]
  public void Bath_forms_worked() {
    PuddlingHearth bed = FormedBed();

    Assert.Equal(0f, bed.StirAge);
    Result r = Run(bed, Every(7, startSec: 9), shutAtNature: true);

    Assert.Equal(0, r.Lost);
  }

  // Fails when PuddlingBoilWastePerHour is 2.0 (19.6 u lost), or when u steps to 1 at the hold in place of the settle ramp (33 u).
  [Fact]
  public void One_lapse_costs_about_25_units() {
    PuddlingHearth bed = FormedBed();
    var strokes = Every(7).Where(s => Math.Abs(s - 21) > 1e-6);

    Result r = Run(bed, strokes);

    Assert.InRange(r.Lost, 22, 27);
    Assert.Equal(5, r.Balls);
    Assert.Equal(125, r.CinderUnits);
    Assert.Equal(1, r.CinderUnits / PuddlingHearthLayout.HeatCinderUnits);
  }

  // Fails when the nature rate is set to 0: the unworked bath never comes to nature within 2 h.
  [Fact]
  public void Boil_left_alone_comes_to_nature_with_one_ball() {
    PuddlingHearth bed = FormedBed();

    Result r = Run(bed, Array.Empty<double>());

    Assert.InRange(r.Lost, 235, 250);
    Assert.Equal(1, r.Balls);
    Assert.Equal(325, r.CinderUnits);
    Assert.Equal(4, r.CinderUnits / PuddlingHearthLayout.HeatCinderUnits);
  }

  // Fails when the nature waste reads the boil's rate (about 100 u lost, 4 balls), or when a gathering stroke restarts the
  // stir again (15 u lost).
  [Fact]
  public void Slow_gatherer_loses_a_ball() {
    PuddlingHearth bed = FormedBed();

    Result r = Run(bed, Every(6), gatherEverySec: 15);

    Assert.InRange(r.Lost, 34, 42);
    Assert.Equal(5, r.Balls);
  }

  // Fails when the iron the waste burns counts the balls on the bed: they burn while they wait.
  [Fact]
  public void Gathered_balls_do_not_waste() {
    PuddlingHearth bed = FormedBed();

    Result r = Run(bed, Every(7), gatherEverySec: 0);
    for (int i = 0; i < 120; i++)
      bed.Work(Step, WorkingHeat);

    Assert.Equal(6, r.Balls);
    Assert.Equal(0f, bed.LostUnits);
    for (int n = 0; n < 6; n++)
      Assert.True(bed.TryDrawBall());
    Assert.Equal(75, bed.CinderUnits);
  }

  // Fails when u is sampled at the step's start: a step across the hold's end reads 0 in place of 0.0625.
  [Fact]
  public void Unworked_share_is_the_exact_mean_over_the_step() {
    float mean = PuddlingHearth.MeanUnworked(0.075f, 0.01f, 0.08f, 0.02f);

    Assert.Equal(0.0625f, mean, 4);
    Assert.Equal(0f, PuddlingHearth.MeanUnworked(0f, 0.01f, 0.08f, 0.02f));
    Assert.Equal(1f, PuddlingHearth.MeanUnworked(1f, 0.01f, 0.08f, 0.02f), 3);
    Assert.Equal(1f, PuddlingHearth.MeanUnworked(0.1f, 0f, 0.08f, 0.02f));
  }

  // Fails when pace is left off the stir's clock: the half-speed bath settles between strokes 14 s apart and loses iron.
  [Fact]
  public void Pace_half_doubles_every_time() {
    WithConfig(
      c => c.PuddlingPace = 0.5f,
      () => {
        PuddlingHearth bed = FormedBed();

        Result r = Run(bed, Every(14));

        Assert.Equal(0.948, r.NatureSec / 120, 0.02);
        Assert.Equal(6, r.Balls);
        Assert.Equal(0, r.Lost);
      }
    );
  }

  #endregion

  #region State

  // Fails when carbon is not persisted: a reloaded bath boils afresh.
  [Fact]
  public void Boil_survives_save_and_load() {
    PuddlingHearth bed = FormedBed();
    for (int i = 0; i < 40; i++)
      bed.Work(Step, WorkingHeat);
    var tree = new TreeAttribute();
    bed.Furnace.ToTreeAttributes(tree);

    PuddlingHearth loaded = ChargedBed();
    loaded.Furnace.FromTreeAttributes(tree, loaded.Furnace.Api.World);

    Assert.True(bed.Carbon < 1f);
    Assert.True(bed.LostUnits > 0f);
    Assert.Equal(bed.Carbon, loaded.Carbon, 5);
    Assert.Equal(bed.StirAge, loaded.StirAge, 5);
    Assert.Equal(bed.LostUnits, loaded.LostUnits, 5);
  }

  // Fails when carbon's clamp on read is dropped: 9 reads as 9 and the bath never boils.
  [Fact]
  public void Boil_state_is_clamped_on_read() {
    var tree = new TreeAttribute();
    tree.SetFloat("meltProgress", 1f);
    tree.SetInt("meltedUnits", 300);
    tree.SetFloat("carbon", 9f);
    tree.SetFloat("stirAge", -3f);
    tree.SetFloat("lostUnits", 9000f);

    PuddlingHearth loaded = ChargedBed();
    loaded.Furnace.FromTreeAttributes(tree, loaded.Furnace.Api.World);

    Assert.Equal(1f, loaded.Carbon);
    Assert.Equal(0f, loaded.StirAge);
    Assert.Equal(300f, loaded.LostUnits);
  }

  // Fails when ClearBed leaves lostUnits: the next heat starts with iron already burned.
  [Fact]
  public void Next_heat_starts_unboiled() {
    PuddlingHearth bed = FormedBed();
    Run(bed, Array.Empty<double>());
    Assert.True(bed.LostUnits > 0f);

    bed.ClearBed();

    Assert.Equal(0f, bed.LostUnits);
    Assert.Equal(1f, bed.Carbon);
    Assert.Equal(0f, bed.StirAge);
  }

  #endregion

  #region The furnace

  private static long _clock;

  /// <summary>The furnace's block info, read a cache interval after the last read.</summary>
  private static string Info(BlockEntityPuddlingFurnace furnace) {
    _clock += 10000L;
    furnace.Api.World.ElapsedMilliseconds.Returns(_clock);
    var sb = new StringBuilder();
    furnace.GetBlockInfo(null!, sb);
    return sb.ToString();
  }

  // Fails when Work is called from the tick in place of SmeltCycle: the bath boils at 1350 C.
  [Fact]
  public void Boil_waits_under_heat() {
    var (furnace, rig) = FireboxTickTests.LoadedPuddler();
    PuddlingHearth bed = FireboxTickTests.ChargedBed(rig, furnace);
    FurnaceClock.RunHours(furnace, FurnaceClock.Second);
    Assert.True(bed.MeltDown(1f));
    float carbon = bed.Carbon;

    for (int i = 0; i < 20; i++) {
      ReflectionHelpers.SetProperty(furnace, "_internalTemp", 1350f);
      FurnaceClock.Jump(furnace, 0.05);
    }

    Assert.True(furnace.Lit);
    Assert.Equal(carbon, bed.Carbon);
    Assert.Equal(0f, bed.StirAge);
    Assert.Equal(0f, bed.LostUnits);
  }

  // Fails when the falling-back line is dropped: the player gets no word before the iron burns.
  [Fact]
  public void Hud_warns_before_the_iron_burns() {
    var (furnace, rig) = FireboxTickTests.LoadedPuddler();
    PuddlingHearth bed = FireboxTickTests.ChargedBed(rig, furnace);
    FurnaceClock.RunHours(furnace, FurnaceClock.Second);
    Assert.True(bed.MeltDown(1f));
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", 1450f);

    Assert.DoesNotContain("puddling-fallingback", Info(furnace));
    Assert.DoesNotContain("puddling-settled", Info(furnace));

    for (int i = 0; i < 5; i++)
      bed.Work(Step, WorkingHeat);
    string warned = Info(furnace);
    Assert.Contains("puddling-fallingback", warned);
    Assert.DoesNotContain("puddling-settled", warned);

    for (int i = 0; i < 8; i++)
      bed.Work(Step, WorkingHeat);
    string settled = Info(furnace);
    Assert.Contains("puddling-settled", settled);
    Assert.DoesNotContain("puddling-fallingback", settled);
  }

  // Fails when the settled line stops carrying the units already burned (mutant: the count argument dropped), or
  // the board stops asking for the rabble (mutant: rabbleNow ignored) or asks for it on a freshly worked bath.
  [Fact]
  public void Settled_bath_says_what_is_lost_and_the_board_asks_for_the_rabble() {
    var (furnace, rig) = FireboxTickTests.LoadedPuddler();
    PuddlingHearth bed = FireboxTickTests.ChargedBed(rig, furnace);
    FurnaceClock.RunHours(furnace, FurnaceClock.Second);
    Assert.True(bed.MeltDown(1f));
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", 1450f);
    Assert.False(bed.NeedsRabble);

    for (int i = 0; i < 13; i++)
      bed.Work(Step, WorkingHeat);
    Assert.True(bed.NeedsRabble);
    Assert.True(bed.LostUnits >= 1f);
    TestLang.Service.ClearReceivedCalls();
    Info(furnace);
    object[] args = TestLang
      .Service.ReceivedCalls()
      .Where(c => c.GetMethodInfo().Name == nameof(ITranslationService.Get))
      .Select(c => c.GetArguments())
      .Where(a => (string?)a[0] == IiexLang.PuddlingSettled)
      .Select(a => (object[])a[1]!)
      .Single();
    Assert.Equal((int)Math.Floor(bed.LostUnits), args.Single());

    var board = new StringBuilder();
    PuddlingHeatBoard.Append(board, PuddlingHeatBoard.Step.Boil, false, true);
    Assert.Contains(IiexLang.PuddlingboardRabblenow, board.ToString());
    board.Clear();
    PuddlingHeatBoard.Append(board, PuddlingHeatBoard.Step.Boil, true, true);
    Assert.Contains(IiexLang.PuddlingboardRabblenow, board.ToString());
    board.Clear();
    PuddlingHeatBoard.Append(board, PuddlingHeatBoard.Step.Boil, false);
    Assert.DoesNotContain(IiexLang.PuddlingboardRabblenow, board.ToString());

    Assert.True(bed.TryRabble());
    Assert.False(bed.NeedsRabble);
    for (int i = 0; i < 13; i++)
      bed.Work(Step, WorkingHeat);
    Assert.True(bed.NeedsRabble);
    bed.FreezeBath();
    Assert.False(bed.NeedsRabble);
  }

  // Fails when a boil line is read from the wrong carbon band, or the waiting and frozen lines are dropped.
  [Fact]
  public void Hud_reads_the_bath_in_words() {
    var (furnace, rig) = FireboxTickTests.LoadedPuddler();
    PuddlingHearth bed = FireboxTickTests.ChargedBed(rig, furnace);
    FurnaceClock.RunHours(furnace, FurnaceClock.Second);
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", 1450f);

    bed.MeltDown(0.3f);
    Assert.Contains("puddling-softening", Info(furnace));
    bed.MeltDown(0.3f);
    Assert.Contains("puddling-runningdown", Info(furnace));
    bed.MeltDown(1f);
    Assert.Contains("puddling-boilrising", Info(furnace));

    void BoilTo(float carbon) {
      while (bed.Carbon > carbon) {
        Assert.True(bed.TryRabble());
        bed.Work(Step, WorkingHeat);
      }
    }

    BoilTo(0.6f);
    Assert.Contains("puddling-boilhigh", Info(furnace));
    BoilTo(0.2f);
    Assert.Contains("puddling-boildropping", Info(furnace));
    PuddlingBoil.ToNature(bed);
    string nature = Info(furnace);
    Assert.Contains("puddling-balls", nature);

    ReflectionHelpers.SetProperty(furnace, "_internalTemp", 1300f);
    string waiting = Info(furnace);
    Assert.Contains("puddling-heatunder", waiting);
    Assert.Contains("puddling-balls", waiting);

    bed.FreezeBath();
    Assert.Contains("puddling-frozen", Info(furnace));
  }

  #endregion
}
