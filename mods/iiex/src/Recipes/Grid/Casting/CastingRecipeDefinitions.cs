using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Structures.Casting;
using static ExpandedLib.Definitions.ExIngredients;
using static IronIndustryExpanded.Recipes.RecipeIngredients;

namespace IronIndustryExpanded.Recipes.Grid.Casting;

/// <summary>
/// Code-first grid recipes for iiex's sand-casting stations, sharing the molten canal's
/// <see cref="RecipeIngredients.BrickItems"/> / <see cref="RecipeIngredients.FireBrickItems"/> captures.
/// </summary>
public class CastingRecipeDefinitions : IExRecipeDefProvider {
  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [SandCastingSmallFlask(domain), GreenSand(domain)];

  /// <summary>Mixes green sand from eight sand around one blue clay.</summary>
  private static ExRecipeDef GreenSand(string domain) =>
    ExRecipeDef
      .Create(domain, "grid", "greensand")
      .Grid(r =>
        r.Name("Green Sand")
          .Pattern("SSS,SCS,SSS")
          .Size(3, 3)
          .Ingredient("S", i => i.Block("game:sand-*").Quantity(1))
          .Ingredient("C", i => i.Item("game:clay-blue").Quantity(1))
          .OutputItem($"{domain}:{GreenSandItemDefinitions.Code}", 8)
      );

  /// <summary>The 1x1 small flask: four planks, a nails and strips, a sand and a fire clay for the spout tray.</summary>
  private static ExRecipeDef SandCastingSmallFlask(string domain) =>
    ExRecipeDef
      .Create(domain, "grid", "sandcastingsmallflask")
      .Grid(r =>
        SmallFlask(r.Name("Small Flask"), SmallFlaskPattern, 1)
          .Ingredient("P", i => i.Item("game:plank-*").Quantity(1))
          .Ingredient("N", IronNails(1))
          .Ingredient("S", i => i.Block("game:sand-*").Quantity(1))
          .OutputBlock("iiex:casting-smallflask-n", 1)
      );

  private const string SmallFlaskPattern = "_PP__,_PNP_,_SD__,_____,_____";

  private static GridRecipeBuilder SmallFlask(
    GridRecipeBuilder r,
    string pattern,
    int clay
  ) =>
    r.Pattern(Laid(pattern, 'F'))
      .Size(5, 5)
      .Diagram("iiex:diagram-molten-smallflask")
      .Ingredient("F", FireClay(clay));
}
