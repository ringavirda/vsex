using System.Collections.Generic;
using ExpandedLib;
using ExpandedLib.Catalogues;
using ExpandedLib.Machines;
using IronIndustryExpanded.Structures.Machines.Stock;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Text.Sources;

/// <summary>The parts the crafting grid joins into an iiex block or item, for the tooltip lines alone: one edge from each iiex
/// ingredient, a diagram and a tool left out, to the product. A block taken back into an item is no build. A product
/// that is a piece of stock is <see cref="PileTextSource"/>'s. An ingredient whose own description says it goes into
/// every product has no edges.</summary>
public sealed class GridBuildTextSource : IProcessTextSource {
  /// <summary>The source's <see cref="Id"/>.</summary>
  public const string SourceId = "iiex:gridbuilds";

  private static readonly HashSet<string> InEveryProduct =
  [
    "iiex:patternboard",
  ];

  /// <inheritdoc />
  public string Id => SourceId;

  /// <inheritdoc />
  public IEnumerable<ProcessEdge> Edges(IWorldAccessor world) {
    foreach (GridRecipe recipe in world.GridRecipes) {
      if (
        recipe.Output?.ResolvedItemStack?.Collectible
          is not { Code: { } made } product
        || product is ItemStockPiece or ItemBloomPile
        || recipe.ResolvedIngredients is not { } cells
      )
        continue;
      string? diagram = RecipeDiagram.Of(recipe);
      var joined = new HashSet<string>();
      foreach (CraftingRecipeIngredient? cell in cells) {
        if (
          cell == null
          || IsKept(cell)
          || cell.ResolvedItemStack?.Collectible.Code is not { } part
          || part.Domain != made.Domain
          || made.Domain != "iiex"
          || part == made
          || part.ToString() == diagram
          || InEveryProduct.Contains(part.ToString())
          || (
            cell.ResolvedItemStack.Collectible is Block && product is not Block
          )
          || !joined.Add(part.ToString())
        )
          continue;
        yield return new ProcessEdge(
          part.ToString(),
          cell.Quantity,
          made.ToString(),
          recipe.Output.Quantity,
          SourceId,
          "",
          null,
          false,
          [],
          Action: ExlibLang.ProcesstextActionBuilt,
          FullName: true
        );
      }
    }
  }

  private static bool IsKept(CraftingRecipeIngredient cell) =>
    RecipeDiagram.IsKept(cell);
}
