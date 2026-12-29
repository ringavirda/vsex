using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The pool's iron floor and slag notch are the heights the cold blast hearth's canal floors are drawn at.</summary>
public class HearthNotchShapeTests {
  // The floor's height within its own cell, in voxels.
  private static float CanalFloorBand(string canal) {
    string path = Path.Combine(
      RepoPaths.Assets("iiex"),
      "shapes",
      "furnace",
      "coldblasthearth.json"
    );
    JToken slab = Premise
      .NotEmpty(
        JObject
          .Parse(File.ReadAllText(path))
          .SelectTokens(
            $"$..[?(@.name=='{canal}')].children[?(@.name=='Slab')]"
          ),
        canal + " Slab elements"
      )
      .First();
    float y = slab["from"]![1]!.Value<float>();
    for (JToken? up = slab.Parent; up != null; up = up.Parent)
      if (up is JObject parent && parent != slab && parent["from"] != null)
        y += parent["from"]![1]!.Value<float>();
    return y % 16;
  }

  // Fails when HearthIronNotchBand moves off the iron canal's drawn floor.
  [Fact]
  public void The_iron_floor_band_is_the_iron_canal_floor() =>
    Assert.Equal(
      IiexValues.HearthIronNotchBand,
      CanalFloorBand("IronTapCanal")
    );

  // Fails when HearthSlagSpoutBand moves off the slag canal's drawn floor.
  [Fact]
  public void The_slag_notch_band_is_the_slag_canal_floor() =>
    Assert.Equal(
      IiexValues.HearthSlagSpoutBand,
      CanalFloorBand("SlagTapCanal")
    );
}
