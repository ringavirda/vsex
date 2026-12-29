using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The turret's pass: the end it rests at, the take-out and a reload mid-pass.</summary>
[Collection(IiexWorldCollection.Name)]
public class LatheMountPassWalkTests(IiexWorld shared)
  : LatheMountPassKit(shared) {
  // Fails when the take-out sends the tailstock home (mutant: TakeFromChuck clears _setFor) or moves the turret off its
  // rest frame.
  [Fact]
  public void Take_out_leaves_the_tailstock_set_at_its_pose_and_the_next_piece_mounts() {
    LatheStationTests.Stand s = Stood();
    _lathe.Turn(s);
    _lathe.Mount(s);
    Settle();
    Assert.Equal(LathePose.WindInFrames, s.Lathe.Frame);

    s.Lathe.TakeFromChuck();
    Settle();

    Assert.Equal(Blank, s.Lathe.SetFor);
    Assert.Equal(LathePose.WindInFrames, s.Lathe.Frame);
    Assert.Equal("feed-l1", s.Lathe.CurrentPose.Rest);
    Assert.Equal(LatheRefusal.None, s.Lathe.Mount(Slot(Blank)));
  }

  // Fails when a finished pass does not leave the turret at the far end (mutant: OnJobDone flips nothing), or the next
  // piece cuts forward from there (same mutant) instead of back.
  [Fact]
  public void A_finished_pass_leaves_the_turret_at_the_far_end_and_the_next_cuts_back() {
    LatheStationTests.Stand s = AtTheFarEnd();
    Assert.Equal(LathePose.FeedLastFrame, s.Lathe.Frame, 3);

    _lathe.Mount(s);
    _lathe.Turn(s);
    _lathe.WindIn(s);
    Assert.Equal(LathePose.FeedLastFrame, s.Lathe.Frame, 3);
    TestPlayer player = _lathe.Player();
    Assert.True(_lathe.Start(s, player, BlockLathe.TurretControl));
    for (int i = 0; i < 8; i++) {
      _lathe.Step(s, player, BlockLathe.TurretControl);
      _lathe.World.FireBlockEntityTicks(0.25f);
    }

    Assert.True(s.Lathe.Progress > 0d);
    Assert.True(s.Lathe.Frame < LathePose.FeedLastFrame);
    Assert.True(
      s.Lathe.Frame >= LathePose.PassFrame((float)s.Lathe.Progress, true)
    );
  }

  // Fails when the far end is not reset by a pose change (mutant: SetPose keeps _far) or the tailstock winds while the
  // turret is still out (mutant: Target returns 0 whatever the end).
  [Fact]
  public void A_pose_change_sends_the_turret_home_before_the_tailstock_moves() {
    LatheStationTests.Stand s = AtTheFarEnd();

    s.Lathe.SetPose(_lathe.Stack(Other));
    _lathe.World.FireBlockEntityTicks(0.25f);

    Assert.Equal("feed-l1", s.Lathe.ShownClip);
    Assert.InRange(s.Lathe.Frame, 100f, 110f);
    Settle();
    Assert.Equal("feed-l4", s.Lathe.ShownClip);
    Assert.Equal(LathePose.WindInFrames, s.Lathe.Frame, 3);
    Assert.False(s.Lathe.Far);
  }

  // Fails when a take-out leaves the turret where it stood (mutant: Target returns _frame for a set lathe with no
  // piece) or runs it to the wrong end (mutant: the end ignores _far).
  [Theory]
  [InlineData(false, 20f)]
  [InlineData(true, 119f)]
  public void Take_out_mid_pass_runs_the_turret_back_to_its_start_end(
    bool far,
    float end
  ) {
    (LatheStationTests.Stand s, TestPlayer player) = PartCut(far);
    Assert.NotEqual(end, s.Lathe.Frame);

    s.Lathe.TakeFromChuck();
    _lathe.Stop(s, player, BlockLathe.TurretControl);
    _lathe.Second(3);

    Assert.Equal(end, s.Lathe.Frame, 3);
    Assert.Equal(far, s.Lathe.Far);
    Assert.Equal(Blank, s.Lathe.SetFor);
  }

  // Fails when a reload restores the saved frame and glides to the pass (mutant: BeforeCut glides inside a pass).
  [Fact]
  public void Reload_mid_pass_stands_at_the_pass_frame() {
    (LatheStationTests.Stand s, _) = PartCut(false);
    var saved = new TreeAttribute();
    s.Lathe.ToTreeAttributes(saved);
    saved.SetFloat("latheFrame", LathePose.WindInFrames);

    LatheStationTests.Stand again = _lathe.Reloaded(
      saved,
      LatheStationTests.Job(Blank, Turned, clip: "feed-l1"),
      LatheStationTests.Job(Other, OtherTurned, clip: "feed-l4")
    );
    _lathe.World.FireBlockEntityTicks(0.25f);

    Assert.True(again.Lathe.Progress > 0.2);
    Assert.False(again.Lathe.Far);
    Assert.Equal(
      LathePose.PassFrame((float)again.Lathe.Progress, false),
      again.Lathe.Frame,
      3
    );
  }

  // Fails when the pose keys do not persist (mutant: latheSetFor or latheFar dropped from DeclareState).
  [Fact]
  public void The_set_key_is_written_only_when_set_and_the_end_always() {
    LatheStationTests.Stand s = Stood();
    var home = new TreeAttribute();
    s.Lathe.ToTreeAttributes(home);

    s.Lathe.SetPose(_lathe.Stack(Blank));
    var set = new TreeAttribute();
    s.Lathe.ToTreeAttributes(set);

    Assert.False(home.HasAttribute("latheSetFor"));
    Assert.True(home.HasAttribute("latheFar"));
    Assert.Equal(Blank, set.GetString("latheSetFor"));
    Assert.False(set.GetBool("latheFar", true));
  }

  // Fails when a roller clip swaps only at frame 0 (mutant: Due's twin arm dropped) or anywhere in the cut (mutant:
  // the frame limits dropped).
  [Fact]
  public void Twin_clips_swap_in_place_at_an_end_and_not_mid_pass() {
    LatheStationTests.Stand s = _lathe.Stood(
      true,
      LatheStationTests.Job(Blank, Turned, "roll-a", "feed-l1"),
      LatheStationTests.Job(Blank, OtherTurned, "roll-b", "feed-l4")
    );
    s.Lathe.SetPose(_lathe.Stack(Blank));
    ReflectionHelpers.SetField(s.Lathe, "_active", "feed-l4");
    s.Lathe.Retarget(s.Lathe.CurrentPose);

    ReflectionHelpers.SetField(s.Lathe, "_frame", 60f);
    Assert.Null(s.Lathe.Due());

    foreach (float end in new[] { 20f, LathePose.FeedLastFrame }) {
      ReflectionHelpers.SetField(s.Lathe, "_frame", end);
      Assert.Equal("feed-l1", s.Lathe.Due());
      s.Lathe.Shown("feed-l1");
      Assert.Equal(end, s.Lathe.Frame);
      ReflectionHelpers.SetField(s.Lathe, "_active", "feed-l4");
    }
  }
}
