using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// Cross-checks the cast-iron metal descriptor (a JSON asset) against the cast-iron item defs (C#,
/// injected as synthetic assets); each side is pinned in isolation.
/// </summary>
[Collection("MetalRegistry")] // the registry is a process-wide static; serialize the mutating classes
public class CastIronCatalogueTests {
  private const string Domain = "iiex";

  private static readonly string MetalAsset = Path.Combine(
    RepoPaths.Assets("iiex"),
    "config",
    "metals",
    "castiron.json"
  );

  public CastIronCatalogueTests() => MetalRegistry.Clear();

  private static MetalDef ShippedDef() {
    MetalDef? def = JsonConvert.DeserializeObject<MetalDef>(
      File.ReadAllText(MetalAsset)
    );
    Assert.NotNull(def);
    return def!;
  }

  private static void RegisterShipped() => MetalRegistry.Register(ShippedDef());

  /// <summary>Registers every metal the hearth block can be made of, not only cast iron.</summary>
  private static void RegisterHearthMetals() {
    foreach (string metal in new[] { "castiron", "pigiron" }) {
      MetalDef? def = JsonConvert.DeserializeObject<MetalDef>(
        File.ReadAllText(
          Path.Combine(
            RepoPaths.Assets("iiex"),
            "config",
            "metals",
            $"{metal}.json"
          )
        )
      );
      Assert.NotNull(def);
      MetalRegistry.Register(def!);
    }
  }

  // The cast-iron item family the emitter generates from the shipped metal descriptor.
  private static IEnumerable<ExItemDef> EmittedDefs() =>
    MetalFamilyEmitter.Emit([ShippedDef()]);

  // A generated def is keyed by its asset location (itemtypes/{metal}/{form}.json); its code is the bare form.
  private static bool IsItem(ExItemDef d, string code) {
    string[] parts = code.Split('-', 2);
    return d.Location.Path == $"itemtypes/{parts[1]}/{parts[0]}.json";
  }

  // The built itemtype JSON for one of the generated cast-iron defs, by item code.
  private static JObject ItemJson(string code) =>
    EmittedDefs().Single(d => IsItem(d, code)).ToJson();

  #region Metal descriptor <-> item catalogue
  [Fact]
  public void The_shipped_metal_json_parses_into_a_registrable_def() {
    // MetalCatalogueLoader.Populate drops a def missing either required field.
    MetalDef def = ShippedDef();
    Assert.Equal("castiron", def.Code);
    Assert.Equal("iiex:ingot-castiron", def.MoltenItem);
    Assert.Equal("iiex", def.CastDomain);
  }

  [Fact]
  public void Cast_iron_flows_lower_than_the_default_but_sets_at_vanillas_line() {
    MetalDef def = ShippedDef();

    // Near-eutectic: fluid at low superheat. 0.75 x 1200 = 900 deg C, vs the global 0.8 default.
    Assert.Equal(0.75f, def.LiquidThreshold);

    // HardenedThreshold is left null; the global 0.3 must match vanilla's hardcoded IsHardened threshold.
    Assert.Null(def.HardenedThreshold);
  }

  [Theory]
  // The carrier every furnace/canal/mold resolves, and the bit MoltenChisel recovers.
  [InlineData("ingot-castiron")]
  [InlineData("metalbit-castiron")]
  public void Every_cast_iron_item_the_registry_names_actually_exists(
    string code
  ) {
    Assert.Contains(EmittedDefs(), d => IsItem(d, code));
  }

  [Fact]
  public void MoltenItemOf_castiron_resolves_to_a_defined_item() {
    RegisterShipped();

    AssetLocation molten = MetalRegistry.MoltenItemOf("castiron");
    Assert.Equal("iiex:ingot-castiron", molten.ToString());

    // Without the shipped def the convention builds game:ingot-castiron, a nonexistent item.
    Assert.Contains(EmittedDefs(), d => IsItem(d, molten.Path));
  }

  [Fact]
  public void SolidDropOf_castiron_yields_cast_iron_bits() {
    RegisterShipped();

    // Cast iron pays out in its own bits, not the shared vanilla metalbit-iron.
    AssetLocation bit = MetalRegistry.SolidDropOf(
      MetalRegistry.MoltenItemOf("castiron")
    );
    Assert.Equal("iiex:metalbit-castiron", bit.ToString());
  }

  /// <summary>Every hearth-metal variant state must name a metal registered with
  /// <see cref="MetalRegistry"/>.</summary>
  [Fact]
  public void Every_hearth_metal_variant_names_a_registered_metal() {
    RegisterHearthMetals();

    JObject block = BlockStructures
      .Products.Blocks.BlockHearthMetal.Definitions(Domain)
      .Single()
      .ToJson();
    string[] metals =
    [
      .. block["variantgroups"]!.Single(g => (string)g["code"]! == "metal")[
        "states"
      ]!.Select(s => (string)s!),
    ];

    Assert.Equal(["pigiron", "castiron"], metals);
    foreach (string metal in metals)
      // Each metal breaks into its own bits, not the shared vanilla one.
      Assert.Equal(
        $"iiex:metalbit-{metal}",
        MetalRegistry.SolidDropOf(MetalRegistry.MoltenItemOf(metal)).ToString()
      );
  }

  /// <summary>The hearth-metal block carries no <c>metal</c> attribute.</summary>
  [Fact]
  public void The_hearth_metal_block_carries_no_metal_attribute() {
    JObject block = BlockStructures
      .Products.Blocks.BlockHearthMetal.Definitions(Domain)
      .Single()
      .ToJson();

    Assert.Null(block["attributes"]?["metal"]);
  }

  [Fact]
  public void Cast_iron_declares_an_opted_in_generated_family() {
    // The emitter reads these generation fields off the shipped JSON; a change here drops cast iron
    // out of family generation.
    MetalDef def = ShippedDef();

    Assert.True(def.GenerateItemFamily);
    Assert.Equal(7200, def.Density);
    Assert.Equal(1200, def.MeltingPoint);
    Assert.Equal("iiex:block/metal/castiron", def.TexturePath);
    Assert.Null(def.Tools);

    Assert.NotNull(def.ItemForms);
    // ingot/plate/bits are the codes the cupola and the hearth metal block reference.
    Assert.Equal(new[] { "ingot", "bits" }, def.ItemForms);

    // The metal pays out in its own bits, keeping it out of the vanilla forging tree.
    Assert.Equal("iiex:metalbit-castiron", def.SolidDrop);
  }

  // Fails when castiron.json lists plate, rod or nails in itemForms, or sets a tools block: the emitter then
  // yields an item beyond these two.
  [Fact]
  public void Cast_iron_emits_only_its_ingot_and_bits() {
    Assert.Equal(
      new[] { "ingot-castiron", "metalbit-castiron" },
      EmittedDefs()
        .Select(d =>
          d.Location.Path.Split('/')[2][..^5]
          + "-"
          + d.Location.Path.Split('/')[1]
        )
        .OrderBy(c => c)
    );
  }
  #endregion

  #region Casting
  [Fact]
  public void Iron_still_casts_into_the_vanilla_plate() {
    RegisterShipped();

    // Registering cast iron must not perturb any other metal.
    Assert.Equal(
      "game:metalplate-iron",
      MetalRegistry
        .CastProductOf(
          new AssetLocation("game:metalplate-{metal}"),
          new AssetLocation("game:ingot-iron")
        )
        .ToString()
    );
  }
  #endregion

  #region Material rules
  [Fact]
  public void Cast_iron_is_not_forgeable() {
    // Cast iron is castable and brittle, never beaten; the rule is carried by the absence of these attributes.
    JObject attributes = (JObject)(
      ItemJson("ingot-castiron")["attributes"] ?? new JObject()
    );

    Assert.DoesNotContain(
      "workableTemperature",
      attributes.Properties().Select(p => p.Name)
    );
    Assert.DoesNotContain(
      "requiresAnvilTier",
      attributes.Properties().Select(p => p.Name)
    );
    Assert.DoesNotContain(
      "carburizableProps",
      attributes.Properties().Select(p => p.Name)
    );
  }

  [Theory]
  [InlineData("ingot-castiron")]
  [InlineData("metalbit-castiron")]
  public void Every_cast_iron_item_melts_at_the_cupola_temperature(string code) {
    // 1200 deg C is read off the carrier item by MoltenMetal.MeltingPointOf.
    Assert.Equal(
      1200,
      (int)ItemJson(code)["combustibleProps"]!["meltingPoint"]!
    );
  }

  [Theory]
  [InlineData("ingot-castiron", "ItemIngot")]
  [InlineData("metalbit-castiron", "ItemNugget")]
  public void Every_cast_iron_item_binds_its_vanilla_class(
    string code,
    string expected
  ) {
    // Vanilla class keys bound by string.
    Assert.Equal(expected, (string?)ItemJson(code)["class"]);
  }

  [Theory]
  [InlineData("ingot-castiron")]
  [InlineData("metalbit-castiron")]
  public void Every_cast_iron_item_smelts_back_into_a_cast_iron_ingot(
    string code
  ) {
    // Closes the recovery loop: bits must return cast iron, not vanilla iron.
    Assert.Equal(
      "iiex:ingot-castiron",
      (string?)ItemJson(code)["combustibleProps"]!["smeltedStack"]!["code"]
    );
  }
  #endregion
}
