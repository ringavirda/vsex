using System;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Casting.Patterns;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The chequer plate, casing plate and wall box castings, taken as poured by the floor, stairs, casing and wall box joins.</summary>
public class StructuralCastPlateTests {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(PatternItemDefinitions).Assembly;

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

  private static JObject Item(string code) =>
    (JObject)
      DefinitionGoldens
        .Collect("iiex", Iiex)
        .OfType<ExItemDef>()
        .Single(d => d.Code == code)
        .ToJson();

  [Theory]
  [InlineData("castironfloor", "P", "castplate-chequer", 2)]
  [InlineData("castironwallbox", "W", "castwallbox", 1)]
  // Fails when a join takes anything but the cast plate or box, in any brick state (mutant: the floor join takes iiex:castplate-casing).
  public void The_joins_take_the_cast_piece_in_every_brick_state(
    string recipe,
    string slot,
    string cast,
    int quantity
  ) {
    JArray grids = (JArray)
      DefinitionGoldens
        .Collect("iiex", Iiex)
        .OfType<ExRecipeDef>()
        .Single(d => d.Code == recipe)
        .ToJson();

    Assert.Equal(4, grids.Count);
    foreach (JObject grid in grids.Cast<JObject>()) {
      Assert.Equal(
        $"iiex:{cast}",
        (string)grid["ingredients"]![slot]!["code"]!
      );
      Assert.Equal(quantity, (int)grid["ingredients"]![slot]!["quantity"]!);
    }
  }

  [Theory]
  [InlineData("drilledplate-chequer")]
  [InlineData("drilledplate-casing")]
  [InlineData("drilledwallbox")]
  [InlineData("castplate-heavy-planed")]
  // Fails when a drilled plate, drilled wall box or planed heavy plate is defined again, or keeps a recipe, bench sequence or scrap role (mutant: a Cast(domain, "drilledwallbox", WallBoxUnits, 8) definition restored).
  public void No_drilled_plate_is_defined(string code) {
    Assert.DoesNotContain(
      DefinitionGoldens.Collect("iiex", Iiex).OfType<ExItemDef>(),
      d => d.Code == code
    );
    Assert.DoesNotContain(
      DefinitionGoldens.Collect("iiex", Iiex).OfType<ExRecipeDef>(),
      d => d.Code.Replace("-", "") == code.Replace("-", "")
    );
    Assert.DoesNotContain(
      JObject.Parse(
        File.ReadAllText(
          Path.Combine(RepoPaths.Assets("iiex"), "config", "materialroles.json")
        )
      )["materials"]!.Select(m => (string)m["code"]!),
      c => c == $"iiex:{code}"
    );
  }
}
