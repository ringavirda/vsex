using System.Collections.Generic;
using ExpandedLib.Catalogues;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Text.Sources;

/// <summary>
/// The parts a player sets in a block by hand, for the tooltip lines alone: the canal plates across a canal joint.
/// </summary>
public sealed class PlacedPartTextSource : IProcessTextSource {
  /// <summary>The source's <see cref="Id"/>.</summary>
  public const string SourceId = "iiex:placedparts";

  /// <inheritdoc />
  public string Id => SourceId;

  /// <inheritdoc />
  public IEnumerable<ProcessEdge> Edges(IWorldAccessor world) {
    foreach (
      string plate in new[] { "iiex:canalplate", "iiex:canalplateforged" }
    )
      yield return new ProcessEdge(
        plate,
        1,
        "",
        1,
        SourceId,
        "",
        null,
        false,
        [],
        Action: IiexLang.ProcesstextActionCanalplate
      );
  }
}
