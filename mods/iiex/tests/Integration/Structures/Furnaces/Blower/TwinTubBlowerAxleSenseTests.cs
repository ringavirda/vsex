using System;
using System.Linq;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The drawn axle of the twin-tub blower turns with the axle at its port, on every placement.</summary>
public class TwinTubBlowerAxleSenseTests {
  private const float NetworkAngle = 0.5f;
  private const int Frames = 60;

  private sealed class PortHost : BlockEntity;

  // Hand, placement, rotateY of its shape in degrees, and the face its port couples on.
  public static TheoryData<string, string, int, string> Placements =>
    new()
    {
      { "twintubblower", "n", 0, "west" },
      { "twintubblower", "e", 270, "north" },
      { "twintubblower", "s", 180, "east" },
      { "twintubblower", "w", 90, "south" },
      { "twintubblowermirror", "n", 0, "east" },
      { "twintubblowermirror", "e", 270, "south" },
      { "twintubblowermirror", "s", 180, "west" },
      { "twintubblowermirror", "w", 90, "north" },
    };

  // Fails when the clip's frame does not follow the driven axle's angle in the shape's own sense: CurrentAngleRad on
  // the drawn n and e rows, a sign flip at the call on s and w, the mirrored rows without that hand's flip.
  [Theory]
  [MemberData(nameof(Placements))]
  public void The_drawn_axle_turns_with_the_axle_at_its_port(
    string hand,
    string placed,
    int rotateY,
    string face
  ) {
    var host = new PortHost { Pos = new BlockPos(0, 1, 0) };
    var port = new BEBehaviorMPFillerPort(host);
    MechPower.Attach(host, port, MechPower.Network(speed: 1f));
    port.Network!.AngleRad = NetworkAngle;
    port.ConfigureFromFiller(null, BlockFacing.FromCode(face), null);
    port.SetOrientations();
    var blower = new BlockEntityTwinTubMPBlower {
      Block = new FacingWorld(
        BlockTwinTubMPBlower.Definitions("iiex").ToArray()
      )
        .Defined.OfType<BlockTwinTubMPBlower>()
        .Single(b =>
          b.Variant["type"] == hand && b.Variant["orientation"] == placed
        ),
    };
    double clip = blower.CycleFrame(port) * 2 * Math.PI / Frames;
    double rad = rotateY * Math.PI / 180;
    double[] axle = [Math.Cos(rad), 0, -Math.Sin(rad)];
    double turned = 0;
    for (int i = 0; i < 3; i++)
      turned += clip * axle[i] * port.AxisSign[i];
    double expected = port.AngleRad;
    double gap = Math.IEEERemainder(turned - expected, 2 * Math.PI);
    Assert.True(
      Math.Abs(gap) < 1e-3,
      $"{hand} {placed}: the drawn axle is at {turned}, the port's axle at {expected}"
    );
  }
}
