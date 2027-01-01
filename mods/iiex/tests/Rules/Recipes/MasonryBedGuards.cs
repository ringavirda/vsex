using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A bill of iiex or bbm that lays 3 or more bricks pays a bed for them: mortar, 1 for each 8
/// bricks rounded up, or fire clay.</summary>
public class MasonryBedGuards {
  /// <summary>One entry of a bill.</summary>
  public readonly record struct Paid(string Code, int Quantity);

  private static IEnumerable<string> Assets(string mod, string folder) =>
    Directory.EnumerateFiles(
      Path.Combine(RepoPaths.Mod(mod), "assets", mod, folder),
      "*.json",
      SearchOption.AllDirectories
    );

  private static IEnumerable<(string Name, List<Paid> Bill)> Recipes(string mod) {
    foreach (string file in Assets(mod, Path.Combine("recipes", "grid"))) {
      JToken json = JToken.Parse(File.ReadAllText(file));
      foreach (JToken recipe in json is JArray many ? many : [json]) {
        var cells = ((string)recipe["ingredientPattern"]!).Where(char.IsLetter);
        List<Paid> bill =
        [
          .. cells
            .Select(c => recipe["ingredients"]![c.ToString()]!)
            .Where(i => (bool?)i["isTool"] != true)
            .Select(i => new Paid(
              (string)i["code"]!,
              (int?)i["quantity"] ?? 1
            )),
        ];
        yield return ($"{mod} {(string?)recipe["name"]}", bill);
      }
    }
  }

  private static IEnumerable<(string Name, List<Paid> Bill)> Stages(string mod) {
    foreach (string file in Assets(mod, "blocktypes")) {
      JToken json = JToken.Parse(File.ReadAllText(file));
      foreach (JArray stages in json.SelectTokens("$..stages").OfType<JArray>())
        foreach (JToken stage in stages)
          yield return (
            $"{mod} {Path.GetFileName(file)} {(string?)stage["name"]}",
            [
              .. (stage["requireStacks"] ?? new JArray()).Select(r => new Paid(
              (string)r["code"]!,
              (int?)r["quantity"] ?? 1
            )),
            ]
          );
    }
  }

  /// <summary>Whether <paramref name="bill"/> lays 3 or more bricks and pays too little mortar and no fire clay.</summary>
  public static bool Unbedded(List<Paid> bill) {
    int bricks = bill.Where(p => p.Code.Contains("brick")).Sum(p => p.Quantity);
    if (bricks < 3 || bill.Any(p => p.Code == "game:clay-fire"))
      return false;
    int mortar = bill.Where(p => p.Code == "game:mortar").Sum(p => p.Quantity);
    return mortar < (int)Math.Ceiling(bricks / 8.0);
  }

  // Fails when a grid recipe or building stage that lays 3 or more bricks loses its mortar.
  [Fact]
  public void Every_bill_of_3_or_more_bricks_pays_its_bed() {
    var bills = Premise.NotEmpty(
      new[] { "iiex", "bbm" }.SelectMany(m => Recipes(m).Concat(Stages(m))),
      "iiex and bbm bills"
    );

    Assert.Equal([], bills.Where(b => Unbedded(b.Bill)).Select(b => b.Name));
  }

  // Fails when Unbedded passes a wall laid dry or with too little mortar, or names one of 2 bricks or in fire clay.
  [Theory]
  [PlantedDefect(typeof(MasonryBedGuards), nameof(Unbedded))]
  [InlineData(3, null, 0, true)]
  [InlineData(2, null, 0, false)]
  [InlineData(8, "game:mortar", 1, false)]
  [InlineData(9, "game:mortar", 1, true)]
  [InlineData(9, "game:mortar", 2, false)]
  [InlineData(9, "game:clay-fire", 1, false)]
  public void A_wall_laid_dry_is_a_finding(
    int bricks,
    string? bed,
    int quantity,
    bool found
  ) {
    List<Paid> bill = [new("game:burnedbrick-fire", bricks)];
    if (bed != null)
      bill.Add(new(bed, quantity));

    Assert.Equal(found, Unbedded(bill));
  }
}
