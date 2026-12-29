using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Castings;
using IronIndustryExpanded.Recipes.Smithing;
using IronIndustryExpanded.Structures.Casting.Patterns;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The belly helve's six castings with their patterns and fillings, and its four smithed parts.</summary>
public class HelveItemTests {
  private const string Domain = "iiex";

  private static readonly string[] Castings =
  [
    "stock",
    "helve",
    "standard",
    "camring",
    "propstand",
    "anvil",
  ];

  private static readonly string[] ClosedCastings =
  [
    "helve",
    "standard",
    "camring",
  ];

  private static readonly System.Reflection.Assembly Iiex =
    typeof(PatternItemDefinitions).Assembly;

  private static JArray Stations(string part) =>
    (JArray)CastingJobSpecs.Mold($"castbellyhelve{part}")["stations"]!;

  private static JObject Casting(string part) =>
    (JObject)
      CastPartItemDefinitions
        .Definitions(Domain)
        .Single(d => d.Code == $"cast-bellyhelve-{part}")
        .ToJson();

  private static int Pieces(string part, string size) =>
    (int)Stations(part).Single(s => (string?)s["size"] == size)["pieces"]!;

  // Fails when an open casting has no pattern, or a station whose filling asset is missing.
  [Fact]
  public void Every_helve_casting_has_its_pattern_and_fillings() {
    foreach (string part in Castings.Except(ClosedCastings)) {
      Assert.Contains(
        $"castbellyhelve{part}",
        PatternItemDefinitions.PatternTypes
      );
      JArray stations = Stations(part);
      Assert.All(
        stations,
        s => {
          string shape = (string)s["shape"]!;
          Assert.StartsWith($"{Domain}:casting/", shape);
          Assert.True(
            File.Exists(
              Path.Combine(
                RepoPaths.Assets(Domain),
                "shapes",
                $"{shape[(Domain.Length + 1)..]}.json"
              )
            ),
            shape
          );
          Assert.Equal(
            FillingShapes.For(shape, out _)!.Pieces.Count,
            (int)s["pieces"]!
          );
        }
      );
      Assert.Equal(
        $"{Domain}:cast-bellyhelve-{part}",
        (string?)
          CastingJobSpecs.Mold($"castbellyhelve{part}")["output"]!["code"]
      );
    }
  }

  // Fails when the helve, standard or cam ring loses its pattern type or pours at the long flask as an open mould.
  [Fact]
  public void The_closed_castings_pour_closed_at_the_long_flask() {
    foreach (string part in ClosedCastings) {
      Assert.Contains(
        $"castbellyhelve{part}",
        PatternItemDefinitions.PatternTypes
      );
      JToken station = Stations(part)
        .Single(s => (string?)s["size"] == "longflask");
      Assert.Equal("closed", (string?)station["mould"]);
    }
  }

  // Fails when the stock's floor or pit flask count changes, or it is cast at a third flask.
  [Fact]
  public void Stock_lays_one_in_the_floor_flask_or_the_pit() {
    Assert.Equal(1, Pieces("stock", "floorflask"));
    Assert.Equal(1, Pieces("stock", "pitflask"));
    Assert.Equal(2, Stations("stock").Count());
  }

  // Fails when the anvil's floor or pit flask count changes, or it is cast at a third flask.
  [Fact]
  public void Anvil_casting_pattern_lays_one_in_the_floor_flask_or_the_pit() {
    Assert.Equal(1, Pieces("anvil", "floorflask"));
    Assert.Equal(1, Pieces("anvil", "pitflask"));
    Assert.Equal(2, Stations("anvil").Count());
  }

  // Fails when a plan's voxel count or its rounded-up ingot count changes.
  [Fact]
  public void Helve_parts_smith_from_their_plans() {
    var expected = new Dictionary<string, (int Voxels, int Ingots)> {
      ["helvelifter"] = (40, 1),
      ["helveface"] = (78, 2),
      ["helvepad"] = (153, 4),
      ["helveprop"] = (83, 2),
    };

    foreach ((string code, (int voxels, int ingots)) in expected) {
      string[][] plan = HelvePartRecipeDefinitions.Patterns[code];
      Assert.Equal(voxels, HelvePartRecipeDefinitions.Voxels(plan));
      Assert.Equal(ingots, HelvePartRecipeDefinitions.Ingots(plan));
    }

    Assert.Equal(
      expected.Keys.Order(),
      HelvePartRecipeDefinitions
        .Definitions(Domain)
        .Select(d => d.ToJson())
        .OfType<JObject>()
        .Select(d => ((string)d["output"]!["code"]!)[(Domain.Length + 1)..])
        .Order()
    );
  }

  // Fails when the cast helve is given a kind other than bar, or the standard, a plate 1.3 cells long, one other than plate.
  [Fact]
  public void The_cast_helve_is_held_as_a_long_item() {
    Assert.Equal(
      "bar",
      (string?)Casting("helve")["attributes"]!["itemViews"]!["kind"]
    );
    Assert.Equal(
      "plate",
      (string?)Casting("standard")["attributes"]!["itemViews"]!["kind"]
    );
  }
}
