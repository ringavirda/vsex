using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Structures.Casting.Patterns;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using static ExpandedLib.Definitions.ExIngredients;
using static IronIndustryExpanded.Recipes.RecipeIngredients;

namespace IronIndustryExpanded.Recipes.Grid.BeddingFloor;

/// <summary>Code-first grid recipes for iiex's ore handling: the bedding floor and the charging box, members of one diagram set.</summary>
public class OreProcessingRecipeDefinitions : IExRecipeDefProvider {
  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [BeddingFloor(domain)];

  private const string Diagram = "iiex:diagram-ore-beddingfloor";

  /// <summary>The bedding floor's floor, cut from its kept diagram: 3 bricks of one
  /// colour and mortar, or 6 planks of one wood and 2 nails; the hammer is the bench's step. The charging box is
  /// the set's third member: 2 iron plates and an iron rod, folded and bent with the hammer.</summary>
  private static ExRecipeDef BeddingFloor(string domain) =>
    ExRecipeDef
      .Create(domain, "grid", "beddingfloor")
      .Grid(r =>
        r.Name("Bedding Floor (Brick)")
          .Pattern("BM")
          .Size(2, 1)
          .Diagram(Diagram)
          .Ingredient(
            "B",
            i => i.Item("game:burnedbrick-*").Named("brick", Bricks).Quantity(3)
          )
          .Ingredient("M", Mortar(1))
          .OutputBlock($"{domain}:ore-beddingfloor-{{brick}}-n", 1)
      )
      .Grid(r =>
        r.Name("Bedding Floor (Timber)")
          .Pattern("PN")
          .Size(2, 1)
          .Diagram(Diagram)
          .Ingredient(
            "P",
            i =>
              i.Item("game:plank-*")
                .Named("wood", PatternItemDefinitions.PatternWoods)
                .Quantity(6)
          )
          .Ingredient("N", IronNails(2))
          .OutputBlock($"{domain}:ore-beddingfloor-{{wood}}-n", 1)
      )
      .Grid(r =>
        r.Name("Charging Box")
          .Pattern("PR")
          .Size(2, 1)
          .Diagram(Diagram)
          .Ingredient("P", i => i.Item("game:metalplate-iron").Quantity(2))
          .Ingredient("R", IronRod(1))
          .OutputItem($"{domain}:{ItemChargingBox.Code}", 1)
      );
}
