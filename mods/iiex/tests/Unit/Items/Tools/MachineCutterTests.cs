using System;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Tools;
using IronIndustryExpanded.Recipes.Smithing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The machine cutter: its tiers and lives, the plan it forges on from one ingot and its shape.</summary>
public class MachineCutterTests {
  private const string Domain = "iiex";

  private static JObject Item() =>
    (JObject)MachineCutterItemDefinitions.Definitions(Domain).Single().ToJson();

  // Fails when a metal moves off its tier or its life: iron 1 and 240 jobs, steel 2 and 600.
  [Fact]
  public void The_cutter_carries_its_tier_and_lasts_its_jobs() {
    JObject item = Item();
    var attributes = (JObject)item["attributesByType"]!;
    var durability = (JObject)item["durabilityByType"]!;

    Assert.Equal(2, attributes.Count);
    Assert.Equal(1, (int)attributes["*-iron"]!["machinetool"]!["tier"]!);
    Assert.Equal(2, (int)attributes["*-steel"]!["machinetool"]!["tier"]!);
    Assert.Equal(
      "cutter",
      (string)attributes["*-iron"]!["machinetool"]!["kind"]!
    );
    Assert.Equal(
      "cutter",
      (string)attributes["*-steel"]!["machinetool"]!["kind"]!
    );
    Assert.Equal(240, (int)durability["*-iron"]!);
    Assert.Equal(600, (int)durability["*-steel"]!);
  }

  // Fails when the plan gains or drops a voxel against the drawing's 21 or the recipes stop being one
  // steel ingot and one crucible-steel ingot.
  [Fact]
  public void The_cutter_forges_from_one_ingot_on_the_drawn_plan() {
    var recipes = MachineCutterRecipeDefinitions
      .Definitions(Domain)
      .Select(d => (JObject)d.ToJson())
      .ToList();

    Assert.Equal(2, recipes.Count);
    foreach (JObject recipe in recipes) {
      int voxels = recipe["pattern"]!
        .SelectMany(layer => layer)
        .Sum(row => ((string)row!).Count(c => c == '#'));

      Assert.Equal(21, voxels);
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
      ["iiex:machinecutter-steel", "iiex:machinecutter-steel"],
      recipes
        .Select(r => (string)r["output"]!["code"]!)
        .OrderBy(c => c, StringComparer.Ordinal)
        .ToArray()
    );
  }

  // Fails when the shape's metal texture is not supplied by both metals, or the shape is not shipped.
  [Fact]
  public void Each_metal_supplies_the_texture_key_the_shape_draws() {
    string path = Path.Combine(
      RepoPaths.Assets("iiex"),
      "shapes",
      "item",
      "machinecutter.json"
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
