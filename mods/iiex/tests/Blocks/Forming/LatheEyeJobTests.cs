using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The large boss's shaper stroke lifts the clapper less than the stock stroke.</summary>
public class LatheEyeJobTests {
  private static JObject Load(string file, params string[] path) =>
    JObject.Parse(
      File.ReadAllText(Path.Combine([RepoPaths.Assets("iiex"), .. path, file]))
    );

  private static JObject Clip(JObject shape, string code) =>
    (JObject)shape["animations"]!.Single(a => (string)a["code"]! == code);

  // Fails when the large boss's stroke lifts the clapper as far as the stock stroke (mutant: cycle-bosslarge's return lift put back to -12 in shapes/forming/shaper.json).
  [Fact]
  public void The_large_boss_stroke_lifts_the_clapper_to_8_degrees() {
    JObject shape = Load("shaper.json", "shapes", "forming");
    double Lift(string code) =>
      Clip(shape, code)["keyframes"]!
        .Select(k => (double?)k["elements"]!["Clapper"]?["rotationX"] ?? 0)
        .Min();
    Assert.Equal(-12.0, Lift("cycle"));
    Assert.Equal(-8.0, Lift("cycle-bosslarge"));
  }
}
