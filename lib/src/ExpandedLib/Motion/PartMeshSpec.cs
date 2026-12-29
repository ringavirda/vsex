using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace ExpandedLib.Motion;

/// <summary>What a machine wants drawn: its shape, narrowed to the built stage, with the textures it wears. The
/// block's turn is not part of it.</summary>
/// <param name="Block">The block whose shape and textures are drawn.</param>
internal sealed record PartMeshSpec(Block Block) {
  /// <summary>Element paths to draw, as <c>selectiveElements</c> reads them, a port's lip half among them; null
  /// takes the block shape's own.</summary>
  public string[]? Elements { get; init; }

  /// <summary>Names of elements cut out with their children, at any depth, case ignored.</summary>
  public IReadOnlyList<string> Hidden { get; init; } = [];

  /// <summary>Paths from the shape's root of elements that move without a clip keying them. One the shape lacks
  /// gives no part.</summary>
  public IReadOnlyList<string> Sourced { get; init; } = [];

  /// <summary>The machine's own textures; null for the block's.</summary>
  public MotionTextures? Textures { get; init; }

  internal string[]? Drawn => Elements ?? Block.Shape.SelectiveElements;

  /// <summary>Everything the meshes depend on; two specs with one key share theirs.</summary>
  internal string Key =>
    string.Join(
      '|',
      ExMeshCache.ShapePathOf(Block),
      Joined(Drawn),
      Joined(Block.Shape.IgnoreElements),
      Block.Shape.QuantityElements,
      Joined(Hidden),
      Joined(Sourced),
      string.Join(
        ',',
        (Block.Textures ?? new Dictionary<string, CompositeTexture>())
          .OrderBy(t => t.Key, StringComparer.Ordinal)
          .Select(t => t.Key + "=" + (t.Value.Baked?.BakedName ?? t.Value.Base))
      ),
      Textures?.Key
    );

  // Null draws the whole shape and an empty list nothing.
  private static string Joined(IEnumerable<string>? names) =>
    names == null ? "null" : $"[{string.Join(',', names)}]";
}
