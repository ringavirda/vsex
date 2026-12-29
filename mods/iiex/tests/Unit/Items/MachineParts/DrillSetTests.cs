using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Items.MachineParts;
using IronIndustryExpanded.Items.Stock;
using IronIndustryExpanded.Recipes.Grid.Machines;
using IronIndustryExpanded.Structures.Machines.DrillingPress;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The drilling machine's frame recipe and spindle set, the two bench-made things its stages build on.</summary>
public class DrillSetTests {
  private const string Domain = "iiex";

  private const string Diagram = "iiex:diagram-drillingpress";

  private static JObject Recipe(string code) =>
    (JObject)
      Assert.Single(
        (JArray)
          FormingRecipeDefinitions
            .Definitions(Domain)
            .Single(d => d.Code == code)
            .ToJson()
      );

  private static JsonArray Steps(string recipe) =>
    JsonNode.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "config",
          "craftsequences",
          "workbench.json"
        )
      )
    )!["sequences"]!
      .AsArray()
      .Single(s => (string)s!["recipe"]! == recipe)!["steps"]!.AsArray();

  // Fails when the frame takes the sole plate and bolts without the diagram, or a craft spends the diagram.
  [Fact]
  public void Frame_takes_the_diagram_and_keeps_it() {
    JObject form = Recipe("drillingpress");
    var ingredients = (JObject)form["ingredients"]!;

    Assert.Equal(Diagram, (string)form["attributes"]!["diagram"]!);
    Assert.False((bool)form["attributes"]![RecipeDiagram.ConsumeAttribute]!);
    Assert.Equal("iiex:castsoleplate-full", (string)ingredients["S"]!["code"]!);
    Assert.Equal("iiex:bolt", (string)ingredients["T"]!["code"]!);
    Assert.Equal(
      FormingRecipeDefinitions.DrillingPressBolts,
      (int)ingredients["T"]!["quantity"]!
    );
    Assert.Equal(
      "iiex:forming-drillingpress-n",
      (string)form["output"]!["code"]!
    );
  }

  // Fails when the frame pays a bolt bundle count other than the four holding-down bolts of the sole plate.
  [Fact]
  public void Frame_pays_the_four_holding_down_bolts() =>
    Assert.Equal(
      BoltBundles.Of(4),
      FormingRecipeDefinitions.DrillingPressBolts
    );

  // Fails when grease joins the spindle set's bill, in the grid or in a bench step, or its rod or bushes change.
  [Fact]
  public void Spindle_set_pays_no_grease() {
    JObject form = Recipe("drillspindle");
    var ingredients = (JObject)form["ingredients"]!;

    Assert.Equal(Diagram, (string)form["attributes"]!["diagram"]!);
    Assert.Equal(
      ["B", "R"],
      ingredients.Properties().Select(i => i.Name).Order()
    );
    Assert.Equal("iiex:turnedrod-iron", (string)ingredients["R"]!["code"]!);
    Assert.Equal("iiex:bush-brass", (string)ingredients["B"]!["code"]!);
    Assert.Equal(2, (int)ingredients["B"]!["quantity"]!);
    Assert.Equal(
      "iiex:assembly-drillspindle",
      (string)form["output"]!["code"]!
    );
    Assert.DoesNotContain(
      Steps("iiex:drilling machine spindle set")
        .SelectMany(s => s!["uses"]?.AsArray() ?? [])
        .Select(u => (string)u!),
      u => u.Contains("grease")
    );
  }

  // Fails when the bench sequence of the spindle set loses a step, takes another tool for it, or the last step
  // asks a tool of the bare hand.
  [Fact]
  public void Spindle_set_steps_are_file_scrape_pass() =>
    Assert.Equal(
      ["iiex:file-*", "iiex:scraper-*", null],
      Steps("iiex:drilling machine spindle set")
        .Select(s => (string?)s!["tool"])
    );

  // Fails when the set is worth other units than its rod and two bushes.
  [Fact]
  public void Spindle_set_holds_the_units_of_what_it_is_made_from() {
    Assert.Equal(
      MachinedRodItemDefinitions.Units
        + 2 * PlainBearingItemDefinitions.BushUnits,
      DrillSetItemDefinitions.SpindleSetUnits
    );
    Assert.Equal(
      DrillSetItemDefinitions.SpindleSetUnits,
      (int)
        Assert.Single(DrillSetItemDefinitions.Definitions(Domain)).ToJson()[
          "attributes"
        ]!["materialUnits"]!
    );
  }
}
