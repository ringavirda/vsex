using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Structures.BeddingFloor;
using static ExpandedLib.Definitions.ExIngredients;

namespace IronIndustryExpanded.Recipes.Grid.BeddingFloor;

/// <summary>Strikes nuggets from a seam lump with a hammer, as vanilla does from a graded ore chunk. The
/// recipe is a template; <c>ItemNugget</c> sets the count from the lump's <c>metalUnits</c>.</summary>
public class BulkOreRecipeDefinitions : IExRecipeDefProvider {
  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      Nuggets(domain, BulkOreItemDefinitions.Ironstone),
      Nuggets(domain, BulkOreItemDefinitions.Hematite),
    ];

  private static ExRecipeDef Nuggets(string domain, string ore) =>
    ExRecipeDef
      .Create(domain, "grid", $"{ore}-nuggets")
      .Grid(r =>
        r.Name($"{ore} Nuggets")
          .Pattern("H,L")
          .Size(1, 2)
          .Ingredient("H", Hammer)
          .Ingredient(
            "L",
            i => i.Item($"{domain}:{BulkOreItemDefinitions.LumpCode(ore)}")
          )
          .OutputItem(BulkOreItemDefinitions.NuggetOf(ore), 1)
      );
}
