using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items.Castings;

namespace IronIndustryExpanded.Recipes.Smithing;

/// <summary>Smithing (anvil) recipe for the forged canal plate, <c>iiex:canalplateforged</c>, beside the cast plate's casting. The plan is
/// one layer of 24 voxels, which an iron ingot's 42 carries.</summary>
public class CanalPlateRecipeDefinitions : IExRecipeDefProvider {
  /// <summary>One layer of the plate's outline from its shape: a 6 by 3 head, a 4 wide neck and a 2 wide tongue, head toward row 0.</summary>
  public static readonly string[][] Plan =
  [
    ["######", "######", "######", "_####_", "__##__"],
  ];

  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      ExRecipeDef
        .Create(
          domain,
          "smithing",
          CastPartItemDefinitions.ForgedCanalPlateCode
        )
        .Body(
          new
          {
            ingredient = new { type = "item", code = "game:ingot-iron" },
            name = CastPartItemDefinitions.ForgedCanalPlateCode,
            pattern = Plan,
            code = CastPartItemDefinitions.ForgedCanalPlateCode,
            output = new
            {
              type = "item",
              code = $"{domain}:{CastPartItemDefinitions.ForgedCanalPlateCode}",
            },
          }
        ),
    ];
}
