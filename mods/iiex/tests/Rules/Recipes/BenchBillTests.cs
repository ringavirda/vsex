using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Machines;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using IronIndustryExpanded.Recipes.Grid.Casting;
using IronIndustryExpanded.Recipes.Grid.Furnaces;
using IronIndustryExpanded.Recipes.Grid.Networks;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The bench bills that build a wall of masonry or planks: they take the bricks, stones, clay and planks, not the
/// finished block, at the block's mass.</summary>
[Collection(SharedIiex.Name)]
public class BenchBillTests(SharedIiex shared) {
  private static JToken Recipe(
    IEnumerable<ExpandedLib.Definitions.ExRecipeDef> defs,
    string name
  ) =>
    defs.SelectMany(d => d.ToJson() is JArray a ? a : [d.ToJson()])
      .Single(r => (string?)r["name"] == name);

  // Each ingredient's code to the items the pattern's cells hold of it, tools left out.
  private static Dictionary<string, int> Bill(JToken recipe) {
    var ingredients = (JObject)recipe["ingredients"]!;
    var bill = new Dictionary<string, int>();
    foreach (
      char key in ((string)recipe["ingredientPattern"]!).Where(char.IsLetter)
    ) {
      JToken ingredient = ingredients[key.ToString()]!;
      if ((bool?)ingredient["isTool"] == true)
        continue;
      string code = (string)ingredient["code"]!;
      bill[code] =
        bill.GetValueOrDefault(code) + ((int?)ingredient["quantity"] ?? 1);
    }
    return bill;
  }

  // Fails when a bench recipe of brick, stone, mortar and clay alone gets a sequence or takes a tool.
  [Fact]
  public void A_bill_of_masonry_alone_is_made_on_the_craft_button() {
    string[] masonry = ["brick", "stone", "mortar", "clay-"];
    string[] worked =
    [
      .. shared
        .World.World.GridRecipes.Where(r =>
          RecipeDiagram.Of(r) != null
          && r.ResolvedIngredients.Where(i => i is { IsTool: false })
            .All(i =>
              masonry.Any(m =>
                i!.Code!.Path.Contains(m, StringComparison.Ordinal)
              )
            )
          && (
            r.ResolvedIngredients.Any(i => i is { IsTool: true })
            || CraftSequenceRegistry.Shared.Sequence(
              BlockEntityWorkbench.Machine,
              r.Name.ToString()
            ) != null
          )
        )
        .Select(r => r.Name.ToString())
        .Distinct()
        .Order(),
    ];

    Assert.True(worked.Length == 0, string.Join("; ", worked));
  }

  // Fails when the coke oven door's grid drops an input or changes a count: 4 refractory bricks, 3 plates for the leaf, frame and
  // post, 2 rods for the lever and the eye with its hook, 8 nails for the post's six bolts and the hook's two, 2 chains.
  [Fact]
  public void Coke_oven_door_pays_the_composed_drawings_parts() {
    JToken recipe = Recipe(
      FurnaceRecipeDefinitions.Definitions("iiex"),
      "Coke Oven Door"
    );

    Dictionary<string, int> bill = Bill(recipe);

    Assert.Equal(
      new Dictionary<string, int> {
        ["game:refractorybrick-fired-tier3"] = 4,
        ["game:metalplate-*"] = 3,
        ["game:rod-*"] = 2,
        ["game:metalnailsandstrips-*"] = 8,
        ["iiex:chain-iron"] = 2,
        ["game:mortar"] = 1,
      },
      bill
    );
  }

  // Fails when the ladle's bench recipe takes a standard short or a bolt short, the support's takes more or fewer than its
  // one standard and a bolt, or either stops keying to its diagram and placing its first stage.
  [Theory]
  [InlineData("Ladle", "ladle", "cast-ladle-standard", 2)]
  [InlineData("Ladle Support", "ladlesupport", "cast-ladlesupport-standard", 1)]
  public void The_ladle_and_its_support_are_paid_in_standards_and_a_bolt(
    string name,
    string code,
    string standard,
    int standards
  ) {
    JToken recipe = Recipe(MoltenRecipeDefinitions.Definitions("iiex"), name);

    Assert.Equal(
      new Dictionary<string, int> {
        [$"iiex:{standard}"] = standards,
        ["iiex:bolt"] = 1,
      },
      Bill(recipe)
    );
    Assert.Equal(
      "iiex:diagram-molten-ladle",
      (string)recipe["attributes"]!["diagram"]!
    );
    Assert.Equal($"iiex:molten-{code}-n", (string)recipe["output"]!["code"]!);
  }

  // Fails when the support's bench recipe or its trestle pattern is keyed to another diagram than the ladle's, or the two
  // bench recipes stop being told apart by the casting at cell S, or the two patterns lay the same planks.
  [Fact]
  public void Ladle_diagram_serves_the_ladle_and_its_support() {
    JToken ladle = Recipe(MoltenRecipeDefinitions.Definitions("iiex"), "Ladle");
    JToken support = Recipe(
      MoltenRecipeDefinitions.Definitions("iiex"),
      "Ladle Support"
    );
    JToken[] patterns =
    [
      .. new[] { "castladlestandard", "castladlesupportstandard" }.Select(t =>
        Recipe(
          PatternRecipeDefinitions.Definitions("iiex"),
          $"Pattern ({t}, from diagram)"
        )
      ),
    ];

    foreach (JToken recipe in new[] { ladle, support }.Concat(patterns))
      Assert.Equal(
        "iiex:diagram-molten-ladle",
        (string)recipe["attributes"]!["diagram"]!
      );
    Assert.Equal(
      (string)ladle["ingredientPattern"]!,
      (string)support["ingredientPattern"]!
    );
    Assert.Equal(
      "iiex:cast-ladle-standard",
      (string)ladle["ingredients"]!["S"]!["code"]!
    );
    Assert.Equal(
      "iiex:cast-ladlesupport-standard",
      (string)support["ingredients"]!["S"]!["code"]!
    );
    Assert.NotEqual(
      (string)patterns[0]["ingredientPattern"]!,
      (string)patterns[1]["ingredientPattern"]!
    );
  }

  // Fails when a member's mortar stops rounding up to whole items or its courses are not laid as two bricks each.
  [Theory]
  [InlineData("Straight", 6, 1)]
  [InlineData("T-Junction", 8, 1)]
  [InlineData("X-Junction", 10, 2)]
  [InlineData("Start", 4, 1)]
  public void Molten_canal_member_takes_its_courses_as_bricks(
    string member,
    int bricks,
    int mortar
  ) {
    JToken recipe = Recipe(
      MoltenRecipeDefinitions.Definitions("iiex"),
      $"Molten Canal ({member}, Fire Brick)"
    );

    Dictionary<string, int> bill = Bill(recipe);

    Assert.Equal(bricks, bill["game:burnedbrick-fire"]);
    Assert.Equal(mortar, bill["game:mortar"]);
  }

  // Fails when a wall kind keeps its block (the stone wall on cobblestone) or its binder or count changes.
  [Theory]
  [InlineData("Coloured Brick", "game:burnedbrick-*", 2, "game:mortar", 1)]
  [InlineData("Fire Brick", "game:burnedbrick-fire", 2, "game:mortar", 1)]
  [InlineData("Slag Brick", "iiex:slagbrick", 4, "game:mortar", 1)]
  [InlineData("Stone", "game:stone-*", 4, "game:clay-*", 1)]
  [InlineData("Planks", "game:plank-*", 8, null, 0)]
  public void Axle_wall_takes_the_items_of_its_wall_block(
    string kind,
    string wall,
    int count,
    string? binder,
    int binderCount
  ) {
    JToken recipe = Recipe(
      EnergyRecipeDefinitions.Definitions("iiex"),
      $"Timber Through-Wall Box ({kind})"
    );

    Dictionary<string, int> bill = Bill(recipe);

    Assert.Equal(count, bill[wall]);
    if (binder != null)
      Assert.Equal(binderCount, bill[binder]);
    else
      Assert.DoesNotContain("game:mortar", bill.Keys);
  }

  // Fails when two recipes under one cost entry differ in an ingredient's quantity (the slag pit flask back at Mortar(12) beside
  // the others' Mortar(6)) or, unless the entry pins one, in their output count: the profile rewrites them to the last read.
  [Fact]
  public void Normal_profile_leaves_every_matched_recipe_as_authored() {
    List<JToken> recipes =
    [
      .. typeof(CastingRecipeDefinitions)
        .Assembly.GetTypes()
        .SelectMany(t => ExDefinitions.RecipeDefinitionsOf(t, "iiex"))
        .SelectMany(d => d.ToJson() is JArray a ? a : [d.ToJson()])
        .Where(r => r["output"]?["code"] != null && r["ingredients"] != null),
    ];
    string[] disagreements =
    [
      .. IiexRecipeConfig
        .DefaultCatalogue()
        .Values.Where(e => e.Type == "grid")
        .SelectMany(entry =>
          Disagreements(
            entry.Match,
            recipes,
            entry.Profiles.Values.Any(p => p.Quantity is > 0)
          )
        ),
    ];

    Assert.NotEmpty(recipes);
    Assert.Empty(disagreements);
  }

  private static IEnumerable<string> Disagreements(
    string match,
    List<JToken> recipes,
    bool outputPinned
  ) {
    var wanted = new AssetLocation(match);
    JToken[] matched =
    [
      .. recipes.Where(r =>
        WildcardUtil.Match(
          wanted,
          new AssetLocation(
            Regex.Replace((string)r["output"]!["code"]!, @"\{[^}]*\}", "*")
          )
        )
      ),
    ];
    var seen = new Dictionary<string, (int Quantity, string Recipe)>();
    foreach (JToken recipe in matched) {
      string name =
        (string?)recipe["name"] ?? (string)recipe["output"]!["code"]!;
      var quantities = new Dictionary<string, int> {
        ["output"] = (int?)recipe["output"]!["quantity"] ?? 1,
      };
      foreach (JProperty cell in ((JObject)recipe["ingredients"]!).Properties())
        if ((bool?)cell.Value["isTool"] != true)
          quantities[
            (string?)cell.Value["code"]
              ?? "#"
                + string.Join(",", cell.Value["tags"]!.Select(t => (string)t!))
          ] = (int?)cell.Value["quantity"] ?? 1;
      foreach ((string code, int quantity) in quantities)
        if (
          !(outputPinned && code == "output")
          && !seen.TryAdd(code, (quantity, name))
          && seen[code].Quantity != quantity
        )
          yield return $"{match}: {code} is {seen[code].Quantity} in {seen[code].Recipe} and {quantity} in {name}";
    }
  }

  private static (int Bricks, int Mortar) Counted(TestWorld world, string name) {
    GridRecipe recipe = world.World.GridRecipes.First(r =>
      r.Name.ToString() == $"iiex:{name} (colored brick)"
    );
    int bricks = 0;
    int mortar = 0;
    foreach (CraftingRecipeIngredient? i in recipe.ResolvedIngredients) {
      if (i?.Code == null || i.IsTool)
        continue;
      if (i.Code.Path.StartsWith("burnedbrick-", StringComparison.Ordinal))
        bricks += i.Quantity;
      else if (i.Code.Path == "mortar")
        mortar += i.Quantity;
    }
    return (bricks, mortar);
  }

  // Fails when a bench or grid recipe makes the floor flask, the pit flask, the long flask or the pig bed again: the output matches.
  [Fact]
  public void No_bench_recipe_makes_a_floor_flask_pit_flask_long_flask_or_the_pig_bed() {
    string[] outputs =
    [
      .. CastingRecipeDefinitions
        .Definitions("iiex")
        .SelectMany(d => d.ToJson() is JArray a ? a : [d.ToJson()])
        .Select(r => (string?)r["output"]?["code"] ?? ""),
    ];

    Assert.DoesNotContain(
      outputs,
      o =>
        o.Contains("casting-floorflask-")
        || o.Contains("casting-longflask-")
        || o.Contains("casting-sandbed-")
    );
  }
}
