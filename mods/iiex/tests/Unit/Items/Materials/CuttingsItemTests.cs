using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Materials;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cuttings a machine tool sheds: three metals at 25 u, the scrap role on the two irons, brass
/// melting back four to an ingot.</summary>
public class CuttingsItemTests {
  private const string Domain = "iiex";

  private static JObject Item() =>
    (JObject)CuttingsItemDefinitions.Definitions(Domain).Single().ToJson();

  // Fails when the cast-iron or wrought cuttings leave the scrap role, or the brass cuttings gain it.
  [Fact]
  public void Iron_cuttings_are_scrap() {
    var scrap = JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "config", "materialroles.json")
      )
    )["materials"]!
      .Where(m => (string?)m["role"] == "scrap")
      .Where(m =>
        ((string?)m["code"] ?? (string?)m["pathPrefix"] ?? "").Contains(
          "cuttings"
        )
      )
      .Select(m => (string?)m["code"] ?? "prefix:" + (string?)m["pathPrefix"])
      .ToArray();

    Assert.Equal(["iiex:cuttings-castiron", "iiex:cuttings-iron"], scrap);
  }

  // Fails when the metals, the 25 u an item holds or the stack size move.
  [Fact]
  public void Cuttings_are_three_metals_of_25_units() {
    JObject item = Item();

    Assert.Equal(
      ["castiron", "iron", "brass"],
      item["variantgroups"]![0]!["states"]!.Select(s => (string)s!).ToArray()
    );
    Assert.Equal(25, (int)item["attributes"]!["materialUnits"]!);
    Assert.Equal(64, (int)item["maxstacksize"]!);
    var density = (JObject)item["materialDensityByType"]!;
    Assert.Equal(7200, (int)density["*-castiron"]!);
    Assert.Equal(7850, (int)density["*-iron"]!);
    Assert.Equal(8500, (int)density["*-brass"]!);
  }

  // Fails when brass cuttings stop smelting to a brass ingot, four to an ingot, or an iron cutting gains a
  // smelted stack.
  [Fact]
  public void Brass_cuttings_melt_four_to_an_ingot() {
    var props = (JObject)Item()["combustiblePropsByType"]!;

    Assert.Equal(920, (int)props["*-brass"]!["meltingPoint"]!);
    Assert.Equal(4, (int)props["*-brass"]!["smeltedRatio"]!);
    Assert.Equal(
      "game:ingot-brass",
      (string)props["*-brass"]!["smeltedStack"]!["code"]!
    );
    Assert.Null(props["*-iron"]!["smeltedStack"]);
    Assert.Null(props["*-castiron"]!["smeltedStack"]);
  }

  // Fails when a variant leaves the shape's metal texture unset, or the shape is not shipped.
  [Fact]
  public void Each_metal_supplies_the_texture_key_the_shape_draws() {
    string path = Path.Combine(
      RepoPaths.Assets("iiex"),
      "shapes",
      "item",
      "cuttings.json"
    );
    var keys = JObject
      .Parse(File.ReadAllText(path))
      .Descendants()
      .OfType<JProperty>()
      .Where(p => p.Name == "texture")
      .Select(p => ((string)p.Value!).TrimStart('#'))
      .Distinct()
      .ToList();
    var byType = (JObject)Item()["texturesByType"]!;

    Assert.NotEmpty(keys);
    Assert.Equal(3, byType.Count);
    foreach ((string wildcard, JToken? value) in byType)
      foreach (string key in keys) {
        var textures = (JObject)value!;
        Assert.True(textures.ContainsKey(key), $"no texture {key}");
        Assert.True(
          CuttingsItemDefinitions.Textures[wildcard.TrimStart('*', '-')]
            == (string)textures[key]!["base"]!,
          $"texture {key} is not the metal's path"
        );
      }
  }
}
