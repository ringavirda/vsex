using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items;

namespace IronIndustryExpanded.Recipes.Grid;

/// <summary>The belt, cut from two leathers with a knife at the workbench.</summary>
public class BeltRecipeDefinitions : IExRecipeDefProvider {
  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      ExRecipeDef
        .Create(domain, "grid", "belt")
        .Grid(r =>
          r.Name("Belt")
            .Pattern("KL")
            .Size(2, 1)
            .Ingredient("K", i => i.Item("game:knife-*").Tool())
            .Ingredient(
              "L",
              i => i.Item("game:leather-normal-plain").Quantity(2)
            )
            .OutputItem($"{domain}:{BeltItemDefinitions.Code}", 1)
        ),
    ];
}
