using ExpandedLib.Testing;
using Xunit;
using Xunit.Abstractions;

namespace BaggeBlower.Tests;

/// <summary>The blower's hosted network port under the port reload law.</summary>
[GuardOf(typeof(PortReloadLaw), nameof(PortReloadLaw.Run))]
public class PortReloadLawGuards(ITestOutputHelper output) : LoadedTest {
  // Fails when a hosted member leaves a cell the graph already holds alone as it initializes.
  [Fact]
  public void Every_hosted_port_is_on_its_neighbours_network_after_a_load() {
    BlockLaws.Law law = PortReloadLaw.Run(World, "bbm");
    output.WriteLine(law.ToString());
    Assert.True(
      law.Blocks >= 1 && law.Cases >= 1,
      $"the law judged {law.Blocks} bbm blocktypes in {law.Cases} cases"
    );
    Assert.Empty(law.Findings);
  }
}
