using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items.Tools;

namespace IronIndustryExpanded.Recipes.Smithing;

/// <summary>Smithing (anvil) recipes for the trowel's blade, forged from one iron
/// ingot. The pattern is the blade's plan: its voxels on the anvil, transposed on landing (rows to x, characters
/// to z).</summary>
public class ConstructionToolRecipeDefinitions : IExRecipeDefProvider {
  /// <summary>The tang, the heel and the blade tapering to the point; 5 x 8.</summary>
  public static readonly string[] BladePattern =
  [
    "###_____",
    "########",
    "#######_",
    "########",
    "###_____",
  ];

  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      Head(
        domain,
        ConstructionToolItemDefinitions.BladeCode,
        "Trowel blade",
        BladePattern
      ),
    ];

  private static ExRecipeDef Head(
    string domain,
    string code,
    string name,
    string[] rows
  ) =>
    ExRecipeDef
      .Create(domain, "smithing", code)
      .Body(
        new {
          ingredient = new { type = "item", code = "game:ingot-iron" },
          name,
          pattern = new[] { rows },
          code,
          output = new { type = "item", code = $"{domain}:{code}" },
        }
      );
}
