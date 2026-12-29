using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Structures.Crafting.CastAnvil;

namespace IronIndustryExpanded.Recipes.Smithing;

/// <summary>Smithing (anvil) recipes for the cast anvil's face plate and key. The iron and meteoric iron faces and
/// the key come from <c>game:ingot-*</c>; the steel face has one recipe per ingot in <see cref="AnvilFace.SteelIngots"/>.</summary>
public class AnvilPartRecipeDefinitions : IExRecipeDefProvider {
  private static object Ingot(params string[] metals) =>
    new {
      type = "item",
      code = "game:ingot-*",
      name = "metal",
      allowedVariants = metals,
    };

  /// <summary>The recipe name of the steel face forged from <paramref name="ingotCode"/>, the code's last
  /// part after <c>ingot-</c> behind <c>anvilface</c>.</summary>
  public static string SteelFaceName(string ingotCode) =>
    AnvilFace.FaceCode + ingotCode[(ingotCode.IndexOf("ingot-") + 6)..];

  // The steel face's recipe code: vanilla steel's is the face's own, any other ingot's adds its metal.
  private static string SteelFaceCode(string ingotCode) {
    string face = $"{AnvilFace.FaceCode}-{AnvilFace.Steel}";
    string metal = ingotCode[(ingotCode.IndexOf("ingot-") + 6)..];
    return metal == AnvilFace.Steel ? face : $"{face}-{metal}";
  }

  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    new[]
    {
      Part(
        domain,
        AnvilFace.FaceCode,
        "Anvil face",
        $"{AnvilFace.FaceCode}-{{metal}}",
        Ingot("iron", "meteoriciron"),
        AnvilFace.FacePattern
      ),
      Part(
        domain,
        AnvilFace.KeyCode,
        "Anvil key",
        AnvilFace.KeyCode,
        Ingot("iron", "meteoriciron"),
        AnvilFace.KeyPattern,
        $"{AnvilFace.KeyCode}-{{metal}}"
      ),
    }.Concat(
      AnvilFace.SteelIngots.Select(ingot =>
        Part(
          domain,
          SteelFaceName(ingot),
          "Anvil face",
          $"{AnvilFace.FaceCode}-{AnvilFace.Steel}",
          new { type = "item", code = ingot },
          AnvilFace.FacePattern,
          SteelFaceCode(ingot)
        )
      )
    );

  private static ExRecipeDef Part(
    string domain,
    string name,
    string title,
    string code,
    object ingredient,
    string[][] pattern,
    string? recipeCode = null
  ) =>
    ExRecipeDef
      .Create(domain, "smithing", name)
      .Body(
        new {
          ingredient,
          name = title,
          pattern,
          code = recipeCode ?? code,
          output = new { type = "item", code = $"{domain}:{code}" },
        }
      );
}
