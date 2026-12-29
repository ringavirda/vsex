using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items.Tools;

namespace IronIndustryExpanded.Recipes.Smithing;

/// <summary>Smithing (anvil) recipes for the fitter's kit, each forged from one ingot. The anvil makes the
/// file's and the scraper's bit, which the grid fits to a stick; both are cutting tools, so each bit also comes
/// from vanilla's steel or crucible steel. The calipers cut nothing and stay on iron.</summary>
public class FitterKitRecipeDefinitions : IExRecipeDefProvider {
  /// <summary>A tang, then a blade tapering to the tip.</summary>
  private static readonly string[] FilePattern =
  [
    "___######__",
    "###########",
    "___######__",
  ];

  /// <summary>A shank flaring to the blade.</summary>
  private static readonly string[] ScraperPattern =
  [
    "_____####",
    "#########",
    "_____####",
  ];

  /// <summary>Two bowed legs meeting at the rivet.</summary>
  private static readonly string[] CalipersPattern =
  [
    "______###",
    "____###__",
    "_####____",
    "____###__",
    "______###",
  ];

  private static object Ingot(params string[] metals) =>
    new {
      type = "item",
      code = "game:ingot-*",
      name = "metal",
      allowedVariants = metals,
    };

  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      Tool(
        domain,
        FitterKitItemDefinitions.FileBitCode,
        "File bit",
        "{metal}",
        Ingot("iron"),
        FilePattern
      ),
      Tool(
        domain,
        FitterKitItemDefinitions.FileBitCode,
        "File bit",
        "steel",
        Ingot("steel"),
        FilePattern,
        "steel"
      ),
      Tool(
        domain,
        FitterKitItemDefinitions.FileBitCode,
        "File bit",
        "steel",
        new { type = "item", code = $"{domain}:ingot-cruciblesteel" },
        FilePattern,
        "cruciblesteel"
      ),
      Tool(
        domain,
        FitterKitItemDefinitions.ScraperBitCode,
        "Scraper bit",
        "{metal}",
        Ingot("iron"),
        ScraperPattern
      ),
      Tool(
        domain,
        FitterKitItemDefinitions.ScraperBitCode,
        "Scraper bit",
        "steel",
        Ingot("steel"),
        ScraperPattern,
        "steel"
      ),
      Tool(
        domain,
        FitterKitItemDefinitions.ScraperBitCode,
        "Scraper bit",
        "steel",
        new { type = "item", code = $"{domain}:ingot-cruciblesteel" },
        ScraperPattern,
        "cruciblesteel"
      ),
      Tool(
        domain,
        FitterKitItemDefinitions.CalipersCode,
        "Calipers",
        "{metal}",
        Ingot("iron", "meteoriciron"),
        CalipersPattern
      ),
    ];

  /// <summary>One tool or bit forged from one ingot. <paramref name="metal"/> is the output's variant, a fixed
  /// metal or <c>{metal}</c> taken from the ingredient; <paramref name="suffix"/> names the recipe
  /// file beside the tool's own.</summary>
  private static ExRecipeDef Tool(
    string domain,
    string code,
    string name,
    string metal,
    object ingredient,
    string[] rows,
    string suffix = ""
  ) =>
    ExRecipeDef
      .Create(domain, "smithing", code + suffix)
      .Body(
        new {
          ingredient,
          name,
          pattern = new[] { rows },
          code = $"{code}-{metal}{(suffix == "cruciblesteel" ? "-cruciblesteel" : "")}",
          output = new { type = "item", code = $"{domain}:{code}-{metal}" },
        }
      );
}
