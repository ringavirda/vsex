using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

[GuardOf(typeof(SectionLaw), nameof(SectionLaw.Run))]
public class SectionLawGuards(ITestOutputHelper output) {
  [Fact]
  public void Every_large_machine_is_lit_from_its_own_cells() {
    using TestWorld world = BlockLaws.Stand(
      Premise.NotEmpty(
        DefinitionGoldens
          .Collect("iiex", typeof(IronIndustryExpandedModSystem).Assembly)
          .OfType<ExBlockDef>(),
        "iiex block definitions"
      ),
      BlockLawGuards.Assemblies,
      BlockLawGuards.Prepare
    );

    BlockLaws.Law law = SectionLaw.Run(world, "iiex");

    output.WriteLine(law.ToString());
    output.WriteLine(string.Join("\n", law.Compared));
    foreach (var entry in world.Log.Entries.ToList())
      world.Log.Expect(entry.Item1, entry.Item2);
    Assert.True(law.Cases > 20, law.ToString());
    Assert.True(law.Findings.Count == 0, string.Join("\n", law.Findings));
  }
}
