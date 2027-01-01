using ExpandedLib.Helpers;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using TwinTubBlower.BlockEntities;
using TwinTubBlower.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using Xunit.Abstractions;

namespace TwinTubBlower.Tests;

/// <summary>The blower's main under the blast gauge law.</summary>
[GuardOf(typeof(BlastGaugeLaw), nameof(BlastGaugeLaw.Run))]
public class BlastGaugeLawGuards(ITestOutputHelper output) {
  [Fact]
  public void The_blower_leaves_the_gauge_its_consumer_settled() {
    var world = new TestWorld();
    world.RegisterNetwork("pipe", sys => new PipeNetwork(sys));
    BlockTwinTubBlower block = TestBlocks.Configure(
      new BlockTwinTubBlower(),
      "twintubblower:blower-twintubblower-n",
      120,
      ("type", "twintubblower"),
      ("orientation", "n")
    );
    block.SetNetworkTypeForTest("twintubblower");
    block.ApplyOrientationForTest("n");
    var pos = new BlockPos(0, 0, 0);
    Block rock = TestBlocks.Configure(new Block(), "game:rock-granite", 10);
    foreach (BlockFacing face in BlockFacing.ALLFACES)
      world.Place(pos.AddCopy(face), rock);
    var blower = new BlockEntityTwinTubBlower();
    world.Place(pos, block, blower);
    world.Attach(blower);
    world.AddNode(pos, "pipe");
    ReflectionHelpers.SetProperty(
      blower,
      nameof(blower.NetworkSystem),
      world.Networks
    );
    RccFake.Complete(blower);

    BlockLaws.Law law = BlastGaugeLaw.Run(
      world,
      new BlastGaugeLaw.Blower(
        "twintubblower:blower-twintubblower",
        typeof(BlockEntityTwinTubBlower),
        (PipeNetwork)world.NetworkAt(pos)!,
        dt => blower.ProduceAir(TwinTubBlowerValues.TwinTubBlowerMaxSpeed, dt)
      )
    );

    output.WriteLine(law.ToString());
    Assert.Empty(law.Findings);
  }
}
