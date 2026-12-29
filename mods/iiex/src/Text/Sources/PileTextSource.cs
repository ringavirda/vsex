using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using IronIndustryExpanded.Structures.Machines.Stock;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Text.Sources;

/// <summary>
/// The piles the crafting grid lays from bars, for the tooltip lines alone: one edge from each ingredient that is not
/// itself a piece of stock to the pile it makes, naming how many are laid, and a note on a square bar or half that at
/// No. 1 joins no pile.
/// </summary>
public sealed class PileTextSource : IProcessTextSource {
  /// <summary>The source's <see cref="Id"/>.</summary>
  public const string SourceId = "iiex:piles";

  /// <inheritdoc />
  public string Id => SourceId;

  /// <inheritdoc />
  public IEnumerable<ProcessEdge> Edges(IWorldAccessor world) {
    var noted = new HashSet<string>();
    foreach (GridRecipe recipe in world.GridRecipes) {
      if (
        recipe.Output?.ResolvedItemStack?.Collectible is not ItemStockPiece pile
        || recipe.ResolvedIngredients is not { } cells
      )
        continue;
      var laid = new List<(CollectibleObject Item, int Count)>();
      foreach (CraftingRecipeIngredient? cell in cells) {
        if (cell?.ResolvedItemStack?.Collectible is not { } item)
          continue;
        int at = laid.FindIndex(l => l.Item == item);
        if (at < 0)
          laid.Add((item, cell.Quantity));
        else
          laid[at] = (item, laid[at].Count + cell.Quantity);
      }
      if (laid.Any(l => l.Item is ItemStockPiece))
        continue;
      foreach ((CollectibleObject item, int count) in laid) {
        string code = item.Code.ToString();
        bool square = item is ItemSquareBar;
        yield return new ProcessEdge(
          code,
          count,
          pile.Code.ToString(),
          1,
          SourceId,
          "",
          null,
          false,
          [],
          Action: IiexLang.ProcesstextActionLay,
          ActionArgs: [count],
          Takes: square ? ItemSquareBar.FeedsPile : null
        );
        if (square && noted.Add(code))
          yield return new ProcessEdge(
            code,
            1,
            "",
            1,
            SourceId,
            "",
            null,
            false,
            [],
            Action: IiexLang.ProcesstextActionNo1,
            Takes: ItemSquareBar.IsNo1
          );
      }
    }
  }
}
