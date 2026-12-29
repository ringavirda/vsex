using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Casting.Beds;

/// <summary>The floor flask's footprint measures, one set per depth, held outside the block so they can be pinned
/// without standing a world up; the cells themselves are the layout files'.</summary>
public static class FloorFlaskLayout {
  /// <summary>Cells along each side of the flask's footprint.</summary>
  public const int Columns = 2;

  /// <summary>How many blocks the floor depth occupies, principal included.</summary>
  public const int CellCount = 4;

  /// <summary>How many blocks the pit depth occupies, principal included.</summary>
  public const int PitCellCount = 12;

  /// <summary>Courses the pit depth is dug, the principal's the highest.</summary>
  public const int PitDepth = 3;

  /// <summary>The floor depth's cells as offsets from the principal in the north frame, the principal included:
  /// the cells a pit holds.</summary>
  public static IReadOnlyCollection<Vec3i> PitCells { get; } =
  [
    .. from x in Enumerable.Range(1 - Columns, Columns)
    from z in Enumerable.Range(0, Columns)
    select new Vec3i(x, 0, z),
  ];

  /// <summary>The pit depth's cells as offsets from the principal in the north frame, the principal included:
  /// the cells a pit flask's pit holds, three courses of four.</summary>
  public static IReadOnlyCollection<Vec3i> PitFlaskCells { get; } =
  [
    .. from y in Enumerable.Range(1 - PitDepth, PitDepth)
    from x in Enumerable.Range(1 - Columns, Columns)
    from z in Enumerable.Range(0, Columns)
    select new Vec3i(x, y, z),
  ];
}
