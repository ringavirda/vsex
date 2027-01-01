using System.Collections.Generic;
using ExpandedLib.Definitions;
using static ExpandedLib.Definitions.ExIngredients;
using static IronIndustryExpanded.Recipes.RecipeIngredients;

namespace IronIndustryExpanded.Recipes.Grid.Networks;

/// <summary>Grid recipes for the cast pipe tier and its fittings (valve, pressure valve, passthrough).</summary>
public class CastPipeRecipeDefinitions : IExRecipeDefProvider {
  /// <summary>One member of the cast set in the workbench's 5 x 5 grid: <c>C</c> the cast part, <c>D</c> the diagram, which sits in the bench's diagram slot and leaves the centre cell empty.</summary>
  private sealed record Member(
    string Name,
    string Shape,
    string Pattern,
    int Yield,
    string Output
  );

  private static readonly Member[] Members =
  [
    new(
      "Straight",
      "straight",
      "_____,_____,_CDC_,_____,_____",
      2,
      "iiex:pipe-cast-straight-ns"
    ),
    new(
      "Bend",
      "bend",
      "_____,_____,_CD__,__C__,_____",
      2,
      "iiex:pipe-cast-bend-nw"
    ),
    new(
      "TJunction",
      "tjunction",
      "_____,_____,_CDC_,__C__,_____",
      3,
      "iiex:pipe-cast-tjunction-uns"
    ),
    new(
      "XJunction",
      "xjunction",
      "_____,__C__,_CDC_,__C__,_____",
      4,
      "iiex:pipe-cast-xjunction-nswe"
    ),
    new(
      "Junction",
      "junction",
      "_____,_CC__,_CDC_,__CC_,_____",
      6,
      "iiex:pipe-cast-junction-nsweud"
    ),
    new(
      "Corner",
      "corner",
      "_____,_C___,_CD__,__C__,_____",
      3,
      "iiex:pipe-cast-corner-unw"
    ),
  ];

  public static IEnumerable<ExRecipeDef> Definitions(string domain) {
    ExRecipeDef def = ExRecipeDef.Create(domain, "grid", "pipes-cast");
    foreach (Member m in Members)
      def = def.Grid(r =>
        r.Name($"Cast Piping ({m.Name})")
          .Pattern(m.Pattern.Replace('D', '_'))
          .Size(5, 5)
          .Diagram("iiex:diagram-pipe-cast")
          .Ingredient(
            "C",
            i => i.Item($"{domain}:castpipe-{m.Shape}").Quantity(1)
          )
          .OutputBlock(m.Output, m.Yield)
      );
    return
    [
      def
      // --- passthrough: a cast pipe segment wrapped in brick ---
      .Grid(r =>
          r.Name("Pipe Passthrough (Straight)")
            .Pattern("BHB,BPB,BMB")
            .Size(3, 3)
            .Ingredient("B", Brick(2))
            .Ingredient("M", Mortar(2))
            .Ingredient("P", CastStraight(1))
            .Ingredient("H", Hammer)
            .OutputBlock("iiex:pipe-cast-passthrough-{brick}-ns")
        )
        .Grid(r =>
          r.Name("Pipe Passthrough (Bend)")
            .Pattern("BPB,PHB,BMB")
            .Size(3, 3)
            .Ingredient("B", Brick(2))
            .Ingredient("M", Mortar(2))
            .Ingredient("P", CastStraight(1))
            .Ingredient("H", Hammer)
            .OutputBlock("iiex:pipe-cast-passthroughbend-{brick}-nw")
        ),
    ];
  }

  // Fitting-specific ingredient factories; the shared ones come from ExIngredients via `using static`.
  internal static System.Func<IngredientBuilder, IngredientBuilder> Brick(
    int qty
  ) =>
    i =>
      i.Item("game:burnedbrick-*")
        .Named(
          "brick",
          "fire",
          "black",
          "brown",
          "cream",
          "gray",
          "orange",
          "red",
          "tan"
        )
        .Quantity(qty);

  private static System.Func<IngredientBuilder, IngredientBuilder> CastStraight(
    int qty
  ) => i => i.Block("iiex:pipe-cast-straight-*").Quantity(qty);
}
