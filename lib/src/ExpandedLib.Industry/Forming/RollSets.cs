using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Vintagestory.API.Common;

namespace ExpandedLib.Industry.Forming;

/// <summary>A collectible that is a roll set, with the spec its <c>rollset</c> attribute carries.</summary>
/// <param name="Item">The collectible, of any domain.</param>
/// <param name="Spec">Its parsed spec.</param>
public sealed record RollSetItem(CollectibleObject Item, RollSetSpec Spec) {
  /// <summary>The collectible's full code.</summary>
  public string Code => Item.Code.ToString();
}

/// <summary>The roll sets of a world: every collectible whose <c>rollset</c> attribute parses.</summary>
public static class RollSets {
  private static readonly ConditionalWeakTable<
    IWorldAccessor,
    RollSetItem[]
  > Read = new();

  /// <summary>The roll sets of <paramref name="world"/>, in the order of its collectibles, which is the creative
  /// inventory's. Read on the first call and kept for the world, so the collectibles must all be registered by
  /// then.</summary>
  /// <param name="world">The world whose collectibles are read.</param>
  /// <returns>The sets; empty when the world has none. A collectible with no <c>rollset</c> attribute, or a
  /// malformed one, is left out.</returns>
  public static IReadOnlyList<RollSetItem> Of(IWorldAccessor world) =>
    Read.GetValue(world, Scan);

  /// <summary>The spec of the first roll set of <paramref name="world"/> in <paramref name="family"/>; null for
  /// none.</summary>
  /// <param name="world">The world whose collectibles are read.</param>
  /// <param name="family">A roller family, as <see cref="RollSetSpec.Family"/>.</param>
  public static RollSetSpec? SpecOf(IWorldAccessor world, string family) =>
    Of(world).FirstOrDefault(s => s.Spec.Family == family)?.Spec;

  private static RollSetItem[] Scan(IWorldAccessor world) {
    var sets = new List<RollSetItem>();
    foreach (CollectibleObject collectible in world.Collectibles)
      if (
        collectible?.Code != null
        && RollSetSpec.TryParse(
          collectible.Attributes?[RollSetSpec.AttributeKey],
          out RollSetSpec? spec,
          out _
        )
      )
        sets.Add(new RollSetItem(collectible, spec!));
    return [.. sets];
  }
}
