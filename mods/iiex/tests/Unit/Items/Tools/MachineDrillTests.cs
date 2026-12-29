using System;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Tools;
using IronIndustryExpanded.Recipes.Smithing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The machine drill: its kind, tiers and lives, the plan it forges on from one ingot and its shape.</summary>
public class MachineDrillTests {
  private const string Domain = "iiex";

  private static JObject Item() =>
    (JObject)MachineDrillItemDefinitions.Definitions(Domain).Single().ToJson();

  private static JObject Shape() =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "item",
          "machinedrill.json"
        )
      )
    );

  // Fails when a metal's kind is the cutter's, which the shaper takes, or its tier or life moves: iron 1 and 120
  // jobs, steel 2 and 300.
  [Fact]
  public void Bit_is_bit_tooling() {
    JObject item = Item();
    var attributes = (JObject)item["attributesByType"]!;
    var durability = (JObject)item["durabilityByType"]!;

    Assert.Equal(2, attributes.Count);
    foreach (string metal in new[] { "iron", "steel" }) {
      var tool = (JObject)attributes[$"*-{metal}"]!["machinetool"]!;
      Assert.Equal("bit", (string)tool["kind"]!);
      Assert.NotEqual(MachineCutterItemDefinitions.Kind, (string)tool["kind"]!);
    }
    Assert.Equal(1, (int)attributes["*-iron"]!["machinetool"]!["tier"]!);
    Assert.Equal(2, (int)attributes["*-steel"]!["machinetool"]!["tier"]!);
    Assert.Equal(120, (int)durability["*-iron"]!);
    Assert.Equal(300, (int)durability["*-steel"]!);
  }

  private static double Volume(JToken element) {
    double[] from = element["from"]!.Select(v => (double)v).ToArray();
    double[] to = element["to"]!.Select(v => (double)v).ToArray();
    double own = (to[0] - from[0]) * (to[1] - from[1]) * (to[2] - from[2]);
    return own + (element["children"]?.Sum(child => Volume(child)) ?? 0);
  }

  // Fails when the plan's voxels leave the drawing's volume, 9 vx^3 rounded, or pass the 25 voxels an ingot gives,
  // or the recipes stop being one steel and one crucible-steel ingot.
  [Fact]
  public void Bit_smithing_matches_the_drawing() {
    int drawn = (int)Math.Round(Shape()["elements"]!.Sum(e => Volume(e)));
    var recipes = MachineDrillRecipeDefinitions
      .Definitions(Domain)
      .Select(d => (JObject)d.ToJson())
      .ToList();

    Assert.Equal(9, drawn);
    Assert.Equal(2, recipes.Count);
    foreach (JObject recipe in recipes) {
      int voxels = recipe["pattern"]!
        .SelectMany(layer => layer)
        .Sum(row => ((string)row!).Count(c => c == '#'));

      Assert.Equal(drawn, voxels);
      Assert.InRange(voxels, 1, 25);
      Assert.Null(recipe["ingredient"]!["quantity"]);
    }
    Assert.Equal(
      ["game:ingot-*", "iiex:ingot-cruciblesteel"],
      recipes
        .Select(r => (string)r["ingredient"]!["code"]!)
        .OrderBy(c => c, StringComparer.Ordinal)
        .ToArray()
    );
    Assert.Equal(
      ["iiex:machinedrill-steel", "iiex:machinedrill-steel"],
      recipes
        .Select(r => (string)r["output"]!["code"]!)
        .OrderBy(c => c, StringComparer.Ordinal)
        .ToArray()
    );
  }

  // Fails when the shape's metal texture is not supplied by both metals (mutant: one metal's texture dropped).
  [Fact]
  public void Each_metal_supplies_the_texture_key_the_shape_draws() {
    var keys = Shape()
      .Descendants()
      .OfType<JProperty>()
      .Where(p => p.Name == "texture")
      .Select(p => ((string)p.Value!).TrimStart('#'))
      .Distinct()
      .ToList();
    var byType = (JObject)Item()["texturesByType"]!;

    Assert.NotEmpty(keys);
    Assert.Equal(2, byType.Count);
    foreach ((string wildcard, JToken? value) in byType) {
      string metal = wildcard.TrimStart('*', '-');
      foreach (string key in keys) {
        Assert.True(((JObject)value!).ContainsKey(key), $"no texture {key}");
        Assert.Equal(
          $"game:block/metal/ingot/{metal}",
          (string)value![key]!["base"]!
        );
      }
    }
  }
}
