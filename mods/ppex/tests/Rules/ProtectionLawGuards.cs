using ExpandedLib.Testing;
using Xunit;
using Xunit.Abstractions;

namespace PipesAndPowerExpanded.Tests;

/// <summary>Every ppex block, loaded from its shipped JSON and built, under the protection law.</summary>
[GuardOf(typeof(ProtectionLaw), nameof(ProtectionLaw.Run))]
public class ProtectionLawGuards(ITestOutputHelper output) {
  // Fails when a finished machine takes a click made with a plumb and square or a padlock in hand.
  [Fact]
  public void Every_finished_block_leaves_protection_to_the_item() {
    BlockLaws.Law law = ProtectionLaw.Run(LoadedLine.Load("ppex"), "ppex");
    output.WriteLine(law.ToString());
    output.WriteLine(string.Join("\n", law.Structures));
    Assert.True(
      law.Blocks >= 1 && law.Cases >= 6,
      $"the law judged {law.Blocks} ppex blocktypes in {law.Cases} cases"
    );
    Assert.True(law.Findings.Count == 0, string.Join("; ", law.Findings));
  }
}
