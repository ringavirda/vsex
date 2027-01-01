using System.Collections.Generic;
using ExpandedLib.Testing;
using Xunit;
using Xunit.Abstractions;

namespace PipesAndPowerExpanded.Tests;

/// <summary>Every ppex block, loaded from its shipped JSON and built, under the stranger law.</summary>
[GuardOf(typeof(StrangerLaw), nameof(StrangerLaw.Run))]
public class StrangerLawGuards(ITestOutputHelper output) {
  // The start of a finding, and why it stands.
  private static readonly Dictionary<string, string> Exceptions = [];

  // Fails when a stranger changes or takes something of a protected block.
  [Fact]
  public void A_stranger_takes_nothing_of_a_protected_block() {
    BlockLaws.Law law = StrangerLaw.Run(LoadedLine.Load("ppex"), "ppex");
    output.WriteLine(law.ToString());
    output.WriteLine(string.Join("\n", law.Structures));
    output.WriteLine(string.Join("\n", law.Findings));
    Assert.True(
      law.Blocks >= 1 && law.Cases >= 6,
      $"the law judged {law.Blocks} ppex blocktypes in {law.Cases} cases"
    );
    Assert.Empty(StrangerLaw.Unexplained(law, Exceptions));
  }
}
