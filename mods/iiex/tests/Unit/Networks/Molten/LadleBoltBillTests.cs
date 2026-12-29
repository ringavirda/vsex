using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Construction;
using IronIndustryExpanded.BlockStructures.Ladle.Blocks;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The ladle's stage bills read against its drawing: the bolts each stage draws.</summary>
public class LadleBoltBillTests {
  private static string[] Leaves(JToken elements, string prefix = "") =>
    [
      .. elements.SelectMany(e =>
        e["children"] is JArray { Count: > 0 } kids
          ? Leaves(kids, prefix + (string)e["name"]! + "/")
          : [prefix + (string)e["name"]!]
      ),
    ];

  // Fails when a stage after the bench-made first pays other than a bundle per eight bolts its added elements draw
  // (the lugs' eight, the nozzle's four, the lever's two), pays nails, or pays bolts for a stage that draws none.
  [Fact]
  public void Each_stage_pays_the_bolts_its_elements_draw() {
    JObject shape = JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "shapes", "molten", "ladle.json")
      )
    );
    string[] leaves = Leaves(shape["elements"]!);
    JArray stages = DefinitionStages.Of(
      BlockLadle.Definitions("iiex").Single()
    );

    for (int i = 1; i < stages.Count; i++) {
      string[] added =
      [
        .. ((JArray)stages[i]["addElements"]!).Select(e => (string)e!),
      ];
      int drawn = leaves.Count(l =>
        l.Contains("Bolt") && added.Any(a => l == a || l.StartsWith(a + "/"))
      );
      JToken[] stacks = [.. (stages[i]["requireStacks"] as JArray ?? [])];
      int paid = stacks
        .Where(s => (string)s["code"]! == "iiex:bolt")
        .Sum(s => (int)s["quantity"]!);

      Assert.Equal(BoltBundles.Of(drawn), paid);
      Assert.DoesNotContain(
        stacks,
        s => ((string)s["code"]!).StartsWith("game:metalnailsandstrips")
      );
    }
  }
}
