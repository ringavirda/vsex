using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.Kilns;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The calcining kiln's items and the <c>kilnfuel</c> role rows that feed its charge.</summary>
public class KilnItemTests {
  private const string Domain = "iiex";

  private static JObject Item(string code) =>
    KilnItemDefinitions
      .Definitions(Domain)
      .Select(d => (JObject)d.ToJson())
      .Single(j => (string?)j["code"] == code);

  private static JToken[] Roles() =>
    [
      .. JObject.Parse(
        File.ReadAllText(
          Path.Combine(RepoPaths.Assets("iiex"), "config", "materialroles.json")
        )
      )["materials"]!,
    ];

  // Fails when a fuel's heat value moves off the page's table.
  [Theory]
  [InlineData("game:ore-bituminouscoal", 1.0)]
  [InlineData("game:ore-anthracite", 1.0)]
  [InlineData("game:coke", 1.0)]
  [InlineData("game:charcoal", 0.75)]
  [InlineData("game:ore-lignite", 0.6)]
  [InlineData("game:peatbrick", 0.5)]
  public void Kilnfuel_values_read_from_roles(string code, double value) {
    JToken row = Roles()
      .Single(m =>
        (string?)m["role"] == "kilnfuel" && (string?)m["code"] == code
      );

    Assert.Equal(value, (double)row["value"]!, 3);
  }

  // Fails when a coal is granted the shaft-charge fuel role the kiln's own role leaves alone.
  [Theory]
  [InlineData("game:ore-bituminouscoal")]
  [InlineData("game:ore-anthracite")]
  [InlineData("game:ore-lignite")]
  [InlineData("game:peatbrick")]
  public void Kiln_only_fuels_do_not_hold_the_shaft_fuel_role(string code) {
    Assert.DoesNotContain(
      Roles(),
      m => (string?)m["role"] == "fuel" && (string?)m["code"] == code
    );
  }

  // Fails when crushingProps is dropped or points at another stack or count.
  [Fact]
  public void Clinker_crushes_to_crushed_iron() {
    JToken props = Item("oreclinker")["crushingProps"]!;

    Assert.Equal("game:crushed-iron", (string?)props["crushedStack"]!["code"]);
    Assert.Equal(1, (double)props["quantity"]!["avg"]!, 3);
  }

  // Fails when the clinker or the charge is granted the ironore role, which lets the bedding floor lay them.
  [Theory]
  [InlineData("iiex:oreclinker")]
  [InlineData("iiex:kilncharge")]
  public void Clinker_is_not_ore(string code) {
    Assert.DoesNotContain(
      Roles(),
      m => (string?)m["role"] == "ironore" && (string?)m["code"] == code
    );
  }

  // Fails when the stamp loses the fuel heat or the ore it was laid from.
  [Fact]
  public void A_charge_stamp_reads_back_its_fuel_and_ore() {
    var stack = new ItemStack(
      new Item { Code = new AssetLocation("iiex:kilncharge"), ItemId = 9101 },
      1
    );

    KilnCharge.Write(stack, 0.05f, "iiex:crushed-ironstone");

    Assert.True(KilnCharge.Is(stack));
    Assert.Equal(0.05f, KilnCharge.FuelPerOreUnit(stack));
    Assert.Equal("iiex:crushed-ironstone", KilnCharge.OreCode(stack));
    Assert.Equal(0f, KilnCharge.FuelPerOreUnit(null));
    Assert.Null(KilnCharge.OreCode(null));
  }
}
