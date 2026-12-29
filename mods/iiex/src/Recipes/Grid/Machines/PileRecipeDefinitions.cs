using System.Collections.Generic;
using ExpandedLib.Definitions;

namespace IronIndustryExpanded.Recipes.Grid.Machines;

/// <summary>The grid recipes that join pieces into one pile: two blooms side by side into the ingot pile, two
/// end to end into the rod pile of the helves, four into the plate pile, four merchant bars or four square bars into the four-bar pile, and four halves of either bar
/// into the rod pile. The pile comes out at the mean heat of the pieces used, cold from cold pieces, and is heated whole in any fire it fits.</summary>
public class PileRecipeDefinitions : IExRecipeDefProvider {
  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      ExRecipeDef
        .Create(domain, "grid", "piles")
        .Grid(r =>
          Join(
            r,
            "Two-bloom pile",
            "BB",
            2,
            1,
            "stock-bloom",
            "stock-bloompile2"
          )
        )
        .Grid(r =>
          Join(
            r,
            "Two-bloom rod pile",
            "B,B",
            1,
            2,
            "stock-bloom",
            "stock-bloompilerod"
          )
        )
        .Grid(r =>
          Join(
            r,
            "Four-bloom pile",
            "BB,BB",
            2,
            2,
            "stock-bloom",
            "stock-bloompile4"
          )
        )
        .Grid(r =>
          Join(
            r,
            "Four-bar pile, merchant bar",
            "BB,BB",
            2,
            2,
            "merchantbar",
            "stock-pile4"
          )
        )
        .Grid(r =>
          Join(
            r,
            "Four-bar pile, square bar",
            "BB,BB",
            2,
            2,
            "squarebar",
            "stock-pile4"
          )
        )
        .Grid(r =>
          Join(
            r,
            "Rod pile, merchant bar halves",
            "BB,BB",
            2,
            2,
            "merchantbarhalf",
            "stock-rodpile"
          )
        )
        .Grid(r =>
          Join(
            r,
            "Rod pile, square bar halves",
            "BB,BB",
            2,
            2,
            "squarebarhalf",
            "stock-rodpile"
          )
        ),
    ];

  private static GridRecipeBuilder Join(
    GridRecipeBuilder r,
    string name,
    string pattern,
    int width,
    int height,
    string piece,
    string pile
  ) =>
    r.Name(name)
      .Pattern(pattern)
      .Size(width, height)
      .Ingredient("B", i => i.Item($"iiex:{piece}").Quantity(1))
      .OutputItem($"iiex:{pile}", 1);
}
