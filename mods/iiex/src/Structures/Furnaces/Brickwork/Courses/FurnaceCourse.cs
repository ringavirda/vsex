using System.Collections.Generic;
using System.Linq;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.SmokeStack;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Func = System.Func<Vintagestory.API.MathTools.BlockPos, bool>;

namespace IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;

/// <summary>Which cells a course iron reads: those a furnace or a smoke stack's base draws, or those of the bricks
/// beside the click.</summary>
internal static class FurnaceCourse {
  /// <summary>The course a held iron reads from <paramref name="pos"/>: where <see cref="Drawn"/> has a course,
  /// the cells of it <paramref name="member"/> accepts; elsewhere what <paramref name="find"/> returns, no drawn cell
  /// taken into it.</summary>
  /// <param name="member">Whether the cell at a position is one the iron's course holds.</param>
  /// <param name="find">The search from <paramref name="pos"/> by neighbours, given which cells are of a drawn
  /// course or in an owner's <see cref="CourseRing"/> and so belong to another course.</param>
  /// <returns>The cells; what <paramref name="find"/> returns where no course is drawn.</returns>
  public static List<BlockPos>? ForIron(
    IBlockAccessor blocks,
    BlockPos pos,
    Func member,
    System.Func<Func, List<BlockPos>?> find
  ) =>
    Drawn(blocks, pos) is { } drawn
      ? [.. drawn.Where(member)]
      : find(p =>
        Drawn(blocks, p) != null || CourseRing.Owned(blocks, p) != null
      );

  /// <summary>The course a cold blast hearth or a smoke stack's intake draws at the height of <paramref name="pos"/>,
  /// openings included.</summary>
  /// <returns>The cells, whatever stands in them; null when neither draws the cell.</returns>
  public static List<BlockPos>? Drawn(IBlockAccessor blocks, BlockPos pos) =>
    ColdBlastCourse.At(blocks, pos)
    ?? (
      SmokeStackCourse.BaseAt(blocks, pos) is { } ring
        ? [.. ring.Cells(pos.Y)]
        : null
    );
}
