using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using IronIndustryExpanded.BlockNetworkPipe.Blocks;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>The valve blocks' declared clip actions, traced on client twins: each action plays its
/// clip to the keyframed pose in its declared time, and no two shapes share an animator cache key. The breast wheel
/// declares none, so each clip of its shapes is a static row.
/// The rule is <see cref="ClipLaws"/>'; the findings still awaiting a fix are in
/// <c>clip-actions.json</c>.</summary>
[GuardOf(typeof(ClipLaws), nameof(ClipLaws.Run))]
public class ClipActionGuards(ITestOutputHelper output) {
  [Fact]
  public void Every_valve_plays_its_clips_as_declared() {
    IReadOnlyList<IExDef> defs = Premise.NotEmpty(
      [
        .. BlockValve.Definitions("iiex"),
        .. BlockPressureValve.Definitions("iiex"),
      ],
      "valve definitions"
    );
    BlockLaws.Result result = ClipLaws.Run(
      "iiex",
      defs,
      [
        typeof(BlockStructureFiller).Assembly,
        typeof(IndustryModule).Assembly,
        typeof(IronIndustryExpandedModSystem).Assembly,
      ],
      Path.Combine(
        RepoPaths.Mod("iiex"),
        "tests",
        "Rules",
        "Lists",
        "clip-actions.json"
      ),
      world => {
        IndustryModule.RegisterNetworkTypes(world.Networks);
        SeamLumpItems.Register(world);
      }
    );
    foreach (BlockLaws.Law law in result.Laws)
      output.WriteLine(law.ToString());

    string[] findings = [.. result.Laws.SelectMany(l => l.Findings)];
    Assert.True(findings.Length == 0, string.Join("\n", findings));
  }

  [Fact]
  public void Every_breast_wheel_plays_its_clips_as_declared() {
    IReadOnlyList<IExDef> defs = Premise.NotEmpty(
      [.. BlockBreastWheel.Definitions("iiex")],
      "breast wheel definitions"
    );
    BlockLaws.Result result = ClipLaws.Run(
      "iiex",
      defs,
      [
        typeof(BlockStructureFiller).Assembly,
        typeof(IndustryModule).Assembly,
        typeof(IronIndustryExpandedModSystem).Assembly,
      ],
      Path.Combine(
        RepoPaths.Mod("iiex"),
        "tests",
        "Rules",
        "Lists",
        "breastwheel-clip-actions.json"
      ),
      world => {
        IndustryModule.RegisterNetworkTypes(world.Networks);
        SeamLumpItems.Register(world);
      }
    );
    foreach (BlockLaws.Law law in result.Laws)
      output.WriteLine(law.ToString());

    string[] findings = [.. result.Laws.SelectMany(l => l.Findings)];
    Assert.True(findings.Length == 0, string.Join("\n", findings));
  }
}
