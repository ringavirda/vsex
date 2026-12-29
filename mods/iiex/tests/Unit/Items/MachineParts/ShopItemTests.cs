using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items.Castings;
using IronIndustryExpanded.Items.MachineParts;
using IronIndustryExpanded.Items.Stock;
using IronIndustryExpanded.Networks.Energy.Shafts.Gears;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shop's items: the masses of the gears and the machined parts as the designs give them.</summary>
public class ShopItemTests {
  private const string Domain = "iiex";

  private static int UnitsOf(IEnumerable<ExItemDef> defs, string code) =>
    (int)
      ((JObject)defs.Single(d => d.Code == code).ToJson())["attributes"]![
        "materialUnits"
      ]!;

  // Fails when the spur gear's units differ from the 324 vx3 of its drawing at 2.5 u a vx3, 810.
  [Fact]
  public void Spur_gear_weighs_810() =>
    Assert.Equal(
      810,
      UnitsOf(SpurGearItemDefinitions.Definitions(Domain), "spurgear")
    );

  // Fails when the bevel gear's units differ from the 192.1 vx3 of its mitre wheel at 2.5 u a vx3, 480.
  [Fact]
  public void Bevel_gear_weighs_480() =>
    Assert.Equal(
      480,
      UnitsOf(BevelGearItemDefinitions.Definitions(Domain), "bevelgear")
    );

  // Fails when the pinion's units differ from the 200 of its drawing.
  [Fact]
  public void Pinion_weighs_200() =>
    Assert.Equal(
      200,
      UnitsOf(PinionItemDefinitions.Definitions(Domain), "pinion")
    );

  // Fails when a machined rod or blank keeps another mass than its page gives: 75 for the rods, 860 the bevel blank,
  // 1086 and 710 the drilled and turned blanks.
  [Theory]
  [InlineData("turnedrod-iron", 75)]
  [InlineData("slidebar-iron", 75)]
  [InlineData("castgearblankbevel", 860)]
  [InlineData("gearblankspur-drilled", 1086)]
  [InlineData("gearblankbevel-turned", 710)]
  public void Shop_items_carry_their_designed_masses(string code, int units) =>
    Assert.Equal(
      units,
      UnitsOf(
        CastBlankItemDefinitions
          .Definitions(Domain)
          .Concat(CastPartItemDefinitions.Definitions(Domain))
          .Concat(MachinedRodItemDefinitions.Definitions(Domain)),
        code
      )
    );
}
