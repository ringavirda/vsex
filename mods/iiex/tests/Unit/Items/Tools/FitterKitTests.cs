using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Tools;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The fitter's kit: the file, the scraper and the calipers, their shapes, the tier the
/// cutting two carry and the wear the calipers carry.</summary>
public class FitterKitTests {
  private const string Domain = "iiex";

  private static JObject Item(string code) =>
    FitterKitItemDefinitions
      .Definitions(Domain)
      .Select(d => (JObject)d.ToJson())
      .Single(j => (string?)j["code"] == code);

  // Fails when a kit item's own textures leave a key its shape draws with unset, or its shape is not shipped.
  [Theory]
  [InlineData("file")]
  [InlineData("scraper")]
  [InlineData("calipers")]
  public void The_item_supplies_every_texture_key_its_shape_draws(string code) {
    JObject item = Item(code);
    string shapeName = ((string)item["shape"]!["base"]!).Split('/').Last();
    string path = Path.Combine(
      RepoPaths.Assets("iiex"),
      "shapes",
      "item",
      shapeName + ".json"
    );
    var keys = JObject
      .Parse(File.ReadAllText(path))
      .Descendants()
      .OfType<JProperty>()
      .Where(p => p.Name == "texture")
      .Select(p => ((string)p.Value!).TrimStart('#'))
      .Distinct()
      .ToList();

    List<JObject> supplied =
    [
      .. ((JObject)item["texturesByType"]!).PropertyValues().Cast<JObject>(),
    ];

    Assert.NotEmpty(keys);
    Assert.NotEmpty(supplied);
    foreach (JObject textures in supplied)
      foreach (string key in keys)
        Assert.True(textures.ContainsKey(key), $"{code}: no texture {key}");
  }

  // Fails when the file or the scraper loses its machinetool tier or a metal moves off its tier, or the
  // calipers gain one.
  [Fact]
  public void The_file_and_scraper_carry_the_tier_and_the_calipers_do_not() {
    foreach (string code in new[] { "file", "scraper" }) {
      var byType = (JObject)Item(code)["attributesByType"]!;

      Assert.Equal(2, byType.Count);
      Assert.Equal(1, (int)byType["*-iron"]!["machinetool"]!["tier"]!);
      Assert.Equal(2, (int)byType["*-steel"]!["machinetool"]!["tier"]!);
    }

    Assert.Null(Item("calipers")["attributesByType"]);
    Assert.DoesNotContain(
      "machinetool",
      Item("calipers").ToString(Newtonsoft.Json.Formatting.None)
    );
  }

  // Fails when the calipers' step wear leaves one in ten, or the file or the scraper gains a wear
  // chance and stops costing every step a point.
  [Fact]
  public void Only_the_calipers_carry_a_step_wear_of_one_in_ten() {
    Assert.Equal(
      0.1,
      (double)
        Item("calipers")["attributes"]![FitterKitItemDefinitions.StepWearKey]!,
      precision: 6
    );
    foreach (string code in new[] { "file", "scraper" })
      Assert.Null(
        Item(code)["attributes"]?[FitterKitItemDefinitions.StepWearKey]
      );
  }
}
