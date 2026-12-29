using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items.Tools;
using static IronIndustryExpanded.Recipes.RecipeIngredients;

namespace IronIndustryExpanded.Recipes.Grid.Items;

/// <summary>The bench recipes that assemble the ratchet brace from its smithed parts, one per bit metal.</summary>
public class HandDrillAssemblyRecipeDefinitions : IExRecipeDefProvider {
  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [Assembly(domain, "iron", "Iron"), Assembly(domain, "steel", "Steel")];

  // The drill's axis down the middle column, the lever beside it, nails and strips for the pawl's pin.
  private static ExRecipeDef Assembly(
    string domain,
    string metal,
    string label
  ) =>
    ExRecipeDef
      .Create(domain, "grid", HandDrillItemDefinitions.HandDrillCode + metal)
      .Grid(r =>
        r.Name($"Ratchet Brace ({label})")
          .Pattern("_F_,LSN,_B_")
          .Size(3, 3)
          .Ingredient("F", Part(domain, HandDrillItemDefinitions.FeedScrewCode))
          .Ingredient("L", Part(domain, HandDrillItemDefinitions.LeverCode))
          .Ingredient("S", Part(domain, HandDrillItemDefinitions.SpindleCode))
          .Ingredient("N", IronNails(1))
          .Ingredient(
            "B",
            Part(domain, $"{HandDrillItemDefinitions.BitCode}-{metal}")
          )
          .OutputItem(
            $"{domain}:{HandDrillItemDefinitions.HandDrillCode}-{metal}",
            1
          )
      );

  private static System.Func<IngredientBuilder, IngredientBuilder> Part(
    string domain,
    string code
  ) => i => i.Item($"{domain}:{code}").Quantity(1);
}
