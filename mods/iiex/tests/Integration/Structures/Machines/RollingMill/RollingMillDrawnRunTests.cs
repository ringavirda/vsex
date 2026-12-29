using System;
using System.Collections.Generic;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Vintagestory.API.Client;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The piece drawn in the rolls travels smoothly while the run turns through whole turns, drawn frame by frame
/// through the mill's render path from the run angles a client keeps.</summary>
public class RollingMillDrawnRunTests {
  private const float Radius = 3.7f;
  private const float FrameS = 1f / 60f;
  private const float TickS = 0.25f;
  private const float SyncS = 1f;
  private static readonly BlockPos Anchor = new(4, 0, 4);

  public static IEnumerable<object[]> Passes() {
    foreach (float length in new[] { 6.5f, 8.9f, 12.8f, 20f, 35f, 80f })
      foreach (float speed in new[] { 2.1f, -2.1f })
        foreach (double phase in new[] { 0d, 4.5d })
          yield return [length, speed, phase];
  }

  private static BlockEntityRollingMill NewMill(TestWorld world, bool client) {
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    var block = TestBlocks.Configure(
      new BlockRollingMill(),
      "iiex:forming-rollingmill-n",
      1,
      ("type", "rollingmill"),
      ("orientation", "n")
    );
    block.SetNetworkTypeForTest("rollingmill");
    block.ApplyOrientationForTest("n");
    var pos = new BlockPos(0, 0, 0);
    var mill = new BlockEntityRollingMill();
    world.Place(pos, block, mill);
    world.Attach(mill);
    world.AddNode(pos, "mpshaft");
    ReflectionHelpers.SetProperty(mill, "NetworkSystem", world.Networks);
    var turning = mill.GetBehavior<BEBehaviorTurningParts>()!;
    if (client)
      turning.Api = world.ClientApi;
    turning.SetRun(0, NodeKey.Centre(Anchor), 1f);
    return mill;
  }

  private static MpRunAnglePacket Packet(double angle, float speed) =>
    new() {
      X = [Anchor.X],
      Y = [Anchor.Y],
      Z = [Anchor.Z],
      Slot = [0],
      Angle = [angle],
      Speed = [speed],
    };

  private static TreeAttribute Tree(BlockEntityRollingMill mill) {
    var tree = new TreeAttribute();
    mill.ToTreeAttributes(tree);
    return tree;
  }

  // Fails when the drawn piece takes its travel from the difference of the folded angle (mutant: OnRenderFrame calls StepDrawn with
  // the difference of ShapeAngleRad), or a drawing that runs out is set back at the next sync (mutant: Resync answers 0).
  [Theory]
  [MemberData(nameof(Passes))]
  public void The_piece_never_leaps_or_goes_back_through_a_pass(
    float length,
    float speed,
    double phase
  ) {
    using var serverWorld = new TestWorld();
    using var clientWorld = new TestWorld();
    BlockEntityRollingMill server = NewMill(serverWorld, false);
    BlockEntityRollingMill client = NewMill(clientWorld, true);
    Assert.True(
      server.BeginPass(
        draft: 0.25f,
        width: 3f,
        length: length,
        tempC: 1100f,
        rollRadius: Radius
      )
    );
    client.FromTreeAttributes(Tree(server), clientWorld.World);
    MpRunAngles angles = MpRunAngles.For(clientWorld.ClientApi);
    angles.Receive(Packet(phase, speed), 0);

    float cap = 2.05f * MathF.Abs(speed) * Radius * FrameS + 1e-3f;
    float previous = client.DrawnRemaining;
    double serverAngle = phase;
    float sinceTick = 0f;
    float sinceSync = 0f;
    int frames = (int)(length / (MathF.Abs(speed) * Radius) / FrameS) + 240;
    for (int i = 0; i < frames; i++) {
      serverAngle += speed * FrameS;
      sinceTick += FrameS;
      sinceSync += FrameS;
      if (sinceTick >= TickS) {
        server.AdvancePass(sinceTick, MathF.Abs(speed));
        angles.Receive(Packet(serverAngle, speed), 0);
        sinceTick = 0f;
      }
      if (sinceSync >= SyncS) {
        client.FromTreeAttributes(Tree(server), clientWorld.World);
        sinceSync = 0f;
      }
      angles.Advance(FrameS, 0);
      client.OnRenderFrame(FrameS, EnumRenderStage.Before);

      float drawn = client.DrawnRemaining;
      Assert.True(
        previous - drawn <= cap,
        $"frame {i}: moved {previous - drawn} from {previous}"
      );
      Assert.True(
        drawn <= previous + 1e-4f,
        $"frame {i}: went back from {previous} to {drawn}"
      );
      previous = drawn;
    }
    Assert.False(server.IsRolling);
    Assert.Equal(0f, client.DrawnRemaining);
  }

  private static (
    BlockEntityRollingMill Server,
    BlockEntityRollingMill Client,
    TestWorld ClientWorld,
    TestWorld ServerWorld
  ) Pass(float length) {
    var serverWorld = new TestWorld();
    var clientWorld = new TestWorld();
    BlockEntityRollingMill server = NewMill(serverWorld, false);
    BlockEntityRollingMill client = NewMill(clientWorld, true);
    Assert.True(
      server.BeginPass(
        draft: 0.25f,
        width: 3f,
        length: length,
        tempC: 1100f,
        rollRadius: Radius
      )
    );
    client.FromTreeAttributes(Tree(server), clientWorld.World);
    return (server, client, clientWorld, serverWorld);
  }

  // Fails when a drawing that has run out is thrown back to the server's remaining at the next sync (mutant: Resync
  // answers the server's remaining at a drawn value of 0).
  [Fact]
  public void A_drawing_that_runs_out_waits_for_the_server_to_end_the_pass() {
    var (server, client, clientWorld, serverWorld) = Pass(40f);
    using (clientWorld)
    using (serverWorld) {
      client.StepDrawn(45f / Radius, FrameS);
      Assert.Equal(0f, client.DrawnRemaining);

      server.AdvancePass(1f, 1f);
      Assert.True(server.IsRolling);
      client.FromTreeAttributes(Tree(server), clientWorld.World);
      Assert.Equal(0f, client.DrawnRemaining);

      server.AdvancePass(30f, 1f);
      Assert.False(server.IsRolling);
      client.FromTreeAttributes(Tree(server), clientWorld.World);
      Assert.Equal(0f, client.DrawnRemaining);
    }
  }

  // Fails when a new pass fed after a drawing ran out is not drawn from its start (mutant: Resync keeps the drawn value
  // at 0).
  [Fact]
  public void A_new_pass_after_a_run_out_is_drawn_from_its_start() {
    var (server, client, clientWorld, serverWorld) = Pass(40f);
    using (clientWorld)
    using (serverWorld) {
      client.StepDrawn(45f / Radius, FrameS);
      server.AdvancePass(30f, 1f);
      client.FromTreeAttributes(Tree(server), clientWorld.World);
      Assert.Equal(0f, client.DrawnRemaining);

      Assert.True(
        server.BeginPass(
          draft: 0.25f,
          width: 3f,
          length: 25f,
          tempC: 1100f,
          rollRadius: Radius
        )
      );
      client.FromTreeAttributes(Tree(server), clientWorld.World);
      Assert.Equal(25f, client.DrawnRemaining);
    }
  }

  // Fails when a client that loads with a piece already under the rolls does not draw the server's remaining (mutant:
  // Resync keeps the drawn value of a client that has never been synced).
  [Fact]
  public void A_client_loading_mid_pass_draws_the_servers_remaining() {
    using var serverWorld = new TestWorld();
    using var clientWorld = new TestWorld();
    BlockEntityRollingMill server = NewMill(serverWorld, false);
    Assert.True(
      server.BeginPass(
        draft: 0.25f,
        width: 3f,
        length: 40f,
        tempC: 1100f,
        rollRadius: Radius
      )
    );
    server.AdvancePass(1f, 2f);
    BlockEntityRollingMill client = NewMill(clientWorld, true);
    client.FromTreeAttributes(Tree(server), clientWorld.World);
    Assert.Equal(server.Remaining, client.DrawnRemaining, 3);
  }

  // Fails when a stalled pass moves the drawn piece (mutant: OnRenderFrame steps by a constant speed).
  [Fact]
  public void A_stalled_run_holds_the_drawn_piece() {
    var (server, client, clientWorld, serverWorld) = Pass(40f);
    using (clientWorld)
    using (serverWorld) {
      MpRunAngles angles = MpRunAngles.For(clientWorld.ClientApi);
      angles.Receive(Packet(1.0, 0f), 0);
      for (int i = 0; i < 120; i++) {
        angles.Advance(FrameS, 0);
        client.OnRenderFrame(FrameS, EnumRenderStage.Before);
      }
      Assert.Equal(40f, client.DrawnRemaining, 3);
      Assert.False(server.AdvancePass(1f, 0f));
      client.FromTreeAttributes(Tree(server), clientWorld.World);
      Assert.Equal(40f, client.DrawnRemaining, 3);
    }
  }
}
