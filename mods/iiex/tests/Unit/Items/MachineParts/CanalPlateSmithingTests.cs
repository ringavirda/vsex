using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Castings;
using IronIndustryExpanded.Recipes.Smithing;
using IronIndustryExpanded.Structures.Crafting.CastAnvil;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The forged canal plate's anvil recipe: the plate's own outline in one layer, within one ingot's 42 voxels, and the item it makes.</summary>
public class CanalPlateSmithingTests {
  private const string Domain = "iiex";

  private static JObject Smithing() =>
    (JObject)CanalPlateRecipeDefinitions.Definitions(Domain).Single().ToJson();

  // Fails when the plan outgrows one iron ingot's 42 voxels (mutant: a second layer in the plan).
  [Fact]
  public void Plan_fits_one_ingot() {
    int voxels = Smithing()["pattern"]!
      .SelectMany(layer => layer)
      .Sum(row => ((string)row!).Count(c => c == '#'));

    Assert.Equal(24, voxels);
    Assert.InRange(voxels, 1, 42);
  }

  // Fails when the plan's rows stop following the plate's shape: head 6 wide by 3 deep, neck 4, tongue 2, on one
  // layer, as the item's PlateHead, PlateBody and PlateTongue boxes.
  [Fact]
  public void Plan_follows_the_plates_shape() {
    string[][] rows = Smithing()["pattern"]!
      .Select(layer => layer.Select(row => (string)row!).ToArray())
      .ToArray();

    string[] layer = Assert.Single(rows);
    Assert.Equal(
      [6, 6, 6, 4, 2],
      layer.Select(row => row.Count(c => c == '#')).ToArray()
    );
    Assert.Equal("_####_", layer[3]);
    Assert.Equal("__##__", layer[4]);
  }

  // Fails when the recipe makes another item than the forged plate, or takes a base other than an iron ingot.
  [Fact]
  public void Recipe_takes_an_iron_ingot_and_makes_the_forged_canal_plate() {
    JObject recipe = Smithing();

    Assert.Equal("game:ingot-iron", (string)recipe["ingredient"]!["code"]!);
    Assert.Equal(
      $"{Domain}:canalplateforged",
      (string)recipe["output"]!["code"]!
    );
  }

  // Fails when the cast plate regains a smithing recipe: the plate is then both cast and forged.
  [Fact]
  public void Only_the_forged_plate_has_a_smithing_recipe() {
    Assert.DoesNotContain(
      CanalPlateRecipeDefinitions.Definitions(Domain),
      d => (string)d.ToJson()["output"]!["code"]! == $"{Domain}:canalplate"
    );
  }

  // Fails when the forged plate's melting point is not iron's, its density not the wrought 7850 or its units not one
  // ingot's 100.
  [Fact]
  public void The_forged_plate_item_is_wrought_iron_of_one_ingot() {
    JObject item = (JObject)
      CastPartItemDefinitions
        .Definitions(Domain)
        .Single(d => (string)d.ToJson()["code"]! == "canalplateforged")
        .ToJson();

    Assert.Equal(
      AnvilFace.MeltingPoint["iron"],
      (int)item["combustibleProps"]!["meltingPoint"]!
    );
    Assert.Equal(7850, (int)item["materialDensity"]!);
    Assert.Equal(100, (int)item["attributes"]!["materialUnits"]!);
    Assert.Equal(16, (int)item["maxstacksize"]!);
  }

  // Fails when the item shape or the shape the canal draws stands taller than one voxel of plate, or the item's
  // texture names no domain (mutant: the item shape's PlateHead back to 2 high).
  [Fact]
  public void The_forged_plate_shapes_are_one_layer_and_name_the_wrought_sheet() {
    string shapes = Path.Combine(RepoPaths.Assets("iiex"), "shapes");
    JObject item = JObject.Parse(
      File.ReadAllText(Path.Combine(shapes, "item", "canalplate-forged.json"))
    );
    JObject canal = JObject.Parse(
      File.ReadAllText(
        Path.Combine(shapes, "molten", "canal", "plate-forged.json")
      )
    );

    Assert.Equal(
      1f,
      item["elements"]!.Max(e => (float)e["to"]![1]! - (float)e["from"]![1]!)
    );
    Assert.All(
      canal["elements"]!,
      e => Assert.Equal(1f, (float)e["to"]![2]! - (float)e["from"]![2]!)
    );
    foreach (JObject shape in new[] { item, canal })
      Assert.Equal(
        "game:block/metal/sheet-plain/iron5",
        (string)shape["textures"]!["iron5"]!
      );
  }
}
