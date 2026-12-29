using ExpandedLib.Definitions;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;

namespace IronIndustryExpanded.Structures;

/// <summary>The brick payments of construction stages: a stage takes its named brick or any better refractory tier.</summary>
internal static class BrickStages {
  /// <summary>Requires fired refractory brick of tier 1, 2 or 3.</summary>
  /// <param name="stage">The stage; its <paramref name="key"/> is stored by no other stage of the construction.</param>
  /// <param name="domain">The mod domain of the ingredient's name.</param>
  /// <param name="quantity">Bricks needed, 1 or more.</param>
  /// <param name="key">The key the paid tier is stored under for the refund.</param>
  public static ConstructionStage RequireRefractory(
    this ConstructionStage stage,
    string domain,
    int quantity,
    string key
  ) =>
    stage.Require(
      "game:refractorybrick-fired-*",
      quantity,
      $"{domain}:rcc-ingredient-refractorybrick",
      storeWildCard: "type",
      allowedVariants: HoopedBrick.Tiers,
      storeAs: key
    );

  /// <summary>Requires brick of one kind among <see cref="PartBrick.Codes"/>: the first stage of a
  /// construction that asks takes any of them, every later one the kind it took.</summary>
  /// <param name="stage">The stage.</param>
  /// <param name="domain">The mod domain of the ingredient's name.</param>
  /// <param name="quantity">Bricks needed, 1 or more.</param>
  public static ConstructionStage RequireCommon(
    this ConstructionStage stage,
    string domain,
    int quantity
  ) =>
    stage.RequireAnyOf(
      PartBrick.Codes,
      quantity,
      $"{domain}:rcc-ingredient-commonbrick",
      storeAs: PartBrick.Key
    );

  /// <summary>Requires fire brick or fired refractory brick of any tier.</summary>
  /// <param name="stage">The stage; its <paramref name="key"/> is stored by no other stage of the construction.</param>
  /// <param name="domain">The mod domain of the ingredient's name.</param>
  /// <param name="quantity">Bricks needed, 1 or more.</param>
  /// <param name="key">The key the paid code is stored under for the refund.</param>
  public static ConstructionStage RequireFireBrick(
    this ConstructionStage stage,
    string domain,
    int quantity,
    string key
  ) =>
    stage.RequireAnyOf(
      ["game:burnedbrick-fire", "game:refractorybrick-fired-tier*"],
      quantity,
      $"{domain}:rcc-ingredient-firebrick",
      storeAs: key
    );
}
