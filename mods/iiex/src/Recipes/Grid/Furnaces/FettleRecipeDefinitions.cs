using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Structures.Furnaces.Puddling;

namespace IronIndustryExpanded.Recipes.Grid.Furnaces;

/// <summary>Prepares puddling fettle, four at a time: <see cref="CrushedIronPerBatch"/> crushed iron
/// or one tap cinder or mill scale in, <see cref="FettlePerBatch"/> fettle out, a heat's worth.</summary>
public class FettleRecipeDefinitions : IExRecipeDefProvider {
  /// <summary>Fettle one batch makes: a heat's, one for each pig place.</summary>
  public const int FettlePerBatch = 4;

  /// <summary>Crushed iron one batch takes.</summary>
  public const int CrushedIronPerBatch = 6;

  /// <summary>Tap cinder or mill scale one batch takes.</summary>
  public const int OxidePerBatch = 1;

  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      Batch(
        domain,
        "puddlingfettle",
        FettleItemDefinitions.CrushedOre,
        CrushedIronPerBatch
      ),
      Batch(
        domain,
        "puddlingfettle-tapcinder",
        $"{domain}:{FettleItemDefinitions.TapCinderCode}",
        OxidePerBatch
      ),
      Batch(
        domain,
        "puddlingfettle-millscale",
        $"{domain}:{FettleItemDefinitions.MillScaleCode}",
        OxidePerBatch
      ),
    ];

  private static ExRecipeDef Batch(
    string domain,
    string name,
    string stock,
    int quantity
  ) =>
    ExRecipeDef
      .Create(domain, "grid", name)
      .Grid(r =>
        r.Name("Puddling Fettle")
          .Pattern("F")
          .Size(1, 1)
          .Ingredient("F", i => i.Item(stock).Quantity(quantity))
          .OutputItem($"{domain}:{FettleItemDefinitions.Code}", FettlePerBatch)
      );
}
