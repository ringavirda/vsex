using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Recipes.Grid.Crafting;
using IronIndustryExpanded.Recipes.Smithing;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using IronIndustryExpanded.Structures.Machines.Stock;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The bolt, its blank and the screw plate: their shapes and textures, the
/// smithing plans and the bench's top stage.</summary>
public class BoltItemTests {
  private const string Domain = "iiex";

  private static IEnumerable<JObject> Objects(ExRecipeDef def) =>
    def.ToJson() is JArray many
      ? many.Cast<JObject>()
      : [(JObject)def.ToJson()];

  private static JObject Item(string code) =>
    FastenerItemDefinitions
      .Definitions(Domain)
      .Select(d => (JObject)d.ToJson())
      .Single(j => (string?)j["code"] == code);

  private static JObject Recipe(IEnumerable<ExRecipeDef> defs, string output) =>
    defs.SelectMany(Objects)
      .Single(r => (string?)r["output"]?["code"] == output);

  private static int Voxels(JObject smithing) =>
    smithing["pattern"]!
      .SelectMany(layer => layer)
      .SelectMany(row => ((string)row!))
      .Count(c => c == '#');

  /// <summary>Fails when an item's own textures leave a key its shape draws with unset and no
  /// <c>all</c> to stand for it.</summary>
  [Theory]
  [InlineData("bolt")]
  [InlineData("boltblank")]
  [InlineData("shaftkey")]
  [InlineData("screwplate")]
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

    List<JObject> supplied = item["texturesByType"] is JObject byType
      ? [.. byType.PropertyValues().Cast<JObject>()]
      : [(JObject)item["textures"]!];

    Assert.NotEmpty(keys);
    Assert.NotEmpty(supplied);
    foreach (JObject textures in supplied)
      foreach (string key in keys)
        Assert.True(
          textures.ContainsKey(key) || textures.ContainsKey("all"),
          $"{code}: no texture {key}"
        );
  }

  /// <summary>Fails when a metal's durability moves off the page's 100, 120 and 200.</summary>
  [Fact]
  public void The_screw_plate_wears_out_by_metal() {
    var byType = (JObject)Item("screwplate")["durabilityByType"]!;

    Assert.Equal(100, (int)byType["*-iron"]!);
    Assert.Equal(120, (int)byType["*-meteoriciron"]!);
    Assert.Equal(250, (int)byType["*-steel"]!);
    Assert.Equal(3, byType.Count);
  }

  /// <summary>Fails when the bench's top stage stops paying one bolt, or the bolt moves to another
  /// stage or the frame recipe.</summary>
  [Fact]
  public void The_bench_top_stage_pays_one_bolt() {
    JToken rcc = BlockWorkbench.Definitions(Domain).Single().ToJson()[
      "entityBehaviors"
    ]!.Single(b => (string?)b["name"] == "ExRightClickConstructable");
    JArray stages = (JArray)rcc["properties"]!["stages"]!;
    var bolts = stages
      .Select(
        (stage, i) =>
          (
            Stage: i,
            Count: (stage["requireStacks"] as JArray ?? [])
              .Where(r => (string?)r["code"] == "iiex:bolt")
              .Sum(r => (int)r["quantity"]!)
          )
      )
      .Where(x => x.Count > 0)
      .ToList();

    Assert.Equal([(1, 1)], bolts);
    Assert.DoesNotContain(
      CraftingStationRecipeDefinitions
        .Definitions(Domain)
        .SelectMany(Objects)
        .Where(r =>
          (string?)r["output"]?["code"] == "iiex:crafting-workbench-n"
        )
        .SelectMany(r => ((JObject)r["ingredients"]!).PropertyValues()),
      i => (string?)i["code"] == "iiex:bolt"
    );
  }

  /// <summary>Fails when a smithing plan's voxel count or output moves: 40 voxels to 8 blank bundles, 40 to 16 rivet piles, 20 to
  /// one screw plate.</summary>
  [Fact]
  public void The_smithing_plans_are_the_pages() {
    List<JObject> plans =
    [
      .. FastenerRecipeDefinitions.Definitions(Domain).SelectMany(Objects),
    ];
    JObject blank = plans.Single(p =>
      (string?)p["output"]?["code"] == "iiex:boltblank"
    );
    JObject rivet = plans.Single(p =>
      (string?)p["output"]?["code"] == "iiex:rivet"
    );
    JObject plate = plans.Single(p =>
      (string?)p["output"]?["code"] == "iiex:screwplate-{metal}"
    );

    Assert.Equal(39, Voxels(blank));
    Assert.Equal(8, (int)blank["output"]!["stacksize"]!);
    Assert.Equal(
      ["iron"],
      blank["ingredient"]!["allowedVariants"]!.Values<string>()
    );
    Assert.Equal(31, Voxels(rivet));
    Assert.Equal(
      FastenerItemDefinitions.RivetPilesPerIngot,
      (int)rivet["output"]!["stacksize"]!
    );
    Assert.Equal(
      ["iron"],
      rivet["ingredient"]!["allowedVariants"]!.Values<string>()
    );
    Assert.Equal(20, Voxels(plate));
    Assert.Equal(
      ["iron", "meteoriciron"],
      plate["ingredient"]!["allowedVariants"]!.Values<string>()
    );
  }

  // Fails when the anvil's sixteen piles an ingot stop making 64 rivets (a pile of 4) and 50 u of rivets from a
  // 100 u ingot, or a pile stops being the heading rod's iron.
  [Fact]
  public void The_anvil_makes_sixty_four_rivets_from_an_ingot() {
    JObject plan = FastenerRecipeDefinitions
      .Definitions(Domain)
      .SelectMany(Objects)
      .Single(p => (string?)p["output"]?["code"] == "iiex:rivet");

    Assert.Equal(16, (int)plan["output"]!["stacksize"]!);
    Assert.Equal(
      64,
      (int)plan["output"]!["stacksize"]! * FastenerItemDefinitions.RivetsPerPile
    );
    Assert.Equal(
      50f,
      (int)plan["output"]!["stacksize"]! * FastenerItemDefinitions.RivetUnits,
      3
    );
    Assert.Equal(
      RolledItemDefinitions.UnitsOf("headingrod"),
      FastenerItemDefinitions.RivetUnits,
      3
    );
  }

  // Fails when the shaft key's plan stops yielding eight keys from one iron ingot.
  [Fact]
  public void The_shaft_key_is_smithed_eight_from_an_iron_ingot() {
    JObject plan = FastenerRecipeDefinitions
      .Definitions(Domain)
      .SelectMany(Objects)
      .Single(p => (string?)p["output"]?["code"] == "iiex:shaftkey");

    Assert.Equal(39, Voxels(plan));
    Assert.Equal(8, (int)plan["output"]!["stacksize"]!);
    Assert.Equal(
      ["iron"],
      plan["ingredient"]!["allowedVariants"]!.Values<string>()
    );
    Assert.Equal(
      FastenerItemDefinitions.BoltUnits,
      FastenerItemDefinitions.KeyUnits
    );
  }
}
