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

/// <summary>The lathe's castings and their patterns and fillings.</summary>
public class LatheCastingTests {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(PatternItemDefinitions).Assembly;

  // Pattern type to the casting it pours, the units one piece holds, its flask and the pieces a pour yields.
  private static readonly Dictionary<
    string,
    (string Code, int Units, string Flask, int Pieces)
  > Parts = new() {
    ["castbedsection"] = ("castbedsection", 2650, "longflask", 1),
    ["castlathesaddle"] = ("cast-lathe-saddle", 840, "longflask", 1),
    ["castlatheheadstock"] = ("cast-lathe-headstock", 1415, "longflask", 1),
    ["castlathepoppet"] = ("cast-lathe-poppet", 710, "longflask", 1),
    ["castlathefaceplate"] = ("cast-lathe-faceplate", 340, "longflask", 1),
    ["castlathebrackets"] = ("cast-lathe-brackets", 205, "floorflask", 1),
    ["castslide"] = ("castslide", 310, "floorflask", 1),
    ["castsoleplatehalf"] = ("castsoleplate-half", 480, "longflask", 6),
  };

  // The long flask castings poured open, the cope thrown back.
  private static readonly string[] OpenInLongFlask =
  [
    "castsoleplatehalf",
    "castlatheheadstock",
  ];

  public static TheoryData<string> PatternTypes() {
    var data = new TheoryData<string>();
    foreach (string type in Parts.Keys)
      data.Add(type);
    return data;
  }

  private static TheoryData<string> PatternTypesAtFlask(string flask) {
    var data = new TheoryData<string>();
    foreach ((string type, var part) in Parts)
      if (part.Flask == flask)
        data.Add(type);
    return data;
  }

  public static TheoryData<string> LongTypes() {
    var data = new TheoryData<string>();
    foreach ((string type, var part) in Parts)
      if (part.Flask == "longflask" && !OpenInLongFlask.Contains(type))
        data.Add(type);
    return data;
  }

  public static TheoryData<string> FloorTypes() {
    var data = new TheoryData<string>();
    foreach ((string type, var part) in Parts)
      if (part.Flask == "floorflask" && type != "castlathebrackets")
        data.Add(type);
    return data;
  }

  private static JToken Pattern() =>
    DefinitionGoldens
      .Collect("iiex", Iiex)
      .OfType<ExItemDef>()
      .Single(d => d.Code == "pattern")
      .ToJson();

  private static MoldSpec Spec(string type, string size) {
    var byType = new Vintagestory.API.Datastructures.JsonObject(
      Pattern()["attributesByType"]!
    );

    Assert.True(
      CastingJobSeeds.TryFor(type, size, out MoldSpec? spec, out string? error),
      $"{type}: {error}"
    );
    return spec!;
  }

  // Fails when a casting's pattern is not poured in the long flask under the cope, or pours another item, weight or
  // piece count than the drawing's, sets its fill box outside the sand, or names an unshipped filling shape.
  [Theory]
  [MemberData(nameof(LongTypes))]
  public void Long_flask_castings_pour_in_the_long_flask(string type) {
    (string code, int units, _, _) = Parts[type];

    MoldSpec spec = Spec(type, "longflask");

    Assert.Equal($"iiex:{code}", spec.Output.Code.ToString());
    Assert.Equal(1, spec.Output.Quantity);
    Assert.Equal(units, spec.Capacity);
    Assert.Equal(MouldKind.Closed, spec.Mould);
    Assert.All(
      spec.Cavity,
      c => {
        Assert.InRange(c.X1, 2f, 30f);
        Assert.InRange(c.X2, 2f, 30f);
        Assert.InRange(c.Z1, -46f, 14f);
        Assert.InRange(c.Z2, -46f, 14f);
        Assert.InRange(c.Y1, -14f, -2f);
        Assert.InRange(c.Y2, -14f, -2f);
      }
    );
    string filling = $"longflask-filling-{type}.json";
    string shapes = Path.Combine(RepoPaths.Assets("iiex"), "shapes", "casting");
    Assert.True(File.Exists(Path.Combine(shapes, filling)), filling);
    Assert.True(
      File.Exists(Path.Combine(shapes, $"longflask-cope-filling-{type}.json")),
      $"longflask-cope-filling-{type}.json"
    );
  }

  // Fails when a lathe pattern is not carved from the lathe's diagram alone.
  [Theory]
  [MemberData(nameof(PatternTypes))]
  public void Long_flask_patterns_are_carved_from_the_lathe_diagram(
    string type
  ) => Assert.Equal(["lathe"], DiagramItemDefinitions.PatternDiagrams(type));

  // Fails when a casting's itemtype carries other materialUnits than its pattern pours, so a remelt would not return
  // what the pour took.
  [Theory]
  [MemberData(nameof(PatternTypes))]
  public void Each_item_holds_its_pour(string type) {
    (string code, int units, string flask, _) = Parts[type];
    JToken item = DefinitionGoldens
      .Collect("iiex", Iiex)
      .OfType<ExItemDef>()
      .Single(d => d.Code == code)
      .ToJson();

    Assert.Equal(units, (int)item["attributes"]!["materialUnits"]!);
    Assert.Equal(units, Spec(type, flask).UnitsPerPiece);
  }

  // Fails when a floor flask casting is not poured open in the floor flask, pours another item or weight, sets a fill
  // box outside the flask's sand, or names a filling shape that is not shipped.
  [Theory]
  [MemberData(nameof(FloorTypes))]
  public void Floor_flask_castings_pour_in_the_floor_flask(string type) {
    (string code, int units, _, int pieces) = Parts[type];

    MoldSpec spec = Spec(type, "floorflask");

    Assert.Equal($"iiex:{code}", spec.Output.Code.ToString());
    Assert.Equal(pieces, spec.Output.Quantity);
    Assert.Equal(pieces * units, spec.Capacity);
    Assert.Equal(MouldKind.Open, spec.Mould);
    Assert.Equal(pieces, spec.Cavity.Length);
    Assert.All(
      spec.Cavity,
      c => {
        Assert.InRange(c.X1, 2f, 30f);
        Assert.InRange(c.X2, 2f, 30f);
        Assert.InRange(c.Z1, -14f, 14f);
        Assert.InRange(c.Z2, -14f, 14f);
        Assert.InRange(c.Y1, 2f, 14f);
        Assert.InRange(c.Y2, 2f, 14f);
      }
    );
    Assert.True(
      File.Exists(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "casting",
          $"floorflask-filling-{type}.json"
        )
      ),
      $"floorflask-filling-{type}.json"
    );
  }

  // Fails when the half sole plate pours other than six to a pour in the long flask, at another weight than six halves of 480 u, or lies outside the drag's sand.
  [Fact]
  public void Half_soles_pour_six_open_in_the_long_flask_at_2880() {
    MoldSpec spec = Spec("castsoleplatehalf", "longflask");

    Assert.Equal(6, spec.Output.Quantity);
    Assert.Equal(2880, spec.Capacity);
    Assert.Equal(MouldKind.Open, spec.Mould);
    Assert.Equal(6, spec.Cavity.Length);
    Assert.All(
      spec.Cavity,
      c => {
        Assert.InRange(c.X1, 2f, 30f);
        Assert.InRange(c.X2, 2f, 30f);
        Assert.InRange(c.Z1, -64f, 14f);
        Assert.InRange(c.Z2, -64f, 14f);
      }
    );
    string shapes = Path.Combine(RepoPaths.Assets("iiex"), "shapes", "casting");
    Assert.True(
      File.Exists(
        Path.Combine(shapes, "longflask-filling-castsoleplatehalf.json")
      )
    );
  }

  // Fails when the headstock kit loses one of its four parts (head base, two standards, drive bracket) from its drawing or
  // from the fill boxes of its pour, or pours as more or less than one open piece.
  [Fact]
  public void The_headstock_kit_is_one_open_pour_of_its_four_parts() {
    MoldSpec spec = Spec("castlatheheadstock", "longflask");
    JObject shape = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "item",
          "cast-lathe-headstock.json"
        )
      )
    );

    Assert.Equal(MouldKind.Open, spec.Mould);
    Assert.Equal(1, spec.Pieces);
    Assert.Equal(4, spec.PieceBoxes![0].Length);
    Assert.Equal(
      ["FrontStandard", "HeadBase", "LargeBracket", "RearStandard"],
      shape["elements"]!.Select(e => (string)e["name"]!).Order()
    );
  }

  // Fails when the brackets kit loses the swing plate or a screw bracket from its drawing or its fill boxes, is not poured
  // open as one piece in both the floor and the pit flask, or names a filling shape that is not shipped.
  [Theory]
  [InlineData("floorflask")]
  [InlineData("pitflask")]
  public void The_brackets_kit_is_one_open_pour_of_three_parts(string flask) {
    MoldSpec spec = Spec("castlathebrackets", flask);
    JObject shape = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "item",
          "cast-lathe-brackets.json"
        )
      )
    );

    Assert.Equal(MouldKind.Open, spec.Mould);
    Assert.Equal(1, spec.Pieces);
    Assert.Equal(205, spec.Capacity);
    Assert.Equal(3, spec.PieceBoxes![0].Length);
    Assert.Equal(
      ["SmallBracketE", "SmallBracketW", "SwingPlate"],
      shape["elements"]!.Select(e => (string)e["name"]!).Order()
    );
    Assert.True(
      File.Exists(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "casting",
          $"{flask}-filling-castlathebrackets.json"
        )
      )
    );
  }

  // Fails when a blank the lathe shares with another machine is carved from any diagram but the lathe's.
  [Theory]
  [InlineData("castlathebrackets")]
  [InlineData("castslide")]
  [InlineData("castsoleplatehalf")]
  public void Shared_blanks_map_to_the_lathe_only(string type) =>
    Assert.Equal(["lathe"], DiagramItemDefinitions.PatternDiagrams(type));
}
