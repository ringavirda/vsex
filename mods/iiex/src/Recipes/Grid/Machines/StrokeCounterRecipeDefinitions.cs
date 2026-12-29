using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Structures.Machines.StrokeCounter;

namespace IronIndustryExpanded.Recipes.Grid.Machines;

/// <summary>The stroke counter's workbench assembly: its case, the brass plate and the movement under the counter's diagram.</summary>
public class StrokeCounterRecipeDefinitions : IExRecipeDefProvider {
  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      ExRecipeDef
        .Create(domain, "grid", StrokeCounterItemDefinitions.Code)
        .Grid(r =>
          r.Name("Stroke Counter (from diagram)")
            .Pattern("CPM")
            .Size(3, 1)
            .Diagram($"{domain}:diagram-{StrokeCounterItemDefinitions.Code}")
            .Ingredient(
              "C",
              i => i.Item($"{domain}:castcountercase").Quantity(1)
            )
            .Ingredient("P", i => i.Item("game:metalplate-brass").Quantity(1))
            .Ingredient(
              "M",
              i => i.Item($"{domain}:countermovement").Quantity(1)
            )
            .OutputItem($"{domain}:{StrokeCounterItemDefinitions.Code}", 1)
        ),
    ];
}
