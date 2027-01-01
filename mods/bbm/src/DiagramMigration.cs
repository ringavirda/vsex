using System.Collections.Generic;
using ExpandedLib.Migrations;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace BaggeBlower;

/// <summary>Turns the diagram of a single casting, held anywhere in a world saved on 1.0.0, into the diagram that
/// holds the casting's pattern.</summary>
public class DiagramMigration : IItemCodeMigration {
  private static readonly string[] Frame =
  [
    "soleplate",
    "crosssole",
    "framehalf",
    "guide",
    "toprail",
    "deck",
  ];

  private static readonly string[] Machinery =
  [
    "throw",
    "crankwheel",
    "rod",
    "crosshead",
    "piston",
    "barrel",
    "cover",
  ];

  /// <inheritdoc/>
  public string Name => "blower casting diagrams";

  /// <inheritdoc/>
  public IEnumerable<(AssetLocation oldCode, AssetLocation newCode)> GetRemaps(
    ICoreServerAPI api
  ) {
    foreach (string part in Frame)
      yield return (Diagram(part), Diagram("blower"));
    foreach (string part in Machinery)
      yield return (Diagram(part), Diagram("machinery"));
  }

  private static AssetLocation Diagram(string type) =>
    new("bbm", "diagram-" + type);
}
