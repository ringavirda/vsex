using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent.Mechanics;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>iiex's mechanical-power behaviours under <see cref="AxisSigns"/>: each placed in the
/// four facings gives one <c>AxisSign</c> per world axis.</summary>
[GuardOf(typeof(AxisSigns), nameof(AxisSigns.Check))]
public class AxisSignGuards(ITestOutputHelper output) {
  // The side variant wears the facing's first letter.
  private static Dictionary<
    Type,
    Func<BlockFacing, BEBehaviorMPBase>
  > Placements() =>
    new() {
      [typeof(BEBehaviorMPAxleWall)] = facing => {
        string rotation = facing.Axis == EnumAxis.X ? "we" : "ns";
        var be = new BlockEntityAxleWall {
          Block = TestBlocks.Configure(
            new BlockAxleWall(),
            $"iiex:woodenaxlewall-red-{rotation}",
            1,
            ("brick", "red"),
            ("rotation", rotation)
          ),
        };
        return new BEBehaviorMPAxleWall(be);
      },
      [typeof(BEBehaviorTakeoffPort)] = facing => {
        var port = new BEBehaviorTakeoffPort(new BlockEntityStructureFiller());
        port.ConfigureFromFiller(null, facing, null);
        return port;
      },
    };

  [Fact]
  public void Every_behaviour_gives_one_sign_per_axis() {
    Premise.NotEmpty(
      AxisSigns.MechanicalTypes(typeof(IronIndustryExpandedModSystem).Assembly),
      "mechanical-power behaviours"
    );

    AxisSigns.Result result = AxisSigns.Check(
      typeof(IronIndustryExpandedModSystem).Assembly,
      Placements()
    );
    foreach (string line in result.Placements.Concat(result.Findings))
      output.WriteLine(line);

    FindingLists.Assert(
      result.Findings,
      new Dictionary<string, string> {
        [nameof(BEBehaviorMPAxleWall)] =
          "an axle: vanilla's axle sets its sign from the rotation variant and names no discovery face, and the network finds it through its neighbours",
      },
      new Dictionary<string, string>(),
      finding => finding.Split(' ')[0]
    );
  }
}
