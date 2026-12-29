using System.Collections.Generic;
using Vintagestory.API.Common;

namespace ExpandedLib.Industry.Casting;

/// <summary>Recognition and load-time validation of mold patterns.</summary>
public static class CastingPatterns {
  /// <summary>Whether <paramref name="collectible"/> is a mold pattern: an item, of any domain and code, that a
  /// casting job names as its <c>needs.tool</c>. False for null and for every block.</summary>
  public static bool IsPattern(CollectibleObject? collectible) =>
    collectible is not null and not Block && CastingWork.Names(collectible);

  private const string MoldAttribute = "mold";

  private const string CastsNothing =
    "the mold attribute casts nothing, write a casting job, see Extending-Processes (A pattern for a station)";

  /// <summary>Reports every item and block that carries a <c>mold</c> attribute, which nothing reads: what a pattern
  /// casts is written in casting jobs (<see cref="CastingWork"/>).</summary>
  /// <param name="collectibles">The loaded collectibles; null entries are skipped.</param>
  /// <returns>One <c>code: error</c> line for each, whether or not a casting job names it.</returns>
  public static List<string> Validate(
    IEnumerable<CollectibleObject?> collectibles
  ) {
    var errors = new List<string>();
    foreach (CollectibleObject? c in collectibles) {
      if (c?.Attributes?[MoldAttribute] is not { Exists: true })
        continue;
      string error =
        c is Block ? "a pattern must be an item, not a block" : CastsNothing;
      errors.Add($"{c.Code}: {error}");
    }
    return errors;
  }
}
