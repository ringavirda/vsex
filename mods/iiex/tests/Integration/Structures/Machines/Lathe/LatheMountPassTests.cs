using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Machining;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The lathe's two-step mount: the tailstock is set for a piece before it mounts.</summary>
[Collection(IiexWorldCollection.Name)]
public class LatheMountPassTests(IiexWorld shared) : LatheMountPassKit(shared) {
  // Fails when the pose is not kept (mutant: SetPose returns None without writing _setFor).
  [Fact]
  public void Setting_the_pose_shows_its_clip_and_mounts_nothing() {
    LatheStationTests.Stand s = Stood();

    Assert.Equal(LatheRefusal.None, s.Lathe.SetPose(_lathe.Stack(Blank)));

    Assert.Equal(Blank, s.Lathe.SetFor);
    Assert.Null(Piece(s));
    Assert.Equal("feed-l1", s.Lathe.CurrentPose.Rest);
  }

  // Fails when a turned piece reads as no job's (mutant: PoseKey drops the lookup by a job's output).
  [Fact]
  public void A_turned_piece_sets_its_blanks_pose() {
    LatheStationTests.Stand s = Stood();

    Assert.Equal(LatheRefusal.None, s.Lathe.SetPose(_lathe.Stack(Turned)));

    Assert.Equal(Blank, s.Lathe.SetFor);
  }

  // Fails when a piece no job works sets or mounts (mutant: PoseKey returns the code it was given).
  [Fact]
  public void A_piece_with_no_job_is_refused_by_the_set_and_the_mount() {
    LatheStationTests.Stand s = Stood();
    _lathe.Stack(Chips);

    Assert.Equal(LatheRefusal.NoJob, s.Lathe.SetPose(_lathe.Stack(Chips)));
    Assert.Equal(LatheRefusal.NoJob, s.Lathe.Mount(Slot(Chips)));

    Assert.Null(s.Lathe.SetFor);
    Assert.Null(Piece(s));
  }

  // Fails when the mount is not behind the set (mutant: Mount's SetFirst refusal dropped).
  [Fact]
  public void A_piece_is_refused_until_the_tailstock_is_set_for_it() {
    LatheStationTests.Stand s = Stood();
    Assert.Equal(LatheRefusal.SetFirst, s.Lathe.Mount(Slot(Blank)));
    s.Lathe.SetPose(_lathe.Stack(Blank));

    Assert.Equal(LatheRefusal.SetFirst, s.Lathe.Mount(Slot(Other)));
    Assert.Null(Piece(s));

    ItemSlot right = Slot(Blank);
    Assert.Equal(LatheRefusal.None, s.Lathe.Mount(right));
    Assert.Equal(Blank, Piece(s));
    Assert.Null(right.Itemstack);
  }

  // Fails when a set lathe keeps its pose for another piece (mutant: SetPose returns when a key is already set).
  [Fact]
  public void A_different_piece_changes_the_pose_and_a_mounted_one_refuses_it() {
    LatheStationTests.Stand s = Stood();
    s.Lathe.SetPose(_lathe.Stack(Blank));

    s.Lathe.SetPose(_lathe.Stack(Other));

    Assert.Equal(Other, s.Lathe.SetFor);
    Assert.Equal("feed-l4", s.Lathe.CurrentPose.Rest);
    Assert.Equal(LatheRefusal.None, s.Lathe.Mount(Slot(Other)));
    Assert.Equal(LatheRefusal.Occupied, s.Lathe.Mount(Slot(Other)));
    Assert.Equal(LatheRefusal.Occupied, s.Lathe.SetPose(_lathe.Stack(Blank)));
    Assert.Equal(Other, s.Lathe.SetFor);
  }

  // Fails when the lathe goes home under a piece (mutant: SendHome's mounted guard dropped) or keeps the pose
  // (mutant: SendHome leaves _setFor).
  [Fact]
  public void Home_clears_the_pose_and_is_refused_while_a_piece_is_mounted() {
    LatheStationTests.Stand s = Stood();
    s.Lathe.SetPose(_lathe.Stack(Blank));
    s.Lathe.Mount(Slot(Blank));

    Assert.Equal(LatheRefusal.Occupied, s.Lathe.SendHome());
    Assert.Equal(Blank, s.Lathe.SetFor);

    s.Lathe.TakeFromChuck();
    Assert.Equal(LatheRefusal.None, s.Lathe.SendHome());
    Assert.Null(s.Lathe.SetFor);
    Assert.Equal("idle", s.Lathe.CurrentPose.Rest);
  }

  // Fails when a faceplate piece needs the pose set (mutant: Mount's centre-out bypass dropped) or leaves it on
  // after the take-out (mutant: TakeFromChuck keeps the key of a centre-out piece).
  [Fact]
  public void A_faceplate_piece_mounts_on_one_click_and_the_take_out_clears_the_set() {
    MachiningJob bush = TestCuts.Shipped.All.Single(j =>
      j.Matches("turn", Slug)
    );
    LatheStationTests.Stand s = _lathe.Stood(true, bush);

    Assert.Equal(LatheRefusal.None, s.Lathe.SetPose(_lathe.Stack(Slug)));
    Assert.Null(s.Lathe.SetFor);
    Assert.Equal(LatheRefusal.None, s.Lathe.Mount(Slot(Slug)));

    Assert.Equal(Slug, Piece(s));
    Assert.Equal(Slug, s.Lathe.SetFor);
    s.Lathe.TakeFromChuck();
    Assert.Null(s.Lathe.SetFor);
    Assert.False(s.Lathe.Far);
  }

  // Fails when a finished job always flips the end (mutant: OnJobDone's centre-out return dropped) or never does
  // (mutant: OnJobDone flips nothing).
  [Fact]
  public void A_finished_job_flips_the_end_except_for_a_faceplate_piece() {
    MachiningJob bush = TestCuts.Shipped.All.Single(j =>
      j.Matches("turn", Slug)
    );
    LatheStationTests.Stand faceplate = _lathe.Stood(true, bush);
    faceplate.Lathe.Mount(Slot(Slug));
    LatheStationTests.Stand s = Stood();
    s.Lathe.SetPose(_lathe.Stack(Blank));

    faceplate.Lathe.JobDone(bush);
    s.Lathe.JobDone(LatheStationTests.Job(Blank, Turned));

    Assert.False(faceplate.Lathe.Far);
    Assert.True(s.Lathe.Far);
  }

  // Fails when the forward formula serves the back pass (mutant: PassFrame ignores back), or the frame leaves the pass
  // (mutant: no clamp).
  [Fact]
  public void Pass_frame_is_linear_in_progress_both_ways() {
    Assert.Equal(20f, LathePose.PassFrame(0f, false), 3);
    Assert.Equal(69.5f, LathePose.PassFrame(0.5f, false), 3);
    Assert.Equal(119f, LathePose.PassFrame(1f, false), 3);
    Assert.Equal(119f, LathePose.PassFrame(0f, true), 3);
    Assert.Equal(69.5f, LathePose.PassFrame(0.5f, true), 3);
    Assert.Equal(20f, LathePose.PassFrame(1f, true), 3);
    Assert.Equal(119f, LathePose.PassFrame(1.5f, false), 3);
    Assert.Equal(119f, LathePose.PassFrame(-1f, true), 3);
  }

  // Fails when an old save reads as home (mutant: Initialize leaves _setFor null).
  [Fact]
  public void Old_save_without_pose_keys_reads_the_mounted_piece_as_set() {
    LatheStationTests.Stand s = Stood();
    _lathe.Mount(s);
    var saved = new TreeAttribute();
    s.Lathe.ToTreeAttributes(saved);
    saved.RemoveAttribute("latheSetFor");
    saved.RemoveAttribute("latheFar");

    LatheStationTests.Stand again = _lathe.Reloaded(
      saved,
      LatheStationTests.Job(Blank, Turned, clip: "feed-l1")
    );

    Assert.Equal(Blank, again.Lathe.SetFor);
    Assert.False(again.Lathe.Far);
  }

  // Fails when an old save's turned piece reads the near end (mutant: Initialize leaves _far false), or a saved end is
  // overwritten (mutant: the missing-key test dropped).
  [Theory]
  [InlineData(true, true)]
  [InlineData(false, false)]
  public void Old_save_with_a_turned_piece_reads_the_far_end(
    bool missing,
    bool far
  ) {
    LatheStationTests.Stand s = Stood();
    _lathe.Mount(s, Turned);
    var saved = new TreeAttribute();
    s.Lathe.ToTreeAttributes(saved);
    saved.RemoveAttribute("latheSetFor");
    if (missing)
      saved.RemoveAttribute("latheFar");

    LatheStationTests.Stand again = _lathe.Reloaded(
      saved,
      LatheStationTests.Job(Blank, Turned, clip: "feed-l1")
    );

    Assert.Equal(Blank, again.Lathe.SetFor);
    Assert.Equal(far, again.Lathe.Far);
  }
}
