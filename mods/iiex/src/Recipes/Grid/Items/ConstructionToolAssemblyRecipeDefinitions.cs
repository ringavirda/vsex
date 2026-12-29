using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items.Tools;

namespace IronIndustryExpanded.Recipes.Grid.Items;

/// <summary>The bench recipes that fit a handle to the trowel's blade.</summary>
public class ConstructionToolAssemblyRecipeDefinitions : IExRecipeDefProvider {
  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      ExRecipeDef
        .Create(
          domain,
          "grid",
          ConstructionToolItemDefinitions.TrowelCode + "iron"
        )
        .Grid(r =>
          r.Name("Trowel (Iron)")
            .Pattern("BH")
            .Size(2, 1)
            .Ingredient(
              "B",
              i =>
                i.Item($"{domain}:{ConstructionToolItemDefinitions.BladeCode}")
                  .Quantity(1)
            )
            .Ingredient("H", i => i.Item("game:stick").Quantity(1))
            .OutputItem(
              $"{domain}:{ConstructionToolItemDefinitions.TrowelCode}-iron",
              1
            )
        ),
    ];
}
