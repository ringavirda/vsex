using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The lathe's server-side wind-in: the tailstock runs in before the cut credits, and the frame survives a
/// save.</summary>
[Collection(IiexWorldCollection.Name)]
public class LatheWindInTests : IClassFixture<IiexWorld> {
  private readonly LatheStationTests _lathe;

  public LatheWindInTests(IiexWorld shared) {
    _lathe = new LatheStationTests(shared);
  }

  // Fails when a hold during the wind-in credits the cut (mutant: BeforeCut returns true).
  [Fact]
  public void Holding_through_the_wind_in_advances_nothing() {
    LatheStationTests.Stand s = _lathe.Stood(
      true,
      LatheStationTests.Job(clip: "feed-l1")
    );
    _lathe.Mount(s);
    _lathe.Turn(s);
    TestPlayer player = _lathe.Player();
    Assert.True(_lathe.Start(s, player, BlockLathe.TurretControl));

    int ticks = 0;
    while (s.Lathe.Frame < LathePose.WindInFrames && ticks++ < 60) {
      Assert.True(_lathe.Step(s, player, BlockLathe.TurretControl));
      _lathe.World.FireBlockEntityTicks(0.25f);
      if (s.Lathe.Frame < LathePose.WindInFrames) {
        Assert.Equal(0d, s.Lathe.Progress);
        Assert.False(s.Lathe.IsCutting);
      }
    }

    Assert.True(ticks >= 40, $"the wind-in ended after {ticks} ticks");
    Assert.True(s.Lathe.Frame >= LathePose.WindInFrames);
  }

  // Fails when a hold begun in the wind-in is dropped there, so the cut waits for a new click (mutant: BeforeCut calls
  // Stop() while it is not wound in).
  [Fact]
  public void A_hold_begun_in_the_wind_in_cuts_once_wound_in() {
    LatheStationTests.Stand s = _lathe.Stood(
      true,
      LatheStationTests.Job(clip: "feed-l1")
    );
    _lathe.Mount(s);
    _lathe.Turn(s);
    TestPlayer player = _lathe.Player();
    Assert.True(_lathe.Start(s, player, BlockLathe.TurretControl));
    for (int i = 0; i < 60 && s.Lathe.Frame < LathePose.WindInFrames; i++) {
      _lathe.Step(s, player, BlockLathe.TurretControl);
      _lathe.World.FireBlockEntityTicks(0.25f);
      Assert.True(
        s.Lathe.IsRunning,
        $"the hold was dropped at frame {s.Lathe.Frame:0.0}"
      );
    }
    Assert.True(s.Lathe.Frame >= LathePose.WindInFrames);

    _lathe.Step(s, player, BlockLathe.TurretControl);
    _lathe.World.FireBlockEntityTicks(0.25f);

    Assert.True(s.Lathe.Progress > 0d);
    Assert.True(s.Lathe.IsCutting);
  }

  // Fails when the server winds the tailstock in at another rate than the clip's travel gives, 20 frames over 10.1 s on
  // feed-l1 (mutant: WindInRateOf always answers the fallback rate).
  [Fact]
  public void The_server_winds_in_at_the_clips_travel() {
    LatheStationTests.Stand s = _lathe.Stood(
      true,
      LatheStationTests.Job(clip: "feed-l1")
    );
    _lathe.Mount(s);

    _lathe.World.FireBlockEntityTicks(0.25f, 40);

    Assert.True(
      s.Lathe.Frame < LathePose.WindInFrames,
      $"wound in {s.Lathe.Frame:0.00} frames after 10 s"
    );
    _lathe.World.FireBlockEntityTicks(0.25f);
    Assert.Equal(LathePose.WindInFrames, s.Lathe.Frame);
  }

  // Fails when the wind-in does not survive a save (mutant: latheFrame dropped from DeclareState).
  [Fact]
  public void The_wind_in_resumes_after_a_reload() {
    LatheStationTests.Stand s = _lathe.Stood(
      true,
      LatheStationTests.Job(clip: "feed-l1")
    );
    _lathe.Mount(s);
    _lathe.Second(5);
    Assert.InRange(s.Lathe.Frame, 1f, LathePose.WindInFrames - 1f);
    var saved = new TreeAttribute();
    s.Lathe.ToTreeAttributes(saved);

    LatheStationTests.Stand again = _lathe.Reloaded(
      saved,
      LatheStationTests.Job(clip: "feed-l1")
    );

    Assert.Equal("feed-l1", again.Lathe.ShownClip);
    Assert.Equal(s.Lathe.Frame, again.Lathe.Frame, 3);
  }
}
