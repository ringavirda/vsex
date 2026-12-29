using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Items.Tools;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The trowel, the fitter's file, scraper and calipers, the screw plate and the hand drill: each hangs on a
/// vanilla tool rack and leans on a wall as the vanilla chisel does.</summary>
public class HandToolStorageTests {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(HandToolStorage).Assembly;

  public static IEnumerable<object[]> Tools() =>
    [
      [ConstructionToolItemDefinitions.TrowelCode],
      [FitterKitItemDefinitions.FileCode],
      [FitterKitItemDefinitions.ScraperCode],
      [FitterKitItemDefinitions.CalipersCode],
      [FastenerItemDefinitions.ScrewPlateCode],
      [HandDrillItemDefinitions.HandDrillCode],
    ];

  private static JToken ToolJson(string code) =>
    DefinitionGoldens
      .Collect("iiex", Iiex)
      .OfType<ExItemDef>()
      .Single(d => d.Code == code)
      .ToJson();

  // Fails when a hand tool loses its rackable attribute (mutant: the rackable attribute dropped) or its rack
  // transform (mutant: the toolrackTransform attribute dropped) - the vanilla rack then refuses it or draws it unseated.
  [Theory]
  [MemberData(nameof(Tools))]
  public void A_hand_tool_hangs_on_the_rack_seated_by_a_transform(string code) {
    JToken attributes = ToolJson(code)["attributes"]!;

    Assert.True((bool)attributes["rackable"]!);
    JToken seat = attributes["toolrackTransform"]!;
    Assert.InRange((double)seat["scale"]!, 1.0, 1.5);
    Assert.Equal(0.61, (double)seat["translation"]!["y"]!, 2);
  }

  // Fails when a hand tool loses its wall layout (mutant: the GroundStorable behaviour dropped) or leans a
  // different height than the chisel's (mutant: wallOffY 3) or drops the Ctrl gate (mutant: ctrlKey false).
  [Theory]
  [MemberData(nameof(Tools))]
  public void A_hand_tool_leans_on_a_wall_one_cell_up(string code) {
    JToken json = ToolJson(code);

    JToken storable = json["behaviors"]!.Single(b =>
      (string?)b["name"] == "GroundStorable"
    )["properties"]!;
    Assert.Equal("WallHalves", (string?)storable["layout"]);
    Assert.Equal(1, (int)storable["wallOffY"]!);
    Assert.True((bool)storable["ctrlKey"]!);
    Assert.InRange(
      (double)json["attributes"]!["groundStorageTransform"]!["scale"]!,
      0.6,
      1.0
    );
  }

  // Fails when a tool with a part standing off its back face hangs the way the flat ones do (mutant: the back
  // face dropped from the trowel's or the hand drill's Rackable call) - the handle or crank then stands into the wall.
  [Theory]
  [InlineData(ConstructionToolItemDefinitions.TrowelCode, 0.0281)]
  [InlineData(HandDrillItemDefinitions.HandDrillCode, 0.0375)]
  public void A_tool_with_a_part_off_its_back_face_is_turned_about_that_face(
    string code,
    double originY
  ) {
    JToken seat = ToolJson(code)["attributes"]!["toolrackTransform"]!;

    Assert.Equal(185, (double)seat["rotation"]!["x"]!);
    Assert.Equal(originY, (double)seat["origin"]!["y"]!, 4);
  }

  // Fails when a flat tool is turned or given an origin (mutant: the trowel's back face passed for the file).
  [Theory]
  [InlineData(FitterKitItemDefinitions.FileCode)]
  [InlineData(FitterKitItemDefinitions.ScraperCode)]
  [InlineData(FitterKitItemDefinitions.CalipersCode)]
  [InlineData(FastenerItemDefinitions.ScrewPlateCode)]
  public void A_flat_tool_keeps_the_chisels_rack_rotation(string code) {
    JToken seat = ToolJson(code)["attributes"]!["toolrackTransform"]!;

    Assert.Equal(5, (double)seat["rotation"]!["x"]!);
    Assert.Null(seat["origin"]);
  }

  // Fails when the rack scale ignores the tool's length (mutant: scale a constant) - the short calipers then
  // hang smaller than the long file.
  [Fact]
  public void A_short_tool_is_drawn_larger_on_the_rack_than_a_long_one() {
    double calipers = (double)
      ToolJson(FitterKitItemDefinitions.CalipersCode)["attributes"]![
        "toolrackTransform"
      ]!["scale"]!;
    double file = (double)
      ToolJson(FitterKitItemDefinitions.FileCode)["attributes"]![
        "toolrackTransform"
      ]!["scale"]!;

    Assert.True(calipers > file);
  }
}
