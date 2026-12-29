using System.Collections.Generic;
using ExpandedLib.Definitions;
using static ExpandedLib.Definitions.ExIngredients;
using static IronIndustryExpanded.Recipes.RecipeIngredients;

namespace IronIndustryExpanded.Recipes.Grid.Furnaces;

/// <summary>Code-first grid recipes for the cupola hat.</summary>
public class HoopedBrickRecipeDefinitions : IExRecipeDefProvider {
  /// <summary>Iron plates a cupola hat takes: its 884 vx2 of sheet over a plate's 9 x 9 face, rounded up.</summary>
  public const int HatPlates = 11;

  /// <summary>Iron rods, the strap of its four legs, a cupola hat takes.</summary>
  public const int HatRods = 8;

  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [Hat(domain)];

  /// <summary>The iron nails and strips a cupola hat takes for its four legs when made from the cone.</summary>
  public const int HatConeStrips = 4;

  /// <summary>The cupola hat: sheet iron over four strap legs, cut from its diagram; or a cone raised on the cast
  /// anvil's horn under the same four legs, in strips.</summary>
  private static ExRecipeDef Hat(string domain) =>
    ExRecipeDef
      .Create(domain, "grid", "cupolahat")
      .Grid(r =>
        r.Name("Cupola Hat")
          .Pattern("P,S")
          .Size(1, 2)
          .Diagram("iiex:diagram-furnace-cupola")
          .Ingredient("P", IronPlate(HatPlates))
          .Ingredient("S", IronRod(HatRods))
          .OutputItem($"{domain}:cupolahat", 1)
      )
      .Grid(r =>
        r.Name("Cupola Hat (from the Cone)")
          .Pattern("C,S")
          .Size(1, 2)
          .Diagram("iiex:diagram-furnace-cupola")
          .Ingredient("C", i => i.Item($"{domain}:cupolahat-cone"))
          .Ingredient("S", IronNails(HatConeStrips))
          .OutputItem($"{domain}:cupolahat", 1)
      );
}
