using ExpandedLib.Testing;
using Xunit;
using Xunit.Abstractions;

namespace BaggeBlower.Tests;

/// <summary>The blower's main under the blast gauge law.</summary>
[GuardOf(typeof(BlastGaugeLaw), nameof(BlastGaugeLaw.Run))]
public class BlastGaugeLawGuards(ITestOutputHelper output) : LoadedTest {
  [Fact]
  public void The_blower_leaves_the_gauge_its_furnace_settled() {
    var rig = new DriveTests.Rig(World);
    rig.Turn();

    BlockLaws.Law law = BlastGaugeLaw.Run(
      World,
      new BlastGaugeLaw.Blower(
        "bbm:blower",
        typeof(BlockEntityBaggeBlower),
        rig.Pipes,
        _ => rig.BlowerTick()
      )
    );

    output.WriteLine(law.ToString());
    Assert.Empty(law.Findings);
  }
}
