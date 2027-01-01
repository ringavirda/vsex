using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Bills;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace ExpandedLib.Catalogues;

/// <summary>The stage bills of every block with <c>ExRightClickConstructable</c>: one edge per named material,
/// summed over the stages, to the block, printed as <c>building the &lt;structure&gt;</c> on the material's side.</summary>
/// <remarks>A requirement any one of several named materials pays gives an edge to each; a wildcard or a stored
/// placeholder gives none. A material only an optional stage takes is told as one the block works without, and what
/// an optional stage takes of another is not counted. What each refit takes is an edge of its own that names the refit,
/// counted apart from the block's. A block turned several ways gives the edges of one side, the
/// first in a creative tab. The edges come block by block, in the order of the codes of the blocks' north sides.
/// A block no grid recipe crafts has one more edge from its registered frame
/// (<see cref="ExpandedLib.Bills.BillSources.RegisterFrame"/>). An item of another domain than the block's has no
/// action line.</remarks>
public sealed class ConstructionTextSource : IProcessTextSource {
  /// <summary>The source's <see cref="Id"/>.</summary>
  public const string SourceId = "exlib:construction";

  private const string BehaviorName = "ExRightClickConstructable";

  /// <inheritdoc />
  public string Id => SourceId;

  /// <inheritdoc />
  public IEnumerable<ProcessEdge> Edges(IWorldAccessor world) {
    HashSet<string> crafted =
    [
      .. world
        .GridRecipes.Select(r => r.Output?.ResolvedItemStack?.Collectible)
        .OfType<Block>()
        .Select(b => (ConstructionSides.North(b) ?? b.Code).ToString()),
    ];
    return world
      .Blocks.Where(b =>
        b?.Code != null
        && b.BlockEntityBehaviors?.Any(e => e.Name == BehaviorName) == true
      )
      .GroupBy(b => (ConstructionSides.North(b) ?? b.Code).ToString())
      .OrderBy(sides => sides.Key, StringComparer.Ordinal)
      .SelectMany(sides => {
        Block shown =
          sides.FirstOrDefault(b =>
            b.CreativeInventoryTabs?.Length > 0
            || b.CreativeInventoryStacks != null
          ) ?? sides.First();
        return
          !crafted.Contains(sides.Key)
          && BillSources.FrameOf(shown.Code) is { } frame
          ? Edges(shown).Prepend(Built(shown, frame, 1, false))
          : Edges(shown);
      });
  }

  internal static IEnumerable<ProcessEdge> Edges(Block block) {
    ExConstructionStage[]? stages = block
      .BlockEntityBehaviors?.FirstOrDefault(b => b.Name == BehaviorName)
      ?.properties?["stages"].AsObject<ExConstructionStage[]>(null);
    if (stages != null)
      foreach ((string code, int count, bool optional) in Bill(stages))
        yield return Built(block, code, count, optional);
    foreach (ExRefit refit in RefitLists.Shipped(block))
      foreach ((string code, int count, _) in Bill(refit.Stages))
        yield return Built(block, code, count, false) with {
          Details =
          [
            new(ExlibLang.ProcesstextBuildingRefit, $"lang:{refit.NameKey}"),
        ],
        };
  }

  private static List<(string Code, int Count, bool Optional)> Bill(
    ExConstructionStage[] stages
  ) {
    var bill = new List<(string Code, int Count, bool Optional)>();
    foreach (ExConstructionStage stage in stages.OrderBy(s => s.Optional))
      foreach (ExConstructionIngredient need in stage.RequireStacks ?? []) {
        foreach (string code in ExWildcards.WholeCodes(need.Code?.ToString())) {
          int at = bill.FindIndex(b => b.Code == code);
          if (at < 0)
            bill.Add((code, need.Quantity, stage.Optional));
          else if (bill[at].Optional == stage.Optional)
            bill[at] = bill[at] with { Count = bill[at].Count + need.Quantity };
        }
      }
    return bill;
  }

  private static ProcessEdge Built(
    Block block,
    string code,
    int count,
    bool optional
  ) =>
    new(
      code,
      count,
      block.Code.ToString(),
      1,
      SourceId,
      ExlibLang.ProcesstextBuilding,
      null,
      false,
      optional ? [new(ExlibLang.ProcesstextBuildingOptional)] : [],
      ExlibLang.ProcesstextBuilding,
      new AssetLocation(code).Domain == block.Code.Domain
        ? ExlibLang.ProcesstextActionBuilt
        : null,
      FullName: true
    );
}
