using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Recipes.Grid.Crafting;
using IronIndustryExpanded.Recipes.Smithing;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The smithed vice set: each part's anvil plan against its drawn part, the parts' items and the
/// grid recipe that assembles them.</summary>
public class ViceSetTests {
  private const string Domain = "iiex";

  private static readonly string[] Parts =
  [
    "viceleg-fixed",
    "viceleg-hinged",
    "vicejaw",
    "vicescrew",
    "vicescrewblank",
    "vicespring",
  ];

  private static JObject Item(string code) =>
    ViceItemDefinitions
      .Definitions(Domain)
      .Select(d => (JObject)d.ToJson())
      .Single(j => (string?)j["code"] == code);

  private static JObject Smithing(string code) =>
    (JObject)
      ViceRecipeDefinitions
        .Definitions(Domain)
        .Single(d => d.Code == code)
        .ToJson();

  private static int Voxels(JObject recipe) =>
    recipe["pattern"]!
      .SelectMany(layer => layer)
      .Sum(row => ((string)row!).Count(c => c == '#'));

  // Fails when a part's plan gains or drops a voxel against the drawn part's measured plan: 38, 34, 20, 22 and 6.
  [Theory]
  [InlineData("viceleg-fixed", 38)]
  [InlineData("viceleg-hinged", 34)]
  [InlineData("vicejaw", 20)]
  [InlineData("vicescrewblank", 22)]
  [InlineData("vicespring", 6)]
  public void The_anvil_plan_holds_the_drawn_parts_voxels(
    string code,
    int voxels
  ) {
    JObject recipe = Smithing(code);

    Assert.Equal(voxels, Voxels(recipe));
    Assert.Equal($"{Domain}:{code}", (string)recipe["output"]!["code"]!);
    Assert.Equal("game:ingot-iron", (string)recipe["ingredient"]!["code"]!);
  }

  // Fails when a part's plan layers or rows change from the drawn plan's size: 1 layer 4 x 16, 1 layer 4 x 14, 2 layers
  // 2 x 5, 2 layers 3 x 12 and 1 layer 1 x 6.
  [Theory]
  [InlineData("viceleg-fixed", 1, 4, 16)]
  [InlineData("viceleg-hinged", 1, 4, 14)]
  [InlineData("vicejaw", 2, 2, 5)]
  [InlineData("vicescrewblank", 2, 3, 12)]
  [InlineData("vicespring", 1, 1, 6)]
  public void The_anvil_plan_has_the_drawn_size(
    string code,
    int layers,
    int rows,
    int columns
  ) {
    JArray pattern = (JArray)Smithing(code)["pattern"]!;

    Assert.Equal(layers, pattern.Count);
    foreach (JToken layer in pattern) {
      Assert.Equal(rows, layer.Count());
      foreach (JToken row in layer)
        Assert.Equal(columns, ((string)row!).Length);
    }
  }

  // Fails when a part, or the vice, loses its iron5 texture or its shipped shape, or the shape draws a key the
  // item does not supply.
  [Theory]
  [InlineData("viceleg-fixed")]
  [InlineData("viceleg-hinged")]
  [InlineData("vicejaw")]
  [InlineData("vicescrew")]
  [InlineData("vicescrewblank")]
  [InlineData("vicespring")]
  [InlineData("legvice")]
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

    Assert.NotEmpty(keys);
    foreach (string key in keys)
      Assert.True(
        ((JObject)item["textures"]!).ContainsKey(key),
        $"{code}: no texture {key}"
      );
  }

  // Fails when a part's or the vice's material units move off the measured values: 67, 64, 33, 51, 4 and 259.
  [Theory]
  [InlineData("viceleg-fixed", 67)]
  [InlineData("viceleg-hinged", 64)]
  [InlineData("vicejaw", 33)]
  [InlineData("vicescrew", 51)]
  [InlineData("vicescrewblank", 51)]
  [InlineData("vicespring", 4)]
  [InlineData("legvice", 259)]
  public void The_item_carries_the_measured_units(string code, int units) =>
    Assert.Equal(units, (int)Item(code)["attributes"]!["materialUnits"]!);

  // Fails when the vice screw is smithed finished, or the blank is not the screw's drawn shape: the anvil's only screw
  // output is the blank and no smithing recipe makes the threaded screw.
  [Fact]
  public void The_anvil_forges_the_blank_and_the_screw_is_not_smithed() {
    Assert.DoesNotContain(
      ViceRecipeDefinitions.Definitions(Domain),
      d => d.Code == "vicescrew"
    );
    Assert.Equal(
      $"{Domain}:vicescrewblank",
      (string)Smithing("vicescrewblank")["output"]!["code"]!
    );
    Assert.Equal(
      (string)Item("vicescrew")["shape"]!["base"]!,
      (string)Item("vicescrewblank")["shape"]!["base"]!
    );
  }

  // Fails when the blank takes the screw's place in the vice: the assembly wants the threaded screw, and no cell
  // takes the blank.
  [Fact]
  public void The_blank_does_not_fit_the_vice_recipe() {
    JObject recipe = (JObject)
      ViceAssemblyRecipeDefinitions
        .Definitions(Domain)
        .Single()
        .ToJson()
        .Single();
    var ingredients = (JObject)recipe["ingredients"]!;

    Assert.DoesNotContain(
      ingredients.Properties(),
      p => (string)p.Value["code"]! == "iiex:vicescrewblank"
    );
    Assert.Contains(
      ingredients.Properties(),
      p => (string)p.Value["code"]! == "iiex:vicescrew"
    );
  }

  // Fails when the assembly drops a part, takes one jaw instead of two, or loses the rod, the nails and strips or
  // the bolt.
  [Fact]
  public void The_vice_is_assembled_from_every_part_two_jaws_and_the_fittings() {
    JObject recipe = (JObject)
      ViceAssemblyRecipeDefinitions
        .Definitions(Domain)
        .Single()
        .ToJson()
        .Single();
    var ingredients = (JObject)recipe["ingredients"]!;
    string pattern = (string)recipe["ingredientPattern"]!;

    Dictionary<string, int> needed = [];
    foreach (char cell in pattern.Where(char.IsLetter)) {
      string code = (string)ingredients[cell.ToString()]!["code"]!;
      int quantity = (int?)ingredients[cell.ToString()]!["quantity"] ?? 1;
      needed[code] = needed.GetValueOrDefault(code) + quantity;
    }

    Assert.Equal(
      new Dictionary<string, int> {
        ["iiex:viceleg-fixed"] = 1,
        ["iiex:viceleg-hinged"] = 1,
        ["iiex:vicejaw"] = 2,
        ["iiex:vicescrew"] = 1,
        ["iiex:vicespring"] = 1,
        ["game:rod-*"] = 1,
        ["game:metalnailsandstrips-*"] = 1,
        ["iiex:bolt"] = 1,
      }.OrderBy(p => p.Key),
      needed.OrderBy(p => p.Key)
    );
    Assert.Equal("iiex:legvice", (string)recipe["output"]!["code"]!);
  }
}
