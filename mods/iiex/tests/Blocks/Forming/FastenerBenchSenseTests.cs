using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A fastener bench's strike distance against the drive clip a client draws, behind a run with reversing junctions.</summary>
public class FastenerBenchSenseTests {
  public static IEnumerable<object[]> Runs() {
    foreach (
      string type in new[]
      {
        BlockFastenerBench.NailCutter,
        BlockFastenerBench.Riveter,
      }
    )
      foreach (
        string orientation in type == BlockFastenerBench.Riveter
          ? new[] { "w", "s" }
          : new[] { "s", "e" }
      )
        foreach (int junctions in new[] { 0, 1, 2 })
          foreach (int sense in new[] { 1, -1 })
            foreach (bool positive in new[] { true, false })
              yield return [type, orientation, junctions, sense, positive];
  }

  private static (
    TestWorld World,
    BlockEntityFastenerBench Bench,
    BlockPos Pos
  ) Stand(string type, string orientation) {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", n => new MpShaftNetwork(n));
    Block block = TestBlocks.Configure(
      new BlockFastenerBench(),
      $"iiex:forming-{type}-{orientation}",
      1,
      ("type", type),
      ("orientation", orientation)
    );
    IEnumerable<ExBlockDef> defs = BlockFastenerBench.Definitions("iiex");
    block.Attributes = new JsonObject(
      DefinitionLayouts.Resolved(
        defs.First(d =>
          d.VariantGroups.Single(g => g.Name == "type").States[0] == type
        )
      )["attributes"]!
    );
    block.Shape = new CompositeShape {
      rotateY = ((IFillerHost)block).StructureAngle,
    };
    var pos = new BlockPos(8, 1, 8);
    var bench = BenchJobs.Bind(world, new BlockEntityFastenerBench());
    world.Place(pos, block, bench);
    world.Initialize(bench);
    return (world, bench, pos);
  }

  // Fails when the strike distance reads the solved angle and speed: behind one reversing junction the stroke ends at a frame the drawn drive clip is not at.
  [Theory]
  [MemberData(nameof(Runs))]
  public void The_strike_is_where_the_drawn_drive_clip_reaches_it(
    string type,
    string orientation,
    int junctions,
    int sense,
    bool positive
  ) {
    var (world, bench, pos) = Stand(type, orientation);
    using (world) {
      BlockPos port = MpRunSeed.PortOf(world, pos);
      BEBehaviorNetworkMember member = (
        port.Equals(pos)
          ? bench.GetBehavior<BEBehaviorNetworkMember>()
          : world.GetBlockEntity(port)!.GetBehavior<BEBehaviorNetworkMember>()
      )!;
      BlockFacing axis = member.Connectors[0];
      MpSenseRig line = MpSenseRig.Lay(
        world,
        port,
        member,
        positive ? axis : axis.Opposite,
        junctions,
        sense
      );
      line.Tick(40);
      double before = line.ClientAngle(bench);
      line.Tick();
      double after = line.ClientAngle(bench);
      float toStrike = (float)
        ReflectionHelpers.GetProperty(bench, "StrikeDistanceRad")!;

      // The node's angle the clip next stands on the strike frame at, going the way the client draws it.
      bench.StepDrive(after + Math.Sign(after - before) * toStrike);
      float frame = (float)ReflectionHelpers.GetField(bench, "_driveFrame")!;

      Assert.Equal(BenchDrive.StrikeFrame(type)!.Value, frame, 0.01f);
    }
  }
}
