using System;
using System.Collections.Generic;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Energy.Shafts;
using IronIndustryExpanded.Structures.Machines.Shear;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A cut on a run that breaks and is joined again in mid-stroke.</summary>
public partial class ShearStationTests {
  private static BlockPos WheelAt => ShearAt.AddCopy(0, 0, -5);
  private static BlockPos BreakAt => ShearAt.AddCopy(0, 0, -2);

  private static double TurnedAt(TestWorld world) =>
    MpRun.Read(world.Networks, NodeKey.Centre(ShearAt)).TurnedRad;

  private static BlockPos BeyondAt => ShearAt.AddCopy(0, 0, -3);

  private static bool Joined(TestWorld world) =>
    world.NetworkAt(ShearAt) == world.NetworkAt(BeyondAt);

  // Steps every run of the line as one server clock does, then the stroke.
  private static void StepAll(TestWorld world, BlockEntityShear shear) {
    var nets = new HashSet<BlockNetwork>
    {
      world.NetworkAt(WheelAt)!,
      world.NetworkAt(BeyondAt)!,
      world.NetworkAt(ShearAt)!,
    };
    if (world.NetworkAt(BreakAt) is { } broken)
      nets.Add(broken);
    foreach (BlockNetwork net in nets)
      ((MpShaftNetwork)net).OnTick(world.Accessor, 0.2f, world.Networks);
    shear.AdvanceStroke(0.2f);
  }

  // Another shaft at the cell under the entity that stood there, and the run built anew from the shear.
  private static void Exchange(TestWorld world, BlockCastIronShaft shaft) {
    world.Place(BreakAt, shaft, world.GetBlockEntity(BreakAt));
    world.Networks.RebuildFromRoot(world.Accessor, ShearAt, "mpshaft");
  }

  // "node" takes a cell's node out of the run; "rebuild" turns that cell's shaft across the line and rebuilds the run
  // from the shear, which reaches a part of it.
  private static void Break(TestWorld world, string how) {
    if (how == "node")
      world.RemoveNode(BreakAt);
    else
      Exchange(world, ShaftBlock("we", 704));
    Assert.False(Joined(world), $"{how} left the run whole");
  }

  private static void Mend(TestWorld world, string how) {
    if (how == "node")
      world.AddNode(BreakAt, "mpshaft");
    else
      Exchange(world, ShaftBlock());
    Assert.True(Joined(world));
  }

  // Fails when a split, merge or rebuild loses a node's turned radians (mutant: CopyNode without _turned), or counts the
  // angle's change (mutant: StrokeLeft on DrawnAngleRad). `at`: the share of the eccentric's turn left at the break.
  [Theory]
  [InlineData("node", 0.9f)]
  [InlineData("node", 0.56f)]
  [InlineData("node", 0.3f)]
  [InlineData("rebuild", 0.9f)]
  [InlineData("rebuild", 0.56f)]
  [InlineData("rebuild", 0.3f)]
  public void A_run_broken_in_mid_stroke_neither_jumps_nor_hangs_the_cut(
    string how,
    float at
  ) {
    StockForm bar = Probe(1f, 1f);
    Tests.Stock.Register(bar);
    try {
      (TestWorld world, BlockEntityShear shear) = OnWheel(
        IiexValues.FlywheelInertiaNormal
      );
      using (world) {
        shear.TryFitBlades(Blades(world, 1), out _);
        for (int i = 0; i < 700; i++)
          StepAll(world, shear);
        Assert.True(TurnedAt(world) > 100d);
        Assert.True(shear.TryCrop(Piece(world, bar, 1f, HotC)).Accepted);
        while (shear.Remaining > at * BlockEntityShear.StrokeAngleRad)
          StepAll(world, shear);

        Assert.True(Joined(world));
        double turned = TurnedAt(world);
        Break(world, how);
        double done = 0d;
        for (int i = 0; i < 2000 && shear.IsStroking; i++) {
          // The first joining sets the node's angle apart from the radians it has turned; the second break copies both.
          if (i is 5 or 9)
            Mend(world, how);
          else if (i == 7)
            Break(world, how);
          float left = shear.Remaining;
          bool cutting = shear.IsCutting;
          StepAll(world, shear);
          double now = TurnedAt(world);
          double step = Math.Abs(now - turned);
          turned = now;
          done += step;
          Assert.InRange(step, 0d, 0.2d * 6d);
          float went = left - shear.Remaining;
          // Short of its cut a stroke may be caught again: the eccentric then rests, whichever tooth is the nearer.
          Assert.True(
            went <= step + 0.01d
              || (
                cutting && shear.Remaining >= BlockEntityShear.StrokeAngleRad
              ),
            $"tick {i}: {went} of {step}"
          );
          if (!cutting && shear.IsStroking)
            Assert.Equal(step, went, 0.01d);
        }

        Assert.False(shear.IsStroking, $"{shear.Remaining} left after {done}");
        Assert.InRange(
          done,
          at * BlockEntityShear.StrokeAngleRad - 1.5d,
          (at + 1.25f) * BlockEntityShear.StrokeAngleRad
        );
        Assert.Equal(2, Assert.Single(world.Drops).StackSize);
      }
    } finally {
      Tests.Stock.Unregister(bar.Name);
    }
  }
}
