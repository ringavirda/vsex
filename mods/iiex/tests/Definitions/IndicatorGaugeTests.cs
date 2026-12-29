using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Pipes.Fittings;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The indicator's readings mapped onto its clip frames, and the clips it names against its shapes.</summary>
public class IndicatorGaugeTests {
  // Fails when the cock is ignored and a shut gauge keeps its reading.
  [Theory]
  [InlineData(0f, false, 0)]
  [InlineData(0.75f, false, 15)]
  [InlineData(1.5f, false, 29)]
  [InlineData(-0.5f, false, 0)]
  [InlineData(4f, false, 29)]
  [InlineData(1.5f, true, 0)]
  public void The_pressure_frame_follows_the_gauge_and_the_cock(
    float pressure,
    bool cockShut,
    int frame
  ) => Assert.Equal(frame, IndicatorGauge.PressureFrame(pressure, cockShut));

  // Fails when the scale's top is taken as 100 C.
  [Theory]
  [InlineData(0f, 0)]
  [InlineData(150f, 15)]
  [InlineData(300f, 29)]
  [InlineData(100f, 10)]
  [InlineData(-40f, 0)]
  [InlineData(800f, 29)]
  public void The_temperature_frame_follows_the_node(
    float temperature,
    int frame
  ) => Assert.Equal(frame, IndicatorGauge.TemperatureFrame(temperature));

  // Fails when a clip with no frames stays named or a keyed clip is left off.
  [Theory]
  [InlineData("cast")]
  [InlineData("riveted")]
  public void Clips_are_the_animations_the_shape_keys(string tier) {
    string path = Path.Combine(
      RepoPaths.Assets("iiex"),
      "shapes",
      "pipe",
      tier,
      "indicator.json"
    );
    var shape = JObject.Parse(File.ReadAllText(path));
    var keyed = ((JArray)shape["animations"]!)
      .Where(a =>
        ((JArray)a["keyframes"]!).Any(k => ((JObject)k["elements"]!).HasValues)
      )
      .Select(a => (string)a["code"]!)
      .Order()
      .ToList();

    Premise.NotEmpty(keyed, "keyed clips");
    Assert.Equal(keyed, PipeIndicatorDefinitions.Clips.Order().ToList());
    Assert.All(
      (JArray)shape["animations"]!,
      a => Assert.Equal(30, (int)a["quantityframes"]!)
    );
    Assert.Equal(30, IndicatorGauge.FrameCount);
  }
}
