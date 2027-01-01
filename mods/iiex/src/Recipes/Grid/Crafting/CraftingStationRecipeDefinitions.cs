using System.Collections.Generic;
using ExpandedLib.Definitions;
using static ExpandedLib.Definitions.ExIngredients;
using static IronIndustryExpanded.Recipes.RecipeIngredients;

namespace IronIndustryExpanded.Recipes.Grid.Crafting;

/// <summary>Grid recipes for iiex's crafting stations: the office table, the workbench and the storage rack.</summary>
public class CraftingStationRecipeDefinitions : IExRecipeDefProvider {
  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      ExRecipeDef
        .Create(domain, "grid", "officetable")
        // The legs from four planks and an iron nails and strips; the top and the board or book are paid on the placed frame.
        .Grid(r =>
          r.Name("Office Table")
            .Pattern("P_P,PNP")
            .Size(3, 2)
            .Ingredient("P", i => i.Item("game:plank-*").Quantity(1))
            .Ingredient("N", IronNails(1))
            .OutputBlock("iiex:crafting-officetable-n", 1)
        ),
      ExRecipeDef
        .Create(domain, "grid", "workbench")
        // The frame from four planks and an iron nails and strips; the top and the vice are paid on the placed frame.
        .Grid(r =>
          r.Name("Workbench")
            .Pattern("PNP,P_P")
            .Size(3, 2)
            .Ingredient("P", i => i.Item("game:plank-*").Quantity(1))
            .Ingredient("N", IronNails(1))
            .OutputBlock("iiex:crafting-workbench-n", 1)
        ),
      ExRecipeDef
        .Create(domain, "grid", "storagerack")
        // Planks only, two racks a craft.
        .Grid(r =>
          r.Name("Storage Rack")
            .Pattern("P_P,P_P,P_P")
            .Size(3, 3)
            .Ingredient("P", i => i.Item("game:plank-*").Quantity(1))
            .OutputBlock("iiex:storage-rack-n", 2)
        ),
    ];
}
