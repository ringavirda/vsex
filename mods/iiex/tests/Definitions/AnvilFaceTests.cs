using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Recipes.Smithing;
using IronIndustryExpanded.Structures.Crafting.CastAnvil;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cast anvil's face plate and key: their smithing plans, the steel list that forges the steel face
/// and the items' stacks and textures.</summary>
public class AnvilFaceTests {
  private const string Domain = "iiex";

  private static List<JObject> Recipes() =>
    [
      .. AnvilPartRecipeDefinitions
        .Definitions(Domain)
        .Select(d => (JObject)d.ToJson()),
    ];

  private static int Voxels(JObject smithing) =>
    smithing["pattern"]!
      .SelectMany(layer => layer)
      .SelectMany(row => (string)row!)
      .Count(c => c == '#');

  private static JObject Item(string code) =>
    AnvilPartItemDefinitions
      .Definitions(Domain)
      .Select(d => (JObject)d.ToJson())
      .Single(j => (string?)j["code"] == code);

  // Fails when a voxel is added to the face pattern, or the key's changes.
  [Fact]
  public void Face_is_126_voxels_and_three_ingots_and_the_key_17() {
    JObject face = Recipes()
      .First(r => (string?)r["code"] == "anvilface-{metal}");
    JObject key = Recipes()
      .Single(r => (string?)r["code"] == "anvilkey-{metal}");

    Assert.Equal(126, Voxels(face));
    Assert.Equal(3, (int)Math.Ceiling(Voxels(face) / 42.0));
    Assert.Equal(17, Voxels(key));
    Assert.Equal(1, (int)Math.Ceiling(Voxels(key) / 42.0));
  }

  // Fails when the steel ingredient is fixed to game:ingot-steel, or an entry in the list forges no face.
  [Fact]
  public void Every_steel_in_the_list_forges_the_steel_face() {
    List<JObject> steel =
    [
      .. Recipes()
        .Where(r => (string?)r["output"]!["code"] == "iiex:anvilface-steel"),
    ];

    Assert.Equal(
      AnvilFace.SteelIngots.Order(),
      steel.Select(r => (string)r["ingredient"]!["code"]!).Order()
    );
    Assert.Contains("iiex:ingot-cruciblesteel", AnvilFace.SteelIngots);
  }

  // Fails when a face metal moves off the vanilla metal whose tier it takes.
  [Fact]
  public void Each_face_takes_the_tier_of_its_own_vanilla_metal() {
    Assert.Equal(
      [("iron", "iron"), ("meteoriciron", "meteoriciron"), ("steel", "steel")],
      AnvilFace.TierMetal.Select(p => (p.Key, p.Value)).Order()
    );
  }

  // Fails when a face or the key is left out of materialroles.json, or an item carries other units than its ingots.
  [Fact]
  public void A_face_is_a_scrap_role_with_its_units() {
    var granted = JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "config", "materialroles.json")
      )
    )["materials"]!
      .Where(m => (string?)m["role"] == "scrap")
      .Select(m => (string)m["code"]!)
      .ToList();

    foreach (string metal in AnvilFace.TierMetal.Keys)
      Assert.Contains($"iiex:anvilface-{metal}", granted);
    Assert.Contains("iiex:anvilkey", granted);
    Assert.Equal(
      AnvilFace.FaceUnits,
      (int)Item("anvilface")["attributes"]!["materialUnits"]!
    );
    Assert.Equal(
      AnvilFace.KeyUnits,
      (int)Item("anvilkey")["attributes"]!["materialUnits"]!
    );
    Assert.Equal(300, AnvilFace.FaceUnits);
    Assert.Equal(40, AnvilFace.KeyUnits);
  }

  // Fails when a stack size, the face's forgable flag or a face texture moves.
  [Fact]
  public void The_items_stack_and_texture_by_metal() {
    JObject face = Item("anvilface");
    JObject key = Item("anvilkey");

    Assert.Equal(4, (int)face["maxstacksize"]!);
    Assert.True((bool)face["attributes"]!["forgable"]!);
    Assert.Equal(32, (int)key["maxstacksize"]!);
    foreach (string metal in AnvilFace.TierMetal.Keys)
      Assert.Equal(
        $"game:block/metal/anvil/{metal}",
        (string)face["texturesByType"]![$"*-{metal}"]!["face"]!["base"]!
      );
    Assert.Equal(
      "game:block/metal/anvil/iron",
      (string)key["textures"]!["key"]!["base"]!
    );
  }

  // Fails when an item's textures leave a key its shape draws unset.
  [Theory]
  [InlineData("anvilface")]
  [InlineData("anvilkey")]
  public void The_item_supplies_every_texture_key_its_shape_draws(string code) {
    JObject item = Item(code);
    string path = Path.Combine(
      RepoPaths.Assets("iiex"),
      "shapes",
      "item",
      code + ".json"
    );
    var keys = JObject
      .Parse(File.ReadAllText(path))
      .Descendants()
      .OfType<JProperty>()
      .Where(p => p.Name == "texture")
      .Select(p => ((string)p.Value!).TrimStart('#'))
      .Distinct()
      .ToList();
    List<JObject> supplied = item["texturesByType"] is JObject byType
      ? [.. byType.PropertyValues().Cast<JObject>()]
      : [(JObject)item["textures"]!];

    Assert.NotEmpty(keys);
    foreach (JObject textures in supplied)
      foreach (string key in keys)
        Assert.True(textures.ContainsKey(key), $"{code}: no texture {key}");
  }
}
