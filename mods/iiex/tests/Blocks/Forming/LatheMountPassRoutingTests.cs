using System.Linq;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Machining;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The clicks of the two-step mount: what the handwheel and the chuck do with a held piece, a sneak or an
/// empty hand, and the help each shows.</summary>
[Collection(IiexWorldCollection.Name)]
public class LatheMountPassRoutingTests(IiexWorld shared)
  : LatheMountPassKit(shared) {
  private TestPlayer Holding(string code, bool sneak = false) {
    TestPlayer player = _lathe.Player(_lathe.Stack(code));
    player.Sneaking = sneak;
    return player;
  }

  private TestPlayer Empty(bool sneak = false) {
    TestPlayer player = _lathe.Player();
    player.Sneaking = sneak;
    return player;
  }

  private static void Refused(TestPlayer player, string code) =>
    player
      .ServerPlayer!.Received()
      .SendIngameError(code, Arg.Any<string>(), Arg.Any<object[]>());

  private string[] Lines(
    LatheStationTests.Stand s,
    TestPlayer player,
    string control
  ) =>
    [
      .. ((IFillerInteractionTarget)s.Block)
        .GetFillerInteractionHelp(
          _lathe.World.World,
          LatheStationTests.Aim(s, control),
          player.Player,
          s.Pos
        )
        .Select(h => h.ActionLangCode),
    ];

  // Fails when the first click mounts (mutant: UseTailstock calls Mount before SetPose).
  [Fact]
  public void A_tailstock_click_with_a_piece_sets_its_pose_and_mounts_nothing() {
    LatheStationTests.Stand s = Stood();
    TestPlayer player = Holding(Blank);

    Assert.True(_lathe.Start(s, player, BlockLathe.TailstockControl));

    Assert.Equal(Blank, s.Lathe.SetFor);
    Assert.Null(Piece(s));
    Assert.Equal(1, player.ActiveSlot.Itemstack!.StackSize);
  }

  // Fails when the tailstock only ever sets (mutant: UseTailstock drops the MountsAtTailstock branch), or the chuck
  // waits for the wind (mutant: Mount requires frame 0).
  [Theory]
  [InlineData(BlockLathe.TailstockControl)]
  [InlineData(BlockLathe.ChuckControl)]
  public void A_second_click_with_that_piece_mounts_it(string control) {
    LatheStationTests.Stand s = Stood();
    Assert.True(_lathe.Start(s, Holding(Blank), BlockLathe.TailstockControl));
    TestPlayer player = Holding(Blank);

    Assert.True(_lathe.Start(s, player, control));

    Assert.Equal(Blank, Piece(s));
    Assert.Null(player.ActiveSlot.Itemstack);
  }

  // Fails when the mount click goes on to feed (mutant: HeldControl drops the _clicked test).
  [Fact]
  public void Holding_on_after_the_mount_click_feeds_nothing() {
    LatheStationTests.Stand s = Stood();
    _lathe.Turn(s);
    _lathe.Start(s, Holding(Blank), BlockLathe.TailstockControl);
    TestPlayer player = Holding(Blank);
    Assert.True(_lathe.Start(s, player, BlockLathe.TailstockControl));
    Assert.Equal(Blank, Piece(s));
    _lathe.WindIn(s);

    for (int i = 0; i < 8; i++) {
      Assert.False(_lathe.Step(s, player, BlockLathe.TailstockControl));
      _lathe.Second();
    }

    Assert.Equal(0d, s.Lathe.Progress);
    Assert.False(s.Lathe.IsRunning);
  }

  // Fails when a press on a mounted handwheel is a set click (mutant: the Mounted test dropped from UseTailstock).
  [Theory]
  [InlineData(Blank)]
  [InlineData(Other)]
  [InlineData(null)]
  public void A_plain_hold_on_the_tailstock_still_feeds(string? held) {
    LatheStationTests.Stand s = Stood();
    _lathe.Mount(s);
    _lathe.Turn(s);
    _lathe.WindIn(s);
    TestPlayer player = held == null ? Empty() : Holding(held);

    Assert.True(_lathe.Start(s, player, BlockLathe.TailstockControl));
    for (int i = 0; i < 4; i++) {
      Assert.True(_lathe.Step(s, player, BlockLathe.TailstockControl));
      _lathe.Second();
    }

    Assert.True(s.Lathe.Progress > 0d);
    Assert.Equal(Blank, s.Lathe.SetFor);
  }

  // Fails when a plain empty hand sends it home (mutant: UseTailstock drops the sneak test), or a sneak does nothing.
  [Theory]
  [InlineData(true, true)]
  [InlineData(false, false)]
  public void Sneak_with_an_empty_hand_sends_the_tailstock_home(
    bool sneak,
    bool home
  ) {
    LatheStationTests.Stand s = Stood();
    s.Lathe.SetPose(_lathe.Stack(Blank));

    Assert.Equal(
      home,
      _lathe.Start(s, Empty(sneak), BlockLathe.TailstockControl)
    );

    Assert.Equal(home ? null : Blank, s.Lathe.SetFor);
  }

  // Fails when a lathe already home answers a sneak (mutant: the SetFor test dropped from UseTailstock).
  [Fact]
  public void Sneak_at_home_does_nothing() {
    LatheStationTests.Stand s = Stood();

    Assert.False(_lathe.Start(s, Empty(true), BlockLathe.TailstockControl));
  }

  // Fails when home goes under a mounted piece (mutant: SendHome's mounted guard dropped), or says nothing (mutant: the
  // refusal not sent).
  [Fact]
  public void Home_is_refused_with_a_message_while_a_piece_is_mounted() {
    LatheStationTests.Stand s = Stood();
    _lathe.Mount(s);
    TestPlayer player = Empty(true);

    Assert.True(_lathe.Start(s, player, BlockLathe.TailstockControl));

    Assert.Equal(Blank, s.Lathe.SetFor);
    Assert.Equal(Blank, Piece(s));
    Refused(player, "iiex-lathe-homemounted");
  }

  // Fails when the turret answers the home click (mutant: the turret routed to UseTailstock).
  [Fact]
  public void The_turret_has_no_home_action() {
    LatheStationTests.Stand s = Stood();
    s.Lathe.SetPose(_lathe.Stack(Blank));

    _lathe.Start(s, Empty(true), BlockLathe.TurretControl);

    Assert.Equal(Blank, s.Lathe.SetFor);
  }

  // Fails when a piece no job works sets or passes silently (mutant: UseTailstock drops its refusal).
  [Theory]
  [InlineData(BlockLathe.TailstockControl)]
  [InlineData(BlockLathe.ChuckControl)]
  public void A_piece_with_no_job_is_refused_with_its_name(string control) {
    LatheStationTests.Stand s = Stood();
    _lathe.Stack(Chips);
    TestPlayer player = Holding(Chips);

    Assert.True(_lathe.Start(s, player, control));

    Assert.Null(s.Lathe.SetFor);
    Assert.Null(Piece(s));
    player
      .ServerPlayer!.Received()
      .SendIngameError(
        "iiex-lathe-nojob",
        Arg.Any<string>(),
        Arg.Is<object[]>(a => a.Length == 1 && (string)a[0] != "")
      );
  }

  // Fails when the chuck mounts a piece the tailstock is not set for (mutant: Mount's SetFirst refusal dropped), or says
  // another thing (mutant: SetFirst mapped to the occupied message).
  [Theory]
  [InlineData(null)]
  [InlineData(Other)]
  public void A_piece_is_refused_at_the_chuck_until_the_tailstock_is_set(
    string? setFor
  ) {
    LatheStationTests.Stand s = Stood();
    if (setFor != null)
      s.Lathe.SetPose(_lathe.Stack(setFor));
    TestPlayer player = Holding(Blank);

    Assert.True(_lathe.Start(s, player, BlockLathe.ChuckControl));

    Assert.Null(Piece(s));
    Assert.Equal(1, player.ActiveSlot.Itemstack!.StackSize);
    Refused(player, "iiex-lathe-setfirst");
  }

  // Fails when a differing piece at the tailstock keeps the old pose (mutant: SetPose returns while a key is set).
  [Fact]
  public void A_different_piece_at_the_tailstock_changes_the_pose() {
    LatheStationTests.Stand s = Stood();
    s.Lathe.SetPose(_lathe.Stack(Blank));

    Assert.True(_lathe.Start(s, Holding(Other), BlockLathe.TailstockControl));

    Assert.Equal(Other, s.Lathe.SetFor);
    Assert.Null(Piece(s));
  }

  // Fails when a faceplate piece needs the pose first (mutant: MountsAtTailstock drops the centre-out test).
  [Fact]
  public void A_faceplate_piece_mounts_on_one_tailstock_click() {
    MachiningJob bush = TestCuts.Shipped.All.Single(j =>
      j.Matches("turn", Slug)
    );
    LatheStationTests.Stand s = _lathe.Stood(true, bush);

    Assert.True(_lathe.Start(s, Holding(Slug), BlockLathe.TailstockControl));

    Assert.Equal(Slug, Piece(s));
  }
}
