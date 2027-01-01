using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ExpandedLib.Catalogues;
using ExpandedLib.Testing;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>Every iiex block, filled and in its network, under the refused break law: struck under a reinforcement,
/// or under another behaviour that stops the break, it drops nothing and keeps everything.</summary>
[Collection(HarmonyCollection.Name)]
[GuardOf(typeof(BlockLaws), nameof(BlockLaws.Run))]
public class RefusedBreakLawGuards(ITestOutputHelper output) {
  private static readonly Assembly[] Assemblies = (Assembly[])
    typeof(BlockLawGuards)
      .GetField("Assemblies", BindingFlags.NonPublic | BindingFlags.Static)!
      .GetValue(null)!;

  // The storage rack takes only what its shipped catalogue lists.
  private static readonly Action<TestWorld> Prepare = world => {
    BlockLawGuards.Prepare(world);
    string path = Path.Combine(
      RepoPaths.Assets("iiex"),
      "config",
      "bayoccupancy",
      "storagerack.json"
    );
    lock (Allowed)
      BayOccupancyLoader.Load([(path, File.ReadAllText(path))]);
  };

  /// <summary>The whole finding line, and why the finding stands.</summary>
  private static readonly Dictionary<string, string> Allowed = new();

  // Fails when a block drops, empties or leaves its network ahead of a break its behaviours refuse.
  [Fact]
  public void Every_block_keeps_everything_when_its_break_is_refused() {
    BlockLaws.Law law = BlockLaws.Run(
      "iiex",
      Premise.NotEmpty(BlockLawGuards.Defs.Value, "iiex definitions"),
      Assemblies,
      Prepare,
      BlockLaws.GroupsFor(
        Environment.ProcessorCount,
        BlockLaws.FreeMemoryBytes()
      ),
      ["refused break"]
    )["refused break"];
    Assert.True(
      law.Blocks >= 75 && law.Cases >= 1000,
      $"the law judged {law.Blocks} iiex blocktypes in {law.Cases} cases"
    );
    output.WriteLine(law.ToString());
    foreach (string drops in law.Structures)
      output.WriteLine("  " + drops);
    foreach (string finding in law.Findings)
      output.WriteLine("  " + finding);
    FindingLists.Assert(
      law.Findings,
      Allowed,
      new Dictionary<string, string>()
    );
  }
}
