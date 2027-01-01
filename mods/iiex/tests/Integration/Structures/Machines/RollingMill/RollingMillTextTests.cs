using System;
using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Stock;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The mill's info lines and refusals read in the shipped en text.</summary>
[Collection(LangCollection.Name)]
public class RollingMillTextTests : IDisposable {
  private readonly ITranslationService? _before;

  public RollingMillTextTests() {
    TestLang.Init();
    Lang.AvailableLanguages.TryGetValue("en", out _before);
    Lang.AvailableLanguages["en"] = StatusLawGuards.IiexLang();
  }

  public void Dispose() {
    if (_before != null)
      Lang.AvailableLanguages["en"] = _before;
  }

  private static string[] Info(BlockEntityRollingMill mill, TestPlayer player) {
    var text = new StringBuilder();
    mill.GetBlockInfo(player.Player, text);
    return text.ToString()
      .Split(
        '\n',
        StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
      );
  }

  private static (
    TestWorld World,
    BlockEntityRollingMill Mill,
    BlockRollingMill Block,
    BlockPos Pos
  ) WideMill(int steps = 0) {
    var (world, mill, block, pos) = RollingMillGapTests.Mill();
    mill.TryFitRollSet(RollingMillGapTests.RollSet(world, "flatwide"), out _);
    for (int i = 0; i < steps; i++)
      mill.TryMoveRollGap(-1);
    return (world, mill, block, pos);
  }

  // Fails when the next pass line drops the gap, or names the screw's gap where the piece's rung is.
  [Fact]
  public void Next_pass_names_its_gap() {
    var (world, mill, _, _) = WideMill(steps: 5);
    var player = TestPlayer.Create(world);
    player.Hold(RollingMillGapTests.HotPiece(world, Stock.Bloom, 2.0f));

    string[] lines = Info(mill, player);

    Assert.Contains("Roll gap: 0.25", lines);
    Assert.Contains("Next pass: 2.0 to 1.75, gap 1.5", lines);
  }

  // Fails when a screw standing at no rung of the piece's route prints no next pass, or the line to the last stop.
  [Fact]
  public void An_open_screw_still_names_the_gap_to_set() {
    var (world, mill, _, _) = WideMill();
    var player = TestPlayer.Create(world);
    player.Hold(RollingMillGapTests.HotPiece(world, Stock.Bloom, 2.0f));

    string[] lines = Info(mill, player);

    Assert.Equal(
      [
        "Roll set: wide flat",
        "Roll gap: 2.0",
        "Feed side: " + mill.FeedSide,
        "Next pass: 2.0 to 1.75, gap 1.5",
        "10 more passes to plate bar",
      ],
      lines
    );
  }

  // A gap is taken in two feeds. Fails when the line halves the draft again for a piece already half way to its gap
  // (mutant: the line's second gauge is the mean of the piece's thickness and the gap).
  [Fact]
  public void A_half_fed_piece_reads_its_second_feed() {
    var (world, mill, _, _) = WideMill();
    var player = TestPlayer.Create(world);
    ItemStack half = RollingMillGapTests.HotPiece(world, Stock.Bloom, 1.75f);
    (WorkPiece.FromStack(half)! with { Gap = 1.5f, Welded = true }).ToStack(
      half
    );
    player.Hold(half);

    Assert.Contains("Next pass: 1.75 to 1.5, gap 1.5", Info(mill, player));
  }

  // Fails when the side line prints with nothing in hand, or a fitted flat set prints more than its own line, or
  // the empty stand prints anything but what it lacks.
  [Fact]
  public void Idle_mill_prints_one_line_or_none() {
    var (world, mill, _, _) = RollingMillGapTests.Mill();
    var player = TestPlayer.Create(world);
    Assert.Equal(["Needs a roll set"], Info(mill, player));

    mill.TryFitRollSet(RollingMillGapTests.RollSet(world, "flat"), out _);

    Assert.Equal(["Roll set: flat"], Info(mill, player));
  }

  // Fails when the raised roll is not told.
  [Fact]
  public void A_raised_roll_is_told() {
    var (world, mill, _, _) = RollingMillGapTests.Mill();
    mill.TryFitRollSet(RollingMillGapTests.RollSet(world, "flat"), out _);
    Assert.True(mill.TryRaiseToTop(out _));

    Assert.Contains("Top roll raised", Info(mill, TestPlayer.Create(world)));
  }

  // Fails when the pass line swaps its two gauges, a jam prints the pass instead of its cause, or a jam with the run
  // offering torque is told as no drive (mutant: AdvancePass keeps _stallDriven false).
  [Fact]
  public void A_pass_and_a_jam_are_told() {
    var (world, mill, _, _) = WideMill(steps: 1);
    var player = TestPlayer.Create(world);
    Assert.True(
      mill.TryFeed(
        RollingMillGapTests.HotPiece(world, Stock.Bloom, 2.0f),
        0
      ).Accepted
    );

    Assert.Contains("Rolling: 2.0 to 1.75", Info(mill, player));

    mill.AdvancePass(1f, speed: 0f);

    Assert.Contains("Jammed: the shaft is not turning", Info(mill, player));
    Assert.DoesNotContain(Info(mill, player), l => l.StartsWith("Rolling"));

    mill.AdvancePass(1f, speed: 0f, driveNm: 500f);

    Assert.Contains(
      "Jammed: the rolls need more than the shaft gives",
      Info(mill, player)
    );
  }

  // Fails when a second piece fed while a pass runs is told the gap is wider than the stock (mutant: TryFeed answers
  // NoReduction while rolling).
  [Fact]
  public void Feeding_during_a_pass_is_told_the_mill_is_busy() {
    var (world, mill, block, pos) = WideMill(steps: 1);
    Assert.True(
      mill.TryFeed(
        RollingMillGapTests.HotPiece(world, Stock.Bloom, 2.0f),
        0
      ).Accepted
    );
    var player = TestPlayer.Create(world);
    player.Hold(RollingMillGapTests.HotPiece(world, Stock.Bloom, 2.0f));

    RollingMillGapTests.Click(
      block,
      world,
      player,
      pos,
      mill.InputDeck,
      RollingMillGapTests.FeedBox(mill)
    );

    Assert.Equal(
      "iiex-rollingmill-busy",
      RollingMillGapTests.LastError(player)[0]
    );
  }

  // Fails when a jammed mill tells the next piece to wait (mutant: BusyCode answers busy while stalled), or names the gap
  // before the jam (mutant: the rolling check dropped from Feed, seen at a screw off the piece's rung).
  [Theory]
  [InlineData(1, 500f, "iiex-rollingmill-jammed")]
  [InlineData(1, 0f, "iiex-rollingmill-jammed-nodrive")]
  [InlineData(5, 500f, "iiex-rollingmill-jammed")]
  [InlineData(0, 500f, "iiex-rollingmill-jammed")]
  public void Feeding_a_jammed_mill_is_told_of_the_jam(
    int steps,
    float driveNm,
    string code
  ) {
    var (world, mill, block, pos) = WideMill(steps);
    Assert.True(
      mill.TryFeed(
        RollingMillGapTests.HotPiece(world, Stock.Bloom, 2.0f),
        0
      ).Accepted
    );
    mill.AdvancePass(0.1f, speed: 0f, driveNm);
    var player = TestPlayer.Create(world);
    player.Hold(RollingMillGapTests.HotPiece(world, Stock.Bloom, 2.0f));

    RollingMillGapTests.Click(
      block,
      world,
      player,
      pos,
      mill.InputDeck,
      RollingMillGapTests.FeedBox(mill)
    );

    Assert.Equal(code, RollingMillGapTests.LastError(player)[0]);
  }

  // Fails when a jam's cooling is not sent, so the client words the load of the moment it jammed (mutant: the resend
  // dropped from AdvancePass), or is sent every tick (mutant: HeatSyncC 0).
  [Fact]
  public void A_jammed_mill_sends_its_cooling_in_steps() {
    var (world, mill, _, _) = WideMill(steps: 1);
    var twin = ClientTwin.Stand(world, mill)[0];
    var player = TestPlayer.Create(world);
    Assert.True(
      mill.TryFeed(
        RollingMillGapTests.HotPiece(world, Stock.Bloom, 2.0f),
        0
      ).Accepted
    );
    mill.AdvancePass(0.05f, speed: 0f, driveNm: 500f);
    twin.Sync();
    string jammed = Load((BlockEntityRollingMill)twin.Twin, player);

    int sent = 0;
    for (int i = 0; i < 6000; i++) {
      mill.AdvancePass(0.05f, speed: 0f, driveNm: 500f);
      if (twin.Sync())
        sent++;
    }

    string cold = Load((BlockEntityRollingMill)twin.Twin, player);
    Assert.NotEqual(jammed, cold);
    Assert.Equal(Figure(Load(mill, player)), Figure(cold), 0.15 * Figure(cold));
    Assert.InRange(sent, 10, 150);
  }

  private static string Load(BlockEntityRollingMill mill, TestPlayer player) =>
    Info(mill, player).Single(l => l.StartsWith("Rolls need"));

  private static double Figure(string line) =>
    double.Parse(string.Concat(line.Where(char.IsDigit)));

  // Fails when the skid refusal names the end gauge of the route or the screw's gap instead of the piece's next rung.
  [Fact]
  public void A_skid_names_the_gap_to_set() {
    var (world, mill, block, pos) = WideMill(steps: 5);
    var player = TestPlayer.Create(world);
    player.Hold(RollingMillGapTests.HotPiece(world, Stock.Bloom, 2.0f));

    RollingMillGapTests.Click(
      block,
      world,
      player,
      pos,
      mill.InputDeck,
      RollingMillGapTests.FeedBox(mill)
    );

    object?[] args = RollingMillGapTests.LastError(player);
    Assert.Equal("iiex-rollingmill-wontbite", args[0]);
    Assert.Equal(["1.5"], Assert.IsType<object[]>(args[2]));
  }

  // Fails when a piece the fitted set cannot roll is refused with the wrong set named: the fitted set, not the one that
  // rolls it.
  [Theory]
  [InlineData("grooved", "flat", "flat")]
  [InlineData("flat", "grooved", "grooved")]
  public void A_piece_the_fitted_set_cannot_roll_is_refused_naming_the_set_it_needs(
    string fitted,
    string routeFamily,
    string needed
  ) {
    var (world, mill, block, pos) = RollingMillGapTests.FittedMill(
      fitted,
      routeFamily
    );
    var player = TestPlayer.Create(world);
    player.Hold(RollingMillGapTests.HotPiece(world, Stock.Bloom, 2.0f));

    RollingMillGapTests.Click(
      block,
      world,
      player,
      pos,
      mill.InputDeck,
      RollingMillGapTests.FeedBox(mill)
    );

    Assert.False(mill.IsRolling);
    object?[] args = RollingMillGapTests.LastError(player);
    Assert.Equal("iiex-rollingmill-wrongset", args[0]);
    var named = Assert.IsType<object[]>(args[2]);
    Assert.Equal($"{needed} roll set", named[1]);
  }

  // Fails when a refusal of the jammed mill is worded past one line of the screen message, about 60 letters.
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void The_jam_refusals_fit_one_line(string language) {
    JObject texts = JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "lang", language + ".json")
      )
    );

    foreach (string code in new[] { "jammed", "jammed-nodrive" })
      Assert.InRange(
        texts
          .Value<string>("game:ingameerror-iiex-rollingmill-" + code)!
          .Length,
        1,
        59
      );
  }
}
