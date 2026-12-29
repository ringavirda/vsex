using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>The damper in the puddling heat, on the standing furnace's own ticks: shut it stops the boil, the waste and
/// the stir, and leaves a window to gather in.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class PuddlingDamperHeatTests(ITestOutputHelper output) {
  #region Harness

  private const float Settled = 1470.8f;

  /// <summary>A lit furnace at the settled heat with its chimney top standing open, its bed charged.</summary>
  private static (
    BlockEntityPuddlingFurnace Furnace,
    BlockEntityPuddlingTop Damper,
    StructureRig Rig
  ) Standing() {
    TestLang.Init();
    var (furnace, rig) = FireboxTickTests.LoadedPuddler();
    BlockPos cell = rig.Cell(3, 12, -1);
    var damper = new BlockEntityPuddlingTop { Pos = cell.Copy() };
    rig.Occupy(
      cell,
      TestBlocks.Configure(
        new BlockPuddlingTop(),
        "iiex:furnace-puddlingtop-n",
        950,
        ("type", "puddlingtop"),
        ("side", "north")
      ),
      damper
    );
    damper.Toggle();
    FireboxTickTests.ChargedBed(rig, furnace);
    Assert.Same(damper, furnace.Damper);
    Heat(furnace, Settled);
    Seconds(furnace, 1);
    Assert.True(furnace.Lit);
    return (furnace, damper, rig);
  }

  private static (
    BlockEntityPuddlingFurnace Furnace,
    BlockEntityPuddlingTop Damper,
    StructureRig Rig
  ) Bathed() {
    var standing = Standing();
    Assert.True(standing.Furnace.Hearth.MeltDown(1f));
    Heat(standing.Furnace, Settled);
    return standing;
  }

  private static void Heat(BlockEntityPuddlingFurnace furnace, float c) =>
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", c);

  private static void Seconds(BlockEntityPuddlingFurnace furnace, int n) =>
    FurnaceClock.RunHours(furnace, n * FurnaceClock.Second);

  private static (float Carbon, float Stir, float Lost) Read(
    PuddlingHearth bed
  ) => (bed.Carbon, bed.StirAge, bed.LostUnits);

  /// <summary>Works the bath every 9 s to nature and returns the strokes it took.</summary>
  private static int BoilOut(BlockEntityPuddlingFurnace furnace) {
    int strokes = 0;
    for (int sec = 1; sec < 200 && !furnace.Hearth.AtNature; sec++) {
      Seconds(furnace, 1);
      if (sec % 9 != 0 || furnace.Hearth.AtNature)
        continue;
      Assert.True(furnace.Hearth.TryRabble());
      strokes++;
    }
    Assert.True(furnace.Hearth.AtNature);
    return strokes;
  }

  /// <summary>Gathers a ball every 3 s until none is left or the chamber refuses; the balls on the bed.</summary>
  private static int GatherAll(BlockEntityPuddlingFurnace furnace) {
    while (furnace.Hearth.BallsRemaining > 0 && furnace.GatherRefusal() is null) {
      Assert.True(furnace.Hearth.TryRabble());
      Seconds(furnace, 3);
    }
    return furnace.Hearth.BallsOnBed;
  }

  private static long _clock;

  private static string Info(
    BlockEntityPuddlingFurnace furnace,
    bool board = false
  ) {
    _clock += 10000L;
    furnace.Api.World.ElapsedMilliseconds.Returns(_clock);
    var looker = Substitute.For<IPlayer>();
    looker.CurrentBlockSelection.Returns(
      new BlockSelection {
        Position = furnace.Pos.Copy(),
        SelectionBoxId = board ? BlockPuddlingHearth.BoardControl : null,
      }
    );
    var sb = new StringBuilder();
    furnace.GetBlockInfo(looker, sb);
    return sb.ToString();
  }

  private static int Lines(string info) =>
    info.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;

  #endregion

  #region The bath under the damper

  // Fails when the bath goes on under a shut damper (mutant: the DamperShut return dropped from PuddlingHearth.Work).
  [Fact]
  public void A_shut_damper_stands_the_boil_and_an_open_one_takes_it_up_again() {
    var (furnace, damper, _) = Bathed();
    PuddlingHearth bed = furnace.Hearth;
    Seconds(furnace, 14);
    var before = Read(bed);
    Assert.True(before.Carbon < 1f && before.Stir > 0f && before.Lost > 0f);

    damper.Toggle();
    for (int i = 0; i < 30; i++) {
      Heat(furnace, Settled);
      Seconds(furnace, 1);
    }
    Assert.Equal(before, Read(bed));

    damper.Toggle();
    Heat(furnace, Settled);
    Seconds(furnace, 2);
    var after = Read(bed);
    Assert.True(after.Carbon < before.Carbon);
    Assert.InRange(after.Stir, before.Stir + 0.001f, before.Stir + 0.03f);
    Assert.True(after.Lost > before.Lost);
  }

  // Fails when the melt waits on the damper too (mutant: the DamperShut return put before the melt in Work).
  [Fact]
  public void A_hot_charge_melts_on_under_a_shut_damper() {
    var (furnace, damper, _) = Standing();
    float before = furnace.Hearth.MeltProgress;
    damper.Toggle();

    Seconds(furnace, 3);

    Assert.True(furnace.Hearth.MeltProgress > before);
  }

  // Fails when a loaded furnace reads its damper open until its first scan (mutant: DamperOpen reading Cap alone), or the
  // stir is not saved.
  [Fact]
  public void A_paused_boil_loads_paused() {
    var (furnace, damper, _) = Bathed();
    Seconds(furnace, 12);
    damper.Toggle();
    Seconds(furnace, 2);
    var saved = Read(furnace.Hearth);
    var tree = new TreeAttribute();
    furnace.ToTreeAttributes(tree);

    var (loaded, shut, rig) = Standing();
    shut.Toggle();
    ReflectionHelpers.SetField(loaded, "<Cap>k__BackingField", null);
    loaded.FromTreeAttributes(tree, rig.World.World);
    Heat(loaded, Settled);
    Seconds(loaded, 5);
    Assert.Equal(saved, Read(loaded.Hearth));

    shut.Toggle();
    Heat(loaded, Settled);
    Seconds(loaded, 2);
    Assert.True(loaded.Hearth.Carbon < saved.Carbon);
  }

  // Fails when blue flames lick from the door over a standing boil (mutant: the DamperShut guard dropped from
  // FlickerAtDoor).
  [Fact]
  public void A_standing_boil_throws_no_blue_flame_from_the_door() {
    var (furnace, damper, rig) = Bathed();
    ReflectionHelpers.SetField(furnace.Hearth, "_carbon", 0.5f);
    furnace.ToggleSmall();
    int Flames() {
      rig.World.World.ClearReceivedCalls();
      ReflectionHelpers.Invoke(furnace, "FlickerAtDoor");
      return rig
        .World.World.ReceivedCalls()
        .Count(c =>
          c.GetMethodInfo().Name == nameof(IWorldAccessor.SpawnParticles)
        );
    }

    Assert.Equal(1, Flames());
    damper.Toggle();
    Assert.Equal(0, Flames());
  }

  #endregion

  #region Gathering

  // Fails when the shut bath wastes (mutant: the DamperShut return dropped from Work), or PuddlingGatherTempC is 1400:
  // the window closes before the sixth ball.
  [Fact]
  public void Shut_within_the_hold_six_strokes_give_six_balls_and_lose_nothing() {
    var (furnace, damper, _) = Bathed();
    Assert.Equal(6, BoilOut(furnace));

    Seconds(furnace, 5);
    damper.Toggle();
    Seconds(furnace, 5);

    Assert.Equal(6, GatherAll(furnace));
    Assert.Equal(0f, furnace.Hearth.LostUnits);
    Assert.Equal(75, furnace.Hearth.CinderUnits);
  }

  // Fails when a gathering stroke restarts the hold (mutant: TryRabble setting the stir to 0 at nature): 6 balls.
  [Theory]
  [InlineData(0)]
  [InlineData(10)]
  public void Gathered_with_the_damper_open_the_same_heat_loses_a_ball(
    int delaySec
  ) {
    var (furnace, _, _) = Bathed();
    Assert.Equal(6, BoilOut(furnace));
    Seconds(furnace, delaySec);

    Assert.Equal(5, GatherAll(furnace));
    output.WriteLine(
      $"open, gathered {delaySec} s after nature: lost {furnace.Hearth.LostUnits:0.0} u"
    );
    Assert.InRange(furnace.Hearth.LostUnits, 1f, 49f);
  }

  // Fails when the line is 1400 C (mutant: PuddlingGatherTempC 1400): the window is 18 s, short of the 20 s that 5 s to the
  // door and six balls 3 s apart take.
  [Fact]
  public void The_shut_damper_leaves_time_to_reach_the_door_and_gather_six() {
    var (furnace, damper, _) = Bathed();
    BoilOut(furnace);
    Assert.Equal(Settled, furnace.InternalTemperature, 0.1f);
    damper.Toggle();

    int under1400 = 0;
    int refused = 0;
    for (int sec = 1; sec < 120 && refused == 0; sec++) {
      Seconds(furnace, 1);
      if (under1400 == 0 && furnace.InternalTemperature < 1400f)
        under1400 = sec;
      if (furnace.GatherRefusal() != null)
        refused = sec;
    }
    output.WriteLine($"under 1400 C at {under1400} s, refused at {refused} s");

    Assert.Equal("iiex-hearth-colddamped", furnace.GatherRefusal());
    Assert.Equal(18, under1400);
    Assert.InRange(refused, 22, 24);

    damper.Toggle();
    int hot = 0;
    while (furnace.GatherRefusal() != null && hot < 600) {
      Assert.Equal("iiex-hearth-coldfire", furnace.GatherRefusal());
      Seconds(furnace, 1);
      hot++;
    }
    output.WriteLine($"open again, gathers after {hot} s");
    Assert.InRange(hot, 1, 30);
  }

  // Fails when the main door is named before the shut damper, or at all while the damper is shut (mutant: GatherRefusal's
  // two causes swapped), or the line itself is refused (mutant: <= for <).
  [Fact]
  public void The_refusal_names_what_holds_the_chamber_down() {
    var (furnace, damper, _) = Bathed();
    BoilOut(furnace);
    Heat(furnace, IiexValues.PuddlingGatherTempC);
    Assert.Null(furnace.GatherRefusal());
    Heat(furnace, IiexValues.PuddlingGatherTempC - 0.5f);

    Assert.Equal("iiex-hearth-coldfire", furnace.GatherRefusal());
    furnace.ToggleMain();
    Assert.Equal("iiex-hearth-coldvented", furnace.GatherRefusal());
    damper.Toggle();
    Assert.Equal("iiex-hearth-colddamped", furnace.GatherRefusal());
    furnace.Hearth.FreezeBath();
    Assert.Null(furnace.GatherRefusal());
  }

  #endregion

  #region The info and the board

  // Fails when the advice on the balls' line or the board's tool is read from the wrong damper state (mutant: GatherAdvice
  // or DamperTool with DamperShut inverted), or either adds a line past the six.
  [Theory]
  [InlineData(true, false, 1470f, "advice-shutdamper", "tool-dampershut")]
  [InlineData(false, false, 1470f, "advice-gather", "tool-rabble")]
  [InlineData(false, false, 1379f, "advice-opendamper", "tool-damperopen")]
  [InlineData(true, true, 1379f, "advice-shutdoor", "tool-rabble")]
  [InlineData(true, false, 1379f, "advice-heat", "tool-rabble")]
  public void At_nature_the_info_and_the_board_say_what_the_damper_wants(
    bool open,
    bool mainDoor,
    float heat,
    string advice,
    string tool
  ) {
    var (furnace, damper, _) = Bathed();
    BoilOut(furnace);
    if (!open)
      damper.Toggle();
    if (mainDoor)
      furnace.ToggleMain();
    Heat(furnace, heat);

    string info = Info(furnace);
    string balls = Assert.Single(
      info.Split('\n'),
      l => l.Contains("puddling-balls")
    );
    Assert.Contains("puddling-" + advice, balls);
    Assert.True(Lines(info) <= 6, info);
    Assert.Contains("puddlingboard-" + tool, Info(furnace, board: true));
    Assert.DoesNotContain("puddlingboard-rabblenow", info);
  }

  // Fails when the short board prints its tool line beside the rabble line (mutant: the tool line without its !rabbleNow).
  [Theory]
  [InlineData(1f, "puddlingboard-boil")]
  [InlineData(0.2f, "puddlingboard-nature")]
  public void A_boil_falling_back_prints_within_six_lines(
    float carbon,
    string step
  ) {
    var (furnace, _, _) = Bathed();
    ReflectionHelpers.SetField(furnace.Hearth, "_carbon", carbon);
    Seconds(furnace, 8);

    string info = Info(furnace);

    Assert.Contains("puddling-fallingback", info);
    Assert.Contains("puddlingboard-rabblenow", info);
    Assert.True(Lines(info) <= 6, info);
    Assert.Contains(step, info);
    string board = Info(furnace, board: true);
    Assert.Contains("puddlingboard-tool-rabble", board);
    Assert.DoesNotContain("puddlingboard-tool-damper", board);
  }

  // Fails when the standing boil reads as one to rabble (mutant: NeedsRabble without DamperShut), or the line is dropped.
  [Fact]
  public void A_standing_boil_says_so() {
    var (furnace, damper, _) = Bathed();
    Seconds(furnace, 8);
    Assert.Contains("puddling-fallingback", Info(furnace));
    damper.Toggle();

    string info = Info(furnace);

    Assert.Contains("puddling-boilstands", info);
    Assert.DoesNotContain("puddling-fallingback", info);
    Assert.DoesNotContain("puddlingboard-rabblenow", info);
    Assert.True(Lines(info) <= 6, info);
    Assert.Contains(
      "puddlingboard-tool-damperopen",
      Info(furnace, board: true)
    );
  }

  // Fails when the advice stays once the bath is gathered dry (mutant: the BallsRemaining test dropped from AppendBath).
  [Fact]
  public void Balls_waiting_on_the_bed_ask_nothing_of_the_damper() {
    var (furnace, damper, _) = Bathed();
    BoilOut(furnace);
    damper.Toggle();
    Assert.Equal(6, GatherAll(furnace));

    string info = Info(furnace);

    Assert.Contains("puddling-balls", info);
    Assert.DoesNotContain("puddling-advice", info);
    Assert.DoesNotContain("puddlingboard-tool-damper", info);
  }

  #endregion
}
