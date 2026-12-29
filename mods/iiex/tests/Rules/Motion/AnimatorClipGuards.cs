using System.Collections.Generic;
using ExpandedLib.Testing;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>Every clip in iiex's shipped shapes ends in <c>Repeat</c> or <c>Hold</c>, so a block
/// drawn only through its animator keeps its mesh; the rule is
/// <see cref="AnimatorClips"/>'.</summary>
[GuardOf(typeof(AnimatorClips), nameof(AnimatorClips.Check))]
public class AnimatorClipGuards(ITestOutputHelper output) {
  private static readonly string[] Trees =
  [
    RepoPaths.Assets("iiex"),
    RepoPaths.Assets("game"),
  ];

  /// <summary>Shape and clip, and why the clip may end.</summary>
  private static readonly Dictionary<string, string> Allowed = new() {
    [
      "mods/iiex/assets/iiex/shapes/furnace/puddlinghearth.json: clip 'paddle'"
    ] =
      "one draw of the paddle: BlockEntityPuddlingFurnace runs it once a ball and takes the paddle out of the "
      + "hole at its end",
    [
      "mods/iiex/assets/iiex/shapes/furnace/puddlinghearth.json: clip 'rabbling'"
    ] =
      "a held bar's stroke: BlockEntityPuddlingFurnace asks it again as soon as it has ended while the "
      + "rabble is held in the hole",
  };

  /// <summary>Shape and clip, and the defect it records.</summary>
  private static readonly Dictionary<string, string> KnownFindings = new();

  [Fact]
  public void Every_shipped_clip_repeats_or_holds() {
    int shapes = 0,
      clips = 0;
    var findings = new List<string>();
    foreach (string tree in Trees) {
      AnimatorClips.Result result = AnimatorClips.Check(tree);
      shapes += result.Shapes;
      clips += result.Clips;
      findings.AddRange(result.Findings);
    }
    output.WriteLine($"{shapes} shapes, {clips} clips");

    Premise.NotEmpty(LoopingAnimations.ShapeFiles(Trees[0]), "shipped shapes");
    FindingLists.Assert(
      MirrorTwins.Shared(findings),
      Allowed,
      KnownFindings,
      AnimatorClips.Key
    );
  }
}
