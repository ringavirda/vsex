using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Castings;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The eleven pieces between a casting and the next machine: their units and their names.</summary>
public class IntermediateItemTests {
  private const string Domain = "iiex";

  private static readonly string[] Codes =
  [
    "castshaft-faced",
    "gearblanksmall-drilled",
    "bored-bellyhelve-camring",
    "bored-flywheel-boss",
    "bored-pulley-1",
    "bored-pulley-2",
    "bored-flywheellarge-boss",
    "gearblankbevel-bored",
    "linegearblank-11-drilled",
    "linegearblank-16-drilled",
    "linegearblank-21-drilled",
  ];

  private static int UnitsOf(IEnumerable<ExItemDef> defs, string code) =>
    (int)
      ((JObject)defs.Single(d => d.Code == code).ToJson())["attributes"]![
        "materialUnits"
      ]!;

  private static string EnglishName(string code) =>
    (string)
      JObject.Parse(
        File.ReadAllText(
          Path.Combine(RepoPaths.Assets("iiex"), "lang", "en.json")
        )
      )[$"item-{code}"]!;

  // Fails when an item holds other than its designed units: its drawing's, or its casting's less the cuttings its
  // machine sheds.
  [Theory]
  [InlineData("castshaft-faced", 497)]
  [InlineData("gearblanksmall-drilled", 349)]
  [InlineData("bored-bellyhelve-camring", 583)]
  [InlineData("bored-flywheel-boss", 1162)]
  [InlineData("bored-pulley-1", 691)]
  [InlineData("bored-pulley-2", 2058)]
  [InlineData("bored-flywheellarge-boss", 4879)]
  [InlineData("gearblankbevel-bored", 735)]
  [InlineData("linegearblank-11-drilled", 1527)]
  [InlineData("linegearblank-16-drilled", 2457)]
  [InlineData("linegearblank-21-drilled", 3654)]
  public void Each_item_holds_its_designed_units(string code, int units) {
    IEnumerable<ExItemDef> defs = IntermediateWorkItemDefinitions.Definitions(
      Domain
    );
    Assert.Equal(units, UnitsOf(defs, code));
    Assert.Equal(
      "castiron",
      (string)
        ((JObject)defs.Single(d => d.Code == code).ToJson())["attributes"]![
          "cuttingMaterial"
        ]!
    );
  }

  // Fails when an item is named as the stage before it, or loses "Blank" the stage before carries (the faced shaft
  // named "Cast Iron Shaft") or gains it the stage before lacks.
  [Theory]
  [InlineData("castshaft-faced", "castshaft")]
  [InlineData("gearblanksmall-drilled", "castgearblankpinion")]
  [InlineData("bored-bellyhelve-camring", "cast-bellyhelve-camring")]
  [InlineData("bored-flywheel-boss", "cast-flywheel-boss")]
  [InlineData("bored-pulley-1", "castpulley-1")]
  [InlineData("bored-pulley-2", "castpulley-2")]
  [InlineData("bored-flywheellarge-boss", "cast-flywheellarge-boss")]
  [InlineData("gearblankbevel-bored", "castgearblankbevel")]
  [InlineData("linegearblank-11-drilled", "castlinegearblank-11")]
  [InlineData("linegearblank-16-drilled", "castlinegearblank-16")]
  [InlineData("linegearblank-21-drilled", "castlinegearblank-21")]
  public void Names_differ_from_the_stage_before(string code, string before) {
    string name = EnglishName(code);
    string beforeName = EnglishName(before);
    Assert.NotEqual(beforeName, name);
    Assert.Equal(beforeName.Contains("Blank"), name.Contains("Blank"));
  }

  // Fails when an item of the eleven is left out of the provider.
  [Fact]
  public void The_provider_lists_the_eleven() =>
    Assert.Equal(
      Codes.Order(),
      IntermediateWorkItemDefinitions
        .Definitions(Domain)
        .Select(d => d.Code)
        .Order()
    );
}
