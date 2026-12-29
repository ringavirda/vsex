using System.Collections.Generic;
using ExpandedLib.Definitions;

namespace IronIndustryExpanded.Recipes.Clayforming;

/// <summary>Clayforming recipe for the steel crucible, authored via <see cref="ExRecipeDef.Body"/>.</summary>
public class CrucibleRecipeDefinitions : IExRecipeDefProvider {
  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      ExRecipeDef
        .Create(domain, "clayforming", "steelcrucible")
        .Body(
          new
          {
            // allowedVariants narrows the vanilla clay-* ingredient to fireclay.
            ingredient = new
            {
              type = "item",
              code = "game:clay-*",
              name = "type",
              allowedVariants = new[] { "fire" },
            },
            // Layer / row / char is Y / X / Z.
            pattern = new[]
            {
              new[] { "_____", "#####", "#####", "#####", "#####", "#####" },
              new[] { "_____", "#####", "#___#", "#___#", "#___#", "#####" },
              new[] { "_____", "#####", "#___#", "#___#", "#___#", "#####" },
              new[] { "_____", "#####", "#___#", "#___#", "#___#", "#####" },
              new[] { "_____", "#####", "#___#", "#___#", "#___#", "#####" },
              new[] { "_____", "#####", "#___#", "#___#", "#___#", "#####" },
              new[] { "_____", "#####", "#___#", "#___#", "#___#", "#####" },
              new[] { "_____", "_____", "_###_", "_#_#_", "_###_", "_____" },
            },
            // Used for logging and workability matching only; never shown to a player.
            name = "Steel Crucible",
            output = new
            {
              type = "block",
              code = $"{domain}:steelcrucible-raw",
            },
          }
        ),
    ];
}
