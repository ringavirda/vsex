using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;
using Xunit.Abstractions;

namespace SteelmakingExpanded.Tests;

/// <summary>Every smex block, loaded from its shipped JSON and built, under the stranger law.</summary>
[GuardOf(typeof(StrangerLaw), nameof(StrangerLaw.Run))]
public class StrangerLawGuards(ITestOutputHelper output) {
  // The start of a finding, and why it stands.
  private static readonly Dictionary<string, string> Exceptions = Allowed();

  // Fails when a stranger changes or takes something of a protected block.
  [Fact]
  public void A_stranger_takes_nothing_of_a_protected_block() {
    TestWorld world = LoadedLine.Load(LoadedLine.Mods);
    // Loading disposes the mod's system, whose unpatching takes the same patch methods off under any id.
    using var mod = new HarmonyFixture(
      "smextest.strangermod",
      typeof(SteelmakingExpanded.Patches.ToolMoldPatches).Assembly
    );
    BlockLaws.Law law = StrangerLaw.Run(world, "smex");
    output.WriteLine(law.ToString());
    output.WriteLine(string.Join("\n", law.Structures));
    output.WriteLine(string.Join("\n", law.Findings));
    Assert.True(
      law.Blocks >= 1 && law.Cases >= 6,
      $"the law judged {law.Blocks} smex blocktypes in {law.Cases} cases"
    );
    Assert.Empty(StrangerLaw.Unexplained(law, Exceptions));
  }

  // Reinforcement alone stops no use, and the game's own tool mold gives itself to any empty hand.
  private static Dictionary<string, string> Allowed() {
    const string reason =
      "an empty mold or a barrel is picked up by use, which reinforcement alone does not stop, as with the game's mold";
    var allowed = new Dictionary<string, string> {
      ["smex:moltenbarrel reinforced, clicked with an empty hand and sneak "] =
        reason,
    };
    foreach (
      Block mold in LoadedLine.Blocks.Where(b =>
        b.Code.Domain == "smex"
        && b.Code.Path.StartsWith("toolmold-")
        && b.Variant["materialtype"] == "fired"
      )
    )
      allowed[$"{mold.Code} reinforced, clicked with an empty hand and "] =
        reason;
    return allowed;
  }
}
