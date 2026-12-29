using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExpandedLib.Testing;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>Every iiex megablock under the port ring law: the preview rings exactly the ports the placed machine
/// opens out of its footprint, on the cell that carries each, judged against the allowed list.</summary>
[GuardOf(typeof(BlockLaws), nameof(BlockLaws.Run))]
public class PortRingLawGuards(ITestOutputHelper output) {
  private static readonly Assembly[] Assemblies = (Assembly[])
    typeof(BlockLawGuards)
      .GetField("Assemblies", BindingFlags.NonPublic | BindingFlags.Static)!
      .GetValue(null)!;

  private static readonly Action<TestWorld> Prepare = typeof(BlockLawGuards)
    .GetMethod("Prepare", BindingFlags.NonPublic | BindingFlags.Static)!
    .CreateDelegate<Action<TestWorld>>();

  /// <summary>The whole finding line, and why the finding stands.</summary>
  private static readonly Dictionary<string, string> Allowed = new();

  [Fact]
  public void Every_megablock_rings_the_ports_it_opens() {
    BlockLaws.Law law = BlockLaws.Run(
      "iiex",
      BlockLawGuards.Defs.Value,
      Assemblies,
      Prepare,
      BlockLaws.GroupsFor(
        Environment.ProcessorCount,
        BlockLaws.FreeMemoryBytes()
      ),
      ["port ring"]
    )["port ring"];
    Premise.NotEmpty(Enumerable.Range(0, law.Blocks), "iiex megablocks read");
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
