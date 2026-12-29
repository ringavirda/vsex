using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Xunit;
using Xunit.Abstractions;

namespace TwinTubBlower.Tests;

/// <summary>Every twintubblower block hosting a network port under the port reload law.</summary>
[GuardOf(typeof(BlockLaws), nameof(BlockLaws.Run))]
public class PortReloadLawGuards(ITestOutputHelper output) {
  // Fails when a hosted member leaves a cell the graph already holds alone as it initializes.
  [Fact]
  public void Every_hosted_port_is_on_its_neighbours_network_after_a_load() {
    var defs = DefinitionGoldens.Collect(
      "twintubblower",
      typeof(TwinTubBlower.Blocks.BlockTwinTubBlower).Assembly
    );
    Premise.Covers(
      defs.Select(DefinitionGoldens.RelativePath),
      "twintubblower"
    );
    BlockLaws.Law law = BlockLaws.Run(
      "twintubblower",
      defs,
      [
        typeof(BlockStructureFiller).Assembly,
        typeof(IndustryModule).Assembly,
        typeof(TwinTubBlower.Blocks.BlockTwinTubBlower).Assembly,
      ],
      world => world.RegisterNetwork("pipe", system => new PipeNetwork(system)),
      1,
      ["port reload"]
    )["port reload"];
    output.WriteLine(law.ToString());
    Assert.True(
      law.Blocks >= 1 && law.Cases >= 1,
      $"the law judged {law.Blocks} twintubblower blocktypes in {law.Cases} cases"
    );
    Assert.Empty(law.Findings);
  }
}
