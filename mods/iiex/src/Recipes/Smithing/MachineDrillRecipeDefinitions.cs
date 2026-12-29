using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items.Tools;

namespace IronIndustryExpanded.Recipes.Smithing;

/// <summary>Smithing (anvil) recipes for the machine drill, each forged from one ingot. The plan is the drawing's
/// voxels: a 6-long shank, one voxel of tip and one flute pair, one voxel each side of the rod behind the tip; 9
/// voxels. It is forged from steel only, vanilla's or crucible steel.</summary>
public class MachineDrillRecipeDefinitions : IExRecipeDefProvider {
  /// <summary>One layer of 3 x 7: the rod along the middle row, the tip at the left.</summary>
  public static readonly string[][] Pattern =
  [
    ["_#_____", "#######", "_#_____"],
  ];

  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      Drill(
        domain,
        new
        {
          type = "item",
          code = "game:ingot-*",
          name = "metal",
          allowedVariants = new[] { "steel" },
        },
        "steel"
      ),
      Drill(
        domain,
        new { type = "item", code = $"{domain}:ingot-cruciblesteel" },
        "cruciblesteel"
      ),
    ];

  /// <summary>One steel bit forged from one ingot; <paramref name="suffix"/> names the recipe file beside the
  /// bit's own.</summary>
  private static ExRecipeDef Drill(
    string domain,
    object ingredient,
    string suffix
  ) =>
    ExRecipeDef
      .Create(domain, "smithing", MachineDrillItemDefinitions.Code + suffix)
      .Body(
        new {
          ingredient,
          name = "Machine drill",
          pattern = Pattern,
          code = $"{MachineDrillItemDefinitions.Code}-steel{(suffix == "cruciblesteel" ? "-cruciblesteel" : "")}",
          output = new {
            type = "item",
            code = $"{domain}:{MachineDrillItemDefinitions.Code}-steel",
          },
        }
      );
}
