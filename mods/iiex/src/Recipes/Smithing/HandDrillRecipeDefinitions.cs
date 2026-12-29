using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items.Tools;

namespace IronIndustryExpanded.Recipes.Smithing;

/// <summary>Smithing (anvil) recipes for the ratchet brace's four parts, each forged from one ingot. The three
/// iron parts take iron; the bit is the one cutting part, so it also comes from vanilla's steel or crucible steel.
/// Each pattern is the drawn part's plan: its voxels on the anvil, transposed on landing (rows to x, characters to z).</summary>
public class HandDrillRecipeDefinitions : IExRecipeDefProvider {
  /// <summary>The fork, the bar and the grip's swell; 3 x 14.</summary>
  public static readonly string[] LeverPattern =
  [
    "####__________",
    "##############",
    "####______####",
  ];

  /// <summary>The socket, the wheel band across and the neck; 5 x 8.</summary>
  public static readonly string[] SpindlePattern =
  [
    "____#___",
    "##__#___",
    "########",
    "##__#___",
    "____#___",
  ];

  /// <summary>The nut and the sleeve; 3 x 8.</summary>
  public static readonly string[] FeedScrewPattern =
  [
    "##______",
    "########",
    "##______",
  ];

  /// <summary>The blade and the shank; 3 x 6.</summary>
  public static readonly string[] BitPattern = ["###___", "######", "###___"];

  private static object Ingot(string metal) =>
    new {
      type = "item",
      code = "game:ingot-*",
      name = "metal",
      allowedVariants = new[] { metal },
    };

  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      Part(
        domain,
        HandDrillItemDefinitions.LeverCode,
        "Ratchet brace lever",
        LeverPattern
      ),
      Part(
        domain,
        HandDrillItemDefinitions.SpindleCode,
        "Ratchet brace spindle",
        SpindlePattern
      ),
      Part(
        domain,
        HandDrillItemDefinitions.FeedScrewCode,
        "Ratchet brace feed screw",
        FeedScrewPattern
      ),
      Bit(domain, Ingot("iron"), "{metal}", ""),
      Bit(domain, Ingot("steel"), "steel", "steel"),
      Bit(
        domain,
        new { type = "item", code = $"{domain}:ingot-cruciblesteel" },
        "steel",
        "cruciblesteel"
      ),
    ];

  private static ExRecipeDef Part(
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

  /// <summary>One bit forged from one ingot. <paramref name="metal"/> is the output's variant, a fixed metal or
  /// <c>{metal}</c> taken from the ingredient; <paramref name="suffix"/> names the recipe file beside the bit's own.</summary>
  private static ExRecipeDef Bit(
    string domain,
    object ingredient,
    string metal,
    string suffix
  ) =>
    ExRecipeDef
      .Create(domain, "smithing", HandDrillItemDefinitions.BitCode + suffix)
      .Body(
        new {
          ingredient,
          name = "Ratchet brace bit",
          pattern = new[] { BitPattern },
          code = $"{HandDrillItemDefinitions.BitCode}-{metal}{(suffix == "cruciblesteel" ? "-cruciblesteel" : "")}",
          output = new {
            type = "item",
            code = $"{domain}:{HandDrillItemDefinitions.BitCode}-{metal}",
          },
        }
      );
}
