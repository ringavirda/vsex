using System;
using System.Collections.Generic;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shear's server crank against the crank a client draws, behind a run with reversing junctions.</summary>
public class ShearSenseTests {
  public static IEnumerable<object[]> Runs() {
    foreach (string orientation in new[] { "ns", "we" })
      foreach (int junctions in new[] { 0, 1, 2 })
        foreach (int sense in new[] { 1, -1 })
          foreach (bool positive in new[] { true, false })
            yield return [orientation, junctions, sense, positive];
  }

  private static float DrawnCrank(BlockEntityShear shear) =>
    (float)ReflectionHelpers.GetField(shear, "_drawCrank")!;

  private static float Apart(float a, float b) {
    float d = (a - b) % MathF.Tau;
    return MathF.Abs(
      d > MathF.PI ? d - MathF.Tau
      : d < -MathF.PI ? d + MathF.Tau
      : d
    );
  }

  // Fails when the server's crank phase or its turning sense is taken from the solved angle and speed: behind one reversing junction the stroke ends at a close the client does not draw.
  [Theory]
  [MemberData(nameof(Runs))]
  public void The_server_crank_is_the_crank_the_client_draws(
    string orientation,
    int junctions,
    int sense,
    bool positive
  ) {
    var (world, shear, pos) = ShearStationTests.Shear(orientation: orientation);
    using (world) {
      BlockFacing axis = ((BlockShear)shear.Block).ShaftPositiveEnd;
      MpSenseRig line = MpSenseRig.Lay(
        world,
        pos,
        shear.GetBehavior<BEBehaviorNetworkMember>()!,
        positive ? axis : axis.Opposite,
        junctions,
        sense
      );
      line.Tick(40);
      double before = line.ClientAngle(shear);
      line.Tick();
      double after = line.ClientAngle(shear);

      shear.DrawCrank(world.World, before);
      float drawnBefore = DrawnCrank(shear);
      shear.DrawCrank(world.World, after);
      float drawnAfter = DrawnCrank(shear);

      Assert.True(Apart(drawnBefore, drawnAfter) > 0f);
      Assert.True(Apart(shear.Crank, drawnAfter) < 1e-3f);
      float turn = (drawnAfter - drawnBefore) % MathF.Tau;
      bool drawnForward = turn > 0f ? turn < MathF.PI : turn < -MathF.PI;
      Assert.Equal(drawnForward, shear.TurnsForward);
    }
  }
}
