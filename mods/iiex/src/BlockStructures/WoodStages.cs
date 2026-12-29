using ExpandedLib.Definitions;
using IronIndustryExpanded.BlockStructures.Casting;

namespace IronIndustryExpanded.BlockStructures;

/// <summary>Construction stage payments in planks: every pattern wood and the aged boards, stored under
/// <c>wood</c>, unless a stage names another key, so the drawn planks take the first payment's wood.</summary>
internal static class WoodStages {
  private static readonly string[] Woods =
  [
    .. PatternItemDefinitions.PatternWoods,
    "aged",
    "veryaged",
  ];

  /// <summary>Pays <paramref name="quantity"/> planks of any one wood.</summary>
  /// <param name="storedAs">The key the paid wood is stored under; null stores it under <c>wood</c>.</param>
  public static ConstructionStage RequirePlanks(
    this ConstructionStage stage,
    string domain,
    int quantity,
    string? storedAs = null
  ) =>
    stage.Require(
      "game:plank-*",
      quantity,
      $"{domain}:rcc-ingredient-plank",
      storeWildCard: "wood",
      allowedVariants: Woods,
      storeAs: storedAs
    );

  /// <summary>Pays <paramref name="quantity"/> planks of the wood an earlier <see cref="RequirePlanks"/> stored.</summary>
  public static ConstructionStage RequireStoredPlanks(
    this ConstructionStage stage,
    string domain,
    int quantity
  ) =>
    stage.Require(
      "game:plank-{wood}",
      quantity,
      $"{domain}:rcc-ingredient-plank"
    );

  /// <summary>Pays <paramref name="quantity"/> resin, the glue of a glued-segment build.</summary>
  public static ConstructionStage RequireGlue(
    this ConstructionStage stage,
    int quantity
  ) => stage.Require("game:resin", quantity);
}
