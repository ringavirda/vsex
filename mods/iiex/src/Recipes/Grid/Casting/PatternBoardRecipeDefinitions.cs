using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Structures.Casting.Patterns;

namespace IronIndustryExpanded.Recipes.Grid.Casting;

/// <summary>Grid recipes making pattern boards from planks sealed with resin or beeswax.</summary>
public class PatternBoardRecipeDefinitions : IExRecipeDefProvider {
  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [Boards(domain)];

  private static ExRecipeDef Boards(string domain) {
    var def = ExRecipeDef.Create(domain, "grid", "patternboard");
    foreach (string seal in new[] { "resin", "beeswax" })
      def = def.Grid(r =>
        r.Name($"Pattern Board ({seal})")
          .Pattern("PS")
          .Size(2, 1)
          .Ingredient("P", i => i.Item("game:plank-*").Quantity(4))
          .Ingredient("S", i => i.Item($"game:{seal}").Quantity(1))
          .OutputItem($"{domain}:{PatternBoardItemDefinitions.Code}", 4)
      );
    return def;
  }
}
