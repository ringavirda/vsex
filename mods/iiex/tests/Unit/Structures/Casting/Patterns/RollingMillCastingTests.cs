using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Casting.Patterns;
using IronIndustryExpanded.Structures.Crafting.DesignTable;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The rolling mill's six castings and the patterns that pour them.</summary>
public class RollingMillCastingTests {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(PatternItemDefinitions).Assembly;

  // Part to the flask it pours in, the units one piece holds and the pieces of a pour.
  private static readonly Dictionary<
    string,
    (string Flask, int Units, int Pieces)
  > Parts = new() {
    ["bed"] = ("longflask", 3950, 1),
    ["standard"] = ("pitflask", 2580, 1),
    ["chock"] = ("smallflask", 330, 1),
    ["apron"] = ("longflask", 1460, 2),
    ["pinionstand"] = ("pitflask", 945, 1),
  };

  public static TheoryData<string> PartNames() {
    var data = new TheoryData<string>();
    foreach (string part in Parts.Keys)
      data.Add(part);
    return data;
  }

  private static MoldSpec Mold(string part) =>
    CastingJobSeeds.For($"castrollingmill{part}", Parts[part].Flask);

  // Fails when a casting's pattern pours another item, another weight of iron or another number of pieces than the
  // drawing's, pours in another flask or filling, or sets a fill box outside that flask's sand.
  [Theory]
  [MemberData(nameof(PartNames))]
  public void Each_casting_pours_its_units_and_pieces_in_its_flask(string part) {
    (string flask, int units, int pieces) = Parts[part];

    MoldSpec spec = Mold(part);

    Assert.Equal($"iiex:cast-rollingmill-{part}", spec.Output.Code.ToString());
    Assert.Equal($"iiex:{flask}", spec.Station);
    string filling =
      part == "chock"
        ? "smallflask-filling-rollingmillchock"
        : $"{flask}-filling-castrollingmill{part}";
    Assert.Equal($"iiex:casting/{filling}", spec.Shape);
    Assert.True(
      File.Exists(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "casting",
          $"{filling}.json"
        )
      ),
      $"{filling}.json is not an asset"
    );
    Assert.Equal(pieces, spec.Output.Quantity);
    Assert.Equal(pieces * units, spec.Capacity);
    Assert.Equal(pieces, spec.Cavity.Length);
    (float x1, float x2, float y1, float y2, float z1, float z2) = flask switch {
      "longflask" => (2f, 30f, -14f, -2f, -62f, 14f),
      "pitflask" => (2f, 30f, -14f, 14f, -14f, 14f),
      _ => (2f, 14f, 2f, 14f, 2f, 14f),
    };
    Assert.All(
      spec.Cavity,
      c => {
        Assert.InRange(c.X1, x1, x2);
        Assert.InRange(c.X2, x1, x2);
        Assert.InRange(c.Y1, y1, y2);
        Assert.InRange(c.Y2, y1, y2);
        Assert.InRange(c.Z1, z1, z2);
        Assert.InRange(c.Z2, z1, z2);
      }
    );
  }

  // Fails when the bed's cavity is shorter or longer than the drawn bed, 46 voxels along the drag.
  [Fact]
  public void The_bed_pours_46_long() {
    var box = Assert.Single(Mold("bed").Cavity);

    Assert.Equal(46f, box.Z2 - box.Z1, 3);
    Assert.Equal(16f, box.X2 - box.X1, 3);
  }

  // Fails when a casting's itemtype carries other materialUnits than its pattern pours, so a remelt would not return
  // what the pour took.
  [Theory]
  [MemberData(nameof(PartNames))]
  public void Each_casting_item_holds_the_units_its_pattern_pours(string part) {
    JToken item = DefinitionGoldens
      .Collect("iiex", Iiex)
      .OfType<ExItemDef>()
      .Single(d => d.Code == $"cast-rollingmill-{part}")
      .ToJson();

    Assert.Equal(Parts[part].Units, (int)item["attributes"]!["materialUnits"]!);
    Assert.Equal(
      Mold(part).UnitsPerPiece,
      (int)item["attributes"]!["materialUnits"]!
    );
  }

  // Fails when a mill pattern is not carved from the rolling mill's diagram, or the diagram has no variant of its own.
  [Fact]
  public void The_six_patterns_are_carved_from_the_rolling_mill_diagram() {
    foreach (string part in Parts.Keys)
      Assert.Equal(
        ["rollingmill"],
        DiagramItemDefinitions.PatternDiagrams($"castrollingmill{part}")
      );

    JToken diagram = DefinitionGoldens
      .Collect("iiex", Iiex)
      .OfType<ExItemDef>()
      .Single(d => d.Code == "diagram")
      .ToJson();
    string[] types =
    [
      .. (
        (JArray)
          diagram["variantgroups"]!.Single(g => (string)g["code"]! == "type")[
            "states"
          ]!
      ).Select(s => (string)s!),
    ];

    Assert.Contains("rollingmill", types);
  }
}
