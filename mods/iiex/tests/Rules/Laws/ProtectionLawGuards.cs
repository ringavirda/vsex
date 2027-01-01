using System;
using System.IO;
using System.Reflection;
using ExpandedLib.Catalogues;
using ExpandedLib.Testing;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>Every iiex block, built, under the protection law.</summary>
[Collection(HarmonyCollection.Name)]
[GuardOf(typeof(BlockLaws), nameof(BlockLaws.Run))]
public class ProtectionLawGuards(ITestOutputHelper output) {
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
    lock (Assemblies)
      BayOccupancyLoader.Load([(path, File.ReadAllText(path))]);
  };

  // Fails when a finished machine takes a click made with a plumb and square or a padlock in hand.
  [Fact]
  public void Every_finished_block_leaves_protection_to_the_item() {
    BlockLaws.Law law = BlockLaws.Run(
      "iiex",
      Premise.NotEmpty(BlockLawGuards.Defs.Value, "iiex definitions"),
      Assemblies,
      Prepare,
      BlockLaws.GroupsFor(
        Environment.ProcessorCount,
        BlockLaws.FreeMemoryBytes()
      ),
      ["protection"]
    )["protection"];
    output.WriteLine(law.ToString());
    output.WriteLine(string.Join("\n", law.Structures));
    output.WriteLine(string.Join("\n", law.Findings));
    Assert.True(
      law.Blocks >= 75 && law.Cases >= 1000,
      $"the law judged {law.Blocks} iiex blocktypes in {law.Cases} cases"
    );
    Assert.Empty(law.Findings);
  }
}
