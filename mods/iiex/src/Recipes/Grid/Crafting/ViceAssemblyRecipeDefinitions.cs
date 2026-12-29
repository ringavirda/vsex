using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using static IronIndustryExpanded.Recipes.RecipeIngredients;

namespace IronIndustryExpanded.Recipes.Grid.Crafting;

/// <summary>The hand-grid recipe that assembles the vice from its smithed parts.</summary>
public class ViceAssemblyRecipeDefinitions : IExRecipeDefProvider {
  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      ExRecipeDef
        .Create(domain, "grid", ViceItemDefinitions.LegViceCode)
        // Both legs, the two jaws, the screw and the spring, with the iron rod for the tommy bar, nails and
        // strips for the straps and a bolt.
        .Grid(r =>
          r.Name("Leg Vice")
            .Pattern("FJH,VSJ,RNB")
            .Size(3, 3)
            .Ingredient("F", Part(domain, ViceItemDefinitions.FixedLegCode))
            .Ingredient("H", Part(domain, ViceItemDefinitions.HingedLegCode))
            .Ingredient("J", Part(domain, ViceItemDefinitions.JawCode))
            .Ingredient("V", Part(domain, ViceItemDefinitions.ScrewCode))
            .Ingredient("S", Part(domain, ViceItemDefinitions.SpringCode))
            .Ingredient("R", IronRod(1))
            .Ingredient("N", IronNails(1))
            .Ingredient(
              "B",
              i =>
                i.Item($"{domain}:{FastenerItemDefinitions.BoltCode}")
                  .Quantity(1)
            )
            .OutputItem($"{domain}:{ViceItemDefinitions.LegViceCode}", 1)
        ),
    ];

  private static System.Func<IngredientBuilder, IngredientBuilder> Part(
    string domain,
    string code
  ) => i => i.Item($"{domain}:{code}").Quantity(1);
}
