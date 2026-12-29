using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.MachineParts;
using IronIndustryExpanded.Items.Stock;
using IronIndustryExpanded.Recipes.Grid.Machines;
using IronIndustryExpanded.Structures.Machines.Lathe;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The lathe's spindle set and feed screw, the two bench-made parts its stages pay.</summary>
[Collection(ItemViewsCollection.Name)]
public class LatheSetTests(WorkbenchSequenceTests.BenchWorld shared)
  : IClassFixture<WorkbenchSequenceTests.BenchWorld> {
  private const string Domain = "iiex";

  private readonly WorkbenchViceTests vice = new(shared);

  private static JObject Spindle() =>
    (JObject)
      Assert.Single(
        (JArray)
          FormingRecipeDefinitions
            .Definitions(Domain)
            .Single(d => d.Code == "lathespindle")
            .ToJson()
      );

  private static JsonArray Steps(string file, string recipe) =>
    JsonNode.Parse(
      file == "workbench-vice.json"
        ? ViceJobFiles.Sequences().ToString()
        : File.ReadAllText(
          Path.Combine(
            RepoPaths.Assets("iiex"),
            "config",
            "craftsequences",
            file
          )
        )
    )!["sequences"]!
      .AsArray()
      .Single(s => (string)s!["recipe"]! == recipe)!["steps"]!.AsArray();

  // Fails when the recipe takes one bush for the two bearings, drops the turned rod, takes a third ingredient, or
  // makes another output.
  [Fact]
  public void Spindle_set_takes_the_diagram_and_two_bushes() {
    JObject form = Spindle();
    var ingredients = (JObject)form["ingredients"]!;

    Assert.Equal("RB", (string)form["ingredientPattern"]!);
    Assert.Equal(
      ["B", "R"],
      ingredients.Properties().Select(i => i.Name).Order()
    );
    Assert.Equal("iiex:turnedrod-iron", (string)ingredients["R"]!["code"]!);
    Assert.Equal("iiex:bush-brass", (string)ingredients["B"]!["code"]!);
    Assert.Equal(2, (int)ingredients["B"]!["quantity"]!);
    Assert.Equal("iiex:diagram-lathe", (string)form["attributes"]!["diagram"]!);
    Assert.Equal(
      "iiex:assembly-lathespindle",
      (string)form["output"]!["code"]!
    );
  }

  // Fails when a craft spends the diagram: it is a tool the player keeps.
  [Fact]
  public void Diagram_stays_with_the_player() =>
    Assert.False(
      (bool)Spindle()["attributes"]![RecipeDiagram.ConsumeAttribute]!
    );

  // Fails when the bench sequence of the spindle set loses a step, takes another tool for it, or the last step
  // asks a tool of the bare hand.
  [Fact]
  public void Spindle_set_steps_are_gauge_scrape_pass() {
    JsonArray steps = Steps("workbench.json", "iiex:lathe spindle set");

    Assert.Equal(
      ["iiex:calipers-*", "iiex:scraper-*", null],
      steps.Select(s => (string?)s!["tool"])
    );
  }

  // Fails when the screw is made without the screw plate or without the file, or the two run the other way round.
  [Fact]
  public void Feed_screw_is_cut_by_screw_plate_and_file() {
    void CutThread(WorkbenchViceTests.Placed p) {
      vice.Work(p, "iiex:screwplate-iron", null, 3.2f);
      vice.Work(p, "iiex:file-iron", null, 2.2f);
    }

    List<string> both = vice.Cut("iiex:turnedrod-iron", CutThread);
    List<string> plateOnly = vice.Cut(
      "iiex:turnedrod-iron",
      p => vice.Work(p, "iiex:screwplate-iron", null, 3.2f)
    );

    Assert.Equal(
      ["iiex:screwplate-*", "iiex:file-*"],
      Steps("workbench-vice.json", "iiex:feed screw (at the vice)")
        .Select(s => (string)s!["tool"]!)
    );
    Assert.Contains("iiex:feedscrew", both);
    Assert.DoesNotContain("iiex:feedscrew", plateOnly);
  }

  // Fails when the screw is worth other units than the turned rod it is cut from, or the set other than the rod
  // and its two bushes.
  [Fact]
  public void The_parts_hold_the_units_of_what_they_are_made_from() {
    Assert.Equal(
      MachinedRodItemDefinitions.Units,
      LatheSetItemDefinitions.FeedScrewUnits
    );
    Assert.Equal(
      MachinedRodItemDefinitions.Units
        + 2 * PlainBearingItemDefinitions.BushUnits,
      LatheSetItemDefinitions.SpindleSetUnits
    );
    Assert.Equal(
      [
        LatheSetItemDefinitions.SpindleSetUnits,
        LatheSetItemDefinitions.FeedScrewUnits,
      ],
      LatheSetItemDefinitions
        .Definitions(Domain)
        .Select(d => (int)d.ToJson()["attributes"]!["materialUnits"]!)
    );
  }
}
