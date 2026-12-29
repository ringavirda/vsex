using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Networks.Energy.Belts;

namespace IronIndustryExpanded.Recipes.Grid.Networks;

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
