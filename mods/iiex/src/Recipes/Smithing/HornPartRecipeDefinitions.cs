using System.Collections.Generic;
using ExpandedLib.Definitions;

namespace IronIndustryExpanded.Recipes.Smithing;

/// <summary>Smithing (anvil) recipes for the hoop, the thin hoop, the band and the small band, each a ring of 40 voxels in
/// two stacked layers forged from one iron ingot; the cast anvil's horn is the faster route to all but the small
/// band.</summary>
public class HornPartRecipeDefinitions : IExRecipeDefProvider {
  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      Ring(
        domain,
        "hoop",
        "Hoop",
        "hoop",
        ["#####", "#___#", "#___#", "#___#", "#___#", "#___#", "#####"]
      ),
      Ring(
        domain,
        "hoopthin",
        "Thin hoop",
        "hoop-thin",
        ["_####_", "##__##", "#____#", "#____#", "##__##", "_####_"]
      ),
      Ring(
        domain,
        "band",
        "Band",
        "band",
        ["####", "#__#", "#__#", "#__#", "#__#", "#__#", "#__#", "####"]
      ),
      Ring(
        domain,
        "bandthin",
        "Small band",
        "band-thin",
        ["######", "#____#", "#____#", "#____#", "#____#", "######"]
      ),
    ];

  /// <summary>A part forged from one iron ingot as <paramref name="ring"/> in two stacked layers.</summary>
  private static ExRecipeDef Ring(
    string domain,
    string code,
    string name,
    string item,
    string[] ring
  ) =>
    ExRecipeDef
      .Create(domain, "smithing", code)
      .Body(
        new {
          ingredient = new { type = "item", code = "game:ingot-iron" },
          name,
          pattern = new[] { ring, ring },
          code = item,
          output = new { type = "item", code = $"{domain}:{item}" },
        }
      );
}
