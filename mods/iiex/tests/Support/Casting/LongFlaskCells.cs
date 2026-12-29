using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;

namespace IronIndustryExpanded.Tests;

/// <summary>The long flask's cells as its layout gives them, read from the definition.</summary>
internal static class LongFlaskCells {
  /// <summary>Every filler cell of the layout, the principal's not among them.</summary>
  internal static readonly IReadOnlyList<(int X, int Y, int Z)> All =
  [
    .. DefinitionLayouts.Resolved(
      BlockSandCastingLongFlask.Definitions("iiex").Single()
    )["attributes"]!["fillerOffsets"]!.Select(r =>
      ((int)r["x"]!, (int)r["y"]!, (int)r["z"]!)
    ),
  ];

  /// <summary>The drag's 19 fillers: the principal's course and the sunk one.</summary>
  internal static readonly IReadOnlyList<(int X, int Y, int Z)> Drag =
  [
    .. All.Where(c => LongFlaskLayout.IsDragCell(c.X, c.Y)),
  ];
}
