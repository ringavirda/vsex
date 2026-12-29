using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;

namespace IronIndustryExpanded.Tests;

/// <summary>The floor flask's cells at each depth as its layout files give them, read from the definition.</summary>
internal static class FloorFlaskCells {
  /// <summary>The floor depth's fillers, the principal's not among them.</summary>
  internal static readonly IReadOnlyList<(int X, int Y, int Z)> Floor = Of(
    "*-floor-*"
  );

  /// <summary>The pit depth's fillers, the principal's not among them.</summary>
  internal static readonly IReadOnlyList<(int X, int Y, int Z)> Pit = Of(
    "*-pit-*"
  );

  private static IReadOnlyList<(int X, int Y, int Z)> Of(string type) =>
    [
      .. DefinitionLayouts.Resolved(
        BlockSandCastingFloorFlask.Definitions("iiex").Single()
      )["attributesByType"]![type]!["fillerOffsets"]!.Select(r =>
        ((int)r["x"]!, (int)r["y"]!, (int)r["z"]!)
      ),
    ];
}
