using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Machines;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Newtonsoft.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The mill's feed side against the rolls as a client draws them, behind a run with reversing junctions.</summary>
public class RollingMillSenseTests {
  public static IEnumerable<object[]> Runs() {
    foreach (string orientation in new[] { "we", "ns" })
      foreach (int junctions in new[] { 0, 1, 2 })
        foreach (int sense in new[] { 1, -1 })
          foreach (bool positive in new[] { true, false })
            yield return [orientation, junctions, sense, positive];
  }

  internal static (
    TestWorld World,
    BlockEntityRollingMill Mill,
    MpSenseRig Line,
    BlockPos Pos
  ) Stand(string orientation, int junctions, int sense, bool positive) {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    var block = TestBlocks.Configure(
      new BlockRollingMill(),
      $"iiex:forming-rollingmill-{FormerOrientations.Mill(orientation)}",
      1,
      ("type", "rollingmill"),
      ("orientation", FormerOrientations.Mill(orientation))
    );
    block.SetNetworkTypeForTest("rollingmill");
    block.ApplyOrientationForTest(FormerOrientations.Mill(orientation));
    var pos = new BlockPos(8, 1, 8);
    var mill = new BlockEntityRollingMill();
    world.Place(pos, block, mill);
    world.Attach(mill);
    ReflectionHelpers.SetProperty(mill, "NetworkSystem", world.Networks);
    BlockFacing axis =
      orientation == "ns" ? BlockFacing.SOUTH : BlockFacing.EAST;
    MpSenseRig line = MpSenseRig.Lay(
      world,
      pos,
      mill.GetBehavior<BEBehaviorNetworkMember>()!,
      positive ? axis : axis.Opposite,
      junctions,
      sense
    );
    return (world, mill, line, pos);
  }

  private static Animation Clip(string code) =>
    JsonConvert
      .DeserializeObject<Shape>(
        File.ReadAllText(
          Path.Combine(
            RepoPaths.Assets("iiex"),
            "shapes",
            "forming",
            "rollingmill.json"
          )
        )
      )!
      .Animations.Single(a => a.Code == code);

  // The sign of the clip's turn of the element about x, first key to last.
  private static int Keyed(Animation clip, string element) {
    AnimationKeyFrame[] keys = [.. clip.KeyFrames.OrderBy(k => k.Frame)];
    return Math.Sign(
      keys[^1].Elements[element].RotationX!.Value
        - keys[0].Elements[element].RotationX!.Value
    );
  }

  // Frames the cycle clip moves between two client angles, signed, the short way round.
  internal static float FramesMoved(
    BlockEntityRollingMill mill,
    double before,
    double after
  ) {
    float from = MillPose.CycleFrame(
      mill.ShapeAngleRad((float)BEBehaviorTurningParts.Wrap(before))
    );
    float to = MillPose.CycleFrame(
      mill.ShapeAngleRad((float)BEBehaviorTurningParts.Wrap(after))
    );
    float half = MillPose.CycleFrames / 2f;
    return (to - from + half + MillPose.CycleFrames) % MillPose.CycleFrames
      - half;
  }

  /// <summary>Whether, while the cycle clip moves <paramref name="framesMoved"/>, the top face of the bottom roll and the
  /// bottom face of the top roll move at the nip the way the piece travels from the input deck to the output deck: +1
  /// where they do, -1 where they move against it.</summary>
  internal static (int Bottom, int Top) Surfaces(
    BlockEntityRollingMill mill,
    float framesMoved
  ) {
    Animation cycle = Clip(MillPose.Cycle);
    int angle = ((BlockRollingMill)mill.Block).StructureAngle;
    BlockPos z = ExOrientation.GlobalPos(mill.Pos, 0, 0, 1, angle);
    int[] along = [z.X - mill.Pos.X, z.Z - mill.Pos.Z];
    int[] travelled =
    [
      mill.OutputDeck.X - mill.InputDeck.X,
      mill.OutputDeck.Z - mill.InputDeck.Z,
    ];
    int travel = Math.Sign(along[0] * travelled[0] + along[1] * travelled[1]);
    // A positive turn about x carries the top of a roll towards +z and its bottom towards -z.
    int bottom = Keyed(cycle, "FlatDown") * Math.Sign(framesMoved) * travel;
    int top = -Keyed(cycle, "FlatUp") * Math.Sign(framesMoved) * travel;
    return (bottom, top);
  }

  // Fails when the feed side takes its sense from the solved speed: behind one reversing junction the decks swap against the rolls the client draws. Both rolls are read at the nip: a positive turn about x carries the top of a roll towards +z.
  [Theory]
  [MemberData(nameof(Runs))]
  public void The_rolls_carry_the_piece_from_the_input_deck_to_the_output_deck(
    string orientation,
    int junctions,
    int sense,
    bool positive
  ) {
    var (world, mill, line, _) = Stand(orientation, junctions, sense, positive);
    using (world) {
      line.Tick(40);
      double before = line.ClientAngle(mill);
      line.Tick();
      double after = line.ClientAngle(mill);
      mill.SyncDrive();

      float moved = FramesMoved(mill, before, after);
      Assert.NotEqual(0f, moved);
      (int bottom, int top) = Surfaces(mill, moved);

      Assert.Equal(1, bottom);
      Assert.Equal(1, top);
    }
  }

  // Fails when a stopped run drops the feed side back to the north deck, or the side is not saved.
  [Theory]
  [InlineData("we", 1, 1)]
  [InlineData("we", 1, -1)]
  [InlineData("ns", 0, 1)]
  [InlineData("ns", 0, -1)]
  [InlineData("ns", 1, 1)]
  public void A_stopped_run_keeps_the_feed_side_it_last_had(
    string orientation,
    int junctions,
    int sense
  ) {
    var (world, mill, line, _) = Stand(orientation, junctions, sense, true);
    using (world) {
      line.Tick(40);
      mill.SyncDrive();
      BlockPos side = mill.InputDeck;
      Assert.True(line.NodeSpeed() != 0f);

      line.Stop(brakeNm: 100_000f);
      line.Tick(40);
      mill.SyncDrive();

      Assert.Equal(0f, line.NodeSpeed());
      Assert.Equal(side, mill.InputDeck);

      var tree = new TreeAttribute();
      mill.ToTreeAttributes(tree);
      var (reloaded, loaded, _, _) = Stand(orientation, junctions, sense, true);
      using (reloaded) {
        loaded.FromTreeAttributes(tree, reloaded.World);
        Assert.Equal(side, loaded.InputDeck);
      }
    }
  }

  // Fails when the drive is synced only inside a pass (mutant: no idle hook, SyncDrive behind IsRolling): an empty mill driven by its registered tick never tells the client which deck the rolls feed from.
  [Theory]
  [MemberData(nameof(Runs))]
  public void An_empty_mill_tells_the_client_its_feed_side_through_its_tick(
    string orientation,
    int junctions,
    int sense,
    bool positive
  ) {
    var (world, mill, line, _) = Stand(orientation, junctions, sense, positive);
    using (world) {
      line.Tick(40);
      Assert.True(line.NodeSpeed() != 0f);
      Assert.False(mill.IsReadyToProduce);

      mill.GetBehavior<BEBehaviorProductionMachine>()!
        .DriveProductionTick(0.25f);

      var tree = new TreeAttribute();
      mill.ToTreeAttributes(tree);
      var (client, copy, _, _) = Stand(orientation, 0, 1, true);
      using (client) {
        copy.FromTreeAttributes(tree, client.World);
        Assert.Equal(mill.InputDeck, copy.InputDeck);
        Assert.Equal(mill.OutputDeck, copy.OutputDeck);
      }
    }
  }
}
