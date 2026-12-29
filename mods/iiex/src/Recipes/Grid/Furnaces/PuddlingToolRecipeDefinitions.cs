using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using static ExpandedLib.Definitions.ExIngredients;
using static IronIndustryExpanded.Recipes.RecipeIngredients;

namespace IronIndustryExpanded.Recipes.Grid.Furnaces;

/// <summary>The puddler's two bars: a rod and a plate over the anvil, differing only in where the plate sits.</summary>
public class PuddlingToolRecipeDefinitions : IExRecipeDefProvider {
  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      ExRecipeDef
        .Create(domain, "grid", "puddlingtools")
        .Grid(r =>
          r.Name("Rabbling Bar")
            .Pattern("_H_,_R_,P__")
            .Size(3, 3)
            .Ingredient("R", IronRod(2))
            .Ingredient("P", IronPlate(1))
            .Ingredient("H", Hammer)
            .OutputItem($"{domain}:{PuddlingToolItemDefinitions.RabbleCode}", 1)
        )
        .Grid(r =>
          r.Name("Puddler's Paddle")
            .Pattern("_H_,_R_,__P")
            .Size(3, 3)
            .Ingredient("R", IronRod(2))
            .Ingredient("P", IronPlate(1))
            .Ingredient("H", Hammer)
            .OutputItem($"{domain}:{PuddlingToolItemDefinitions.PaddleCode}", 1)
        ),
    ];
}
