using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Definitions;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The recipe-cost framework holds one quantity per ingredient code for every recipe a cost entry matches, so a
/// recipe that takes one code at two quantities, or two recipes under one entry that differ, cannot be costed.</summary>
public class IiexCostQuantityTests {
  private sealed record Grid(
    string Name,
    IReadOnlyList<string> Outputs,
    IReadOnlyList<(string Code, int Quantity)> Ingredients
  );

  private static readonly Regex Placeholder = new(@"\{([^}]*)\}");

  private static List<Grid> Grids() {
    var grids = new List<Grid>();
    foreach (
      ExRecipeDef def in DefinitionGoldens
        .Collect("iiex", typeof(IronIndustryExpandedModSystem).Assembly)
        .OfType<ExRecipeDef>()
        .Where(d => d.Location.Path.StartsWith("recipes/grid/"))
    ) {
      JToken json = def.ToJson();
      foreach (JToken recipe in json is JArray arr ? arr : [json]) {
        if (recipe["output"]?["code"]?.ToString() is not { } output)
          continue;
        var ingredients = new List<JToken>();
        foreach (
          JToken ing in (recipe["ingredients"] as JObject)?.PropertyValues()
            ?? []
        )
          ingredients.AddRange(ing is JArray list ? list : [ing]);
        List<(string, int)> slots =
        [
          .. ingredients
            .Where(i => i["code"] != null && (bool?)i["isTool"] != true)
            .Select(i => (i["code"]!.ToString(), (int?)i["quantity"] ?? 1)),
        ];
        grids.Add(
          new Grid(
            $"{def.Location} '{recipe["name"]}'",
            Concrete(output, ingredients),
            slots
          )
        );
      }
    }
    return grids;
  }

  private static List<string> Concrete(string output, List<JToken> ingredients) {
    var codes = new List<string> { output };
    foreach (Match hole in Placeholder.Matches(output)) {
      string name = hole.Groups[1].Value;
      string[] values = ingredients
        .Where(i => (string?)i["name"] == name)
        .SelectMany(i => i["allowedVariants"]?.Select(v => (string)v!) ?? [])
        .Distinct()
        .ToArray()
        is { Length: > 0 } found
        ? found
        : ["x"];
      codes =
      [
        .. codes.SelectMany(c => values.Select(v => c.Replace(hole.Value, v))),
      ];
    }
    return codes;
  }

  /// <summary>Each grid recipe's findings: a code in two slots at different quantities.</summary>
  private static IEnumerable<string> SplitQuantities(IEnumerable<Grid> grids) =>
    grids.SelectMany(g =>
      g.Ingredients.GroupBy(i => i.Code)
        .Select(c =>
          (
            c.Key,
            Quantities: c.Select(i => i.Quantity).Distinct().Order().ToList()
          )
        )
        .Where(c => c.Quantities.Count > 1)
        .Select(c =>
          $"{g.Name} holds {c.Key} in slots of {string.Join(" and ", c.Quantities)}"
        )
    );

  /// <summary>Each cost entry's findings: a code the recipes it matches take at different quantities.</summary>
  private static IEnumerable<string> EntryDisagreements(
    IReadOnlyDictionary<string, RecipeCostEntry> catalogue,
    IReadOnlyList<Grid> grids
  ) {
    foreach (
      var (key, entry) in catalogue.Where(kv =>
        (kv.Value.Type ?? "grid") == "grid"
        && !string.IsNullOrEmpty(kv.Value.Match)
      )
    ) {
      var pattern = new AssetLocation(entry.Match!);
      List<Grid> matched =
      [
        .. grids.Where(g =>
          g.Outputs.Any(o => WildcardUtil.Match(pattern, new AssetLocation(o)))
        ),
      ];
      foreach (
        var code in matched
          .SelectMany(g => g.Ingredients.Select(i => i.Code))
          .Distinct()
          .Order()
      ) {
        var taken = matched
          .Select(g =>
            (
              g.Name,
              Quantities: g.Ingredients.Where(i => i.Code == code)
                .Select(i => i.Quantity)
                .Distinct()
                .Order()
                .ToList()
            )
          )
          .Where(m => m.Quantities.Count > 0)
          .ToList();
        if (taken.SelectMany(t => t.Quantities).Distinct().Count() > 1)
          yield return $"cost entry '{key}' ({entry.Match}) matches recipes that take {code} at different quantities: "
            + string.Join(
              "; ",
              taken.Select(t => $"{t.Name} {string.Join("/", t.Quantities)}")
            );
      }
    }
  }

  [Fact]
  public void No_grid_recipe_holds_one_ingredient_code_in_two_slots_at_different_quantities() {
    List<Grid> grids = Grids();
    Assert.True(grids.Count > 0, "no grid recipe is read");
    List<string> found = [.. SplitQuantities(grids)];
    Assert.True(
      found.Count == 0,
      $"{found.Count} recipe(s) split a code:\n  " + string.Join("\n  ", found)
    );
  }

  [Fact]
  public void Every_cost_entry_matches_recipes_that_agree_on_each_ingredient_quantity() {
    List<Grid> grids = Grids();
    var catalogue = IiexRecipeConfig.DefaultCatalogue();
    Assert.Contains(
      grids,
      g =>
        catalogue.Values.Any(e =>
          g.Outputs.Any(o =>
            WildcardUtil.Match(
              new AssetLocation(e.Match!),
              new AssetLocation(o)
            )
          )
        )
    );
    List<string> found = [.. EntryDisagreements(catalogue, grids)];
    Assert.True(
      found.Count == 0,
      $"{found.Count} cost entr(ies) disagree:\n  " + string.Join("\n  ", found)
    );
  }
}
