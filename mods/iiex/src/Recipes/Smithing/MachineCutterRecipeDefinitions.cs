using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items.Tools;

namespace IronIndustryExpanded.Recipes.Smithing;

/// <summary>Smithing (anvil) recipes for the machine cutter, each forged from one ingot. The plan is the
/// drawing's voxels: an 8-long shank two high and the bent head, its nose one layer lower; 21 voxels. It is forged
/// from steel only, vanilla's or crucible steel.</summary>
public class MachineCutterRecipeDefinitions : IExRecipeDefProvider {
  /// <summary>Two layers of 2 x 10: the shank along the lower row, the head bending off its end.</summary>
  public static readonly string[][] Pattern =
  [
    ["_______###", "########__"],
    ["_______##_", "########__"],
  ];

  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      Cutter(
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
      Cutter(
        domain,
        new { type = "item", code = $"{domain}:ingot-cruciblesteel" },
        "cruciblesteel"
      ),
    ];

  /// <summary>One steel cutter forged from one ingot; <paramref name="suffix"/> names the recipe file beside the
  /// cutter's own.</summary>
  private static ExRecipeDef Cutter(
    string domain,
    object ingredient,
    string suffix
  ) =>
    ExRecipeDef
      .Create(domain, "smithing", MachineCutterItemDefinitions.Code + suffix)
      .Body(
        new {
          ingredient,
          name = "Machine cutter",
          pattern = Pattern,
          code = $"{MachineCutterItemDefinitions.Code}-steel{(suffix == "cruciblesteel" ? "-cruciblesteel" : "")}",
          output = new {
            type = "item",
            code = $"{domain}:{MachineCutterItemDefinitions.Code}-steel",
          },
        }
      );
}
