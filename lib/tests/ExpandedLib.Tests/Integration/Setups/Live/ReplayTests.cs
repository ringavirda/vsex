using System.Linq;
using ExpandedLib.DevTools;
using ExpandedLib.Scenarios;
using Xunit;

namespace ExpandedLib.Tests.Scenarios.Live;

/// <summary>A case named <c>SETUP@STEP</c>: what it runs, who runs it and how long it waits.</summary>
public class ReplayTests {
  private const string Place =
    """{ "place": { "id": "a", "code": "game:stone", "at": [0, 0, 0] } }""";
  private const string Other =
    """{ "place": { "id": "b", "code": "game:stone", "at": [1, 0, 0] } }""";
  private const string Stone =
    """{ "expect": { "at": { "of": "a" }, "block": "game:stone" } }""";
  private const string Air =
    """{ "expect": { "at": { "of": "a" }, "block": "game:air" } }""";
  private const string Wait = """{ "wait": 100 }""";

  private static ScenarioCase Case(string name, params string[] steps) =>
    ScenarioCase.Load(
      name,
      LiveFixture.Text($"[{string.Join(", ", steps)}]"),
      "case.json",
      [],
      "1.22"
    );

  private static (LiveFixture Fixture, ScenarioCaseRun Run) Go(
    ScenarioCase scenario,
    System.Action<LiveFixture>? onTick = null
  ) {
    var fixture = new LiveFixture();
    var run = new ScenarioCaseRun(scenario, fixture.Context);
    int ticks = 0;
    foreach (bool _ in run.Run()) {
      fixture.Clock += 0.5;
      onTick?.Invoke(fixture);
      if (++ticks > 1000)
        break;
    }
    return (fixture, run);
  }

  private static void TakeAwayAtFive(LiveFixture fixture) {
    if (fixture.Clock >= 5)
      fixture.Test.Accessor.SetBlock(0, LiveFixture.Origin);
  }

  [Theory]
  [InlineData("exlib/case", 0)]
  [InlineData("exlib/case@2", 2)]
  [InlineData("exlib/case@2.3.1", 2)]
  public void A_name_gives_the_step_its_replay_ends_at(string name, int step) =>
    Assert.Equal(step, Case(name, Place, Stone).ReplayAt);

  [Theory]
  [InlineData("exlib/case@0")]
  [InlineData("exlib/case@3")]
  [InlineData("exlib/case@x")]
  public void A_step_the_setup_does_not_have_is_refused(string name) =>
    Assert.Throws<SetupFileException>(() => Case(name, Place, Stone));

  [Fact]
  public void The_server_does_the_steps_before_the_last_place_up_to_the_step() {
    var steps = Case(
      "exlib/case",
      Place,
      Wait,
      Other,
      Wait,
      Stone,
      Stone,
      Wait,
      Stone
    ).Model.Steps;

    Assert.Equal((2, 6), ScenarioReplay.Span(steps, 4));
    Assert.Equal((0, 1), ScenarioReplay.Span(steps, 1));
  }

  [Fact]
  public void With_no_place_the_server_does_every_step_before_the_one_named() {
    var steps = Case("exlib/case", Wait, Wait, Wait).Model.Steps;

    Assert.Equal((2, 3), ScenarioReplay.Span(steps, 3));
  }

  [Fact]
  public void A_replay_ends_after_the_expects_of_its_step_with_no_settle_wait() {
    (LiveFixture fixture, ScenarioCaseRun run) = Go(
      Case("exlib/case@1", Place, Stone, Wait, Air)
    );

    Assert.True(run.Passed);
    Assert.Equal(0, run.Seconds);
    Assert.DoesNotContain(fixture.Lines, l => l.Contains(" 3 wait "));
  }

  [Fact]
  public void A_servers_wait_ends_when_the_expects_after_it_come_to_hold() {
    (LiveFixture _, ScenarioCaseRun run) = Go(
      Case("exlib/case@4", Place, Wait, Air, Other),
      TakeAwayAtFive
    );

    Assert.True(run.Passed);
    Assert.Equal(5, run.Seconds);
  }

  [Fact]
  public void A_wait_whose_expects_hold_already_is_waited_whole() {
    (LiveFixture _, ScenarioCaseRun run) = Go(
      Case("exlib/case@4", Place, Wait, Stone, Other)
    );

    Assert.Equal(100, run.Seconds);
  }

  [Fact]
  public void A_wait_the_hands_part_holds_is_waited_whole() {
    (LiveFixture _, ScenarioCaseRun run) = Go(
      Case("exlib/case@3", Place, Other, Wait, Air),
      TakeAwayAtFive
    );

    Assert.Equal(100, run.Seconds);
  }

  [Fact]
  public void Expects_with_a_test_that_cannot_be_asked_early_cut_nothing() {
    var steps = Case(
      "exlib/case",
      Place,
      Wait,
      Air,
      """{ "expect": { "at": { "of": "a" }, "info": "x" } }"""
    ).Model.Steps;

    Assert.Empty(ScenarioReplay.After(steps, 1));
  }
}
