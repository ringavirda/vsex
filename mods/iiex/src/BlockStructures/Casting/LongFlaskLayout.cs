using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Casting;

/// <summary>The long flask's 2x5 footprint measures, held outside the block so they can be pinned without
/// standing a world up; the cells themselves are the layout file's.</summary>
public static class LongFlaskLayout {
  /// <summary>How many blocks the station occupies, principal included.</summary>
  public const int CellCount = Columns * Rows;

  /// <summary>Blocks across the flask.</summary>
  public const int Columns = 2;

  /// <summary>Blocks along the flask, the launder cell's row included.</summary>
  public const int Rows = 5;

  /// <summary>How many blocks of the course sunk below the principal's the drag stands in, one under each of
  /// the flask's cells; they must be dug out before the flask is placed.</summary>
  public const int PitCellCount = CellCount;

  /// <summary>How many fillers the drag has: its cells in the principal's course, less the principal, and the
  /// sunk course.</summary>
  public const int DragFillerCount = CellCount - 1 + PitCellCount;

  /// <summary>Height in voxels of the drag's rim in the principal cell's frame: the ground the flask is sunk in, level with its floor.</summary>
  public const float Rim = 0f;

  /// <summary>The longest lane a filling may draw, in voxels: the flask's length less its end walls and the runner
  /// box's seat.</summary>
  public const int MaxLaneLength = Rows * 16 - 10;

  /// <summary>The ten cells of the sunk course as offsets from the principal in the north frame: the cells a
  /// pit holds, one deep; the principal's course stands above it.</summary>
  public static IReadOnlyCollection<Vec3i> PitCells { get; } =
  [
    .. from x in Enumerable.Range(1 - Columns, Columns)
    from z in Enumerable.Range(0, Rows)
    select new Vec3i(x, -1, z),
  ];

  /// <summary>Whether the layout cell at north-frame offset (<paramref name="x"/>, <paramref name="y"/>) belongs
  /// to the drag: the flask's columns, in the principal's course and the sunk one. Every other cell is the
  /// cope's.</summary>
  /// <param name="x">The cell's offset along the flask's width; 0 or negative.</param>
  /// <param name="y">The cell's offset in height; 0 for the principal's course, -1 for the sunk one.</param>
  public static bool IsDragCell(int x, int y) => y <= 0 && x > -Columns;
}
