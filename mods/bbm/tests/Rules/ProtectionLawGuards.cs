using ExpandedLib.Testing;
using Xunit;
using Xunit.Abstractions;

namespace BaggeBlower.Tests;

/// <summary>The blower, built, under the protection law.</summary>
[GuardOf(typeof(ProtectionLaw), nameof(ProtectionLaw.Run))]
public class ProtectionLawGuards(ITestOutputHelper output) : LoadedTest {
  // Fails when a finished machine takes a click made with a plumb and square or a padlock in hand.
  [Fact]
  public void Every_finished_block_leaves_protection_to_the_item() {
    BlockLaws.Law law = ProtectionLaw.Run(World, "bbm");
    output.WriteLine(law.ToString());
    output.WriteLine(string.Join("\n", law.Structures));
    Assert.True(
      law.Blocks >= 1 && law.Cases >= 6,
      $"the law judged {law.Blocks} bbm blocktypes in {law.Cases} cases"
    );
    Assert.True(law.Findings.Count == 0, string.Join("; ", law.Findings));
  }
}
