using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The drawings of the lined banded bricks, each drawn north away from its lining.</summary>
public class LinedShapeTests {
  private const double Depth = 6;

  private static List<(double[] From, double[] To)> Lining(string shape) =>
    [
      .. JObject.Parse(
        File.ReadAllText(
          Path.Combine(
            RepoPaths.Assets("iiex"),
            "shapes",
            "furnace",
            shape + ".json"
          )
        )
      )["elements"]!
        .Where(e => ((string)e["name"]!).StartsWith("Lining"))
        .Select(e =>
          (
            e["from"]!.Values<double>().ToArray(),
            e["to"]!.Values<double>().ToArray()
          )
        ),
    ];

  [Theory]
  [InlineData("bandedbricklined", false)]
  [InlineData("bandedbricklinedcorner", true)]
  [InlineData("bandedbricklinedface", false)]
  // Fails when the lining is not 6 deep, stops short of an end of its side or of the block's height, or
  // lies on a side that takes none.
  public void Lining_is_six_deep_along_the_whole_side(string shape, bool west) {
    var lining = Lining(shape);
    var wrong = new List<string>();
    for (double x = 0.5; x < 16; x++)
      for (double y = 0.5; y < 16; y++)
        for (double z = 0.5; z < 16; z++) {
          double[] at = [x, y, z];
          bool drawn = lining.Any(box =>
            Enumerable
              .Range(0, 3)
              .All(i => at[i] > box.From[i] && at[i] < box.To[i])
          );
          if (drawn != (z > 16 - Depth || (west && x < Depth)))
            wrong.Add($"{x} {y} {z}");
        }

    Assert.True(wrong.Count == 0, string.Join(", ", wrong.Take(10)));
  }

  [Theory]
  [InlineData("bandedbricklined", false)]
  [InlineData("bandedbricklinedcorner", true)]
  [InlineData("bandedbricklinedface", false)]
  // Fails when a lining box crosses into the outer half of the block, which a leaning wall moves.
  public void Lining_stays_in_the_inner_half(string shape, bool west) {
    var lining = Lining(shape);
    Premise.NotEmpty(lining, "lining boxes");

    Assert.All(
      lining,
      box => Assert.True(box.From[2] >= 8 || (west && box.To[0] <= 8))
    );
  }
}
