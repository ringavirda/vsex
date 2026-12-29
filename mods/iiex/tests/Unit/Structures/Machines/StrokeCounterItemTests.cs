using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The stroke counter's items: their defs and the case's casting pattern.</summary>
public class StrokeCounterItemTests {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(StrokeCounterItemDefinitions).Assembly;

  private static ExItemDef Def(string code) =>
    DefinitionGoldens
      .Collect("iiex", Iiex)
      .OfType<ExItemDef>()
      .Single(d => d.Code == code);

  // Fails when a counter item does not wear its own iiex:item shape, or its shape file is missing.
  [Theory]
  [InlineData("strokecounter")]
  [InlineData("castcountercase")]
  [InlineData("countermovement")]
  public void Each_counter_item_wears_its_own_shape(string code) {
    Assert.Equal(
      $"iiex:item/{code}",
      (string)Def(code).ToJson()["shape"]!["base"]!
    );
    Assert.True(
      File.Exists(
        Path.Combine(RepoPaths.Assets("iiex"), "shapes", "item", $"{code}.json")
      ),
      $"{code} has no shape file"
    );
  }

  // Fails when the case is worth other than the 8 u its drawing measures (3.2 vx3 at 2.5 u per vx3), or the pattern casts a different amount.
  [Fact]
  public void The_case_is_worth_its_casting_and_the_pattern_pours_it() {
    int worth = (int)
      Def("castcountercase").ToJson()["attributes"]!["materialUnits"]!;
    Assert.Equal(8, worth);

    MoldSpec spec = CastingJobSeeds.For("castcountercase", "smallflask");
    Assert.Equal("iiex:castcountercase", spec.Output.Code.ToString());
    Assert.Equal(worth, spec.Capacity);
    Assert.Equal("iiex:smallflask", spec.Station);
    Assert.True(
      File.Exists(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "casting",
          "smallflask-filling-castcountercase.json"
        )
      ),
      "the impression is not shipped"
    );
  }

  private static JToken Recipe(string path) =>
    DefinitionGoldens
      .Collect("iiex", Iiex)
      .Single(d => d.Location.Path == path)
      .ToJson();

  // Fails when the bench recipe takes other ingredients, or its key names another diagram or spends it.
  [Fact]
  public void The_bench_joins_case_plate_and_movement_into_the_counter() {
    JToken recipe = Recipe("recipes/grid/strokecounter.json").Single();

    Assert.Equal("iiex:strokecounter", (string)recipe["output"]!["code"]!);
    var codes = ((JObject)recipe["ingredients"]!)
      .Properties()
      .ToDictionary(p => p.Name, p => (string)p.Value["code"]!);
    Assert.Equal(
      new[]
      {
        "game:metalplate-brass",
        "iiex:castcountercase",
        "iiex:countermovement",
      },
      codes.Values.Order().ToArray()
    );
    Assert.Equal(
      "iiex:diagram-strokecounter",
      (string)recipe["attributes"]!["diagram"]!
    );
    Assert.False((bool)recipe["attributes"]!["consumeDiagram"]!);
  }

  // Fails when the movement is smithed from another ingot, its plan is empty or over 42 voxels, or its rows differ in width.
  [Fact]
  public void The_movement_is_smithed_from_an_iron_ingot_to_a_plan_one_ingot_holds() {
    JToken recipe = Recipe("recipes/smithing/countermovement.json");

    Assert.Equal("game:ingot-iron", (string)recipe["ingredient"]!["code"]!);
    Assert.Equal("iiex:countermovement", (string)recipe["output"]!["code"]!);
    int voxels = recipe["pattern"]!
      .SelectMany(layer => layer)
      .Select(row => ((string)row!).Count(c => c == '#'))
      .Sum();
    Assert.InRange(voxels, 1, 42);
    Assert.Single(
      recipe["pattern"]!
        .SelectMany(layer => layer)
        .Select(r => ((string)r!).Length)
        .Distinct()
    );
  }

  // Fails when the diagram omits the counter or lists the case pattern as its own type, or the overlay is not shipped, or the pattern routes to another diagram.
  [Fact]
  public void The_diagram_routes_the_case_pattern_and_the_assembly() {
    JObject types = (JObject)
      Def("diagram").ToJson()["variantgroups"]!.Single(g =>
        (string)g["code"]! == "type"
      );
    string[] states = types["states"]!.Select(s => (string)s!).ToArray();

    Assert.Contains("strokecounter", states);
    Assert.DoesNotContain("item-castcountercase", states);
    Assert.True(
      File.Exists(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "textures",
          "item",
          "diagram",
          "diag-strokecounter.png"
        )
      ),
      "the overlay is not shipped"
    );

    JToken pattern = Recipe("recipes/grid/pattern.json")
      .Single(r => ((string)r["name"]!).Contains("castcountercase"));
    Assert.Equal(
      "iiex:diagram-strokecounter",
      (string)pattern["attributes"]!["diagram"]!
    );
    Assert.Equal(
      "iiex:pattern-castcountercase",
      (string)pattern["output"]!["code"]!
    );
  }
}
