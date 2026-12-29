using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ExpandedLib.Definitions;
using ExpandedLib.Industry;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Xunit;
using Xunit.Abstractions;

namespace LeverShear.Tests;

/// <summary>The shear's blocktype under the laws of its breaking, its parts and its clip.</summary>
[GuardOf(typeof(BlockLaws), nameof(BlockLaws.Run))]
public class ShearLawGuards(ITestOutputHelper output) {
  private static readonly Assembly[] Assemblies =
  [
    typeof(BlockStructureFiller).Assembly,
    typeof(IndustryModule).Assembly,
    typeof(BlockLeverShear).Assembly,
  ];

  private static IReadOnlyList<IExDef> Definitions() {
    var defs = DefinitionGoldens.Collect(
      "levershear",
      typeof(BlockLeverShear).Assembly
    );
    Premise.Covers(defs.Select(DefinitionGoldens.RelativePath), "levershear");
    return [.. defs];
  }

  private BlockLaws.Law Run(string name) {
    BlockLaws.Law law = BlockLaws.Run(
      "levershear",
      Definitions(),
      Assemblies,
      null,
      1,
      [name]
    )[name];
    output.WriteLine(law.ToString());
    Assert.True(law.Cases >= 1, law.ToString());
    return law;
  }

  // Fails when a drawn box has no part or no purpose.
  [Theory]
  [InlineData("control")]
  [InlineData("box purpose")]
  public void The_shear_keeps_the_law_on_every_side(string name) =>
    Assert.Empty(Run(name).Findings);

  // The placed shear is a kit of its own recipe, so it comes back beside the paid stages.
  // Fails when a break of some side loses a stack.
  [Fact]
  public void A_break_on_every_side_gives_back_the_kit_and_the_stages() =>
    Assert.All(
      Run("break").Findings,
      finding =>
        Assert.EndsWith(
          "refunds its paid stages and also drops its own code",
          finding
        )
    );

  // Fails when the shape gains a clip nothing plays, or a row of clip-actions.json matches no finding.
  [Fact]
  public void Every_clip_of_the_shear_has_a_driver() {
    BlockLaws.Result result = ClipLaws.Run(
      "levershear",
      Definitions(),
      Assemblies,
      Path.Combine(
        RepoPaths.Mod("levershear"),
        "tests",
        "Invariants",
        "clip-actions.json"
      )
    );

    Assert.True(result["clip driver"].Blocks >= 1);
    Assert.All(result.Laws, law => Assert.Empty(law.Findings));
  }
}
