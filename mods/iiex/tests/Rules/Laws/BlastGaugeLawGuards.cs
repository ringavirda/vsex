using System;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.Blower;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>Every blower of the mod under the blast gauge law.</summary>
[GuardOf(typeof(BlastGaugeLaw), nameof(BlastGaugeLaw.Run))]
public class BlastGaugeLawGuards(ITestOutputHelper output) {
  [Fact]
  public void Every_blower_leaves_the_gauge_its_furnace_settled() {
    Premise.Covers(
      [nameof(BlockEntityTwinTubMPBlower)],
      typeof(BlockEntityTwinTubMPBlower)
        .Assembly.GetTypes()
        .Where(t =>
          typeof(BlockEntity).IsAssignableFrom(t)
          && t.Name.EndsWith("Blower", StringComparison.Ordinal)
        )
        .Select(t => t.Name),
      "blower block entities of iiex"
    );
    var world = new TestWorld();
    world.RegisterNetwork("pipe", sys => new PipeNetwork(sys));
    BlockTwinTubMPBlower block = TestBlocks.Configure(
      new BlockTwinTubMPBlower(),
      "iiex:furnace-twintubblower-n",
      120,
      ("type", "twintubblower"),
      ("orientation", "n")
    );
    block.SetNetworkTypeForTest("twintubblower");
    block.ApplyOrientationForTest("n");
    var blower = new BlockEntityTwinTubMPBlower();
    world.Place(new BlockPos(0, 0, 0), block, blower);
    world.Attach(blower);
    ReflectionHelpers.SetProperty(
      blower,
      nameof(blower.NetworkSystem),
      world.Networks
    );
    RccFake.Complete(blower);
    BlockPos outlet = new(0, 1, -2);
    world.PlaceFillerNode(outlet, "pipe", "n");
    world.Place(
      outlet.NorthCopy(),
      TestBlocks.Configure(new Block(), "game:rock-granite", 10)
    );
    world.AddNode(outlet, "pipe");

    BlockLaws.Law law = BlastGaugeLaw.Run(
      world,
      new BlastGaugeLaw.Blower(
        "iiex:furnace-twintubblower",
        typeof(BlockEntityTwinTubMPBlower),
        (PipeNetwork)world.NetworkAt(outlet)!,
        dt =>
          ReflectionHelpers.Invoke(
            blower,
            "Blow",
            BlockEntityTwinTubMPBlower.RatedSpeed,
            dt
          )
      )
    );

    output.WriteLine(law.ToString());
    Assert.Empty(law.Findings);
  }
}
