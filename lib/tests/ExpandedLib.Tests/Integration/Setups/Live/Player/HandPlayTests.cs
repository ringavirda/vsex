using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using ExpandedLib.Assembling;
using ExpandedLib.DevTools;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests.Scenarios.Live;

/// <summary>The acts of a client's hand as the server follows them, with a hand and a player the test
/// scripts.</summary>
public class HandPlayTests {
  private sealed class Side : IHandPlayer {
    public int Uses { get; set; }
    public int Places { get; set; }
    public int Breaks { get; set; }
    public int SlotChanges { get; set; }
    public bool Using { get; set; }
    public bool Left { get; set; }
    public bool? BlockAnswer { get; set; }
    public bool? ItemAnswer { get; set; }
    public int Listened { get; private set; }
    public List<AssemblyResult?> Answers { get; } = [];
    public IReadOnlyList<AssemblyResult?> Assembled => Answers;

    public void Listen(BlockPos at) {
      Listened++;
      Answers.Clear();
    }

    public int Holding { get; set; }
    public int Carried { get; set; }
    public bool Open { get; set; }

    public bool HasOpen(BlockPos at) => Open;

    public List<(int Id, byte[] Data)> Sent { get; } = [];
    public IReadOnlyList<(int Id, byte[] Data)> Pressed => Sent;
    public Dictionary<int, int> Grid { get; } = [];

    public int Laid(int cell) => Grid.GetValueOrDefault(cell);
  }

  private sealed class Hand : IScenarioHand {
    public List<string> Asked { get; } = [];
    public HandAct Next { get; set; } = new();
    public System.Action? OnStop { get; set; }
    public List<HandAim> Aims { get; } = [];
    public Queue<HandAct> Acts { get; } = new();

    private HandAct Ask(string act) {
      Asked.Add(act);
      return Next;
    }

    private static HandAct Finished() {
      var act = new HandAct();
      act.Finish();
      return act;
    }

    public HandAct Start(HandAim aim) {
      Aims.Add(aim);
      Asked.Add("start");
      return Acts.Count > 0 ? Acts.Dequeue() : Next;
    }

    public HandAct Look(HandAim aim) {
      Asked.Add("look");
      return Acts.Count > 0 ? Acts.Dequeue() : Next;
    }

    public HandAct Step(double secondsHeld) {
      Asked.Add("step");
      return Finished();
    }

    public HandAct Stop() {
      Asked.Add("stop");
      OnStop?.Invoke();
      return Finished();
    }

    public HandAct Place(string code, BlockPos at, HandAim aim) => Ask("place");

    public HandAct Break(HandAim aim) => Ask("break");

    public HandAct Select(int slot) => Ask("select");

    public HandAct Open(HandAim aim) => Ask("open");

    public HandAct Put(HandAim aim, IReadOnlyList<int> slots) => Ask("put");

    public HandAct Take(HandAim aim, int slot) => Ask("take");

    public HandAct Shut(BlockPos at) => Ask("shut");

    public HandAct Press(BlockPos at, IReadOnlyList<HandClick> clicks) =>
      Ask("press " + string.Join(",", clicks.Select(c => c.Key)));

    public HandAct Lay(int slot, string code, int count, int cell) =>
      Ask("lay");

    public HandAct Make(int slot) => Ask("make");

    public string? UnseenLabel { get; set; }

    public string? Unseen(string label) =>
      label == UnseenLabel ? "over too soon" : null;
  }

  private sealed class PlainHand : IScenarioHand {
    public HandAct Start(HandAim aim) => new();

    public HandAct Look(HandAim aim) => new();

    public HandAct Step(double secondsHeld) => new();

    public HandAct Stop() => new();

    public HandAct Place(string code, BlockPos at, HandAim aim) => new();

    public HandAct Break(HandAim aim) => new();

    public HandAct Open(HandAim aim) => new();

    public HandAct Put(HandAim aim, IReadOnlyList<int> slots) => new();

    public HandAct Take(HandAim aim, int slot) => new();

    public HandAct Shut(BlockPos at) => new();

    public HandAct Select(int slot) => new();
  }

  private static readonly HandAim Aim = new(
    new BlockSelection { Position = new BlockPos(1, 2, 3) },
    false,
    false,
    false,
    [],
    0,
    null,
    0,
    true
  );

  private readonly LiveFixture _live = new();
  private readonly Side _side = new();
  private readonly Hand _hand = new();
  private readonly HandPlay _play;

  public HandPlayTests() {
    _play = new HandPlay(_hand, _side, _live.Context);
  }

  private int Drive(IEnumerable<bool> act, System.Action<int>? onTick = null) {
    int ticks = 0;
    foreach (bool _ in act) {
      _live.Clock += 0.5;
      ticks++;
      onTick?.Invoke(ticks);
      Assert.True(ticks < 1000);
    }
    return ticks;
  }

  /// <summary>Fails when the click does not wait for the client, or the block's answer is not the
  /// server's.</summary>
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_click_waits_for_the_client_and_takes_the_servers_answer(
    bool answer
  ) {
    int ticks = Drive(
      _play.Click(Aim, 0),
      t => {
        if (t == 3)
          _hand.Next.Finish(HandSent.Block);
        if (t != 5)
          return;
        _side.BlockAnswer = answer;
        _side.Uses++;
      }
    );
    Assert.Equal(5, ticks);
    Assert.Equal(answer, _play.Answered);
    Assert.Equal(1, _side.Listened);
    Assert.Equal(["start", "stop"], _hand.Asked);
    Assert.Equal(2.5, _live.Context.HandSeconds);
  }

  /// <summary>Fails when a fire is taken as lit before its hold lit it, the keys or the hold's seconds are
  /// not asked of the hand, or a lighter that did not catch is not held again.</summary>
  [Fact]
  public void A_fire_is_held_until_it_is_lit() {
    _hand.Next.Finish(HandSent.Item);
    _side.ItemAnswer = true;
    int asked = 0;

    Drive(_play.Light(Aim with { Keys = ["sneak"] }, 3, 5, () => asked++ < 3));

    Assert.Equal(["start", "stop", "start", "stop"], _hand.Asked);
    Assert.Equal(["sneak"], _hand.Aims[0].Keys);
    Assert.Equal(3, _hand.Aims[0].HoldSeconds);
  }

  /// <summary>Fails when a fire still unlit after the last hold passes, or one that takes no flame is
  /// clicked.</summary>
  [Fact]
  public void A_fire_that_stays_unlit_fails_the_step() {
    _hand.Next.Finish(HandSent.Item);
    _side.ItemAnswer = true;

    var failure = Assert.Throws<StepFailure>(() =>
      Drive(_play.Light(Aim, 0, 2, () => true))
    );

    Assert.Equal(
      "the fire is not lit after 2 hold(s) by the client's hand.",
      failure.Message
    );
    Assert.Equal(["start", "stop", "start", "stop"], _hand.Asked);
    _hand.Asked.Clear();
    var refused = Assert.Throws<StepFailure>(() =>
      Drive(_play.Light(Aim, 0, 2, () => false))
    );
    Assert.Equal(
      "the fire takes no flame from the held lighter.",
      refused.Message
    );
    Assert.Empty(_hand.Asked);
  }

  /// <summary>Fails when a fire that takes no hold is not clicked, is clicked again, or is not lit by the
  /// change of its state.</summary>
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_fire_that_takes_no_hold_is_clicked_once(bool changes) {
    _hand.Next.Finish(HandSent.Item);
    _side.ItemAnswer = true;

    Exception? failure = Record.Exception(() =>
      Drive(
        _play.Light(
          Aim,
          0,
          5,
          () => false,
          () => changes && _hand.Asked.Count > 0
        )
      )
    );

    Assert.Equal(
      changes ? null : "the fire takes no flame from the held lighter.",
      failure?.Message
    );
    Assert.Equal(["start", "stop"], _hand.Asked);
  }

  /// <summary>Fails when a click the block took, or one that sent nothing, counts as the flame's.</summary>
  [Theory]
  [InlineData(HandSent.Block)]
  [InlineData(HandSent.Nothing)]
  public void A_fire_the_flame_never_reached_fails_the_step(HandSent sent) {
    _hand.Next.Finish(sent);

    var failure = Assert.Throws<StepFailure>(() =>
      Drive(
        _play.Light(Aim, 0, 1, () => true),
        t => _side.Uses = sent == HandSent.Block ? 1 : 0
      )
    );

    Assert.Equal(
      $"the click on the fire sent {sent}, not the held item's use.",
      failure.Message
    );
  }

  /// <summary>Fails when a press the client sent nothing for waits for an event or answers true.</summary>
  [Fact]
  public void A_click_that_sent_nothing_answers_false_with_no_event() {
    _side.BlockAnswer = true;
    _hand.Next.Finish();
    Assert.Equal(0, Drive(_play.Click(Aim, 0)));
    Assert.False(_play.Answered);
    Assert.Null(_play.Unable);
  }

  /// <summary>Fails when a second did-use event of one click passes.</summary>
  [Fact]
  public void A_click_the_server_hears_twice_fails() {
    _hand.Next.Finish(HandSent.Block);
    var failure = Assert.Throws<StepFailure>(() =>
      Drive(_play.Click(Aim, 0), t => _side.Uses = 2)
    );
    Assert.Contains("fired 2 did-use events", failure.Message);
  }

  /// <summary>Fails when the hold does not last its seconds, outlasts the server's use, or its seconds are
  /// taken off the case's time.</summary>
  [Theory]
  [InlineData(100, 3)]
  [InlineData(3, 2)]
  public void A_hold_lasts_its_seconds_or_until_the_server_ends_the_use(
    int endsAt,
    int steps
  ) {
    _hand.Next.Finish(HandSent.Block);
    _side.Using = true;
    _hand.OnStop = () => _side.Using = false;
    Drive(
      _play.Click(Aim, 2),
      t => {
        _side.Uses = 1;
        if (t == endsAt)
          _side.Using = false;
      }
    );
    Assert.Equal(2, _hand.Aims[0].HoldSeconds);
    Assert.Equal(steps, _hand.Asked.Count(a => a == "step"));
    Assert.Equal("stop", _hand.Asked[^1]);
    Assert.Equal(0.5, _live.Context.HandSeconds);
  }

  /// <summary>Fails when the time the server takes to answer is added to the hold.</summary>
  [Fact]
  public void A_hold_is_measured_from_the_press() {
    _hand.Next.Finish(HandSent.Block);
    _side.Using = true;
    _hand.OnStop = () => _side.Using = false;
    Drive(
      _play.Click(Aim, 2),
      t => {
        if (t == 3)
          _side.Uses = 1;
      }
    );
    Assert.Equal(1, _hand.Asked.Count(a => a == "step"));
  }

  /// <summary>Fails when a refused act is waited on further or counts as done.</summary>
  [Fact]
  public void An_act_the_hand_refuses_is_left_to_the_server() {
    _hand.Next.Refuse("no place to stand");
    Assert.Equal(0, Drive(_play.Click(Aim, 0)));
    Assert.Equal("no place to stand", _play.Unable);
    Assert.Equal(0, Drive(_play.Place("game:stone", new BlockPos(0), Aim)));
    Assert.Equal(0, Drive(_play.Break(Aim)));
  }

  /// <summary>Fails when a failure of the client passes, or leaves the button down.</summary>
  [Fact]
  public void An_act_the_client_fails_fails_the_step_and_lets_go() {
    _hand.Next.Fail("lost its aim");
    var failure = Assert.Throws<StepFailure>(() => Drive(_play.Break(Aim)));
    Assert.Contains("lost its aim", failure.Message);
    Assert.Equal(["break", "stop"], _hand.Asked);
  }

  /// <summary>Fails when a client that never answers, or a server that never follows, hangs the
  /// run.</summary>
  [Fact]
  public void An_act_nobody_ends_fails_in_its_time() {
    var silent = Assert.Throws<StepFailure>(() => Drive(_play.Click(Aim, 0)));
    Assert.Contains("did not end its click in 60 s", silent.Message);
    Assert.Equal("stop", _hand.Asked[^1]);
    _hand.Next.Finish(HandSent.Placement);
    var deaf = Assert.Throws<StepFailure>(() =>
      Drive(_play.Place("game:stone", new BlockPos(0), Aim))
    );
    Assert.Contains("did not follow the client's placement", deaf.Message);
  }

  /// <summary>Fails when an act of a client that left is waited out.</summary>
  [Fact]
  public void An_act_of_a_client_that_left_fails_at_once() {
    _side.Left = true;
    var gone = Assert.Throws<StepFailure>(() => Drive(_play.Click(Aim, 0)));
    Assert.Contains("left the game during its click", gone.Message);
    Assert.Equal("stop", _hand.Asked[^1]);
  }

  /// <summary>Fails when two did-break events of one break pass.</summary>
  [Fact]
  public void A_break_the_server_hears_twice_fails() {
    _hand.Next.Finish();
    var failure = Assert.Throws<StepFailure>(() =>
      Drive(_play.Break(Aim), t => _side.Breaks = 2)
    );
    Assert.Contains("fired 2 did-break events", failure.Message);
  }

  /// <summary>Fails when the key of the active slot waits for an event, a changed slot reads as vetoed, or a
  /// vetoed one as changed.</summary>
  [Fact]
  public void A_select_reads_the_change_or_its_veto() {
    _hand.Next.Finish();
    Assert.Equal(0, Drive(_play.Select(2, 2)));
    Assert.True(_play.Went);
    Assert.Equal(4, Drive(_play.Select(2, 3)));
    Assert.False(_play.Went);
    Assert.Equal(1, Drive(_play.Select(2, 3), t => _side.SlotChanges++));
    Assert.True(_play.Went);
  }

  /// <summary>Fails when a click's cell, or the hearing of a joined player's refusals, is dropped.</summary>
  [Fact]
  public void Refusals_are_heard_for_the_joined_player_while_it_is_set() {
    Assert.True(ScenarioRefusals.Hears(ScenarioPlayer.Uid));
    Assert.False(ScenarioRefusals.Hears("joined"));
    ScenarioRefusals.Joined = "joined";
    try {
      Assert.True(ScenarioRefusals.Hears("joined"));
      Assert.False(ScenarioRefusals.Hears("other"));
    } finally {
      ScenarioRefusals.Joined = null;
    }
  }

  /// <summary>Fails when the run takes a joined player with no hand to move it.</summary>
  [Fact]
  public void A_run_by_the_client_with_no_hand_registered_fails_its_check() {
    Assert.Null(ScenarioPlayer.Join(null!, null, out string? failure));
    Assert.Equal(
      "EXMOD_HAND: read client, and no client registered a hand",
      failure
    );
  }

  /// <summary>Fails when the lines of an act the server did change their form.</summary>
  [Fact]
  public void The_lines_name_the_act_and_the_count() {
    Assert.Equal(
      "[scenario]   | not by hand 70 place shaft: laid by assembly",
      ScenarioOutput.NotByHand("70", "place", "shaft", "laid by assembly")
    );
    Assert.Equal(
      "[scenario] not by hand: 3 act(s)",
      ScenarioOutput.NotByHand(3)
    );
  }

  /// <summary>Fails when an expect the hand can not see in time is read, or one it names not is let by.</summary>
  [Fact]
  public void An_expect_the_hand_can_not_see_in_time_is_not_read() {
    var player = (ScenarioPlayer)
      RuntimeHelpers.GetUninitializedObject(typeof(ScenarioPlayer));
    ReflectionHelpers.SetField(player, "<JoinedHand>k__BackingField", _hand);
    _live.Context.Player = player;
    _live.Context.Carried = () => null;
    _hand.UnseenLabel = "1";

    var failure = Assert.Throws<StepFailure>(() =>
      _live.Run(
        LiveFixture
          .Case(
            """
            [{ "expect": { "at": [0, 0, 0], "block": "game:stone" } },
             { "expect": { "at": [0, 0, 0], "block": "game:stone" } }]
            """
          )
          .Model.Steps
      )
    );

    Assert.Contains("game:stone", failure.Message);
    Assert.Equal(1, player.NotByHand);
    Assert.StartsWith(
      "[scenario]   | not by hand 1 expect ",
      Assert.Single(_live.Lines, l => l.Contains("not by hand"))
    );
  }

  /// <summary>Fails when an open or a close is taken as done before the server holds the window's
  /// inventory so.</summary>
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_window_is_followed_on_the_server(bool opening) {
    _hand.Next.Finish();
    _side.Open = !opening;

    int ticks = Drive(
      opening ? _play.Open(Aim) : _play.Shut(Aim.Selection.Position),
      t => {
        if (t == 4)
          _side.Open = opening;
      }
    );

    Assert.Equal(4, ticks);
    Assert.Equal([opening ? "open" : "shut"], _hand.Asked);
  }

  /// <summary>Fails when a put is done while the hand or the cursor still holds some of the stack, or one
  /// the window never took whole is let by.</summary>
  [Fact]
  public void A_put_waits_until_the_window_has_the_whole_stack() {
    _hand.Next.Finish();
    _side.Holding = 5;

    int ticks = Drive(
      _play.Put(Aim with { Count = 5 }, [1]),
      t => {
        if (t == 2)
          (_side.Holding, _side.Carried) = (0, 2);
        if (t == 4)
          _side.Carried = 0;
      }
    );

    Assert.Equal(4, ticks);
    _side.Holding = 5;
    var failure = Assert.Throws<StepFailure>(() =>
      Drive(_play.Put(Aim with { Count = 5 }, [1]), _ => _side.Holding = 3)
    );
    Assert.Equal(
      "the window took 2 of 5 by the client's hand.",
      failure.Message
    );
  }

  /// <summary>Fails when a take is done before the stack is in the server's hand.</summary>
  [Fact]
  public void A_take_waits_until_the_stack_is_in_the_hand() {
    _hand.Next.Finish();

    int ticks = Drive(
      _play.Take(Aim, 3),
      t => {
        if (t == 2)
          _side.Carried = 1;
        if (t == 3)
          _side.Holding = 1;
        if (t == 4)
          _side.Carried = 0;
      }
    );

    Assert.Equal(4, ticks);
  }

  /// <summary>Fails when a refused window act is waited on or counted as done.</summary>
  [Fact]
  public void A_refused_window_act_is_left_to_the_server() {
    _hand.Next.Refuse("no window is open");
    _side.Holding = 5;

    Assert.Equal(0, Drive(_play.Put(Aim with { Count = 5 }, [1])));
    Assert.Equal("no window is open", _play.Unable);
  }

  private IEnumerable<bool> PressAdd(byte[]? data) =>
    _play.Press(new BlockPos(1, 2, 3), 1002, data, [new HandClick("add")]);

  /// <summary>Fails when a press is done before the server has its packet, or the exact packet does not
  /// pass.</summary>
  [Theory]
  [InlineData(new byte[] { 8, 5 })]
  [InlineData(null)]
  public void A_press_waits_for_its_packet(byte[]? data) {
    _hand.Next.Finish();

    int ticks = Drive(
      PressAdd(data),
      t => {
        if (t == 3)
          _side.Sent.Add((1002, data ?? []));
      }
    );

    Assert.Equal(4, ticks);
    Assert.Equal(["press add"], _hand.Asked);
    Assert.Equal(1, _side.Listened);
  }

  /// <summary>Fails when a packet of another id or data, or a second one, passes.</summary>
  [Theory]
  [InlineData(1003, 8, false, "sent press 1003 [8], not press 1002 [8].")]
  [InlineData(1002, 9, false, "sent press 1002 [9], not press 1002 [8].")]
  [InlineData(
    1002,
    8,
    true,
    "sent press 1002 [8] and press 1002 [8], not press 1002 [8]."
  )]
  public void A_press_that_sends_another_packet_fails(
    int id,
    byte value,
    bool twice,
    string message
  ) {
    _hand.Next.Finish();

    var failure = Assert.Throws<StepFailure>(() =>
      Drive(
        PressAdd([8]),
        t => {
          if (t == 1 || (t == 2 && twice))
            _side.Sent.Add((id, [value]));
        }
      )
    );

    Assert.Equal("the window " + message, failure.Message);
  }

  /// <summary>Fails when a press the server never hears is let by.</summary>
  [Fact]
  public void A_press_nothing_sends_fails() {
    _hand.Next.Finish();

    var failure = Assert.Throws<StepFailure>(() => Drive(PressAdd(null)));

    Assert.Contains("did not follow the client's press", failure.Message);
  }

  private (List<string> Server, List<string> Told) ActOn(
    HandPlay? play,
    bool named
  ) {
    List<string> server = [],
      told = [];
    Drive(
      WindowStep.Act(
        play,
        named ? p => p.Open(Aim) : null,
        () => server.Add("server"),
        told.Add
      ),
      _ => _side.Open = true
    );
    return (server, told);
  }

  /// <summary>Fails when the server acts over a hand that did the act, or the hand's act is skipped.</summary>
  [Fact]
  public void A_window_act_the_hand_does_is_not_done_by_the_server() {
    _hand.Next.Finish();

    var (server, told) = ActOn(_play, true);

    Assert.Equal(["open"], _hand.Asked);
    Assert.Empty(server);
    Assert.Empty(told);
  }

  /// <summary>Fails when a refused act, or one with no control named, is not done by the server or not told
  /// as not by hand, or a run with no hand tells it.</summary>
  [Theory]
  [InlineData(true, true, "no window is open")]
  [InlineData(true, false, "the setup names no control for the press")]
  [InlineData(false, true, null)]
  [InlineData(false, false, null)]
  public void A_window_act_left_to_the_server_is_told(
    bool joined,
    bool named,
    string? reason
  ) {
    _hand.Next.Refuse("no window is open");

    var (server, told) = ActOn(joined ? _play : null, named);

    Assert.Equal(["server"], server);
    Assert.Equal(reason == null ? [] : new[] { reason }, told);
  }

  /// <summary>Fails when a hand that works no control presses, or the refusal is lost.</summary>
  [Fact]
  public void A_hand_without_window_controls_refuses_them() {
    IScenarioHand plain = new PlainHand();

    Assert.Equal(
      "the hand works no window control",
      plain.Press(new BlockPos(0), [new HandClick("add")]).Unable
    );
    Assert.Equal(
      "the hand works no crafting grid",
      plain.Lay(0, "game:stone", 1, 0).Unable
    );
    Assert.Equal("the hand works no crafting grid", plain.Make(0).Unable);
  }

  /// <summary>Fails when a stack is laid before the grid holds all of it, or a product is taken before it is
  /// in the hand.</summary>
  [Fact]
  public void The_grid_is_followed_on_the_server() {
    _hand.Next.Finish();
    _side.Carried = 2;
    Assert.Equal(
      3,
      Drive(
        _play.Lay(0, "game:stone", 2, 4),
        t => {
          if (t == 2)
            _side.Grid[4] = 2;
          if (t == 3)
            _side.Carried = 0;
        }
      )
    );
    Assert.Equal(
      2,
      Drive(
        _play.Make(0),
        t => {
          if (t == 2)
            _side.Holding = 1;
        }
      )
    );
    Assert.Equal(["lay", "make"], _hand.Asked);
  }

  /// <summary>Fails when a control's row, code, zone or text is dropped, or a malformed one is let
  /// by.</summary>
  [Fact]
  public void The_controls_of_a_press_are_read() {
    Assert.Equal(
      [
        new HandClick("add"),
        new HandClick("tabs") { Row = 1 },
        new HandClick("order") { Code = "game:stone", Zone = "tick" },
        new HandClick("title") { Text = "Wheel" },
      ],
      WindowStep.Clicks(
        JArray.Parse(
          """
          ["add", {"in":"tabs","row":1}, {"in":"order","row":"game:stone","zone":"tick"},
           {"in":"title","text":"Wheel"}]
          """
        )
      )
    );
    foreach (
      string body in new[]
      {
        "[]",
        "\"add\"",
        "[1]",
        "[{\"row\":1}]",
        "[{\"in\":\"a\",\"at\":1}]",
      }
    )
      Assert.Throws<StepFailure>(() => WindowStep.Clicks(JToken.Parse(body)));
  }

  private static HandAct Offers(string? code, string? line = null) {
    var act = new HandAct();
    act.Finish(offered: code, line: line);
    return act;
  }

  /// <summary>Fails when the fix is clicked before the client offers the wanted placement, or without
  /// sneak.</summary>
  [Fact]
  public void An_assembly_steps_without_sneak_to_its_candidate_and_fixes_with_it() {
    _hand.Acts.Enqueue(Offers("a"));
    _hand.Acts.Enqueue(Offers("b"));
    _hand.Acts.Enqueue(Offers("c"));
    _hand.Acts.Enqueue(Offers("c"));
    Drive(_play.Assemble(Aim, "c"), _ => _side.Answers.Add(null));
    Assert.Equal(
      ["look", "start", "stop", "start", "stop", "start", "stop"],
      _hand.Asked
    );
    Assert.Equal([0, 0, 1], _hand.Aims.Select(a => a.Keys.Count));
    Assert.Equal("sneak", _hand.Aims[2].Keys[0]);
    Assert.Null(_play.Refused);
    Assert.Null(_play.Unable);
  }

  /// <summary>Fails when a candidate the client never offers is clicked in, or the steps do not
  /// end.</summary>
  [Fact]
  public void An_assembly_whose_candidate_is_never_offered_is_not_fixed() {
    _hand.Next = Offers("a");
    Drive(_play.Assemble(Aim, "c"));
    Assert.Equal(HandPlay.MostOffers, _hand.Aims.Count);
    Assert.All(_hand.Aims, a => Assert.Empty(a.Keys));
    Assert.Equal("the client offers a, not c", _play.Unable);
  }

  /// <summary>Fails when the server's refusal is dropped or the act does not wait for the
  /// server.</summary>
  [Fact]
  public void An_assembly_takes_the_servers_refusal() {
    _hand.Next = Offers(null);
    int ticks = Drive(
      _play.Assemble(Aim, null),
      t => {
        if (t == 2)
          _side.Answers.Add(new AssemblyResult { Code = "no", Args = ["x"] });
      }
    );
    Assert.Equal(2, ticks);
    Assert.Equal(("no", "no x"), _play.Refused);
  }

  /// <summary>Fails when a refusal the client shows without sending waits for the server.</summary>
  [Fact]
  public void An_assembly_the_client_refuses_takes_its_line() {
    _hand.Next = Offers(null, "needstool");
    Assert.Equal(0, Drive(_play.Assemble(Aim, null)));
    Assert.Equal(("needstool", "needstool"), _play.Refused);
  }

  /// <summary>Fails when the click that takes a cap off holds sneak.</summary>
  [Fact]
  public void An_act_without_sneak_is_one_plain_click() {
    _hand.Next = Offers(null);
    Drive(
      _play.Assemble(Aim, null, sneak: false),
      _ => _side.Answers.Add(null)
    );
    Assert.Empty(Assert.Single(_hand.Aims).Keys);
    Assert.Null(_play.Refused);
  }

  /// <summary>Fails when the hand is asked for an end the ground covers, or left out of one in the
  /// open.</summary>
  [Fact]
  public void A_cap_end_against_a_solid_block_is_out_of_the_hands_reach() {
    var world = new TestWorld();
    var rock = TestBlocks.Configure(new Block(), "test:rock", 1);
    rock.SideSolid = new SmallBoolArray(1 << BlockFacing.UP.Index);
    BlockPos pipe = new(0, 1, 0);
    world.Place(pipe.DownCopy(), rock);

    Assert.Equal(
      "the down end lies against test:rock",
      CapStep.Covered(world.Accessor, pipe, BlockFacing.DOWN)
    );
    Assert.Null(CapStep.Covered(world.Accessor, pipe, BlockFacing.UP));
  }

  /// <summary>Fails when a use the block answered is refused, or one nothing answered passes.</summary>
  [Theory]
  [InlineData(HandSent.Item, true, true)]
  [InlineData(HandSent.Block, true, true)]
  [InlineData(HandSent.Block, false, false)]
  [InlineData(HandSent.Item, false, false)]
  [InlineData(HandSent.Placement, true, false)]
  [InlineData(HandSent.Nothing, false, false)]
  public void A_use_is_taken_by_the_item_or_the_block_that_answered(
    HandSent sent,
    bool answered,
    bool taken
  ) => Assert.Equal(taken, UseStep.Taken(sent, answered));

  private sealed class HandCraft {
    public DummySlot Active { get; } = new();
    public IPlayerInventoryManager Manager { get; } =
      Substitute.For<IPlayerInventoryManager>();
    public InventoryGeneric Grid { get; }
    public CraftOrder Order { get; }
    public ItemStack Kept { get; }
    public ItemStack Product { get; }
    public List<ItemStack> Made { get; } = [];

    public HandCraft(LiveFixture live) {
      live.Test.RegisterItem("test:plank");
      live.Test.RegisterItem("test:saw");
      CraftInput Input(int slot, string code, bool tool) {
        var ingredient = new CraftingRecipeIngredient {
          Code = new AssetLocation(code),
          Type = EnumItemClass.Item,
          Quantity = 1,
          IsTool = tool,
        };
        ingredient.Resolve(live.Test.World, "test");
        return new CraftInput(slot, code, ingredient);
      }
      Kept = new ItemStack(live.Test.RegisterItem("test:kept"));
      Product = new ItemStack(live.Test.RegisterItem("test:board"));
      Active.Itemstack = Kept;
      Manager.ActiveHotbarSlot.Returns(Active);
      Manager.ActiveHotbarSlotNumber.Returns(4);
      Grid = new InventoryGeneric(10, "grid", null, live.Test.Api);
      Order = new CraftOrder(
        "test:board",
        [Input(0, "test:plank", false), Input(1, "test:saw", true)],
        null,
        null,
        [],
        Product
      );
    }
  }

  private IEnumerable<bool> CraftBy(HandCraft craft) =>
    CraftStep.CraftByHand(
      _live.Context,
      _play,
      craft.Manager,
      stack => craft.Active.Itemstack = stack,
      craft.Grid,
      craft.Order,
      null,
      craft.Made
    );

  /// <summary>Fails when an input is laid elsewhere, the product stays in the hand, the tool stays in the
  /// grid or the hand does not get its stack back.</summary>
  [Fact]
  public void A_craft_by_the_hand_lays_the_bill_and_takes_the_product() {
    var craft = new HandCraft(_live);
    _hand.Next.Finish();
    var laid = new List<string>();

    Drive(
      CraftBy(craft),
      _ => {
        ItemStack? held = craft.Active.Itemstack;
        int cell = laid.Count;
        if (held != null && held != craft.Product && cell < 2) {
          laid.Add(held.Collectible.Code.ToString());
          craft.Grid[cell].Itemstack = held;
          craft.Active.Itemstack = null;
          _side.Grid[cell] = held.StackSize;
          if (cell == 1)
            craft.Grid[9].Itemstack = craft.Product.Clone();
        } else if (_hand.Asked.Contains("make")) {
          craft.Active.Itemstack = craft.Product.Clone();
          _side.Holding = 1;
        }
      }
    );

    Assert.Equal(["test:plank", "test:saw"], laid);
    Assert.Equal(["lay", "lay", "make"], _hand.Asked);
    Assert.Equal(
      "test:board",
      Assert.Single(craft.Made).Collectible.Code.ToString()
    );
    Assert.False(craft.Grid[0].Empty);
    Assert.True(craft.Grid[1].Empty);
    Assert.Same(craft.Kept, craft.Active.Itemstack);
  }

  /// <summary>Fails when a refused lay goes on to the next input, or the hand does not get its stack
  /// back.</summary>
  [Fact]
  public void A_craft_the_hand_refuses_stops_at_that_input() {
    var craft = new HandCraft(_live);
    _hand.Next.Refuse("no grid");

    Drive(CraftBy(craft));

    Assert.Equal("no grid", _play.Unable);
    Assert.Equal(["lay"], _hand.Asked);
    Assert.Empty(craft.Made);
    Assert.Same(craft.Kept, craft.Active.Itemstack);
  }

  /// <summary>Fails when a bill the grid finds no recipe for is taken.</summary>
  [Fact]
  public void A_craft_with_no_product_in_the_grid_fails() {
    var craft = new HandCraft(_live);
    _hand.Next.Finish();
    int laid = 0;

    var failure = Assert.Throws<StepFailure>(() =>
      Drive(
        CraftBy(craft),
        _ => {
          _side.Grid[laid] = 1;
          laid++;
        }
      )
    );

    Assert.Equal(
      "the crafting grid finds no recipe for the bill of test:board.",
      failure.Message
    );
    Assert.DoesNotContain("make", _hand.Asked);
    Assert.Same(craft.Kept, craft.Active.Itemstack);
  }
}
