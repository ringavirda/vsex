using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExpandedLib.Testing;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>Every iiex block hosting a network port under the port reload law: each port is on its neighbour's
/// network after a load in either order, judged against the allowed list.</summary>
[GuardOf(typeof(BlockLaws), nameof(BlockLaws.Run))]
public class PortReloadLawGuards(ITestOutputHelper output) {
  private static readonly Assembly[] Assemblies = (Assembly[])
    typeof(BlockLawGuards)
      .GetField("Assemblies", BindingFlags.NonPublic | BindingFlags.Static)!
      .GetValue(null)!;

  private static readonly Action<TestWorld> Prepare = typeof(BlockLawGuards)
    .GetMethod("Prepare", BindingFlags.NonPublic | BindingFlags.Static)!
    .CreateDelegate<Action<TestWorld>>();

  /// <summary>The whole finding line, and why the finding stands.</summary>
  private static readonly Dictionary<string, string> Allowed = new();

  // Fails when a hosted member leaves a cell the graph already holds alone as it initializes.
  [Fact]
  public void Every_hosted_port_is_on_its_neighbours_network_after_a_load() {
    BlockLaws.Law law = BlockLaws.Run(
      "iiex",
      Premise.NotEmpty(BlockLawGuards.Defs.Value, "iiex definitions"),
      Assemblies,
      Prepare,
      BlockLaws.GroupsFor(
        Environment.ProcessorCount,
        BlockLaws.FreeMemoryBytes()
      ),
      ["port reload"]
    )["port reload"];
    Assert.True(
      law.Blocks >= 7 && law.Cases >= 96,
      $"the law judged {law.Blocks} iiex blocktypes in {law.Cases} cases"
    );
    output.WriteLine(law.ToString());
    foreach (string finding in law.Findings)
      output.WriteLine("  " + finding);
    FindingLists.Assert(
      law.Findings,
      Allowed,
      new Dictionary<string, string>()
    );
  }
}
