using System.Linq;
using ExpandedLib.Testing;
using Vintagestory.GameContent;
using Xunit;
using Xunit.Abstractions;

namespace BaggeBlower.Tests;

/// <summary>The blower, filled and built, under the refused break law.</summary>
[GuardOf(typeof(RefusedBreakLaw), nameof(RefusedBreakLaw.Run))]
public class RefusedBreakLawGuards(ITestOutputHelper output) : LoadedTest {
  // Fails when the blower drops, empties or leaves its network ahead of a break its behaviours refuse.
  [Fact]
  public void The_blower_keeps_everything_when_its_break_is_refused() {
    if (World.Api.ModLoader.GetModSystem<ModSystemBlockReinforcement>() == null) {
      var reinforcement = new ModSystemBlockReinforcement();
      World.Mods.Register(reinforcement);
      reinforcement.Start(World.Api);
    }
    BlockLaws.Law law = RefusedBreakLaw.Run(World, "bbm");
    output.WriteLine(law.ToString());
    output.WriteLine(string.Join("\n", law.Structures.Concat(law.Findings)));
    Assert.True(
      law.Blocks >= 1 && law.Cases >= 2,
      $"the law judged {law.Blocks} bbm blocktypes in {law.Cases} cases"
    );
    Assert.Empty(law.Findings);
  }
}
