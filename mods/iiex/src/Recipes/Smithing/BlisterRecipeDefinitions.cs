using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items.Materials;

namespace IronIndustryExpanded.Recipes.Smithing;

/// <summary>The smithing recipe a cold blister-steel ingot is crushed down to, authored via <see cref="ExRecipeDef.Body"/>.</summary>
public class BlisterRecipeDefinitions : IExRecipeDefProvider {
  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      ExRecipeDef
        .Create(domain, "smithing", "blister")
        .Body(
          new
          {
            ingredient = new
            {
              type = "item",
              code = BlisterBreaking.IngotCode,
            },
            // Read by the anvil only; the name is not one of the two vanilla helve-workability grants.
            name = BlisterBreaking.RecipeName,
            // A 10-voxel target, two rows of five, landing at x 5..9, z 7..8 after the pattern's transpose.
            pattern = new[] { new[] { "#####", "#####" } },
            code = BlisterBreaking.RecipeCode,
            output = new
            {
              type = "item",
              code = BlisterBreaking.BitCode,
              quantity = BlisterBreaking.ChunkUnits / BlisterBreaking.BitUnits,
            },
          }
        ),
    ];
}
