using ExpandedLib.Definitions;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Items.Forgings;

namespace IronIndustryExpanded.Structures.Furnaces.HollowFire;

/// <summary>The payments the hollow fire's construction stages make.</summary>
internal static class HollowFireStages {
  public static ConstructionStage RequireCasting(
    this ConstructionStage stage,
    string domain,
    string part,
    int quantity
  ) =>
    stage.Require(
      $"{domain}:cast-hollowfire-{part}",
      quantity,
      $"{domain}:rcc-ingredient-hollowfire{part}"
    );

  public static ConstructionStage RequireBolts(
    this ConstructionStage stage,
    string domain,
    int quantity
  ) =>
    stage.Require(
      $"{domain}:{FastenerItemDefinitions.BoltCode}",
      quantity,
      $"{domain}:rcc-ingredient-bolt"
    );

  public static ConstructionStage RequireBricks(
    this ConstructionStage stage,
    string domain,
    int quantity,
    int number
  ) => stage.RequireRefractory(domain, quantity, $"brick{number}");

  public static ConstructionStage RequireMortar(
    this ConstructionStage stage,
    string domain,
    int quantity
  ) =>
    stage.Require("game:mortar", quantity, $"{domain}:rcc-ingredient-mortar");

  public static ConstructionStage RequireChains(
    this ConstructionStage stage,
    string domain,
    int quantity
  ) =>
    stage.Require(
      $"{domain}:{ChainItemDefinitions.ChainCode}",
      quantity,
      $"{domain}:rcc-ingredient-chain"
    );
}
