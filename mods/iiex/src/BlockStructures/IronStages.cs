using ExpandedLib.Definitions;

namespace IronIndustryExpanded.BlockStructures;

/// <summary>Construction stage payments in iron only: iiex's machines are built in the iron
/// stage, so steel stock is refused where exlib's metal payments take either.</summary>
internal static class IronStages {
  public static ConstructionStage RequireIronPlate(
    this ConstructionStage stage,
    string domain,
    int quantity
  ) =>
    stage.Require(
      "game:metalplate-iron",
      quantity,
      $"{domain}:rcc-ingredient-metalplate"
    );

  public static ConstructionStage RequireIronRod(
    this ConstructionStage stage,
    string domain,
    int quantity
  ) => stage.Require("game:rod-iron", quantity, $"{domain}:rcc-ingredient-rod");
}
