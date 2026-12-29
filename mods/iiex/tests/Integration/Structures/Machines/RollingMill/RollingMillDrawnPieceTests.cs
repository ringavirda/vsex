using System;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The piece the client draws in the rolls does not step back when the server's state arrives.</summary>
public class RollingMillDrawnPieceTests {
  private const float Radius = 3.7f;

  private static (TestWorld World, BlockEntityRollingMill Mill) NewMill() {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    var block = TestBlocks.Configure(
      new BlockRollingMill(),
      "iiex:forming-rollingmill-n",
      1,
      ("type", "rollingmill"),
      ("orientation", "n")
    );
    block.SetNetworkTypeForTest("rollingmill");
    block.ApplyOrientationForTest("we");
    var pos = new BlockPos(0, 0, 0);
    var mill = new BlockEntityRollingMill();
    world.Place(pos, block, mill);
    world.Attach(mill);
    world.AddNode(pos, "mpshaft");
    ReflectionHelpers.SetProperty(mill, "NetworkSystem", world.Networks);
    return (world, mill);
  }

  private static TreeAttribute Tree(BlockEntityRollingMill mill) {
    var tree = new TreeAttribute();
    mill.ToTreeAttributes(tree);
    return tree;
  }

  // A server mill with a pass under way and a client mill that has read its first sync.
  private static (
    BlockEntityRollingMill Server,
    BlockEntityRollingMill Client,
    TestWorld World
  ) Pass() {
    var (world, server) = NewMill();
    Assert.True(
      server.BeginPass(
        draft: 0.25f,
        width: 3f,
        length: 40f,
        tempC: 1100f,
        rollRadius: Radius
      )
    );
    var (_, client) = NewMill();
    client.FromTreeAttributes(Tree(server), world.World);
    return (server, client, world);
  }

  // Fails when a sync that finds the drawn piece far ahead of the server's remaining pulls it back (mutant: Resync
  // answers the server's remaining whenever the drawing leads it by more than 4 voxels).
  [Fact]
  public void A_sync_never_steps_the_drawn_piece_back() {
    var (server, client, world) = Pass();
    client.StepDrawn(15f / Radius, 0.016f);
    float drawn = client.DrawnRemaining;
    Assert.Equal(25f, drawn, 2);

    server.AdvancePass(5f / Radius / 2f, 2f);
    client.FromTreeAttributes(Tree(server), world.World);

    Assert.Equal(drawn, client.DrawnRemaining, 3);
  }

  // Fails when a sync that finds the drawing behind snaps it to the server's remaining, a step forward (mutant:
  // Resync answers the server's remaining whenever the drawing lags it).
  [Fact]
  public void A_lagging_drawing_is_eased_forward_not_snapped() {
    var (server, client, world) = Pass();
    server.AdvancePass(10f / Radius / 2f, 2f);
    float serverRemaining = server.Remaining;
    Assert.True(serverRemaining < 31f);

    client.FromTreeAttributes(Tree(server), world.World);
    Assert.Equal(40f, client.DrawnRemaining, 3);

    client.StepDrawn(0f, 0.05f);
    Assert.True(client.DrawnRemaining < 40f);
    Assert.True(client.DrawnRemaining > serverRemaining);
    for (int i = 0; i < 40; i++)
      client.StepDrawn(0f, 0.05f);
    Assert.Equal(serverRemaining, client.DrawnRemaining, 2);
  }

  // Fails when a new pass fed while the drawing still holds the last one is not drawn from its start (mutant:
  // Resync always keeps the drawn value while it is above 0).
  [Fact]
  public void A_new_pass_is_drawn_from_its_start() {
    Assert.Equal(40f, MillPieceLayout.Resync(3f, 0f, 40f));
    Assert.Equal(40f, MillPieceLayout.Resync(3f, 12f, 40f));
  }

  // Fails when the end of a pass leaves the piece drawn mid-pass (mutant: Resync keeps the drawn value at remaining 0).
  [Fact]
  public void The_end_of_a_pass_clears_the_drawing() {
    Assert.Equal(0f, MillPieceLayout.Resync(6f, 10f, 0f));
  }

  // Fails when the drawing is eased while it leads the server (mutant: Ease pulls the drawing to the server's remaining
  // whichever side it is on).
  [Fact]
  public void A_leading_drawing_is_left_alone_by_the_ease() {
    Assert.Equal(12f, MillPieceLayout.Ease(12f, 20f, 0.5f));
    Assert.Equal(
      20f,
      MillPieceLayout.Ease(30f, 20f, MillPieceLayout.EaseSeconds),
      3
    );
  }
}
