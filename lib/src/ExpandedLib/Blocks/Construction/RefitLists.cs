using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;

namespace ExpandedLib.Blocks;

/// <summary>The refits a block declares beside its stage table.</summary>
internal static class RefitLists {
  private const string Key = "refits";

  /// <summary>The refits of <paramref name="block"/> in the order declared, each with its stages; none for a
  /// block that has no construction or declares no refit. A new list at each call.</summary>
  internal static ExRefit[] Of(Block block) =>
    block
      .BlockEntityBehaviors?.FirstOrDefault(b =>
        b.Name == nameof(ExRightClickConstructable)
      )
      ?.properties?[Key].AsObject<ExRefit[]>(null)
    ?? [];

  /// <summary>The refits of <paramref name="block"/> a player can mark: <see cref="Of(Block)"/> less those whose
  /// diagram the running release withholds.</summary>
  internal static ExRefit[] Shipped(Block block) {
    IReadOnlySet<string> withheld = ExReleases.WithheldCodes;
    return [.. Of(block).Where(r => !withheld.Contains(r.Diagram))];
  }

  /// <summary>The same lists as they are written in <paramref name="properties"/>, the properties of an
  /// <see cref="ExRightClickConstructable"/>: the live tokens, so a write reaches the block.</summary>
  internal static IEnumerable<(string Name, JArray Stages)> Of(
    JToken? properties
  ) =>
    (properties as JObject)?[Key] is JArray refits
      ? refits
        .Where(r => r["stages"] is JArray)
        .Select(r => ((string?)r["name"] ?? "", (JArray)r["stages"]!))
      : [];

  /// <summary>What <paramref name="refit"/> takes stage by stage, as text: alike for two that ask the same under one
  /// name.</summary>
  internal static string BillOf(ExRefit refit) =>
    string.Join(
      '\n',
      refit
        .Stages.Select(s =>
          string.Join(
            '|',
            (s.RequireStacks ?? [])
              .Select(i => $"{i.Type} {i.Code} {i.Quantity}")
              .Prepend($"{s.Tool} {s.OffHandTool}")
          )
        )
        .Prepend(refit.Name)
    );
}
