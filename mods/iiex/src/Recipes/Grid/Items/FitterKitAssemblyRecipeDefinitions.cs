using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items.Tools;

namespace IronIndustryExpanded.Recipes.Grid.Items;

/// <summary>The bench recipes that fit a stick handle to the file's and the scraper's forged bit.</summary>
public class FitterKitAssemblyRecipeDefinitions : IExRecipeDefProvider {
  public static IEnumerable<ExRecipeDef> Definitions(string domain) {
    List<ExRecipeDef> defs = [];
    foreach (string metal in FitterKitItemDefinitions.CuttingTiers.Keys) {
      defs.Add(
        Fit(
          domain,
          FitterKitItemDefinitions.FileCode,
          FitterKitItemDefinitions.FileBitCode,
          "File",
          metal
        )
      );
      defs.Add(
        Fit(
          domain,
          FitterKitItemDefinitions.ScraperCode,
          FitterKitItemDefinitions.ScraperBitCode,
          "Scraper",
          metal
        )
      );
    }
    return defs;
  }

  private static ExRecipeDef Fit(
    string domain,
    string code,
    string bitCode,
    string name,
    string metal
  ) =>
    ExRecipeDef
      .Create(domain, "grid", code + metal)
      .Grid(r =>
        r.Name($"{name} ({char.ToUpperInvariant(metal[0])}{metal[1..]})")
          .Pattern("BH")
          .Size(2, 1)
          .Ingredient(
            "B",
            i => i.Item($"{domain}:{bitCode}-{metal}").Quantity(1)
          )
          .Ingredient("H", i => i.Item("game:stick").Quantity(1))
          .OutputItem($"{domain}:{code}-{metal}", 1)
      );
}
