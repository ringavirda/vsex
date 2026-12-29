using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Structures.Crafting.Workbench;

namespace IronIndustryExpanded.Recipes.Smithing;

/// <summary>Smithing (anvil) recipes for the vice's parts, each forged from one iron ingot. Each pattern is the
/// drawn part's plan: its voxels on the anvil, transposed on landing (rows to x, characters to z).</summary>
public class ViceRecipeDefinitions : IExRecipeDefProvider {
  /// <summary>Leg, foot at one end and swell near the other; 4 x 16.</summary>
  public static readonly string[] FixedLegPattern =
  [
    "#___________##__",
    "################",
    "################",
    "#___________##__",
  ];

  /// <summary>Leg with open-slot cheeks at one end and a swell; 4 x 14.</summary>
  public static readonly string[] HingedLegPattern =
  [
    "###_______##__",
    "__############",
    "__############",
    "###_______##__",
  ];

  /// <summary>Two layers of a 2 x 5 block.</summary>
  public static readonly string[][] JawPattern =
  [
    ["#####", "#####"],
    ["#####", "#####"],
  ];

  /// <summary>Shaft and a head two wide, in two layers; 3 x 12. Forged as the unthreaded screw blank.</summary>
  public static readonly string[][] ScrewPattern =
  [
    ["__________##", "############", "__________##"],
    ["__________##", "__________##", "__________##"],
  ];

  /// <summary>A leaf and its root in one row.</summary>
  public static readonly string[] SpringPattern = ["######"];

  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      Part(
        domain,
        ViceItemDefinitions.FixedLegCode,
        "Vice leg",
        [FixedLegPattern]
      ),
      Part(
        domain,
        ViceItemDefinitions.HingedLegCode,
        "Hinged vice leg",
        [HingedLegPattern]
      ),
      Part(domain, ViceItemDefinitions.JawCode, "Vice jaw", JawPattern),
      Part(
        domain,
        ViceItemDefinitions.ScrewBlankCode,
        "Vice screw blank",
        ScrewPattern
      ),
      Part(
        domain,
        ViceItemDefinitions.SpringCode,
        "Vice spring",
        [SpringPattern]
      ),
    ];

  private static ExRecipeDef Part(
    string domain,
    string code,
    string name,
    string[][] pattern
  ) =>
    ExRecipeDef
      .Create(domain, "smithing", code)
      .Body(
        new {
          ingredient = new { type = "item", code = "game:ingot-iron" },
          name,
          pattern,
          code,
          output = new { type = "item", code = $"{domain}:{code}" },
        }
      );
}
