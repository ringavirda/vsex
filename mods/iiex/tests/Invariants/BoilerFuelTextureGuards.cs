using System.IO;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Steam.Boilers;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// Ties <c>BlockEntityBoiler.FuelTextureCode</c> to the texture key the shipped shape declares
/// for its coal layer.
/// </summary>
public class BoilerFuelTextureGuards {
  private static readonly string ShapePath = Path.Combine(
    RepoPaths.Assets("iiex"),
    "shapes",
    "boiler",
    "cornish.json"
  );

  private static JObject Shape() => JObject.Parse(File.ReadAllText(ShapePath));

  /// <summary>Whether <paramref name="shape"/>'s own top-level <c>textures</c> map holds the key
  /// <paramref name="code"/>; an element's own map does not count.</summary>
  public static bool DeclaresTexture(JObject shape, string code) =>
    shape["textures"]?[code] != null;

  [Fact]
  public void The_fuel_texture_code_is_a_key_the_shipped_shape_declares() {
    Assert.True(
      DeclaresTexture(Shape(), BlockEntityBoiler.FuelTextureCode),
      $"BlockEntityBoiler.FuelTextureCode names \"{BlockEntityBoiler.FuelTextureCode}\", which is not "
        + $"a key in {ShapePath}'s own textures map. The coal-layer elements were re-keyed without "
        + "updating the resolver (or the resolver's constant drifted from the art), so a charged bed "
        + "now falls through to the block's own empty texture set and draws pink."
    );
  }

  // Fails when DeclaresTexture misses a key of the top-level map or reads one outside it.
  [Fact]
  [PlantedDefect(typeof(BoilerFuelTextureGuards), nameof(DeclaresTexture))]
  public void Only_the_top_level_textures_map_declares_a_key() {
    JObject shape = JObject.Parse(
      """{ "textures": { "coal": "x" }, "ash": "y", "elements": [ { "textures": { "ash": "y" } } ] }"""
    );

    Assert.True(DeclaresTexture(shape, "coal"));
    Assert.False(DeclaresTexture(shape, "ash"));
  }
}
