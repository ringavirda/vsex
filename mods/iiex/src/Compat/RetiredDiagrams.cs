using System.Collections.Generic;
using ExpandedLib.Migrations;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.Compat;

/// <summary>Turns the diagrams of 0.7.0 that hold a single pattern or one half of the long flask, held anywhere, into
/// the diagrams that hold their patterns.</summary>
public class RetiredDiagrams : IItemCodeMigration {
  /// <summary>Diagram types: (old, new), without the <c>iiex:diagram-</c> prefix.</summary>
  internal static readonly (string Old, string New)[] Types =
  [
    ("item-longflaskcope", "molten-smallflask"),
    ("item-longflaskdrag", "molten-smallflask"),
    ("item-bushblankbrass", "bearing-plain"),
    ("item-castwallboxmain", "item-structural"),
    ("item-castshaft", "item-gearblank"),
  ];

  /// <inheritdoc/>
  public string Name => "retired diagrams";

  /// <inheritdoc/>
  public IEnumerable<(AssetLocation oldCode, AssetLocation newCode)> GetRemaps(
    ICoreServerAPI api
  ) {
    foreach ((string old, string now) in Types)
      yield return (Diagram(old), Diagram(now));
  }

  private static AssetLocation Diagram(string type) =>
    new("iiex", "diagram-" + type);
}
