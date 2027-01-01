using System;
using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using static IronIndustryExpanded.Recipes.RecipeIngredients;

namespace IronIndustryExpanded.Recipes.Grid.Furnaces;

/// <summary>Code-first recipes of the brick flue, in the hand grid and under a diagram.</summary>
public class BrickFlueRecipeDefinitions : IExRecipeDefProvider {
  /// <summary>Flue blocks one craft yields.</summary>
  public const int Yield = 4;

  /// <summary>Mortar one craft takes.</summary>
  public const int CraftMortar = 1;

  private const string StraightLayout = "B_B,_M_,B_B";
  private const string JunctionLayout = "_B_,BMB,_B_";

  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    Definitions(domain, BrickFlueDefinitions.ItemOrientation);

  /// <summary>Adds to <paramref name="recipes"/> both flues at the hand grid's bills, keyed to
  /// <paramref name="diagram"/> for the workbench.</summary>
  /// <param name="recipes">The recipe file of the diagram.</param>
  /// <param name="domain">The domain of the flue blocks.</param>
  /// <param name="diagram">The diagram's full code.</param>
  /// <returns><paramref name="recipes"/>.</returns>
  internal static ExRecipeDef AtBench(
    ExRecipeDef recipes,
    string domain,
    string diagram
  ) {
    foreach (
      Action<GridRecipeBuilder> bill in Bills(
        domain,
        BrickFlueDefinitions.ItemOrientation,
        ", at the Bench"
      )
    )
      recipes.Grid(r => {
        bill(r);
        r.Diagram(diagram);
      });
    return recipes;
  }

  /// <summary>The recipes of both flues, the straight one in orientation <paramref name="item"/>.</summary>
  internal static IEnumerable<ExRecipeDef> Definitions(
    string domain,
    string item
  ) {
    ExRecipeDef recipes = ExRecipeDef.Create(domain, "grid", "brickflue");
    foreach (Action<GridRecipeBuilder> bill in Bills(domain, item, ""))
      recipes.Grid(bill);
    return [recipes];
  }

  private static IEnumerable<Action<GridRecipeBuilder>> Bills(
    string domain,
    string item,
    string place
  ) {
    string straight = Code(domain, BrickFlueDefinitions.Straight, item);
    string junction = Code(
      domain,
      BrickFlueDefinitions.Junction,
      BrickFlueDefinitions.AllOpen
    );
    return
    [
      r => Common(r, "Brick Flue", place, StraightLayout, straight),
      r => Refractory(r, "Brick Flue", place, StraightLayout, straight),
      r => Common(r, "Brick Flue Junction", place, JunctionLayout, junction),
      r =>
        Refractory(r, "Brick Flue Junction", place, JunctionLayout, junction),
    ];
  }

  private static GridRecipeBuilder Common(
    GridRecipeBuilder recipe,
    string name,
    string place,
    string layout,
    string output
  ) =>
    recipe
      .Name($"{name} (Common Brick{place})")
      .Pattern(layout)
      .Size(3, 3)
      .Ingredient(
        "B",
        i =>
          i.Item("game:burnedbrick-*")
            .Named("brick", BrickFlueDefinitions.CommonBricks)
            .Quantity(1)
      )
      .Ingredient("M", Mortar(CraftMortar))
      .OutputBlock(output, Yield);

  private static GridRecipeBuilder Refractory(
    GridRecipeBuilder recipe,
    string name,
    string place,
    string layout,
    string output
  ) =>
    recipe
      .Name($"{name} (Refractory Brick{place})")
      .Pattern(layout)
      .Size(3, 3)
      .Ingredient(
        "B",
        i =>
          i.Item("game:refractorybrick-fired-*")
            .Named("brick", BandedBrick.RefractoryBricks)
            .Quantity(2)
      )
      .Ingredient("M", Mortar(CraftMortar))
      .OutputBlock(output, Yield);

  private static string Code(string domain, string type, string item) =>
    $"{domain}:flue-{type}-{{brick}}-{item}";
}
