using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items.Forgings;

namespace IronIndustryExpanded.Recipes.Smithing;

/// <summary>The smithing (anvil) recipe for the forged link chain, one iron ingot worked into two flat links and the
/// upright links through them. The pattern is the drawn chain's plan, transposed on landing (rows to x, characters
/// to z).</summary>
public class ChainRecipeDefinitions : IExRecipeDefProvider {
  /// <summary>Two flat links in the lower layer, the upright links as a bar two voxels tall between them in the upper
  /// layer, every upper voxel resting on the lower; 3 x 16, 36 voxels.</summary>
  public static readonly string[][] ChainPattern =
  [
    ["####____####____", "#__######__#####", "####____####____"],
    ["________________", "____####____####", "________________"],
  ];

  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      ExRecipeDef
        .Create(domain, "smithing", ChainItemDefinitions.ChainCode)
        .Body(
          new
          {
            ingredient = new { type = "item", code = "game:ingot-iron" },
            name = "Chain",
            pattern = ChainPattern,
            code = ChainItemDefinitions.ChainCode,
            output = new
            {
              type = "item",
              code = $"{domain}:{ChainItemDefinitions.ChainCode}",
            },
          }
        ),
    ];
}
