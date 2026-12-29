using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every iiex item laid out as a bar is at least three times as long as it is wide, as the
/// <see cref="ItemViewKind.Bar"/> rule says.</summary>
[Collection(SharedIiex.Name)]
public class BarKindGuards(SharedIiex shared) {
  /// <summary>The box's longest, middle and shortest side in voxels; the library keeps the measure internal.</summary>
  private static double[] Extents(object box) =>
    (double[])
      box.GetType()
        .GetMethod(
          "Extents",
          System.Reflection.BindingFlags.Instance
            | System.Reflection.BindingFlags.Public
            | System.Reflection.BindingFlags.NonPublic
        )!
        .Invoke(box, null)!;

  // Fails when an item declares the bar kind over a box whose longest side is under three times its middle.
  [Fact]
  public void Every_bar_is_three_times_as_long_as_its_middle_side() {
    var groups = ViewGates
      .Groups(shared.World, "iiex")
      .Where(g => !g.IsBlock && g.Kind == ItemViewKind.Bar)
      .ToList();
    Assert.NotEmpty(groups);
    var narrow = groups
      .Select(g => (g.Codes[0], Sides: Extents(g.Box)))
      .Where(b => b.Sides[0] < 3 * b.Sides[1])
      .Select(b => $"{b.Item1} {b.Sides[0]:0.0} x {b.Sides[1]:0.0}")
      .ToList();
    Assert.True(narrow.Count == 0, string.Join("\n", narrow));
  }
}
