using System.Collections.Generic;
using ExpandedLib.Definitions;

namespace IronIndustryExpanded.Recipes.Smithing;

/// <summary>Smithing (anvil) recipe for iiex's large gear, authored via <see cref="ExRecipeDef.Add"/> / <see cref="ExRecipeDef.Body"/>.</summary>
public class GearRecipeDefinitions : IExRecipeDefProvider {
  private static object IngotMetal =>
    new {
      type = "item",
      code = "game:ingot-*",
      name = "metal",
      allowedVariants = new[] { "iron" },
    };

  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      ExRecipeDef
        .Create(domain, "smithing", "largegear")
        .Body(
          new
          {
            ingredient = IngotMetal,
            name = "largegear",
            pattern = new[]
            {
              new[]
              {
                "__######__",
                "_########_",
                "###____###",
                "##_#__#_##",
                "##__##__##",
                "##__##__##",
                "##_#__#_##",
                "###____###",
                "_########_",
                "__######__",
              },
            },
            code = "largegear-{metal}",
            output = new
            {
              type = "item",
              code = "iiex:largegear-{metal}",
              stacksize = 1,
            },
          }
        ),
    ];
}
