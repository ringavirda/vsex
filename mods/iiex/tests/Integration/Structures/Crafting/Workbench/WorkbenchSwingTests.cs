using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Crafting.BlockEntities;
using IronIndustryExpanded.BlockStructures.Crafting.Blocks;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The holder's own swing at the bench stops when the hold ends by release, by the step finishing, by
/// looking away or by changing the hotbar slot.</summary>
[Collection(ItemViewsCollection.Name)]
public class WorkbenchSwingTests(WorkbenchSequenceTests.BenchWorld shared)
  : IClassFixture<WorkbenchSequenceTests.BenchWorld> {
  private sealed class Recorder : ICraftEffects {
    public readonly List<string> Log = [];

    public void StartAnimation(string animation) =>
      Log.Add("start " + animation);

    public void StopAnimation(string animation) => Log.Add("stop " + animation);

    public void Strike(string sound) => Log.Add("sound " + sound);
  }

  private sealed record Stood(
    WorkbenchViceTests.Placed Placed,
    BlockEntityWorkbench Client,
    ClientTwin Twin,
    Recorder Server,
    Recorder Own
  );

  private Stood Stand() {
    var vice = new WorkbenchViceTests(shared);
    WorkbenchViceTests.Placed p = vice.Bench();
    vice.Seat(p, vice.Stack("iiex:casthandwheel"));
    p.Player.HoldOffHand(vice.Stack("game:hammer-copper"));
    p.Player.Hold(vice.Stack("game:chisel-iron"));
    ClientTwin twin = ClientTwin.Stand(shared.World, p.Bench)[0];
    var client = (BlockEntityWorkbench)twin.Twin;
    var server = new Recorder();
    var own = new Recorder();
    p.Bench.Effects = _ => server;
    client.Effects = _ => own;
    return new Stood(p, client, twin, server, own);
  }

  private static string Swung(Recorder log) =>
    Assert.Single(log.Log.Where(l => l.StartsWith("start ")).Distinct())[6..];

  // Fails when EndWork leaves the stroke the client started playing: the holder's arm swings on after the release.
  [Fact]
  public void A_released_hold_stops_the_swing() {
    Stood s = Stand();

    Assert.True(s.Client.BeginWork(s.Placed.Player.Player));
    Assert.True(s.Client.Work(1f, s.Placed.Player.Player));
    string swing = Swung(s.Own);
    s.Client.EndWork();

    Assert.Equal("stop " + swing, s.Own.Log[^1]);
  }

  // Fails when a client hold swings on after the server's step moved on, or ends instead of idling until released:
  // the swing runs into the next step, or the game restarts the click.
  [Fact]
  public void A_finished_step_stops_the_client_swing_and_idles_the_hold() {
    Stood s = Stand();
    IPlayer player = s.Placed.Player.Player;
    Assert.True(s.Client.BeginWork(player));
    Assert.True(s.Client.Work(0.2f, player));
    string swing = Swung(s.Own);
    var tree = new Vintagestory.API.Datastructures.TreeAttribute();
    s.Placed.Bench.ToTreeAttributes(tree);
    tree.SetInt("sequenceStep", 1);
    s.Placed.Bench.FromTreeAttributes(tree, shared.World.World);
    s.Placed.Bench.MarkDirty();
    Assert.True(s.Twin.Sync());
    Assert.Equal(1, s.Client.SequenceStep);

    Assert.True(s.Client.Work(0.6f, player));
    int logged = s.Own.Log.Count;
    Assert.True(s.Client.Work(2f, player));

    Assert.Equal("stop " + swing, s.Own.Log[^1]);
    Assert.Equal(logged, s.Own.Log.Count);
  }

  // Fails when the bench block ignores a cancelled hold on either side.
  [Fact]
  public void A_cancelled_hold_stops_the_swing() {
    Stood s = Stand();
    IPlayer player = s.Placed.Player.Player;
    Assert.True(s.Client.BeginWork(player));
    Assert.True(s.Client.Work(0.3f, player));
    Assert.True(s.Placed.Bench.BeginWork(player));
    Assert.True(s.Placed.Bench.Work(0.3f, player));
    string swing = Swung(s.Own);
    var block = (BlockWorkbench)s.Placed.Bench.Block;

    foreach (
      IWorldAccessor world in new IWorldAccessor[]
      {
        shared.World.World,
        shared.World.ClientApi.World,
      }
    )
      block.OnBlockInteractCancel(
        0.3f,
        world,
        player,
        new BlockSelection { Position = s.Placed.Bench.Pos.Copy() },
        EnumItemUseCancelReason.MovedAway
      );

    Assert.Equal("stop " + swing, s.Own.Log[^1]);
    Assert.Contains("stop " + swing, s.Server.Log);
  }

  // Fails when the bench's run is not released as its worker changes the hotbar slot.
  [Fact]
  public void A_slot_change_releases_the_run() {
    Stood s = Stand();
    IPlayer player = s.Placed.Player.Player;
    Assert.True(s.Placed.Bench.BeginWork(player));
    Assert.True(s.Placed.Bench.Work(0.3f, player));
    string swing = Swung(s.Server);

    s.Placed.Player.Select(1);

    Assert.Equal("stop " + swing, s.Server.Log[^1]);
  }

  private const long WatchId = 7;

  private (Action<float> Watch, string Swing) Watching(Stood s) {
    IPlayer player = s.Placed.Player.Player;
    shared
      .World.ClientApi.Event.RegisterGameTickListener(
        Arg.Any<Action<float>>(),
        Arg.Any<int>(),
        Arg.Any<int>()
      )
      .Returns(WatchId);
    Assert.True(s.Client.BeginWork(player));
    Assert.True(s.Client.Work(1f, player));
    string swing = Swung(s.Own);
    s.Placed.Player.Entity.AnimManager = Substitute.For<IAnimationManager>();
    s.Placed.Player.Entity.AnimManager.ActiveAnimationsByAnimCode.Returns(
      new Dictionary<string, AnimationMetaData> { [swing] = new() }
    );
    Action<float> watch = shared
      .World.ClientApi.Event.ReceivedCalls()
      .Where(c => c.GetMethodInfo().Name == "RegisterGameTickListener")
      .Select(c => (Action<float>)c.GetArguments()[0]!)
      .Last();
    return (watch, swing);
  }

  private static int Stops(Recorder log, string swing) =>
    log.Log.Count(l => l == "stop " + swing);

  // Fails when the client registers no watch on the swing, or the watch does not stop the clip while the holder
  // has looked away, goes on past its linger, or leaves its tick listener registered.
  [Fact]
  public void Looking_away_stops_the_clip_through_the_linger_and_then_the_watch_ends() {
    Stood s = Stand();
    (Action<float> watch, string swing) = Watching(s);

    watch(0.5f);
    watch(0.6f);

    Assert.Equal(2, Stops(s.Own, swing));
    shared.World.ClientApi.Event.Received().UnregisterGameTickListener(WatchId);

    watch(0.1f);

    Assert.Equal(2, Stops(s.Own, swing));
  }

  // Fails when the watch stops the clip of a hold the player has begun at another block within the linger.
  [Fact]
  public void A_hold_at_another_block_keeps_its_clip() {
    Stood s = Stand();
    (Action<float> watch, string swing) = Watching(s);
    EntityControls controls = s.Placed.Player.Entity.Controls;
    controls.HandUse = EnumHandInteract.BlockInteract;
    controls.HandUsingBlockSel = new BlockSelection {
      Position = s.Placed.Bench.Pos.AddCopy(20, 0, 20),
    };

    watch(0.1f);

    Assert.Equal(0, Stops(s.Own, swing));
    shared.World.ClientApi.Event.Received().UnregisterGameTickListener(WatchId);
  }
}
