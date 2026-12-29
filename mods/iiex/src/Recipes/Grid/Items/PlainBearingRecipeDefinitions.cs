using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Items.MachineParts;

namespace IronIndustryExpanded.Recipes.Grid.Items;

/// <summary>The bench assembly of the plain bearing: the block casting, the brass bush and one bolt under the bearing's diagram.</summary>
public class PlainBearingRecipeDefinitions : IExRecipeDefProvider {
  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      ExRecipeDef
        .Create(domain, "grid", "plainbearing")
        .Grid(r =>
          r.Name("Plain Bearing")
            .Pattern("CB,T_")
            .Size(2, 2)
            .Diagram($"{domain}:diagram-bearing-plain")
            .Ingredient(
              "C",
              i => i.Item($"{domain}:castbearingblock").Quantity(1)
            )
            .Ingredient(
              "B",
              i =>
                i.Item(
                    $"{domain}:{PlainBearingItemDefinitions.BushCode}-{PlainBearingItemDefinitions.Metal}"
                  )
                  .Quantity(1)
            )
            .Ingredient(
              "T",
              i =>
                i.Item($"{domain}:{FastenerItemDefinitions.BoltCode}")
                  .Quantity(1)
            )
            .OutputItem(
              $"{domain}:{PlainBearingItemDefinitions.BearingCode}-{PlainBearingItemDefinitions.Plain}",
              1
            )
        ),
    ];
}
