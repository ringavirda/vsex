using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.MachineParts;
using IronIndustryExpanded.Recipes.Grid.Casting;
using IronIndustryExpanded.Recipes.Grid.Items;
using IronIndustryExpanded.Structures.CastIron;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The plain bearing: the bush blank's cast, the bearing's grid recipe and its bench sequence.</summary>
public class PlainBearingTests {
  private const string Domain = "iiex";

  private static JObject Bearing() =>
    (JObject)
      Assert.Single(
        (JArray)
          PlainBearingRecipeDefinitions
            .Definitions(Domain)
            .Single(d => d.Code == "plainbearing")
            .ToJson()
      );

  private static ExItemDef Item(string code) =>
    DefinitionGoldens
      .Collect(Domain, typeof(PlainBearingItemDefinitions).Assembly)
      .OfType<ExItemDef>()
      .Single(d => d.Code == code);

  private static JToken SlugMold() => CastingJobSpecs.Mold("bushblankbrass");

  // Fails when a smithing plan makes the blank again, or the slug's pattern leaves the small flask or casts another item.
  [Fact]
  public void The_bush_blank_is_cast_not_forged() {
    string blank =
      $"{Domain}:{PlainBearingItemDefinitions.BushBlankCode}-{PlainBearingItemDefinitions.Metal}";
    JToken mold = SlugMold();

    Assert.DoesNotContain(
      DefinitionGoldens
        .Collect(Domain, typeof(PlainBearingItemDefinitions).Assembly)
        .OfType<ExRecipeDef>()
        .Where(d => d.Location.Path.StartsWith("recipes/smithing")),
      d => d.ToJson().ToString().Contains(blank)
    );
    Assert.Equal(blank, (string)mold["output"]!["code"]!);
    Assert.Equal(
      ["smallflask"],
      mold["stations"]!.Select(st => (string)st["size"]!)
    );
    Assert.Equal(
      "iiex:casting/smallflask-filling-bushblankbrass",
      (string)mold["stations"]![0]!["shape"]!
    );
  }

  // Fails when the slug holds no more brass than the bush it is turned into, in the item or in the pour its pattern casts.
  [Fact]
  public void The_slug_holds_its_bush() {
    JToken mold = SlugMold();
    int poured = (int)mold["units"]! * (int)mold["stations"]![0]!["pieces"]!;

    Assert.Equal(269, PlainBearingItemDefinitions.BushBlankUnits);
    Assert.True(
      PlainBearingItemDefinitions.BushBlankUnits
        > PlainBearingItemDefinitions.BushUnits
    );
    Assert.Equal(PlainBearingItemDefinitions.BushBlankUnits, poured);
    Assert.Equal(
      PlainBearingItemDefinitions.BushBlankUnits,
      (int)Item("bushblank").ToJson()["attributes"]!["materialUnits"]!
    );
  }

  // Fails when the recipe drops the block, the bush or the bolt, takes another ingredient, or makes another output.
  [Fact]
  public void Bearing_plain_takes_block_bush_and_bolt() {
    JObject form = Bearing();
    var ingredients = (JObject)form["ingredients"]!;

    Assert.Equal("CB,T_", (string)form["ingredientPattern"]!);
    Assert.Equal(
      ["B", "C", "T"],
      ingredients.Properties().Select(i => i.Name).Order()
    );
    Assert.Equal("iiex:castbearingblock", (string)ingredients["C"]!["code"]!);
    Assert.Equal("iiex:bush-brass", (string)ingredients["B"]!["code"]!);
    Assert.Equal("iiex:bolt", (string)ingredients["T"]!["code"]!);
    Assert.Equal("iiex:bearing-plain", (string)form["output"]!["code"]!);
  }

  // Fails when the bench assembly drops the bearing's diagram or names another.
  [Fact]
  public void Bearing_plain_assembly_takes_the_bearing_diagram() =>
    Assert.Equal(
      "iiex:diagram-bearing-plain",
      (string)Bearing()["attributes"]!["diagram"]!
    );

  // Fails when the bearing block pattern is given a placed layout again: the row is the diagram, a knife and two
  // planks, as the case pattern's is.
  [Fact]
  public void Bearing_block_pattern_keeps_the_component_row() {
    Assert.False(
      PatternRecipeDefinitions.Layouts.ContainsKey("castbearingblock")
    );

    JToken recipe = PatternRecipeDefinitions
      .Definitions(Domain)
      .First()
      .ToJson()
      .Single(r => ((string)r["name"]!).Contains("castbearingblock"));

    Assert.Equal("P", (string)recipe["ingredientPattern"]!);
    Assert.Equal(2, (int)recipe["ingredients"]!["P"]!["quantity"]!);
    Assert.Equal(
      "iiex:diagram-bearing-plain",
      (string)recipe["attributes"]!["diagram"]!
    );
  }

  // Fails when a unit figure leaves the page: the casting 1084 and the bearing the casting and the bush's 75.
  [Fact]
  public void Bearing_units_are_the_casting_and_the_bush() {
    Assert.Equal(1084, StructuralCastItemDefinitions.BearingBlockUnits);
    Assert.Equal(75, PlainBearingItemDefinitions.BushUnits);
    Assert.Equal(1159, PlainBearingItemDefinitions.BearingUnits);
  }

  // Fails when the bench sequence of the bearing loses a step or takes another tool for it.
  [Fact]
  public void Bearing_plain_is_filed_scraped_and_bolted() {
    string path = Path.Combine(
      RepoPaths.Assets("iiex"),
      "config",
      "craftsequences",
      "workbench.json"
    );
    var steps = JsonNode.Parse(File.ReadAllText(path))!["sequences"]!
      .AsArray()
      .Single(s => (string)s!["recipe"]! == "iiex:plain bearing")![
      "steps"
    ]!.AsArray();

    Assert.Equal(
      ["iiex:file-*", "iiex:scraper-*", "game:wrench-*"],
      steps.Select(s => (string)s!["tool"]!)
    );
  }
}
