using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using static ExpandedLib.Definitions.ExIngredients;
using static IronIndustryExpanded.Recipes.RecipeIngredients;

namespace IronIndustryExpanded.Recipes.Grid.Furnaces;

/// <summary>Code-first grid recipes for the banded brick kinds with no pick: the door corners.</summary>
public class BandedBrickRecipeDefinitions : IExRecipeDefProvider {
  /// <summary>Vanilla's brick course colours, the running bond captured as <c>{brick}</c>.</summary>
  private static readonly string[] Colours =
  [
    "black",
    "brown",
    "cream",
    "gray",
    "orange",
    "red",
    "tan",
    "clinker",
  ];

  /// <summary>The kinds crafted from a brick and bands, each with the pattern that tells it from the others; a left and a right differ by column order, as the grid reads a row mirrored.</summary>
  private static readonly (
    string Kind,
    string Pattern,
    int Width,
    int Height
  )[] Crafted =
  [
    (BandedBrick.CornerLeft, "H,B,N", 1, 3),
    (BandedBrick.CornerRight, "N,B,H", 1, 3),
  ];

  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      .. Crafted.Select(c =>
        BandedBricks(domain, c.Kind, c.Pattern, c.Width, c.Height)
      ),
    ];

  /// <summary>A banded brick of <paramref name="kind"/>, one recipe a brick of the group: a placed brick with its bands under the hammer.</summary>
  private static ExRecipeDef BandedBricks(
    string domain,
    string kind,
    string pattern,
    int width,
    int height
  ) {
    ExRecipeDef def = ExRecipeDef.Create(domain, "grid", $"bandedbrick{kind}");
    foreach (string tier in new[] { "tier1", "tier2", "tier3" })
      def = Add(
        def,
        $"Banded Brick {kind} ({tier})",
        $"game:refractorybricks-good-{tier}",
        tier,
        kind,
        pattern,
        width,
        height,
        domain
      );
    def = Add(
      def,
      $"Banded Brick {kind} (fire)",
      "game:claybricks-good-fire",
      "fire",
      kind,
      pattern,
      width,
      height,
      domain
    );
    def = Add(
      def,
      $"Banded Brick {kind} (clinkerrough)",
      "game:claybricks-clinkerrough",
      "clinkerrough",
      kind,
      pattern,
      width,
      height,
      domain
    );
    return def.Grid(r =>
      r.Name($"Banded Brick {kind} (Brick Course)")
        .Pattern(pattern)
        .Size(width, height)
        .Ingredient("H", Hammer)
        .Ingredient(
          "B",
          i =>
            i.Block("game:brickcourse-four-running-*")
              .Named("brick", Colours)
              .Quantity(1)
        )
        .Ingredient(
          "N",
          i => i.Item($"{domain}:band").Quantity(BandedBrick.Bands(kind))
        )
        .OutputBlock($"{domain}:bandedbrick-{kind}-{{brick}}-n", 1)
    );
  }

  private static ExRecipeDef Add(
    ExRecipeDef def,
    string name,
    string brickBlock,
    string brick,
    string kind,
    string pattern,
    int width,
    int height,
    string domain
  ) =>
    def.Grid(r =>
      r.Name(name)
        .Pattern(pattern)
        .Size(width, height)
        .Ingredient("H", Hammer)
        .Ingredient("B", i => i.Block(brickBlock).Quantity(1))
        .Ingredient(
          "N",
          i => i.Item($"{domain}:band").Quantity(BandedBrick.Bands(kind))
        )
        .OutputBlock($"{domain}:bandedbrick-{kind}-{brick}-n", 1)
    );
}
