using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>Every iiex construction stage under <see cref="StageSoundLaw"/>, in a world loaded as the game so
/// each stage hears the sounds its materials, tools and the craft sequence catalogue give it on a server.</summary>
[GuardOf(typeof(StageSoundLaw), nameof(StageSoundLaw.Run))]
[Collection(ItemViewsCollection.Name)]
public class StageSoundLawGuards(ITestOutputHelper output) {
  /// <summary>The blocktypes the law paid at its last green run.</summary>
  private const int Floor = 15;

  /// <summary>The stages the law paid at its last green run; fewer means a stage stopped being paid by a
  /// click on its block.</summary>
  private const int CaseFloor = 1694;

  /// <summary>Variant code, and the defect awaiting a fix.</summary>
  private static readonly Dictionary<string, string> Known = [];

  // Fails when a stage is paid silently (mutants: PaidSound's tool fallback dropped and the forged parts and cogs
  // taken off the places list; a toolless stage given no default).
  [Fact]
  public void Every_paid_construction_stage_plays_a_sound() {
    using TestWorld world = ItemViewsCollection.LoadIiex();
    Premise.NotEmpty(
      world.World.Blocks.Where(b =>
        b?.Code?.Domain == "iiex"
        && b.BlockEntityBehaviors?.Any(x =>
          x.Name == nameof(ExpandedLib.Blocks.ExRightClickConstructable)
        ) == true
      ),
      "iiex blocks with construction stages"
    );
    BlockLaws.Law law = StageSoundLaw.Run(world, "iiex");

    output.WriteLine(law.ToString());
    foreach (string finding in law.Findings)
      output.WriteLine("  " + finding);
    Assert.True(
      law.Blocks >= Floor,
      $"the stage sound law paid {law.Blocks} iiex blocktypes, below its floor of {Floor}"
    );
    Assert.True(
      law.Cases >= CaseFloor,
      $"the stage sound law paid {law.Cases} iiex stages, below its floor of {CaseFloor}"
    );
    FindingLists.Assert(
      law.Findings,
      new Dictionary<string, string>(),
      Known,
      BlockLaws.CodeOf
    );
  }
}
