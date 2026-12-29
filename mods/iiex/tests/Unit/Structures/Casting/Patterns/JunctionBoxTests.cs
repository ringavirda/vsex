using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.Items;
using IronIndustryExpanded.Recipes.Grid;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the cast and riveted main junction box and corner to their drawings: the pour, the cast craft, the riveted bill, the corner's eight variants and each form's layout among its set.</summary>
public class JunctionBoxTests {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(PatternItemDefinitions).Assembly;

  private static JObject[] Grids(string code) =>
    [
      .. DefinitionGoldens
        .Collect("iiex", Iiex)
        .OfType<ExRecipeDef>()
        .Where(d => d.Code == code)
        .SelectMany(d => ((JArray)d.ToJson()).Cast<JObject>()),
    ];

  private static JObject Member(string set, string name) =>
    Assert.Single(Grids(set), g => (string)g["name"]! == name);

  private static HashSet<int> Slots(JObject grid) =>
    [
      .. ((string)grid["ingredientPattern"]!)
        .Replace(",", "")
        .Select((c, i) => (c, i))
        .Where(x => x.c != '_')
        .Select(x => x.i),
    ];

  // Fails when the box's pour drifts from its drawing: units one off, so the capacity no longer holds one drawn piece.
  [Fact]
  public void Junction_PourMatchesDrawing() {
    Assert.True(
      CastingJobSeeds.TryFor(
        "castpipejunction",
        "pitflask",
        out MoldSpec? spec,
        out string? error
      ),
      error
    );

    Assert.Equal(1, spec!.Pieces);
    Assert.Equal(1800, CastPartItemDefinitions.CastPipeJunctionUnits);
    Assert.Equal(1800, spec.Capacity);
    Assert.Equal("iiex:castpipe-junction", spec.Output.Code.ToString());
  }

  // Fails when a cast craft takes other than one part a box (mutant: 5 parts for 6 boxes).
  [Fact]
  public void Junction_CastCraftOnePartABox() {
    JObject grid = Member("pipes-cast", "Cast Piping (Junction)");
    string pattern = (string)grid["ingredientPattern"]!;
    int boxes = (int)grid["output"]!["quantity"]!;

    Assert.Equal(
      "iiex:pipe-cast-junction-nsweud",
      (string)grid["output"]!["code"]!
    );
    Assert.Equal(6, boxes);
    Assert.Equal(boxes, pattern.Count(c => c == 'C'));
    Assert.Equal(1, (int)grid["ingredients"]!["C"]!["quantity"]!);
  }

  // Fails when the riveted craft's plates or rivets drift from the drawing (mutant: one plate fewer).
  [Fact]
  public void Junction_RivetedBillMatchesDrawing() {
    JObject grid = Member("pipes-riveted", "Piping (Junction)");
    string pattern = (string)grid["ingredientPattern"]!;
    int plates = pattern.Count(c => c == 'P' || c == 'D');
    int necks = pattern.Count(c => c == 'N');
    int perNeck = (int)grid["ingredients"]!["N"]!["quantity"]!;

    Assert.Equal(6, (int)grid["output"]!["quantity"]!);
    Assert.Equal(7, plates);
    Assert.Equal(6, necks);
    Assert.Equal(144, necks * perNeck);
  }

  // Fails when two members of a set occupy the same slots (mutant: the box given the cross's slots; the corner given the tee's slots).
  [Theory]
  [InlineData("pipes-cast")]
  [InlineData("pipes-riveted")]
  public void Junction_SlotsUniqueInSet(string set) {
    JObject[] members =
    [
      .. Grids(set)
        .Where(g =>
          ((string)g["name"]!).StartsWith("Cast Piping")
          || ((string)g["name"]!).StartsWith("Piping")
        ),
    ];

    Assert.Contains(members, g => ((string)g["name"]!).EndsWith("(Junction)"));
    Assert.Contains(members, g => ((string)g["name"]!).EndsWith("(Corner)"));
    var seen = new List<(string Name, HashSet<int> Slots)>();
    foreach (JObject g in members) {
      HashSet<int> slots = Slots(g);
      foreach ((string name, HashSet<int> other) in seen)
        Assert.False(
          slots.SetEquals(other),
          $"{(string)g["name"]!} and {name} occupy the same slots"
        );
      seen.Add(((string)g["name"]!, slots));
    }
  }

  // Fails when the corner's pour drifts from its drawing (mutant: units 1 off).
  [Fact]
  public void Corner_PourMatchesDrawing() {
    Assert.True(
      CastingJobSeeds.TryFor(
        "castpipecorner",
        "pitflask",
        out MoldSpec? spec,
        out string? error
      ),
      error
    );

    Assert.Equal(1, spec!.Pieces);
    Assert.Equal(1250, CastPartItemDefinitions.CastPipeCornerUnits);
    Assert.Equal(1250, spec.Capacity);
    Assert.Equal("iiex:castpipe-corner", spec.Output.Code.ToString());
  }

  // Fails when a cast craft takes other than one part a corner (mutant: 2 parts for 3 corners).
  [Fact]
  public void Corner_CastCraftOnePartACorner() {
    JObject grid = Member("pipes-cast", "Cast Piping (Corner)");
    string pattern = (string)grid["ingredientPattern"]!;
    int corners = (int)grid["output"]!["quantity"]!;

    Assert.Equal("iiex:pipe-cast-corner-unw", (string)grid["output"]!["code"]!);
    Assert.Equal(3, corners);
    Assert.Equal(corners, pattern.Count(c => c == 'C'));
    Assert.Equal(1, (int)grid["ingredients"]!["C"]!["quantity"]!);
  }

  // Fails when the riveted craft's plates or rivets drift from the drawing (mutant: 3 rivets a cell read as 2).
  [Fact]
  public void Corner_RivetedBillMatchesDrawing() {
    JObject grid = Member("pipes-riveted", "Piping (Corner)");
    string pattern = (string)grid["ingredientPattern"]!;
    int plates = pattern.Count(c => c == 'P' || c == 'D');
    int necks = pattern.Count(c => c == 'N');
    int perNeck = (int)grid["ingredients"]!["N"]!["quantity"]!;

    Assert.Equal(3, (int)grid["output"]!["quantity"]!);
    Assert.Equal(4, plates);
    Assert.Equal(3, necks);
    Assert.Equal(36, necks * perNeck);
  }

  // Fails when a set's corner is not the eight variants of ExOrientations.PipeCorner (mutant: the riveted tier left on Segments).
  [Theory]
  [InlineData("cast")]
  [InlineData("riveted")]
  public void Corner_EightVariantsPerSet(string tier) {
    JToken[] defs =
    [
      .. DefinitionGoldens
        .Collect("iiex", Iiex)
        .OfType<ExBlockDef>()
        .Select(d => d.ToJson())
        .Where(j =>
          j["variantgroups"] is JArray groups
          && groups.Any(g =>
            (string)g["code"]! == "tier"
            && g["states"]!.Select(s => (string)s!).Contains(tier)
          )
          && groups.Any(g =>
            (string)g["code"]! == "type"
            && g["states"]!.Select(s => (string)s!).Contains("corner")
          )
        ),
    ];

    JToken corner = Assert.Single(defs);
    string[] tokens =
    [
      .. corner["variantgroups"]!.Single(g =>
        (string)g["code"]! == "orientation"
      )["states"]!.Select(s => (string)s!),
    ];
    string[] expected =
    [
      "unw",
      "uen",
      "use",
      "uws",
      "dnw",
      "den",
      "dse",
      "dws",
    ];
    Assert.Equal(expected.Order(), tokens.Order());
  }
}
