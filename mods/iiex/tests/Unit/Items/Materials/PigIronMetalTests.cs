using System.IO;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Testing;
using Newtonsoft.Json;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the shipped pig-iron metal descriptor at <c>assets/iiex/config/metals/pigiron.json</c>.</summary>
public class PigIronMetalTests {
  private static MetalDef ShippedDef() {
    MetalDef? def = JsonConvert.DeserializeObject<MetalDef>(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "config",
          "metals",
          "pigiron.json"
        )
      )
    );
    Assert.NotNull(def);
    return def!;
  }

  [Fact]
  public void Pig_iron_is_an_iwex_feedstock_paying_out_in_its_own_bits() {
    MetalDef def = ShippedDef();

    Assert.Equal("pigiron", def.Code);
    Assert.Equal("iiex:ingot-pigiron", def.MoltenItem);
    Assert.Equal("iiex", def.CastDomain);
    Assert.Equal("iiex:metalbit-pigiron", def.SolidDrop);
  }

  [Fact]
  public void Pig_iron_generates_the_ingot_and_its_bits_and_no_tools() {
    MetalDef def = ShippedDef();

    Assert.True(def.GenerateItemFamily);
    Assert.Equal(new[] { "ingot", "bits" }, def.ItemForms);
    Assert.Null(def.Tools);
  }
}
