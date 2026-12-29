using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Energy.Belts;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins what the belt in hand shows: the held end, the strap a second click would string, and the line.</summary>
public class BeltAimTests {
  private static readonly BlockPos A = new(10, 10, 10);
  private static readonly BlockPos B = new(13, 10, 10);
  private static readonly BlockPos C = new(10, 13, 10);

  private static BlockSelection At(BlockPos pos) =>
    new() { Position = pos.Copy() };

  private static BeltAim? Aim(
    ItemBeltTests.Rig rig,
    BlockPos aimed,
    bool shift,
    BeltAnswers? answers = null
  ) =>
    ItemBelt.Aim(
      rig.World.World,
      rig.Player.ActiveSlot,
      At(aimed),
      shift,
      answers
    );

  private static BeltAnswers Wire(ItemBeltTests.Rig rig, out TestChannels ch) {
    ch = rig.World.Channels(BeltAimSystem.ChannelName);
    ch.Sender.Entity.Pos.SetPos(A.X + 0.5, A.Y + 0.5, A.Z + 0.5);
    BeltAimSystem.Serve(ch.Server, rig.World.World);
    return BeltAimSystem.Listen(ch.Client);
  }

  // Wiring the channel makes a second player of the uid, which the click's error then goes to.
  private static void AssertRefused(TestChannels ch, string code) =>
    ch
      .Sender.Received()
      .SendIngameError(code, Arg.Any<string>(), Arg.Any<object[]>());

  private static void LayRing(ItemBeltTests.Rig rig) {
    rig.World.PlaceMemberBlock(A.AddCopy(0, 0, 1), "mpshaft", "ne", 810);
    rig.World.PlaceMemberBlock(A.AddCopy(1, 0, 1), "mpshaft", "we", 811);
    rig.World.PlaceMemberBlock(A.AddCopy(2, 0, 1), "mpshaft", "we", 812);
    rig.World.PlaceMemberBlock(B.AddCopy(0, 0, 1), "mpshaft", "wn", 813);
    Assert.Same(rig.World.NetworkAt(A), rig.World.NetworkAt(B));
  }

  private static BeltKey Key(int heldX, int aimedX, bool crossed = false) =>
    new(new BlockPos(heldX, 10, 10), new BlockPos(aimedX, 10, 10), crossed);

  private static BeltAimAnswer Reply(BeltKey key, string code) =>
    new() {
      HeldX = key.Held.X,
      HeldY = key.Held.Y,
      HeldZ = key.Held.Z,
      AimedX = key.Aimed.X,
      AimedY = key.Aimed.Y,
      AimedZ = key.Aimed.Z,
      Crossed = key.Crossed,
      Code = code,
    };

  private static string Refusal(string code) => "game:ingameerror-" + code;

  // Fails when the strap ignores sneak, or draws it the wrong way round (mutant: Crossed taken as !shift; Refused always true).
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void An_accepted_aim_draws_the_strap_crossed_with_sneak(bool shift) {
    var rig = new ItemBeltTests.Rig();
    rig.Place(A, 1);
    rig.Place(B, 2);
    rig.Click(A, rig.Stack());

    BeltAim aim = Assert.NotNull(Aim(rig, B, shift));
    BeltStrap strap = Assert.NotNull(aim.Strap);

    Assert.Equal(shift, strap.Crossed);
    Assert.False(strap.Refused);
    Assert.Equal(A, strap.From.Cell);
    Assert.Equal(B, strap.To.Cell);
    Assert.Equal(2, strap.To.Size);
    Assert.Equal(ItemBelt.HeldLine, aim.Line);
  }

  // Fails when the ring fillers of a size 2 pulley block its own strap (mutant: claimed emptied in Judge's whole: false branch).
  [Fact]
  public void An_aim_across_the_ring_of_a_size_2_pulley_is_accepted() {
    var rig = new ItemBeltTests.Rig();
    rig.Place(A, 1);
    rig.Place(B, 2);
    rig.Click(A, rig.Stack());

    BeltAim aim = Assert.NotNull(Aim(rig, B, false));

    Assert.False(Assert.NotNull(aim.Strap).Refused);
    Assert.Equal(ItemBelt.HeldLine, aim.Line);
  }

  // Fails when a pair past the belt's reach is shown as fitting (mutant: Judge's path check dropped).
  [Fact]
  public void An_aim_past_the_reach_is_refused_with_its_line() {
    var rig = new ItemBeltTests.Rig();
    var far = new BlockPos(19, 10, 10);
    rig.Place(A, 1);
    rig.Place(far, 1);
    rig.Click(A, rig.Stack());

    BeltAim aim = Assert.NotNull(Aim(rig, far, false));

    Assert.True(Assert.NotNull(aim.Strap).Refused);
    Assert.Equal(Refusal(BeltPath.Reach), aim.Line);
  }

  // Fails when a block across the strap's path is not refused (mutant: Judge's path check dropped).
  [Fact]
  public void An_aim_across_a_block_in_the_path_is_refused() {
    var rig = new ItemBeltTests.Rig();
    rig.Place(A, 1);
    rig.Place(B, 1);
    rig.PlaceInPath(new BlockPos(11, 10, 10));
    rig.Click(A, rig.Stack());

    BeltAim aim = Assert.NotNull(Aim(rig, B, false));

    Assert.True(Assert.NotNull(aim.Strap).Refused);
    Assert.Equal(Refusal(BeltPath.Blocked), aim.Line);
  }

  // Fails when a pulley that carries a belt is offered a second (mutant: the far Carries check dropped).
  [Fact]
  public void An_aim_at_a_belted_pulley_is_refused_as_taken() {
    var rig = new ItemBeltTests.Rig();
    rig.Place(A, 1);
    rig.Place(B, 1);
    rig.Place(C, 1);
    rig.Click(B, rig.Stack());
    rig.Click(C);
    rig.Click(A, rig.Stack());

    BeltAim aim = Assert.NotNull(Aim(rig, B, false));

    Assert.True(Assert.NotNull(aim.Strap).Refused);
    Assert.Equal(Refusal(ItemBelt.TakenCode), aim.Line);
  }

  // Fails when the aim shows a line the click does not raise.
  [Theory]
  [InlineData("accepted", false)]
  [InlineData("accepted", true)]
  [InlineData("reach", false)]
  [InlineData("axes", false)]
  [InlineData("same", false)]
  public void The_projection_refuses_what_the_click_refuses(
    string over,
    bool shift
  ) {
    var rig = new ItemBeltTests.Rig();
    var near = rig.Place(A, 1);
    BlockPos second = over switch {
      "reach" => new BlockPos(19, 10, 10),
      "same" => A,
      _ => B,
    };
    if (over != "same")
      rig.Place(second, 1, over == "axes" ? "we" : "ns");
    rig.Click(A, rig.Stack(count: 2));
    BeltAnswers answers = Wire(rig, out TestChannels ch);

    BeltAim aim = Assert.NotNull(Aim(rig, second, shift, answers));
    rig.Click(second, sneak: shift);

    if (aim.Line == ItemBelt.HeldLine) {
      Assert.Equal(second, near.Belt.FarCell);
      return;
    }
    string code = over switch {
      "reach" => BeltPath.Reach,
      "axes" => BeltPath.NotParallel,
      _ => ItemBelt.SameCode,
    };
    Assert.Equal(Refusal(code), aim.Line);
    AssertRefused(ch, code);
  }

  // Fails when the server answers a sender out of reach of a cell (mutant: the whole distance check dropped; the held cell's dropped; the aimed cell's dropped).
  [Theory]
  [InlineData(1.5)]
  [InlineData(25.5)]
  [InlineData(100.5)]
  public void A_request_from_out_of_reach_of_a_cell_gets_no_answer(double x) {
    var rig = new ItemBeltTests.Rig();
    var far = new BlockPos(16, 10, 10);
    rig.Place(A, 1);
    rig.Place(far, 1);
    rig.Click(A, rig.Stack());
    BeltAnswers answers = Wire(rig, out TestChannels ch);
    ch.Sender.Entity.Pos.SetPos(x, 10.5, 10.5);

    Aim(rig, far, false, answers);

    Assert.Single(ch.SentToServer);
    Assert.Empty(ch.SentToClients);
  }

  // Fails when a stack with no end held shows an aim (mutant: the ReadFirst guard dropped).
  [Fact]
  public void No_first_end_shows_nothing() {
    var rig = new ItemBeltTests.Rig();
    rig.Place(A, 1);
    rig.Place(B, 1);
    rig.Player.Hold(rig.Stack());

    Assert.Null(Aim(rig, B, true));
  }

  // Fails when the mark follows the aim instead of the held end (mutant: Held taken from the aimed cell).
  [Fact]
  public void An_aim_off_a_pulley_marks_the_held_end_and_draws_no_strap() {
    var rig = new ItemBeltTests.Rig();
    rig.Place(A, 1);
    rig.Click(A, rig.Stack());

    BeltAim aim = Assert.NotNull(Aim(rig, B, true));

    Assert.Equal(A, aim.Held);
    Assert.Null(aim.Strap);
    Assert.Equal(ItemBelt.HeldLine, aim.Line);
  }

  // Fails when the server refuses a crossed belt that closes a ring that cannot turn (mutant: Judge refuses every verdict it runs whole).
  [Fact]
  public void A_belt_closing_a_ring_that_cannot_turn_is_answered_as_fitting() {
    var rig = new ItemBeltTests.Rig();
    var near = rig.Place(A, 1);
    rig.Place(B, 1);
    LayRing(rig);
    rig.Click(A, rig.Stack());

    BeltAim local = Assert.NotNull(Aim(rig, B, true));
    BeltAnswers answers = Wire(rig, out _);
    BeltAim served = Assert.NotNull(Aim(rig, B, true, answers));
    rig.Click(B, sneak: true);

    Assert.False(Assert.NotNull(local.Strap).Refused);
    Assert.False(Assert.NotNull(served.Strap).Refused);
    Assert.Equal(B, near.Belt.FarCell);
  }

  // Fails when Aim ignores the answer, or the server judges whole: false.
  [Fact]
  public void A_crossing_answers_refused_with_the_clicks_line() {
    var rig = new ItemBeltTests.Rig();
    var start = new BlockPos(10, 10, 10);
    var end = new BlockPos(14, 10, 10);
    var held = new BlockPos(11, 8, 10);
    var aimed = new BlockPos(13, 12, 10);
    rig.Place(start, 1);
    rig.Place(end, 1);
    rig.Place(held, 1);
    rig.Place(aimed, 1);
    rig.Click(start, rig.Stack(count: 2));
    rig.Click(end);
    rig.Click(held, rig.Stack());

    BeltAim local = Assert.NotNull(Aim(rig, aimed, false));
    BeltAnswers answers = Wire(rig, out TestChannels ch);
    BeltAim served = Assert.NotNull(Aim(rig, aimed, false, answers));
    rig.Click(aimed);

    Assert.False(Assert.NotNull(local.Strap).Refused);
    Assert.True(Assert.NotNull(served.Strap).Refused);
    Assert.Equal(Refusal(BeltPath.CrossBelt), served.Line);
    AssertRefused(ch, BeltPath.CrossBelt);
  }

  // Fails when the unanswered verdict skips BeltPath.Check (mutant: whole: false also skips it) or is taken as fits.
  [Fact]
  public void Before_the_answer_the_client_judges_length_and_path() {
    var ring = new ItemBeltTests.Rig();
    ring.Place(A, 1);
    ring.Place(B, 1);
    LayRing(ring);
    ring.Click(A, ring.Stack());
    var silent = new BeltAnswers(Substitute.For<IClientNetworkChannel>());

    BeltAim jam = Assert.NotNull(Aim(ring, B, true, silent));

    Assert.False(Assert.NotNull(jam.Strap).Refused);
    Assert.Equal(ItemBelt.HeldLine, jam.Line);

    var far = new BlockPos(19, 10, 10);
    var reach = new ItemBeltTests.Rig();
    reach.Place(A, 1);
    reach.Place(far, 1);
    reach.Click(A, reach.Stack());

    BeltAim past = Assert.NotNull(Aim(reach, far, false, silent));

    Assert.True(Assert.NotNull(past.Strap).Refused);
    Assert.Equal(Refusal(BeltPath.Reach), past.Line);
  }

  // Fails when Ask sends on every call (mutant: the key comparison always true).
  [Fact]
  public void One_aim_asks_once() {
    var rig = new ItemBeltTests.Rig();
    rig.Place(A, 1);
    rig.Place(B, 1);
    rig.Click(A, rig.Stack());
    BeltAnswers answers = Wire(rig, out TestChannels ch);

    Aim(rig, B, false, answers);
    Aim(rig, B, false, answers);

    Assert.Single(ch.SentToServer);
  }

  // Fails when BeltKey's comparison leaves out Crossed (mutant: Ask compares only the two cells).
  [Fact]
  public void Sneak_is_a_new_aim() {
    var rig = new ItemBeltTests.Rig();
    rig.Place(A, 1);
    rig.Place(B, 1);
    rig.Click(A, rig.Stack());
    BeltAnswers answers = Wire(rig, out TestChannels ch);

    Assert.NotNull(Aim(rig, B, false, answers));
    Assert.NotNull(Aim(rig, B, true, answers));

    Assert.Equal(2, ch.SentToServer.Count);
    answers.Receive(Reply(new BeltKey(A, B, false), BeltPath.CrossBelt));
    Assert.Equal((true, null), answers.Ask(new BeltKey(A, B, true)));
  }

  // Fails when Receive stores an answer without the key check.
  [Fact]
  public void A_late_answer_for_an_old_aim_is_ignored() {
    var answers = new BeltAnswers(Substitute.For<IClientNetworkChannel>());
    BeltKey first = Key(10, 13);
    BeltKey second = Key(10, 14);
    answers.Ask(first);
    answers.Ask(second);

    answers.Receive(Reply(first, BeltPath.CrossBelt));

    Assert.Equal((false, null), answers.Ask(second));

    answers.Receive(Reply(second, ""));

    Assert.Equal((true, null), answers.Ask(second));
  }

  // Fails when Drop is not called with no pulley aimed (mutant: the drop dropped), so a look back asks nothing.
  [Fact]
  public void Looking_away_asks_again() {
    var rig = new ItemBeltTests.Rig();
    rig.Place(A, 1);
    rig.Place(B, 1);
    rig.Click(A, rig.Stack());
    BeltAnswers answers = Wire(rig, out TestChannels ch);

    Aim(rig, B, false, answers);
    Aim(rig, C, false, answers);
    Aim(rig, B, false, answers);

    Assert.Equal(2, ch.SentToServer.Count);
  }
}
