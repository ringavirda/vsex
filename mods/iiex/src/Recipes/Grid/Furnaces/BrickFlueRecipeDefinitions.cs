using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using static IronIndustryExpanded.Recipes.RecipeIngredients;

namespace IronIndustryExpanded.Recipes.Grid.Furnaces;

/// <summary>Code-first hand grid recipes of the upright brick flue.</summary>
public class BrickFlueRecipeDefinitions : IExRecipeDefProvider {
  /// <summary>Flue blocks one craft yields.</summary>
  public const int Yield = 4;

  /// <summary>Mortar one craft takes.</summary>
  public const int CraftMortar = 1;

  private const string Layout = "B_B,_M_,B_B";

  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      ExRecipeDef
        .Create(domain, "grid", "brickflue")
        .Grid(r =>
          r.Name("Brick Flue (Common Brick)")
            .Pattern(Layout)
            .Size(3, 3)
            .Ingredient(
              "B",
              i =>
                i.Item("game:burnedbrick-*")
                  .Named("brick", BrickFlueDefinitions.CommonBricks)
                  .Quantity(1)
            )
            .Ingredient("M", Mortar(CraftMortar))
            .OutputBlock(Code(domain), Yield)
        )
        .Grid(r =>
          r.Name("Brick Flue (Refractory Brick)")
            .Pattern(Layout)
            .Size(3, 3)
            .Ingredient(
              "B",
              i =>
                i.Item("game:refractorybrick-fired-*")
                  .Named("brick", BandedBrick.RefractoryBricks)
                  .Quantity(2)
            )
            .Ingredient("M", Mortar(CraftMortar))
            .OutputBlock(Code(domain), Yield)
        ),
    ];

  private static string Code(string domain) =>
    $"{domain}:flue-{BrickFlueDefinitions.Straight}-{{brick}}-{BrickFlueDefinitions.Upright}";
}
