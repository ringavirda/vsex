using System;
using System.Linq;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.Items;
using IronIndustryExpanded.Recipes.Grid;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The calcining kiln's build recipes and the six castings they take, read off the definitions.</summary>
public class KilnBuildTests {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(FurnaceRecipeDefinitions).Assembly;

  private static JToken Recipe(string name) =>
    DefinitionGoldens
      .Collect("iiex", Iiex)
      .Single(d => d.Location.Path == "recipes/grid/calciningkiln.json")
      .ToJson()
      .Single(r => (string)r["name"]! == name);

  private static JToken Ingredient(JToken recipe, string key) =>
    recipe["ingredients"]![key]!;

  // Fails when the core spends its diagram: consumeDiagram then reads true.
  [Theory]
  [InlineData(
    "Calcining Kiln Core (Colored Brick)",
    "iiex:furnace-kilncore-{brick}-n",
    "game:burnedbrick-*"
  )]
  [InlineData(
    "Calcining Kiln Core (Fire Brick)",
    "iiex:furnace-kilncore-fire-n",
    "game:burnedbrick-fire"
  )]
  public void The_core_keeps_its_diagram_and_takes_two_bricks_of_one_kind(
    string name,
    string output,
    string brick
  ) {
    JToken recipe = Recipe(name);

    Assert.Equal(
      "iiex:diagram-furnace-kiln",
      (string)recipe["attributes"]!["diagram"]!
    );
    Assert.False((bool)recipe["attributes"]!["consumeDiagram"]!);
    Assert.Equal(output, (string)recipe["output"]!["code"]!);
    Assert.Equal(brick, (string)Ingredient(recipe, "B")["code"]!);
    Assert.Equal(2, (int)Ingredient(recipe, "B")["quantity"]!);
    Assert.Equal("iiex:trowel-*", (string)Ingredient(recipe, "T")["code"]!);
  }

  // Fails when the eye is paid in plate: the frame and door castings and the three nails are then not its ingredients.
  [Fact]
  public void The_eye_is_paid_in_its_castings_and_three_nails_under_a_tool_diagram() {
    JToken recipe = Recipe("Calcining Kiln Draw Eye");

    Assert.Equal(
      "iiex:diagram-furnace-kiln",
      (string)recipe["attributes"]!["diagram"]!
    );
    Assert.False((bool)recipe["attributes"]!["consumeDiagram"]!);
    Assert.Equal(
      new[]
      {
        "iiex:cast-kilneye-frame",
        "iiex:cast-kilneye-door",
        "game:metalnailsandstrips-*",
      },
      new[] { "F", "D", "N" }.Select(k =>
        (string)Ingredient(recipe, k)["code"]!
      )
    );
    Assert.Equal(3, (int)Ingredient(recipe, "N")["quantity"]!);
    Assert.Null(recipe["ingredients"]!["H"]);
    Assert.DoesNotContain(
      ((JObject)recipe["ingredients"]!).Properties(),
      p => ((string)p.Value["code"]!).StartsWith("game:metalplate")
    );
  }

  // Fails when the eye's bench recipe or any kiln casting pattern is keyed to another diagram than the core's, or the
  // eye and the core stop being told apart by their layouts, or two kiln patterns lay the same planks.
  [Fact]
  public void Kiln_diagram_serves_the_core_and_the_eye() {
    JToken core = Recipe("Calcining Kiln Core (Fire Brick)");
    JToken eye = Recipe("Calcining Kiln Draw Eye");
    JToken[] patterns =
    [
      .. new[]
      {
        "castkilncone",
        "castkilnhead",
        "castkilnringsegment",
        "castkilnfloorplate",
        "castkilneyeframe",
        "castkilneyedoor",
      }.Select(t =>
        DefinitionGoldens
          .Collect("iiex", Iiex)
          .Single(d => d.Location.Path == "recipes/grid/pattern.json")
          .ToJson()
          .Single(r => (string)r["name"]! == $"Pattern ({t}, from diagram)")
      ),
    ];

    foreach (JToken recipe in new[] { core, eye }.Concat(patterns))
      Assert.Equal(
        "iiex:diagram-furnace-kiln",
        (string)recipe["attributes"]!["diagram"]!
      );
    Assert.NotEqual(
      (string)core["ingredientPattern"]!,
      (string)eye["ingredientPattern"]!
    );
    Assert.Equal(
      patterns.Length,
      patterns.Select(r => (string)r["ingredientPattern"]!).Distinct().Count()
    );
  }

  // Fails when the cone takes fewer or more floor plates than the eight its floor drawing shows.
  [Fact]
  public void The_cone_is_its_casting_and_eight_floor_plates() {
    JToken recipe = Recipe("Calcining Kiln Cone");

    Assert.Equal(
      "iiex:cast-kiln-cone",
      (string)Ingredient(recipe, "C")["code"]!
    );
    Assert.Equal(
      "iiex:cast-kiln-floorplate",
      (string)Ingredient(recipe, "P")["code"]!
    );
    Assert.Equal(8, (int)Ingredient(recipe, "P")["quantity"]!);
    Assert.Equal("iiex:furnace-kilncone", (string)recipe["output"]!["code"]!);
  }

  // Fails when a ring segment kit is left out of the head's bill, or the ring's four kits or sixteen bolts are miscounted.
  [Fact]
  public void The_head_is_its_casting_four_ring_kits_and_four_bolt_bundles() {
    JToken recipe = Recipe("Calcining Kiln Head");

    Assert.Equal(
      "iiex:cast-kiln-head",
      (string)Ingredient(recipe, "H")["code"]!
    );
    Assert.Equal(
      "iiex:cast-kiln-ringsegment",
      (string)Ingredient(recipe, "R")["code"]!
    );
    Assert.Equal(4, (int)Ingredient(recipe, "R")["quantity"]!);
    Assert.Equal("iiex:bolt", (string)Ingredient(recipe, "B")["code"]!);
    Assert.Equal(4, (int)Ingredient(recipe, "B")["quantity"]!);
    Assert.Equal("iiex:furnace-kilnhead", (string)recipe["output"]!["code"]!);
  }

  // Fails when a kiln pattern loses its station entry (a filling dropped) or its filling, pattern or item shape is missing.
  [Theory]
  [InlineData("castkilncone", "pitflask", 10650)]
  [InlineData("castkilnhead", "pitflask", 4150)]
  [InlineData("castkilneyeframe", "pitflask", 2765)]
  [InlineData("castkilneyedoor", "floorflask", 295)]
  [InlineData("castkilnringsegment", "floorflask", 815)]
  [InlineData("castkilnfloorplate", "longflask", 505)]
  public void Each_kiln_casting_has_its_pattern_filling_and_item_shapes(
    string type,
    string flask,
    int units
  ) {
    Assert.Contains(
      CastingJobSpecs.Casts(),
      c => c.Type == type && c.Size == flask
    );
    string shapes = System.IO.Path.Combine(RepoPaths.Assets("iiex"), "shapes");
    string item = CastingJobSpecs
      .Casts()
      .Single(c => c.Type == type)
      .Code.Replace("iiex:", "");

    Assert.True(
      System.IO.File.Exists(
        System.IO.Path.Combine(
          shapes,
          "casting",
          $"{flask}-filling-{type}.json"
        )
      )
    );
    Assert.True(
      System.IO.File.Exists(
        System.IO.Path.Combine(shapes, "item", $"pattern-{type}.json")
      )
    );
    Assert.True(
      System.IO.File.Exists(
        System.IO.Path.Combine(shapes, "item", $"{item}.json")
      )
    );
    Assert.Equal(units, Units(item));
  }

  // Fails when a mold's pour yield or fill box moves off the drawing's flask extents.
  [Theory]
  [InlineData("castkilncone", 1, "5,-2,-13,27,14,9")]
  [InlineData("castkilnhead", 1, "8,-2,-8,24,14,8")]
  [InlineData("castkilneyeframe", 1, "8,-2.9375,-8,24,14,8")]
  [InlineData("castkilneyedoor", 1, "10.5,12.0625,-8.75,21.94,14,8")]
  [InlineData("castkilnringsegment", 1, "3,11,-13,29,14,7")]
  [InlineData(
    "castkilnfloorplate",
    4,
    "8.05,-2.8,-8.9,23.95,-2,7;8.05,-2.8,-25.8,23.95,-2,-9.9;8.05,-2.8,-42.7,23.95,-2,-26.8;8.05,-2.8,-59.6,23.95,-2,-43.7"
  )]
  public void Each_kiln_mold_pours_its_pieces_into_its_drawn_cavity(
    string type,
    int pieces,
    string boxes
  ) {
    JToken station = CastingJobSpecs.Mold(type)["stations"]!.Single();

    Assert.Equal(pieces, (int)station["pieces"]!);
    Assert.Equal(
      boxes,
      string.Join(
        ";",
        FillingShapes
          .For((string)station["shape"]!, out _)!
          .Pieces.Select(p =>
            string.Join(
              ",",
              new[]
              {
                p[0].X1,
                p[0].Y1,
                p[0].Z1,
                p[0].X2,
                p[0].Y2,
                p[0].Z2,
              }.Select(v =>
                Math.Round((double)v, 4)
                  .ToString(System.Globalization.CultureInfo.InvariantCulture)
              )
            )
          )
      )
    );
  }

  // Fails when the core is given a drops list: it then no longer drops itself, with the brick it is built of.
  [Theory]
  [InlineData("fire")]
  [InlineData("black")]
  [InlineData("brown")]
  [InlineData("cream")]
  [InlineData("gray")]
  [InlineData("orange")]
  [InlineData("red")]
  [InlineData("tan")]
  public void The_core_drops_itself_with_its_brick(string brick) {
    JToken core = DefinitionGoldens
      .Collect("iiex", Iiex)
      .OfType<ExpandedLib.Definitions.ExBlockDef>()
      .Single(d =>
        d.Location.Path == $"blocktypes/furnace/kilncore-{brick}.json"
      )
      .ToJson();

    Assert.Null(core["drops"]);
    Assert.Equal(
      brick,
      (string)
        core["variantgroups"]!.Single(g => (string)g["code"]! == "brick")[
          "states"
        ]![0]!
    );
  }

  private static int Units(string item) =>
    (int)(
      DefinitionGoldens
        .Collect("iiex", Iiex)
        .OfType<ExpandedLib.Definitions.ExItemDef>()
        .Single(d => d.Code == item)
        .ToJson()["attributes"]!["materialUnits"]!
    );
}
