using System.Collections.Generic;
using ExpandedLib.Definitions;

namespace IronIndustryExpanded.Recipes.Smithing;

/// <summary>Smithing (anvil) recipe for the pig-breaking chain: a brittle <c>iiex:pig</c> hammered to a 10-voxel <c>iiex:metalchunk-pigiron</c>.</summary>
public class PigRecipeDefinitions : IExRecipeDefProvider {
  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      ExRecipeDef
        .Create(domain, "smithing", "pig")
        .Body(
          new
          {
            ingredient = new { type = "item", code = "iiex:pig" },
            name = "Broken pig iron",
            // A 10-voxel target, two rows of five.
            pattern = new[] { new[] { "#####", "#####" } },
            code = "iwexpigbreak",
            output = new { type = "item", code = "iiex:metalchunk-pigiron" },
          }
        ),
    ];
}
