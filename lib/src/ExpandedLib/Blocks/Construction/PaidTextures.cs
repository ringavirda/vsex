using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Blocks;

/// <summary>The construction's bound texture codes as drawn now, with the mesh cache key they
/// imply. Immutable; replaced whole when the stored variants change.</summary>
internal sealed class PaidTextures {
  internal static readonly PaidTextures None = new(
    new Dictionary<string, string>(),
    ""
  );

  internal IReadOnlyDictionary<string, string> Drawn { get; }

  internal string Key { get; }

  private PaidTextures(IReadOnlyDictionary<string, string> drawn, string key) {
    Drawn = drawn;
    Key = key;
  }

  private sealed record Placed(
    string[] Keys,
    Dictionary<string, string> Bindings
  );

  private static readonly ConditionalWeakTable<Block, Placed> PlacedOf = [];

  private static Placed ReadPlaced(Block block) {
    var properties = block
      .BlockEntityBehaviors?.FirstOrDefault(b =>
        b.Name == nameof(ExRightClickConstructable)
      )
      ?.properties;
    return new Placed(
      properties?["placedKeys"].AsArray<string>([]) ?? [],
      properties?["paidTextures"].AsObject<Dictionary<string, string>>(null)
        ?? []
    );
  }

  /// <summary>The bound codes of <paramref name="block"/> as it is drawn when just placed from
  /// <paramref name="stack"/>: each of the construction's <c>placedKeys</c> read from the stack attribute of its
  /// name.</summary>
  /// <param name="block">The variant placed; its construction is read once.</param>
  /// <param name="stack">The stack held; null names nothing.</param>
  /// <returns><see cref="None"/> for a block with no construction or no <c>placedKeys</c>, or a stack naming none of
  /// them.</returns>
  internal static PaidTextures OfStack(Block block, ItemStack? stack) {
    if (stack?.Attributes is not { } attributes)
      return None;
    Placed placed = PlacedOf.GetValue(block, ReadPlaced);
    var stored = new Dictionary<string, string>();
    foreach (string key in placed.Keys)
      if (attributes.GetString(key) is { } value)
        stored[key] = value;
    return stored.Count == 0 ? None : Of(placed.Bindings, stored, block);
  }

  /// <summary>Fills each binding's template from <paramref name="stored"/>, a stored code with its domain
  /// by its path, and keeps the ones whose filled name is a texture of <paramref name="block"/>. Returns <see cref="None"/> when
  /// <paramref name="bindings"/> is empty or none is kept.</summary>
  internal static PaidTextures Of(
    IReadOnlyDictionary<string, string> bindings,
    IReadOnlyDictionary<string, string> stored,
    Block block
  ) {
    var drawn = new Dictionary<string, string>();
    foreach ((string code, string template) in bindings) {
      string filled = template;
      foreach ((string key, string value) in stored)
        filled = filled.Replace(
          "{" + key + "}",
          value[(value.IndexOf(':') + 1)..]
        );
      if (block.Textures != null && block.Textures.ContainsKey(filled))
        drawn[code] = filled;
    }
    if (drawn.Count == 0)
      return None;
    string joined = string.Join(
      ",",
      drawn
        .OrderBy(p => p.Key, StringComparer.Ordinal)
        .Select(p => p.Key + "=" + p.Value)
    );
    return new PaidTextures(drawn, joined);
  }
}

/// <summary>Answers a bound code with its filled texture and every other code as the inner
/// source does.</summary>
internal sealed class PaidTextureSourceOver(
  ITexPositionSource inner,
  IReadOnlyDictionary<string, string> drawn
) : ITexPositionSource {
  public TextureAtlasPosition? this[string textureCode] =>
    inner[drawn.TryGetValue(textureCode, out string? t) ? t : textureCode];

  public Size2i? AtlasSize => inner.AtlasSize;
}
