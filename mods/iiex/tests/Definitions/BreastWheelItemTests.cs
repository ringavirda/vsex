using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Castings;
using IronIndustryExpanded.Networks.Energy.Wheels.BreastWheel;
using IronIndustryExpanded.Structures.Casting.Patterns;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The breast wheel's castings with their patterns and fillings, and the worked items cut from two of them.</summary>
public class BreastWheelItemTests {
  private const string Domain = "iiex";

  private static readonly System.Reflection.Assembly Iiex =
    typeof(PatternItemDefinitions).Assembly;

  private static JArray Stations(string type) =>
    (JArray)CastingJobSpecs.Mold(type)["stations"]!;

  private static int Pieces(string type, string size) =>
    (int)Stations(type).Single(s => (string?)s["size"] == size)["pieces"]!;

  // Fails when the normal beam's floor flask count or its pit flask count leaves three.
  [Fact]
  public void Beam_pattern_makes_three_a_pour_in_the_floor_and_pit_flask() {
    Assert.Equal(3, Pieces("castbreastwheelbeam", "floorflask"));
    Assert.Equal(3, Pieces("castbreastwheelbeam", "pitflask"));
  }

  // Fails when the shuttle's pattern pours its plate and racks as more than one casting.
  [Fact]
  public void Shuttle_pattern_pours_plate_and_racks_as_one_casting() {
    Assert.Equal(1, Pieces("castbreastwheelshuttle", "pitflask"));
    Assert.Equal(1, Pieces("castbreastwheellargeshuttle", "longflask"));
  }

  // Fails when a worked item's units leave its casting's, or it has no shape.
  [Fact]
  public void Worked_items_take_their_castings_units() {
    Dictionary<string, int> expected = new() {
      [BreastWheelItemDefinitions.RingShroudCode] =
        CastPartItemDefinitions.BreastWheelRingShroudUnits,
      [BreastWheelItemDefinitions.ShuttleCode] =
        CastPartItemDefinitions.BreastWheelShuttleUnits,
      [BreastWheelItemDefinitions.LargeRingShroudCode] =
        CastPartItemDefinitions.BreastWheelLargeRingShroudUnits,
      [BreastWheelItemDefinitions.LargeShuttleCode] =
        CastPartItemDefinitions.BreastWheelLargeShuttleUnits,
    };

    foreach (ExItemDef def in BreastWheelItemDefinitions.Definitions(Domain)) {
      JObject json = (JObject)def.ToJson();
      Assert.Equal(
        expected[def.Code],
        (int)json["attributes"]!["materialUnits"]!
      );
      Assert.NotNull((string?)json["shape"]!["base"]);
    }
    Assert.Equal(
      expected.Count,
      BreastWheelItemDefinitions.Definitions(Domain).Count()
    );
  }
}
