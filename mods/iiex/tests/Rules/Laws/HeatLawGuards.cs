using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>iiex's and exlib's sources and iiex's blocks under <see cref="HeatLaw"/>, judged
/// against <c>heat-known.json</c>: a permanent row gives its reason, a row awaiting a fix its task,
/// and a row that excuses nothing fails.</summary>
[GuardOf(typeof(HeatLaw), nameof(HeatLaw.SecondCurve))]
[GuardOf(typeof(HeatLaw), nameof(HeatLaw.BrightShapes))]
[GuardOf(typeof(HeatLaw), nameof(HeatLaw.UnfollowedGroups))]
[GuardOf(typeof(HeatLaw), nameof(HeatLaw.DrawnCold))]
[GuardOf(typeof(HeatLaw), nameof(HeatLaw.ColdAttachments))]
public class HeatLawGuards(ITestOutputHelper output) {
  [Fact]
  public void Heat_is_drawn_by_the_layer() {
    IReadOnlyList<string> files = Premise.NotEmpty(Sources(), "sources");
    string assets = RepoPaths.Assets("iiex");
    string[] findings =
    [
      .. HeatLaw.SecondCurve(files),
      .. HeatLaw.BrightShapes("iiex", assets),
      .. HeatLaw.UnfollowedGroups("iiex", assets),
      .. HeatLaw.DrawnCold(files),
      .. HeatLaw.ColdAttachments(files),
    ];
    foreach (string finding in findings)
      output.WriteLine(finding);
    FindingLists.Assert(
      findings,
      new Dictionary<string, string>(),
      JsonConvert.DeserializeObject<Dictionary<string, string>>(
        File.ReadAllText(
          Path.Combine(
            RepoPaths.Mod("iiex"),
            "tests",
            "Rules",
            "Lists",
            "heat-known.json"
          )
        )
      )!,
      HeatLaw.Key
    );
  }

  private static string[] Sources() =>
    [
      .. new[]
      {
        Path.Combine(RepoPaths.Root, "lib", "src", "ExpandedLib"),
        Path.Combine(RepoPaths.Root, "lib", "src", "ExpandedLib.Industry"),
        RepoPaths.Src("iiex"),
      }.SelectMany(dir =>
        Directory
          .EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories)
          .Where(f =>
            !f.Replace('\\', '/').Contains("/obj/")
            && !f.Replace('\\', '/').Contains("/bin/")
          )
      ),
    ];
}
