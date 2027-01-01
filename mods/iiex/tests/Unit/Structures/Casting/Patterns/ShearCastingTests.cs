using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.Recipes.Grid.Machines;
using IronIndustryExpanded.Structures.Casting.Patterns;
using IronIndustryExpanded.Structures.Crafting.DesignTable;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shear's four casting kits, their patterns and the frame recipe and bench steps that take them.</summary>
public class ShearCastingTests {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(PatternItemDefinitions).Assembly;

  // Part to the units one piece holds and the pieces a pour yields.
  private static readonly Dictionary<string, (int Units, int Pieces)> Parts =
    new() {
      ["soleplates"] = (2220, 1),
      ["bladestandard"] = (1435, 1),
      ["sideframes"] = (1115, 1),
      ["lever"] = (2510, 1),
    };

  // The parts of a kit's drawing.
  private static readonly Dictionary<string, string[]> Kits = new() {
    ["soleplates"] = ["SoleJaw", "SoleDrive"],
    ["bladestandard"] =
    [
      "BladeStandard",
      "BackStandard",
      "Pedestals",
      "RestPostWest",
      "RestPostEast",
    ],
    ["sideframes"] = ["MiddleFrame", "BackFrame", "TieWest", "TieEast"],
    ["lever"] =
    [
      "Lever",
      "Eccentric",
      "ClutchSleeve",
      "ClutchPlate",
      "ClutchWeight",
      "ClutchFork",
    ],
  };

  public static TheoryData<string> PartNames() {
    var data = new TheoryData<string>();
    foreach (string part in Parts.Keys)
      data.Add(part);
    return data;
  }

  private static MoldSpec LongFlask(string part) {
    Assert.True(
      CastingJobSeeds.TryFor(
        $"castshear{part}",
        "longflask",
        out MoldSpec? spec,
        out string? error
      ),
      $"castshear{part}: {error}"
    );
    return spec!;
  }

  // Fails when a casting's pattern pours another item, another weight of iron or another number of pieces than the
  // drawing's, or sets a fill box outside the long flask's sand.
  [Theory]
  [MemberData(nameof(PartNames))]
  public void Each_casting_pours_its_units_and_pieces_in_the_long_flask(
    string part
  ) {
    (int units, int pieces) = Parts[part];

    MoldSpec spec = LongFlask(part);

    Assert.Equal($"iiex:cast-shear-{part}", spec.Output.Code.ToString());
    Assert.Equal(pieces, spec.Output.Quantity);
    Assert.Equal(pieces * units, spec.Capacity);
    Assert.Equal(pieces, spec.Cavity.Length);
    Assert.All(
      spec.Cavity,
      c => {
        Assert.InRange(c.X1, 2f, 30f);
        Assert.InRange(c.X2, 2f, 30f);
        Assert.InRange(c.Z1, -64f, 16f);
        Assert.InRange(c.Z2, -64f, 16f);
        Assert.InRange(c.Y1, -11.6f, 0.4f);
        Assert.InRange(c.Y2, -11.6f, 0.4f);
      }
    );
  }

  // Fails when a kit's drawing loses or gains a part, or its pattern pours more than the one kit or leaves a part without
  // a fill box.
  [Theory]
  [MemberData(nameof(PartNames))]
  public void A_kit_is_one_pour_of_all_its_parts(string part) {
    JObject shape = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "item",
          $"cast-shear-{part}.json"
        )
      )
    );
    MoldSpec spec = LongFlask(part);

    Assert.Equal(
      Kits[part].Order(),
      shape["elements"]!.Select(e => (string)e["name"]!).Order()
    );
    Assert.Equal(1, spec.Pieces);
    Assert.True(
      (spec.PieceBoxes?[0].Length ?? 1) >= Kits[part].Length,
      $"{part}: fewer boxes than parts"
    );
  }

  // Fails when a casting's itemtype carries other materialUnits than its pattern pours, so a remelt would not return
  // what the pour took.
  [Theory]
  [MemberData(nameof(PartNames))]
  public void Each_casting_item_holds_the_units_its_pattern_pours(string part) {
    JToken item = DefinitionGoldens
      .Collect("iiex", Iiex)
      .OfType<ExItemDef>()
      .Single(d => d.Code == $"cast-shear-{part}")
      .ToJson();

    Assert.Equal(Parts[part].Units, (int)item["attributes"]!["materialUnits"]!);
  }

  // Each ingredient's code to the items the pattern's cells hold of it, tools left out.
  private static Dictionary<string, int> Bill(JToken recipe) {
    var ingredients = (JObject)recipe["ingredients"]!;
    var bill = new Dictionary<string, int>();
    foreach (
      char key in ((string)recipe["ingredientPattern"]!).Where(char.IsLetter)
    ) {
      JToken ingredient = ingredients[key.ToString()]!;
      if ((bool?)ingredient["isTool"] == true)
        continue;
      string code = (string)ingredient["code"]!;
      bill[code] =
        bill.GetValueOrDefault(code) + ((int?)ingredient["quantity"] ?? 1);
    }
    return bill;
  }

  // Fails when the frame recipe drops a casting or changes a count of the drawing's bill (5 bundles for its 37
  // bolts, 2 rods, 2 turned rods), or stops giving the shear standing at stage 1.
  [Fact]
  public void The_frame_recipe_pays_the_drawings_castings_and_fittings() {
    JToken recipe = FormingRecipeDefinitions
      .Definitions("iiex")
      .SelectMany(d => d.ToJson() is JArray a ? a : [d.ToJson()])
      .Single(r => (string?)r["name"] == "Crop Shear (from diagram)");

    Assert.Equal(
      new Dictionary<string, int> {
        ["iiex:cast-shear-soleplates"] = 1,
        ["iiex:cast-shear-bladestandard"] = 1,
        ["iiex:cast-shear-sideframes"] = 1,
        ["iiex:bolt"] = 5,
        ["game:rod-*"] = 2,
        ["iiex:turnedrod-iron"] = 2,
      },
      Bill(recipe)
    );
    Assert.Equal("iiex:forming-shear-n", (string)recipe["output"]!["code"]!);
  }

  // Fails when the plain four-plate frame recipe comes back beside the diagram's.
  [Fact]
  public void No_plain_four_plate_frame_recipe_remains() {
    JToken[] recipes =
    [
      .. FormingRecipeDefinitions
        .Definitions("iiex")
        .SelectMany(d => d.ToJson() is JArray a ? a : [d.ToJson()])
        .Where(r => (string?)r["output"]?["code"] == "iiex:forming-shear-n"),
    ];

    Assert.Single(recipes);
    Assert.DoesNotContain("iiex:castplate-casing", Bill(recipes[0]).Keys);
  }

  // Fails when a bench step of the frame is dropped or reordered, or changes its tool or hits: the fulcrum bores and
  // the blade seat are filed before the standards and frames are wrenched to the soles.
  [Fact]
  public void The_frame_is_filed_then_wrenched_down() {
    string path = Path.Combine(
      RepoPaths.Assets("iiex"),
      "config",
      "craftsequences",
      "workbench.json"
    );
    var steps = JsonNode.Parse(File.ReadAllText(path))!["sequences"]!
      .AsArray()
      .Single(s => (string?)s!["recipe"] == "iiex:crop shear (from diagram)")![
      "steps"
    ]!.AsArray();

    Assert.Equal(
      ["iiex:file-*", "game:wrench-*"],
      steps.Select(s => (string)s!["tool"]!).ToArray()
    );
    Assert.All(steps, s => Assert.Equal(2, (int)s!["hits"]!));
  }

  // Fails when a shear pattern is not carved from the shear's diagram, or the diagram has no variant of its own.
  [Fact]
  public void The_four_patterns_are_carved_from_the_shear_diagram() {
    foreach (string part in Parts.Keys)
      Assert.Equal(
        ["shear"],
        DiagramItemDefinitions.PatternDiagrams($"castshear{part}")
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

    Assert.Contains("shear", types);
  }
}
