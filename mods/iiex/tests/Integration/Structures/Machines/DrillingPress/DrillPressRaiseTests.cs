using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;
using Stand = IronIndustryExpanded.Tests.DrillPressStationTests.Stand;

namespace IronIndustryExpanded.Tests;

/// <summary>The drilling machine's feed between syncs and its raise: the clip carried on the client between cut
/// ticks, and a finished job's bit that stays down in the piece until the lever raises it.</summary>
[Collection(IiexWorldCollection.Name)]
public class DrillPressRaiseTests : IClassFixture<IiexWorld> {
  private const string Blank = DrillPressStationTests.Blank;
  private const string Drilled = DrillPressStationTests.Drilled;

  private readonly DrillPressStationTests _press;

  public DrillPressRaiseTests(IiexWorld shared) {
    _press = new DrillPressStationTests(shared);
  }

  private Stand Stood() => _press.Stood();

  private Stand Halved() => _press.Stood(turnAt: 0.5f);

  private ItemStack Stack(string code) => _press.Stack(code);

  private TestPlayer Player() => _press.Player();

  private bool Start(Stand s, TestPlayer player, string control) =>
    _press.Start(s, player, control);

  private bool Step(Stand s, TestPlayer player, string control) =>
    _press.Step(s, player, control);

  private void Stop(Stand s, TestPlayer player, string control) =>
    _press.Stop(s, player, control);

  private void Turn(Stand s) => _press.Turn(s);

  private void Second(int times = 1) => _press.Second(times);

  private static string? Piece(Stand s) => DrillPressStationTests.Piece(s);

  private WorldInteraction[] Help(Stand s, TestPlayer player, string control) =>
    _press.Help(s, player, control);

  private static string[] Codes(WorldInteraction[] lines) =>
    DrillPressStationTests.Codes(lines);

  private bool Finish(Stand s, TestPlayer player) {
    Start(s, player, BlockDrillingPress.HoldControl);
    for (int i = 0; i < 300 && Piece(s) != Drilled; i++) {
      Second();
      Step(s, player, BlockDrillingPress.HoldControl);
    }
    Stop(s, player, BlockDrillingPress.HoldControl);
    return Piece(s) == Drilled;
  }

  private Stand Done() {
    Stand s = Stood();
    s.Press.Mount(new DummySlot(Stack(Blank)));
    Turn(s);
    Assert.True(Finish(s, Player()));
    MpRunSeed.Turn(_press.World, s.Press.Drive, 0f);
    Second();
    return s;
  }

  private Stand AtHalf(out TestPlayer player) {
    Stand s = Halved();
    s.Press.Mount(new DummySlot(Stack(Blank)));
    Turn(s);
    player = Player();
    Start(s, player, BlockDrillingPress.HoldControl);
    for (int i = 0; i < 300 && !s.Press.AwaitsTurn; i++) {
      Second();
      Step(s, player, BlockDrillingPress.HoldControl);
    }
    Assert.True(s.Press.AwaitsTurn);
    return s;
  }

  private void Sync(Stand s) {
    var tree = new TreeAttribute();
    s.Press.ToTreeAttributes(tree);
    s.Press.FromTreeAttributes(tree, _press.World.World);
  }

  private float Frame(Stand s, float dt = 0.05f) {
    ((IRenderer)s.Press).OnRenderFrame(dt, EnumRenderStage.Before);
    return s.Press.FedFraction;
  }

  // Fails when the feed clip is drawn from the synced progress alone: two frames between syncs draw the same fraction
  // (mutant: OnRenderFrame does not call FeedFraction).
  [Fact]
  public void The_feed_moves_between_syncs() {
    Stand s = Stood();
    s.Press.Mount(new DummySlot(Stack(Blank)));
    Turn(s);
    TestPlayer player = Player();
    Start(s, player, BlockDrillingPress.HoldControl);
    for (int i = 0; i < 3; i++) {
      Second();
      Step(s, player, BlockDrillingPress.HoldControl);
    }
    Sync(s);
    float synced = (float)s.Press.Progress;
    Assert.True(s.Press.ProgressRate > 0f);

    float first = Frame(s);
    float second = Frame(s);

    Assert.True(first > synced, $"{first} {synced} {s.Press.ProgressRate}");
    Assert.True(second > first);
    for (int i = 0; i < 40; i++)
      Frame(s);
    Assert.Equal(
      synced + s.Press.ProgressRate * FeedCarry.DrawAheadSeconds,
      s.Press.FedFraction,
      3
    );
  }

  // Fails when a swapped piece goes on from the last piece's drawn progress (mutant: FromTreeAttributes does not reset
  // the carry when the piece changes).
  [Fact]
  public void A_swapped_piece_starts_the_carry_afresh() {
    Stand s = Done();
    Sync(s);
    Assert.Equal(1f, Frame(s), 3);
    s.Press.Raise();
    Assert.NotNull(s.Press.TakePiece());
    s.Press.Mount(new DummySlot(Stack(Blank)));

    Sync(s);

    Assert.Equal(0f, Frame(s), 3);
  }

  // Fails when a finished job lets its piece go from under the bit, or says nothing (mutant: the AwaitsRaise guard
  // dropped from TakePiece; mutant: the iiex-drillpress-raise error not sent).
  [Fact]
  public void A_finished_drill_holds_the_piece_and_says_to_raise_it() {
    Stand s = Done();
    Assert.True(s.Press.AwaitsRaise);
    TestPlayer empty = Player();

    Assert.True(Start(s, empty, BlockDrillingPress.BedControl));

    Assert.Equal(Drilled, Piece(s));
    empty
      .ServerPlayer!.Received()
      .SendIngameError(
        "iiex-drillpress-raise",
        Arg.Any<string>(),
        Arg.Any<object[]>()
      );
  }

  // Fails when the lever click on a finished job raises nothing, or asks the drive for it (mutant: the lever calls Hold
  // on a finished job, not Raise).
  [Fact]
  public void One_click_on_the_lever_raises_a_finished_drill_without_a_drive() {
    Stand s = Done();

    Assert.True(Start(s, Player(), BlockDrillingPress.HoldControl));

    Assert.False(s.Press.AwaitsRaise);
    Assert.Equal(Drilled, Piece(s));
    Assert.True(Start(s, Player(), BlockDrillingPress.BedControl));
    Assert.Null(Piece(s));
  }

  // Fails when a held lever keeps feeding a finished job (mutant: OnFillerInteractStep holds without the IsDone guard).
  [Fact]
  public void A_step_on_the_lever_of_a_finished_drill_holds_nothing() {
    Stand s = Done();
    TestPlayer player = Player();
    Start(s, player, BlockDrillingPress.HoldControl);

    Assert.True(Step(s, player, BlockDrillingPress.HoldControl));

    Assert.False(s.Press.IsRunning);
  }

  // Fails when the prompt offers the feed on a done job, or the raise at another time (mutant: the feed line's IsDone
  // guard dropped).
  [Fact]
  public void The_lever_prompt_follows_the_job() {
    Stand s = Stood();
    TestPlayer player = Player();
    Assert.Empty(Help(s, player, BlockDrillingPress.HoldControl));

    s.Press.Mount(new DummySlot(Stack(Blank)));
    Assert.Equal(
      ["iiex:drillpress-help-feed"],
      Codes(Help(s, player, BlockDrillingPress.HoldControl))
    );

    Turn(s);
    Finish(s, player);
    Assert.Equal(
      ["iiex:drillpress-help-raise"],
      Codes(Help(s, player, BlockDrillingPress.HoldControl))
    );
    Assert.Empty(Help(s, player, BlockDrillingPress.BedControl));

    s.Press.Raise();
    Assert.Empty(Help(s, player, BlockDrillingPress.HoldControl));
    Assert.Equal(
      ["iiex:drillpress-help-takework"],
      Codes(Help(s, player, BlockDrillingPress.BedControl))
    );
  }

  // Fails when the down state is not saved and synced (mutant: the drillDown line dropped from DeclareState): a tree
  // written while down brings it back after the raise.
  [Fact]
  public void The_down_state_is_saved_and_synced() {
    Stand s = Done();
    var tree = new TreeAttribute();
    s.Press.ToTreeAttributes(tree);
    s.Press.Raise();
    Assert.False(s.Press.AwaitsRaise);

    s.Press.FromTreeAttributes(tree, _press.World.World);

    Assert.True(s.Press.AwaitsRaise);
  }

  // Fails when a finished piece saved before the state existed stands stuck down (mutant: AwaitsRaise reads IsDone
  // alone).
  [Fact]
  public void A_finished_piece_with_no_saved_state_is_raised() {
    Stand s = Stood();
    s.Press.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack = Stack(
      Drilled
    );

    Assert.True(s.Press.IsDone);
    Assert.False(s.Press.AwaitsRaise);
    Assert.Equal(0f, Frame(s));
    Assert.Equal(Drilled, s.Press.TakePiece()!.Collectible.Code.ToString());
  }

  // Fails when the bit leaves a finished piece on its own, or does not run up after the click (mutant: IsRaised true
  // while down; mutant: IsRaised false once raised).
  [Fact]
  public void The_bit_stays_down_until_raised_and_then_runs_up() {
    Stand s = Done();
    Sync(s);
    for (int i = 0; i < 40; i++)
      Assert.Equal(1f, Frame(s), 3);

    s.Press.Raise();
    Sync(s);
    float last = 1f;
    for (int i = 0; i < 15; i++) {
      float now = Frame(s, 0.1f);
      Assert.True(now < last);
      last = now;
    }

    Assert.Equal(0f, Frame(s, 0.1f), 3);
  }

  // Fails when the done line still says to take the piece out while the bit is down (mutant: DoneInfoKey not
  // overridden).
  [Fact]
  public void The_info_line_of_a_finished_drill_says_to_raise_it() {
    Stand s = Done();
    Assert.Contains("drillpress-info-raise", s.Press.InfoLine());

    s.Press.Raise();

    Assert.Contains("machine-tool-info-done", s.Press.InfoLine());
  }

  // Fails when the cut stops at the half with the bit up (mutant: OnTurnDue does not set the bit down); fails when a held
  // lever goes on feeding a piece that waits to be turned (mutant: OnFillerInteractStep holds on IsDone alone).
  [Fact]
  public void The_bit_stays_down_at_the_half_while_the_feed_is_held() {
    Stand s = AtHalf(out TestPlayer player);

    for (int i = 0; i < 3; i++) {
      Second();
      Step(s, player, BlockDrillingPress.HoldControl);
    }

    Assert.True(s.Press.AwaitsRaise);
    Assert.False(s.Press.IsTurned);
    Assert.Equal(0.5d, s.Press.Progress, 6);
    Assert.Equal(Blank, Piece(s));
    Assert.False(s.Press.IsRunning);
    Assert.Contains("drillpress-info-raiseturn", s.Press.InfoLine());
  }

  // Fails when a click with the bit down turns the piece (mutant: TurnOver does not test AwaitsRaise); fails when the
  // refusal says nothing (mutant: the iiex-drillpress-raiseturn error not sent).
  [Fact]
  public void A_click_with_the_bit_down_is_refused_with_the_raise_and_turn_text() {
    Stand s = AtHalf(out _);
    TestPlayer empty = Player();

    Assert.True(Start(s, empty, BlockDrillingPress.BedControl));

    Assert.False(s.Press.IsTurned);
    Assert.Equal(Blank, Piece(s));
    empty
      .ServerPlayer!.Received()
      .SendIngameError(
        "iiex-drillpress-raiseturn",
        Arg.Any<string>(),
        Arg.Any<object[]>()
      );
  }

  // Fails when the click after the raise takes the piece out instead of turning it (mutant: the AwaitsTurn branch of
  // the bed click removed); fails when the second half does not bore through (mutant: TurnOver does not set the state).
  [Fact]
  public void Raising_then_clicking_turns_the_piece_and_the_second_half_bores_through() {
    Stand s = AtHalf(out TestPlayer player);
    Assert.True(Start(s, player, BlockDrillingPress.HoldControl));
    Assert.False(s.Press.AwaitsRaise);

    Assert.True(Start(s, Player(), BlockDrillingPress.BedControl));

    Assert.True(s.Press.IsTurned);
    Assert.False(s.Press.AwaitsTurn);
    Assert.Equal(Blank, Piece(s));
    Second(2);
    Assert.True(Finish(s, player));
  }

  // Fails when the cut goes on while the piece turns over (mutant: BeforeCut answers true); fails when the piece can be
  // taken out meanwhile (mutant: the IsTurning guard of the bed click removed).
  [Fact]
  public void Nothing_cuts_and_nothing_comes_out_during_the_second_it_turns() {
    Stand s = AtHalf(out TestPlayer player);
    Start(s, player, BlockDrillingPress.HoldControl);
    Start(s, Player(), BlockDrillingPress.BedControl);
    Assert.True(s.Press.IsTurning);

    Assert.True(Start(s, Player(), BlockDrillingPress.BedControl));
    Start(s, player, BlockDrillingPress.HoldControl);
    Step(s, player, BlockDrillingPress.HoldControl);
    _press.World.FireBlockEntityTicks(0.5f);

    Assert.Equal(Blank, Piece(s));
    Assert.Equal(0.5d, s.Press.Progress, 6);
    Assert.True(s.Press.IsTurned);
  }
}
