using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>Every iiex block stands up in one world and its signals are read: the census the block
/// laws and the live generic layer choose their cases by.</summary>
[GuardOf(typeof(BlockSignalCensus), nameof(BlockSignalCensus.Run))]
public class BlockSignalCensusGuards(ITestOutputHelper output) {
  [Fact]
  public void Every_block_is_read_and_the_census_printed() {
    var defs = DefinitionGoldens.Collect(
      "iiex",
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    Premise.Covers(defs.Select(DefinitionGoldens.RelativePath), "iiex");

    BlockSignalCensus.Result census = BlockSignalCensus.Run(
      "iiex",
      defs.OfType<ExBlockDef>(),
      [
        typeof(BlockStructureFiller).Assembly,
        typeof(IndustryModule).Assembly,
        typeof(IronIndustryExpandedModSystem).Assembly,
      ],
      world => {
        IndustryModule.RegisterNetworkTypes(world.Networks);
        SeamLumpItems.Register(world);
      }
    );

    output.WriteLine(census.ToString());
    Assert.True(census.Blocks > 0, "no iiex block was stood up");
  }
}
