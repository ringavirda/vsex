using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Items.MachineParts;
using static IronIndustryExpanded.Recipes.RecipeIngredients;

namespace IronIndustryExpanded.Recipes.Grid.Networks;

/// <summary>The bench assembly of the disengaging coupling: two box castings, two plain bearings, two rods and a bolt bundle under the coupling's diagram.</summary>
public class DisengagingCouplingRecipeDefinitions : IExRecipeDefProvider {
  /// <summary>Box castings, bearings and rods a coupling takes.</summary>
  public const int Parts = 2;

  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      ExRecipeDef
        .Create(domain, "grid", "disengagingcoupling")
        .Grid(r =>
          r.Name("Disengaging Coupling")
            .Pattern("CB,TR")
            .Size(2, 2)
            .Diagram($"{domain}:diagram-mpenergy-disengagingcoupling")
            .Ingredient(
              "C",
              i => i.Item($"{domain}:castcouplingbox").Quantity(Parts)
            )
            .Ingredient(
              "B",
              i =>
                i.Item(
                    $"{domain}:{PlainBearingItemDefinitions.BearingCode}-{PlainBearingItemDefinitions.Plain}"
                  )
                  .Quantity(Parts)
            )
            .Ingredient(
              "T",
              i =>
                i.Item($"{domain}:{FastenerItemDefinitions.BoltCode}")
                  .Quantity(BoltBundles.Of(4))
            )
            .Ingredient("R", IronRod(Parts))
            .OutputBlock($"{domain}:mpenergy-disengagingcoupling-n-drawn", 1)
        ),
    ];
}
