using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Casting.Patterns;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cast-iron beam block: its four sides, the axis each draws along, and the bench work that makes it.</summary>
public class StructuralBeamTests {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(PatternItemDefinitions).Assembly;

  private static JObject Beam() =>
    (JObject)
      DefinitionGoldens
        .Collect("iiex", Iiex)
        .OfType<ExBlockDef>()
        .Single(d => d.Code == "castiron-beam")
        .ToJson();

  [Fact]
  // Fails when the beam loses a side or gains one: the four states are n, e, s, w.
  public void The_beam_carries_four_sides() {
    JObject side = (JObject)
      ((JArray)Beam()["variantgroups"]!).Single(g =>
        (string?)g["code"] == "side"
      );

    Assert.Equal(["n", "e", "s", "w"], side["states"]!.Select(t => (string)t!));
  }

  [Fact]
  // Fails when n is drawn along e's axis, or e along n's (mutant: n spun 90 degrees).
  public void North_draws_as_south_and_east_as_west() {
    JObject spin = (JObject)Beam()["shape"]!["rotateYByType"]!;
    int Axis(string side) => (int)spin[$"*-{side}"]! % 180;

    Assert.Equal(0, Axis("n"));
    Assert.Equal(0, Axis("s"));
    Assert.Equal(90, Axis("e"));
    Assert.Equal(90, Axis("w"));
  }

  [Fact]
  // Fails when the boxes lie along another axis than the shape or across it (mutant: n's box spun 90 degrees, or its x and z extents swapped).
  public void The_boxes_lie_along_the_shapes_axis() {
    JObject box = Beam();
    foreach (string key in new[] { "collisionbox", "selectionbox" }) {
      Assert.Equal(0.1875, (double)box[key]!["x1"]!, 4);
      Assert.Equal(0.8125, (double)box[key]!["x2"]!, 4);
      Assert.Equal(0, (double)box[key]!["z1"]!, 4);
      Assert.Equal(1, (double)box[key]!["z2"]!, 4);
      JObject spin = (JObject)box[key]!["rotateYByType"]!;
      Assert.Equal(0, (int)spin["*-n"]! % 180);
      Assert.Equal(0, (int)spin["*-s"]! % 180);
      Assert.Equal(90, (int)spin["*-e"]! % 180);
      Assert.Equal(90, (int)spin["*-w"]! % 180);
    }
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
  // Fails when the beam is bolted from anything but the cast beam and an end plate count other than two (mutant: one end plate).
  public void Beam_frame_takes_the_cast_beam_and_two_end_plates() {
    JObject grid = Grid("castironbeam");
    JObject ingredients = (JObject)grid["ingredients"]!;

    Assert.Equal("iiex:castiron-beam-n", (string)grid["output"]!["code"]!);
    Assert.Equal(2, ingredients.Count);
    Assert.Equal("iiex:castbeam", (string)ingredients["B"]!["code"]!);
    Assert.Equal(1, (int?)ingredients["B"]!["quantity"] ?? 1);
    Assert.Equal("iiex:castendplate", (string)ingredients["E"]!["code"]!);
    Assert.Equal(2, (int)ingredients["E"]!["quantity"]!);
  }

  [Fact]
  // Fails when a drilled beam, end plate or bracket is defined as an item, a grid recipe, a bench sequence or a scrap role (mutant: the drilledbeam definition restored).
  public void No_drilled_frame_part_is_defined() {
    string[] drilled = ["drilledbeam", "drilledendplate", "drilledbracket"];
    var defs = DefinitionGoldens.Collect("iiex", Iiex);

    Assert.DoesNotContain(
      defs.OfType<ExItemDef>(),
      d => drilled.Contains(d.Code)
    );
    Assert.DoesNotContain(
      defs.OfType<ExRecipeDef>(),
      d => drilled.Contains(d.Code)
    );
    string workbench = File.ReadAllText(
      Path.Combine(
        RepoPaths.Assets("iiex"),
        "config",
        "craftsequences",
        "workbench.json"
      )
    );
    string roles = File.ReadAllText(
      Path.Combine(RepoPaths.Assets("iiex"), "config", "materialroles.json")
    );
    foreach (string code in drilled) {
      Assert.DoesNotContain($"iiex:{code}", roles);
      Assert.DoesNotContain($"craftstep-{code}", workbench);
    }
    Assert.DoesNotContain("iiex:drilled beam", workbench);
    Assert.DoesNotContain("iiex:drilled end plate", workbench);
    Assert.DoesNotContain("iiex:drilled bracket", workbench);
  }

  [Fact]
  // Fails when the beam takes other than two wrench steps (mutant: the beam's second step is the hammer).
  public void The_beam_takes_two_wrench_steps() {
    JObject[] steps =
    [
      .. Sequence("iiex:cast-iron beam")["steps"]!.OfType<JObject>(),
    ];
    Assert.Equal(2, steps.Length);
    Assert.All(steps, s => Assert.Equal("game:wrench-*", (string)s["tool"]!));
  }

  [Fact]
  // Fails when a casting, or the beam is no cast iron part, or the beam block weighs other than its 1690 units (mutant: drop the castings from Derive, or drop the beam's materialUnits).
  public void The_castings_and_beam_are_cast_parts() {
    foreach (
      string code in new[]
      {
        "iiex:castbeam",
        "iiex:castendplate",
        "iiex:castiron-beam-n",
      }
    )
      Assert.True(CastIronParts.UnitsOf(code) > 0);
    Assert.Equal(1691, (int)Beam()["attributes"]!["materialUnits"]!);
  }
}
