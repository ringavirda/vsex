using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items;

namespace IronIndustryExpanded.Recipes.Grid;

/// <summary>The grid recipes that pair two turned rolls into a roll set at the workbench: a top and a bottom of
/// one set, or two wide rolls.</summary>
public class RollSetRecipeDefinitions : IExRecipeDefProvider {
  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      ExRecipeDef
        .Create(domain, "grid", "rollsets")
        .Grid(r => Pair(r, domain, "Flat", "flat-top", "flat-bottom", "flat"))
        .Grid(r =>
          Pair(r, domain, "Grooved", "grooved-top", "grooved-bottom", "grooved")
        )
        .Grid(r =>
          Pair(r, domain, "Wide Flat", "flatwide", "flatwide", "flatwide")
        ),
    ];

  private static GridRecipeBuilder Pair(
    GridRecipeBuilder r,
    string domain,
    string name,
    string top,
    string bottom,
    string set
  ) =>
    r.Name($"Roll Set, {name}")
      .Pattern("TB")
      .Size(2, 1)
      .Ingredient("T", i => i.Item($"{domain}:roll-{top}").Quantity(1))
      .Ingredient("B", i => i.Item($"{domain}:roll-{bottom}").Quantity(1))
      .OutputItem($"{domain}:rollset-{set}", 1);
}
