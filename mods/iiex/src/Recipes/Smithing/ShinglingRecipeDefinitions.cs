using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Machines.BellyHelve;

namespace IronIndustryExpanded.Recipes.Smithing;

/// <summary>The helve recipes that turn a puddled ball into a bloom and a pile of blooms into an ingot, a rod or a plate, authored via <see cref="ExRecipeDef.Body"/>.</summary>
public class ShinglingRecipeDefinitions : IExRecipeDefProvider {
  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      ExRecipeDef
        .Create(domain, "smithing", "shingle")
        .Body(
          new
          {
            ingredient = new
            {
              type = "item",
              code = $"{domain}:{WroughtBallItemDefinitions.Code}",
            },
            name = "Bloom",
            pattern = SolidPile(Shingling.BloomBox),
            code = Shingling.RecipeCode,
            output = new { type = "item", code = $"{domain}:stock-bloom" },
          }
        ),
      Pile(
        domain,
        "shingleingot",
        "Iron ingot",
        Shingling.BloomPile2Code,
        Shingling.IngotBox,
        Shingling.IngotRecipeCode,
        Shingling.IngotCode
      ),
      Pile(
        domain,
        "shinglerod",
        "Iron rod",
        Shingling.BloomPileRodCode,
        Shingling.RodBox,
        Shingling.RodRecipeCode,
        Shingling.RodCode
      ),
      Pile(
        domain,
        "shingleplate",
        "Iron plate",
        Shingling.BloomPile4Code,
        Shingling.PlateBox,
        Shingling.PlateRecipeCode,
        Shingling.PlateCode
      ),
    ];

  private static ExRecipeDef Pile(
    string domain,
    string name,
    string title,
    string pile,
    Shingling.FormBox box,
    string code,
    string output
  ) =>
    ExRecipeDef
      .Create(domain, "smithing", name)
      .Body(
        new {
          ingredient = new { type = "item", code = pile },
          name = title,
          pattern = SolidPile(box),
          code,
          output = new { type = "item", code = output },
        }
      );

  // One string per z-row, one array per y-layer: the form, filled solid.
  private static string[][] SolidPile(Shingling.FormBox box) =>
    [
      .. Enumerable
        .Range(0, box.Layers)
        .Select(_ =>
          Enumerable
            .Range(0, box.Depth)
            .Select(_ => new string('#', box.Width))
            .ToArray()
        ),
    ];
}
