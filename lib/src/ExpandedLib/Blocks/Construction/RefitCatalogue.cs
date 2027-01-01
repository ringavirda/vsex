using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Util;

namespace ExpandedLib.Blocks;

/// <summary>The loaded blocks each refit's diagram is for.</summary>
internal static class RefitCatalogue {
  private const string CacheKey = "exlib:refit-diagrams";

  /// <summary>The blocks by the item code of the diagram, every variant of a machine; read once a world, after
  /// the blocks are loaded.</summary>
  internal static IReadOnlyDictionary<string, Block[]> Of(ICoreAPI api) =>
    ObjectCacheUtil.GetOrCreate(
      api,
      CacheKey,
      () =>
        api
          .World.Blocks.Where(b => b?.Code != null)
          .SelectMany(b => DiagramsOf(b).Select(d => (Diagram: d, Block: b)))
          .GroupBy(x => x.Diagram, x => x.Block)
          .ToDictionary(g => g.Key, g => g.ToArray())
    );

  /// <summary>The names of <paramref name="machines"/> in the language <paramref name="langCode"/>, each
  /// once.</summary>
  internal static string Names(IEnumerable<Block> machines, string langCode) =>
    string.Join(
      ", ",
      machines
        .Select(b =>
          Lang.GetMatchingL(langCode, $"{b.Code.Domain}:block-{b.Code.Path}")
        )
        .Distinct()
    );

  private static IEnumerable<string> DiagramsOf(Block block) =>
    RefitLists.Of(block).Select(r => r.Diagram).Where(d => d != "").Distinct();
}
