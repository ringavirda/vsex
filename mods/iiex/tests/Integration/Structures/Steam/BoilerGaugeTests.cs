using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Steam.Boilers;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The Cornish boiler's pressure and water gauges: the frame each clip is held at for the
/// vessel's state, in the shipped shape's own frame count.</summary>
public class BoilerGaugeTests {
  private static readonly string ShapePath = Path.Combine(
    RepoPaths.Assets("iiex"),
    "shapes",
    "boiler",
    "cornish.json"
  );

  /// <summary>The frame count of the shipped shape's <paramref name="code"/> clip.</summary>
  private static int QuantityFrames(string code) {
    JObject? clip = (
      JObject.Parse(File.ReadAllText(ShapePath))["animations"] as JArray
    )
      ?.OfType<JObject>()
      .FirstOrDefault(a => (string?)a["code"] == code);
    Assert.True(
      clip != null,
      $"{ShapePath} carries no '{code}' clip for the gauge to drive."
    );
    return (int)clip!["quantityframes"]!;
  }

  // 600 L of water leaves 1000 L of steam space, so steam litres / 1000 is the pressure in atm.
  // Fails if the needle reads against anything but MaxOutputPressure (5 atm), or goes unclamped.
  [Theory]
  [InlineData(0f, 0f)]
  [InlineData(2500f, 0.5f)]
  [InlineData(5000f, 1f)]
  [InlineData(8000f, 1f)]
  public void The_pressure_needle_reads_internal_pressure_against_the_rating(
    float steam,
    float fraction
  ) {
    int frames = QuantityFrames(BlockEntityBoiler.PressureGaugeAnimation);
    var rig = new BoilerRig().SetWater(600f).SetSteam(steam);

    Assert.Equal(fraction * (frames - 1), rig.Be.PressureGaugeFrame(frames), 3);
  }

  // Fails if the glass reads against MaxBoilWater or the intake fill instead of Capacity (1600 L).
  [Theory]
  [InlineData(0f, 0f)]
  [InlineData(800f, 0.5f)]
  [InlineData(1600f, 1f)]
  public void The_water_glass_reads_the_water_against_capacity(
    float water,
    float fraction
  ) {
    int frames = QuantityFrames(BlockEntityBoiler.WaterGaugeAnimation);
    var rig = new BoilerRig().SetWater(water).SetSteam(0f);

    Assert.Equal(fraction * (frames - 1), rig.Be.WaterGaugeFrame(frames), 3);
  }
}
