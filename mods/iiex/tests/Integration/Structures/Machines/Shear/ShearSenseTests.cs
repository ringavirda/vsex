using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.Shear;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shear's loose wheel on the server against the one a client draws, behind a run with reversing junctions.</summary>
public class ShearSenseTests {
  public static IEnumerable<object[]> Runs() {
    foreach (string orientation in new[] { "ns", "we" })
      foreach (int junctions in new[] { 0, 1, 2 })
        foreach (int sense in new[] { 1, -1 })
          foreach (bool positive in new[] { true, false })
            yield return [orientation, junctions, sense, positive];
  }

  // The phase the loose wheel is drawn at on a shear of the drawn hand, radians.
  private static float DrawnWheel(BlockEntityShear shear) =>
    float.DegreesToRadians(
      shear
        .DrawnMotion()
        .Offsets.Single(o => o.Element == "ThirdWheel")
        .Degrees.Z
    );

  private static float Apart(float a, float b) {
    float d = (a - b) % MathF.Tau;
    return MathF.Abs(
      d > MathF.PI ? d - MathF.Tau
      : d < -MathF.PI ? d + MathF.Tau
      : d
    );
  }

  // Fails when the server's wheel phase or its turning sense is taken from the solved angle and speed: behind one reversing junction the piece is caught on a tooth the client does not draw.
  [Theory]
  [MemberData(nameof(Runs))]
  public void The_server_wheel_is_the_wheel_the_client_draws(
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

      shear.DrawTrain(world.World, before, 0f);
      float drawnBefore = DrawnWheel(shear);
      shear.DrawTrain(world.World, after, 0f);
      float drawnAfter = DrawnWheel(shear);

      Assert.True(Apart(drawnBefore, drawnAfter) > 0f);
      Assert.True(Apart(shear.Wheel, drawnAfter) < 1e-3f);
      float turn = (drawnAfter - drawnBefore) % MathF.Tau;
      bool drawnForward = turn > 0f ? turn < MathF.PI : turn < -MathF.PI;
      Assert.Equal(drawnForward, shear.TurnsForward);
    }
  }
}
