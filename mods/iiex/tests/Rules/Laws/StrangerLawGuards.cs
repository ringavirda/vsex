using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using ExpandedLib.Catalogues;
using ExpandedLib.Testing;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>Every iiex block, built, under the stranger law.</summary>
[Collection(HarmonyCollection.Name)]
[GuardOf(typeof(BlockLaws), nameof(BlockLaws.Run))]
public class StrangerLawGuards(ITestOutputHelper output) {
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

  // The start of a finding, and why it stands.
  private static readonly Dictionary<string, string> Exceptions = Allowed();

  // Knocking the key out, the hammer with sneak on the key, is not among them.
  private static Dictionary<string, string> Allowed() {
    const string work =
      "a padlock bars no work on the game's anvil: anyone lays metal on it, turns it and takes it off";
    var allowed = new Dictionary<string, string> {
      [
        "iiex:castanvil-bare padlocked, clicked with an empty hand and none on horn at "
      ] = work,
      [
        "iiex:castanvil-bare padlocked, clicked with an empty hand and sneak on horn at "
      ] = work,
      [
        "iiex:castanvil-bare padlocked, clicked with an empty hand and ctrl on horn at "
      ] = work,
      [
        "iiex:crafting-workbench-n reinforced, clicked with an empty hand and "
      ] =
        "the piece lying on the bench is taken by use, which reinforcement alone does not stop, as with a chest",
    };
    foreach (string face in new[] { "iron", "meteoriciron", "steel" })
      foreach (
        string click in new[]
        {
        "an empty hand and none on horn",
        "an empty hand and sneak on horn",
        "an empty hand and ctrl on horn",
        "iiex:pig and sneak",
        "iiex:hammer-cruciblesteel and none",
        "iiex:hammer-cruciblesteel and ctrl",
        "iiex:hammer-cruciblesteel and sneak at ",
        "iiex:hammer-cruciblesteel and sneak on horn",
        }
      )
        allowed[$"iiex:castanvil-{face} padlocked, clicked with {click}"] = work;
    return allowed;
  }

  // Fails when a stranger changes or takes something of a protected block.
  [Fact]
  public void A_stranger_takes_nothing_of_a_protected_block() {
    using var lib = new HarmonyFixture(
      "iiextest.strangerlib",
      typeof(ExpandedLib.Structures.BlockStructureFiller).Assembly
    );
    using var industry = new HarmonyFixture(
      "iiextest.strangerindustry",
      typeof(ExpandedLib.Industry.IndustryModule).Assembly
    );
    using var mod = new HarmonyFixture(
      "iiextest.strangermod",
      typeof(IronIndustryExpanded.Patches.Anvil.ShingleSlagTexturePatch).Assembly
    );
    BlockLaws.Law law = BlockLaws.Run(
      "iiex",
      Premise.NotEmpty(BlockLawGuards.Defs.Value, "iiex definitions"),
      Assemblies,
      Prepare,
      BlockLaws.GroupsFor(
        Environment.ProcessorCount,
        BlockLaws.FreeMemoryBytes()
      ),
      ["stranger"]
    )["stranger"];
    output.WriteLine(law.ToString());
    output.WriteLine(string.Join("\n", law.Structures));
    output.WriteLine(string.Join("\n", law.Findings));
    Assert.True(
      law.Blocks >= 75 && law.Cases >= 1000,
      $"the law judged {law.Blocks} iiex blocktypes in {law.Cases} cases"
    );
    Assert.Empty(StrangerLaw.Unexplained(law, Exceptions));
  }
}
