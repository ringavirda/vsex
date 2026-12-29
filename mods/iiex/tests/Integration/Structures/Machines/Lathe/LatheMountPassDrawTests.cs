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

/// <summary>The client draws a pass at a steady rate from the synced progress.</summary>
[Collection(IiexWorldCollection.Name)]
public class LatheMountPassDrawTests(IiexWorld shared)
  : LatheMountPassKit(shared) {
  // A lathe on the client's part: its animator draws the shown clip and the sync packets come as the server sends them.
  private sealed class Draw {
    private const float Tick = 1f / 60f;

    private readonly LatheStationTests _lathe;
    public readonly LatheStationTests.Stand S;

    public Draw(LatheStationTests lathe) {
      _lathe = lathe;
      S = lathe.Stood(
        true,
        LatheStationTests.Job(Blank, Turned, clip: "feed-l1")
      );
      S.Lathe.Drawn = true;
      lathe.Turn(S);
      S.Lathe.Shown(LathePose.Idle);
      for (int i = 0; i < 5; i++)
        Run();
      lathe.Mount(S);
      for (int i = 0; i < 3000 && !S.Lathe.WoundIn; i++)
        Run();
      Assert.True(S.Lathe.WoundIn, $"{S.Lathe.ShownClip} {S.Lathe.Frame}");
    }

    public void Run() {
      S.Lathe.Retarget(S.Lathe.CurrentPose);
      if (S.Lathe.Due() is { } next)
        S.Lathe.Shown(next);
      S.Lathe.Advance(Tick);
    }

    // Frame of every tick for <paramref name="seconds"/>, a packet at <paramref name="p"/> first.
    public List<float> Second(double p, float rate, float seconds) {
      Sync(p, rate);
      return Frames(seconds);
    }

    public List<float> Frames(float seconds) {
      var frames = new List<float>();
      for (int i = 0; i < (int)System.Math.Round(seconds / Tick); i++) {
        Run();
        frames.Add(S.Lathe.Frame);
      }
      return frames;
    }

    public void Sync(double p, float rate) {
      var tree = new TreeAttribute();
      S.Lathe.ToTreeAttributes(tree);
      tree.SetFloat("toolRate", rate);
      tree.SetDouble("toolJoules", 1e-3);
      S.Lathe.FromTreeAttributes(tree, _lathe.World.World);
      double unit = S.Lathe.Progress / 1e-3;
      tree.SetDouble("toolJoules", p / unit);
      S.Lathe.FromTreeAttributes(tree, _lathe.World.World);
    }
  }

  // Fails when the pass glides at the cut rate inside a pass (mutant: Advance glides while InPass).
  [Fact]
  public void A_steady_hold_draws_a_steady_rate() {
    var d = new Draw(_lathe);
    const float rate = 0.02f;
    double p = 0.1;
    var frames = new List<float>();
    for (int packet = 0; packet < 16; packet++) {
      frames.AddRange(d.Second(p, rate, 0.25f));
      p += rate * 0.25;
    }

    List<float> steady = frames.Skip(30).ToList();
    var deltas = steady.Zip(steady.Skip(1), (a, b) => b - a).ToList();
    Assert.True(deltas.All(x => x > 0f));
    Assert.True(
      deltas.Max() - deltas.Min() < 1e-3f,
      $"{deltas.Min()} {deltas.Max()}"
    );
    Assert.Equal(99f * rate / 60f, deltas.Average(), 3);
  }

  // Fails when a late packet drags the drawing back (mutant: Advance drops the last drawn progress floor).
  [Fact]
  public void The_drawing_never_runs_back_within_a_pass() {
    var d = new Draw(_lathe);
    const float rate = 0.02f;
    d.Second(0.3, rate, 0.25f);
    List<float> before = d.Frames(0.2f);

    List<float> after = d.Second(0.28, rate, 0.5f);

    Assert.True(
      after.All(f => f >= before.Last()),
      $"{after.Min()} {before.Last()}"
    );
  }

  // Fails when a lapsed hold goes on drawing (mutant: Advance drops the half second cap).
  [Fact]
  public void The_drawing_stops_within_two_ticks_of_a_lapsed_hold() {
    var d = new Draw(_lathe);
    const float rate = 0.02f;

    List<float> frames = d.Second(0.3, rate, 3f);

    float cap = LathePose.PassFrame(
      (float)(0.3 + rate * FeedCarry.DrawAheadSeconds),
      false
    );
    Assert.Equal(cap, frames.Last(), 2);
  }
}
