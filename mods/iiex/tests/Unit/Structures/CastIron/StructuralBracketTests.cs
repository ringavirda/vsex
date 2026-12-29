using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Casting.Patterns;
using IronIndustryExpanded.Structures.CastIron;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cast-iron bracket block: its four sides, the wall its back plate lands on, what is solid, and the casting and bench work that makes it.</summary>
public class StructuralBracketTests {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(PatternItemDefinitions).Assembly;

  private static readonly string[] Sides = ["n", "e", "s", "w"];

  private static readonly Dictionary<string, string> Wall = new() {
    ["n"] = "north",
    ["e"] = "east",
    ["s"] = "south",
    ["w"] = "west",
  };

  private static JObject Bracket() =>
    (JObject)
      DefinitionGoldens
        .Collect("iiex", Iiex)
        .OfType<ExBlockDef>()
        .Single(d => d.Code == "castiron-bracket")
        .ToJson();

  private static JObject Shape(string file) =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "shapes", file + ".json")
      )
    );

  [Fact]
  // Fails when the bracket loses a side or gains one: the four states are n, e, s, w.
  public void The_bracket_carries_four_sides() {
    JObject side = (JObject)
      ((JArray)Bracket()["variantgroups"]!).Single(g =>
        (string?)g["code"] == "side"
      );

    Assert.Equal(Sides, side["states"]!.Select(t => (string)t!));
  }

  [Fact]
  // Fails when the drawn back plate is not on the shape's north face, so no spin lands it on the wall (mutant: BackPlate drawn at z 15 to 16).
  public void The_drawn_back_plate_lies_on_the_shapes_north_face() {
    JObject plate = (JObject)
      Shape("castiron/bracket")["elements"]!.Single(e =>
        (string?)e["name"] == "BackPlate"
      );

    Assert.Equal(0, (double)plate["from"]![2]!);
    Assert.Equal(1, (double)plate["to"]![2]!);
  }

  [Fact]
  // Fails when a side spins the back plate away from the wall that side names (mutant: the shape spun a further 180 degrees).
  public void Each_side_turns_the_back_plate_to_its_wall() {
    JObject spin = (JObject)Bracket()["shape"]!["rotateYByType"]!;

    foreach (string side in Sides)
      Assert.Equal(
        side,
        ExOrientation.SideFromAngle((int)spin[$"*-{side}"]!, asLetter: true)
      );
  }

  [Fact]
  // Fails when the boxes are turned other than the shape (mutants: the collision box spun with the opposite sides swapped; the box drawn on the room side, z 0.375 to 1).
  public void The_boxes_turn_with_the_shape() {
    JObject bracket = Bracket();
    JObject spin = (JObject)bracket["shape"]!["rotateYByType"]!;
    foreach (string key in new[] { "collisionbox", "selectionbox" }) {
      foreach (string side in Sides)
        Assert.Equal(
          (int)spin[$"*-{side}"]!,
          (int)bracket[key]!["rotateYByType"]![$"*-{side}"]!
        );
      Assert.Equal(0.1875, (double)bracket[key]!["x1"]!);
      Assert.Equal(0.8125, (double)bracket[key]!["x2"]!);
      Assert.Equal(0, (double)bracket[key]!["y1"]!);
      Assert.Equal(1, (double)bracket[key]!["y2"]!);
      Assert.Equal(0, (double)bracket[key]!["z1"]!);
      Assert.Equal(0.625, (double)bracket[key]!["z2"]!);
    }
  }

  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  // Fails when the top is not solid in any state, or the back face is not solid on the wall's side, or another side face is (mutant: up dropped from sidesolidByType).
  public void It_is_solid_on_top_and_on_its_back_alone(string side) {
    JToken sides = Bracket()["sidesolidByType"]![$"*-{side}"]!;
    string[] faces = ["north", "east", "south", "west", "up", "down"];

    foreach (string face in faces)
      Assert.Equal(
        face is "up" || face == Wall[side],
        (bool?)sides[face] ?? (bool)sides["all"]!
      );
  }

  private static JObject Grid(string code) =>
    (JObject)
      (
        (JArray)
          DefinitionGoldens
            .Collect("iiex", Iiex)
            .OfType<ExRecipeDef>()
            .Single(d => d.Code == code)
            .ToJson()
      ).Single();

  private static JObject Sequence(string recipe) =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "config",
          "craftsequences",
          "workbench.json"
        )
      )
    )["sequences"]!
      .OfType<JObject>()
      .Single(q => (string?)q["recipe"] == recipe);

  [Fact]
  // Fails when the bracket is bolted from anything but the cast bracket (mutant: the bracket recipe takes iiex:castplate-chequer).
  public void The_bracket_is_bolted_up_from_the_casting_alone() {
    JObject grid = Grid("castironbracket");
    JProperty only = Assert.Single(
      ((JObject)grid["ingredients"]!).Properties()
    );

    Assert.Equal("iiex:castbracket", (string)only.Value["code"]!);
    Assert.Equal("iiex:castiron-bracket-n", (string)grid["output"]!["code"]!);
  }

  [Fact]
  // Fails when the bracket takes other than one wrench step (mutant: the bolting step is the hammer).
  public void The_bracket_takes_one_wrench_step() {
    JObject bolt = Assert.Single(
      Sequence("iiex:cast-iron bracket")["steps"]!.OfType<JObject>()
    );
    Assert.Equal("game:wrench-*", (string)bolt["tool"]!);
  }

  private static int Units(JObject item) =>
    (int)item["attributes"]!["materialUnits"]!;

  private static JObject Item(string code) =>
    (JObject)
      DefinitionGoldens
        .Collect("iiex", Iiex)
        .OfType<ExItemDef>()
        .Single(d => d.Code == code)
        .ToJson();

  [Fact]
  // Fails when the casting's units leave the 857 u of its drawing (343.0 vx3 by vsshape mass at 2.5 u a vx3), or the block or the casting is no cast iron part (mutant: BracketUnits 896; drop the castings from Derive).
  public void The_casting_weighs_its_drawing_and_the_bracket_pieces_are_cast_parts() {
    Assert.Equal(857, StructuralCastItemDefinitions.BracketUnits);
    Assert.Equal(
      StructuralCastItemDefinitions.BracketUnits,
      Units(Item("castbracket"))
    );
    Assert.Equal(
      StructuralCastItemDefinitions.BracketUnits,
      (int)Bracket()["attributes"]!["materialUnits"]!
    );

    foreach (
      string code in new[] { "iiex:castbracket", "iiex:castiron-bracket-n" }
    )
      Assert.True(CastIronParts.UnitsOf(code) > 0);
  }

  [Fact]
  // Fails when the floor flask pours other than one bracket or takes other than its units (mutant: pieces 2).
  public void The_floor_flask_pours_one_bracket() {
    Assert.True(
      CastingJobSeeds.TryFor(
        "castbracket",
        "floorflask",
        out MoldSpec? spec,
        out string? error
      ),
      error
    );

    Assert.Equal(1, spec!.Pieces);
    Assert.Equal("iiex:castbracket", spec.Output.Code.ToString());
    Assert.Equal(StructuralCastItemDefinitions.BracketUnits, spec.Capacity);
    Assert.Equal("iiex:casting/floorflask-filling-castbracket", spec.Shape);
  }

  private static JToken? Named(JToken elements, string name) {
    foreach (JToken e in elements) {
      if ((string?)e["name"] == name)
        return e;
      if (
        e["children"] is JArray children
        && Named(children, name) is { } found
      )
        return found;
    }
    return null;
  }
}
