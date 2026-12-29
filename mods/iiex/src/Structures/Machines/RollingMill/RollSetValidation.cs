using System.Collections.Generic;
using ExpandedLib.Industry.Forming;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Structures.Machines.RollingMill;

/// <summary>
/// Load-time validation of the roll sets: every collectible carrying a
/// <see cref="RollSetSpec.AttributeKey"/> attribute must parse into a valid <see cref="RollSetSpec"/>.
/// </summary>
public static class RollSetValidation {
  /// <summary>
  /// Returns one human-readable error per malformed roll set (empty when all valid). A roll set is any
  /// collectible carrying a <c>rollset</c> attribute; collectibles without one are skipped.
  /// </summary>
  public static List<string> Validate(
    IEnumerable<CollectibleObject> collectibles
  ) {
    var errors = new List<string>();
    foreach (CollectibleObject c in collectibles) {
      var node = c?.Attributes?[RollSetSpec.AttributeKey];
      if (node is not { Exists: true })
        continue; // not a roll set
      if (!RollSetSpec.TryParse(node, out _, out string? error))
        errors.Add($"{c!.Code}: {error}");
    }
    return errors;
  }
}
