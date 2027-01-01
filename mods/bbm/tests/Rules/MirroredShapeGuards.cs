using System.Collections.Generic;
using System.IO;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace BaggeBlower.Tests;

/// <summary>The mirrored blower's shape and layout are the drawn one's reflected across x = 8 of the principal
/// cell.</summary>
[GuardOf(typeof(MirrorLaw), nameof(MirrorLaw.Shape))]
public class MirroredShapeGuards {
  private static JObject Read(string file) =>
    JObject.Parse(
      File.ReadAllText(Path.Combine(RepoPaths.Assets("bbm"), file))
    );

  // Fails when either shape is changed alone.
  [Fact]
  public void The_mirrored_shape_is_the_drawing_reflected() =>
    Holds(
      MirrorLaw.Shape(
        Read("shapes/block/blower.json"),
        Read("shapes/block/blowermirror.json"),
        MirrorLaw.X
      )
    );

  // Fails when a box or stage of either layout is changed alone.
  [Fact]
  public void The_mirrored_layout_is_the_drawing_reflected() =>
    Holds(
      MirrorLaw.Layout(
        Read("layouts/blower/blower.json"),
        Read("layouts/blower/blowermirror.json"),
        MirrorLaw.X
      )
    );

  private static void Holds(List<string> faults) =>
    Assert.True(faults.Count == 0, string.Join("\n", faults));
}
