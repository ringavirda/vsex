using System.IO;
using System.Linq;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Testing;
using Newtonsoft.Json;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// Pins the shipped crucible-steel descriptor: the top of the mod's metal ladder, melted whole in a
/// sealed pot.
/// </summary>
public class CrucibleSteelMetalTests {
  private static MetalDef Def(string code) {
    MetalDef? def = JsonConvert.DeserializeObject<MetalDef>(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "config",
          "metals",
          $"{code}.json"
        )
      )
    );
    Assert.NotNull(def);
    return def!;
  }

  [Fact]
  public void Crucible_steel_is_a_made_steel_paying_out_in_its_own_bits() {
    MetalDef def = Def("cruciblesteel");

    Assert.Equal("cruciblesteel", def.Code);
    Assert.Equal("iiex:ingot-cruciblesteel", def.MoltenItem);
    Assert.Equal("iiex", def.CastDomain);
    Assert.True(def.IsAlloy);
    // Its own bits, not `game:metalbit-steel`.
    Assert.Equal("iiex:metalbit-cruciblesteel", def.SolidDrop);
  }

  /// <summary>The highest melting point in the mod's catalogue, and by a margin.</summary>
  [Fact]
  public void Crucible_steel_melts_hotter_than_anything_else_iiex_ships() {
    MetalDef def = Def("cruciblesteel");
    Assert.Equal(1600, def.MeltingPoint);

    // Slag is deliberately absent: it declares no melting point at all.
    foreach (string other in new[] { "castiron", "pigiron" }) {
      MetalDef lower = Def(other);
      Assert.NotNull(lower.MeltingPoint);
      Assert.True(
        lower.MeltingPoint < def.MeltingPoint,
        $"{other} must melt below crucible steel"
      );
    }
    Assert.Null(Def("slag").MeltingPoint);
  }

  /// <summary>Crucible steel generates the full worked family plus a tool set.</summary>
  [Fact]
  public void Crucible_steel_generates_the_worked_family_and_tools() {
    MetalDef def = Def("cruciblesteel");

    Assert.True(def.GenerateItemFamily);
    Assert.Equal(
      new[] { "ingot", "plate", "bits", "rod", "nails" },
      def.ItemForms
    );
    Assert.NotNull(def.Tools);
  }

  /// <summary>Crucible steel out-lasts the `good` preset it rides, on durability alone.</summary>
  [Fact]
  public void Crucible_steel_lasts_longer_than_the_good_preset() {
    MetalToolSpec tools = Def("cruciblesteel").Tools!;

    Assert.Equal("good", tools.Preset);
    Assert.NotNull(tools.Durability);
    Assert.True(
      tools.Durability > 2600,
      "crucible steel must out-last the `good` preset it rides"
    );
    Assert.Null(tools.AttackPower);
    Assert.Null(tools.MiningTier);
  }

  /// <summary>Every metal iiex ships, including crucible steel, is registered under a distinct code.</summary>
  [Fact]
  public void The_shipped_catalogue_contains_crucible_steel() {
    string[] codes =
    [
      .. Directory
        .EnumerateFiles(
          Path.Combine(RepoPaths.Assets("iiex"), "config", "metals"),
          "*.json"
        )
        .Select(f => Def(Path.GetFileNameWithoutExtension(f)).Code),
    ];

    Assert.Contains("cruciblesteel", codes);
    Assert.Equal(codes.Length, codes.Distinct().Count());
  }
}
