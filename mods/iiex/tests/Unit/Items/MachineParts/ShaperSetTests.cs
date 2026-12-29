using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Items.MachineParts;
using IronIndustryExpanded.Items.Stock;
using IronIndustryExpanded.Recipes.Grid.Machines;
using IronIndustryExpanded.Structures.Machines.Shaper;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shaper's frame recipe and its crank set, the two bench-made parts before its stages.</summary>
public class ShaperSetTests {
  private const string Domain = "iiex";

  private static JObject Form(string code) =>
    (JObject)
      Assert.Single(
        (JArray)
          (
            code == "shaper"
              ? IiexFileDefs.Recipe("grid", code)
              : FormingRecipeDefinitions
                .Definitions(Domain)
                .Single(d => d.Code == code)
          ).ToJson()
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

  // Fails when the frame takes another count of bolt bundles, drops a casting or the ways, loses the diagram or
  // spends it, or makes another block.
  [Fact]
  public void Frame_takes_the_diagram_and_keeps_it() {
    JObject form = Form("shaper");
    var ingredients = (JObject)form["ingredients"]!;

    Assert.Equal("FWST", (string)form["ingredientPattern"]!);
    Assert.Equal(
      [
        ("iiex:cast-shaper-frame", 1),
        ("iiex:shaper-ways", 1),
        ("iiex:cast-shaper-standard", 1),
        ("iiex:bolt", 3),
      ],
      "FWST".Select(c =>
        (
          (string)ingredients[c.ToString()]!["code"]!,
          (int)ingredients[c.ToString()]!["quantity"]!
        )
      )
    );
    Assert.Equal(
      "iiex:diagram-shaper",
      (string)form["attributes"]!["diagram"]!
    );
    Assert.False((bool)form["attributes"]![RecipeDiagram.ConsumeAttribute]!);
    Assert.Equal("iiex:forming-shaper-n", (string)form["output"]!["code"]!);
  }

  // Fails when the frame's bolt bundles stop following the twenty bolts the drawing carries.
  [Fact]
  public void Frame_bolts_are_the_drawn_twenty_over_eight() =>
    Assert.Equal(
      BoltBundles.Of(20),
      (int)Form("shaper")["ingredients"]!["T"]!["quantity"]!
    );

  // Fails when a step is added to the frame's bench sequence, or the two run the other way round.
  [Fact]
  public void Frame_steps_are_wrench_then_scraper() =>
    Assert.Equal(
      ["game:wrench-*", "iiex:scraper-*"],
      Steps("iiex:shaper (from diagram)").Select(s => (string)s!["tool"]!)
    );

  // Fails when the crank set takes one bush for the two bearings, drops the turned rod, takes a third ingredient
  // (grease among them), or makes another output.
  [Fact]
  public void Crank_set_pays_no_grease() {
    JObject form = Form("shapercrank");
    var ingredients = (JObject)form["ingredients"]!;

    Assert.Equal("RB", (string)form["ingredientPattern"]!);
    Assert.Equal(
      [("iiex:bush-brass", 2), ("iiex:turnedrod-iron", 1)],
      ingredients
        .Properties()
        .Select(i => ((string)i.Value["code"]!, (int)i.Value["quantity"]!))
        .Order()
    );
    Assert.Equal(
      "iiex:diagram-shaper",
      (string)form["attributes"]!["diagram"]!
    );
    Assert.False((bool)form["attributes"]![RecipeDiagram.ConsumeAttribute]!);
    Assert.Equal("iiex:assembly-shapercrank", (string)form["output"]!["code"]!);
    Assert.DoesNotContain(
      "grease",
      Steps("iiex:shaper crank set").ToJsonString()
    );
  }

  // Fails when the bench sequence of the crank set loses a step, takes another tool for it, or the last step asks a
  // tool of the bare hand.
  [Fact]
  public void Crank_set_steps_are_gauge_scrape_set() =>
    Assert.Equal(
      ["iiex:calipers-*", "iiex:scraper-*", null],
      Steps("iiex:shaper crank set").Select(s => (string?)s!["tool"])
    );

  // Fails when the set is worth other units than its turned rod and two bushes.
  [Fact]
  public void The_crank_set_holds_the_units_of_what_it_is_made_from() {
    Assert.Equal(
      MachinedRodItemDefinitions.Units
        + 2 * PlainBearingItemDefinitions.BushUnits,
      (int)
        Assert.Single(ShaperCrankItemDefinitions.Definitions(Domain)).ToJson()[
          "attributes"
        ]!["materialUnits"]!
    );
  }
}
