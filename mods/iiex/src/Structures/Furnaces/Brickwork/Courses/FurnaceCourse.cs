using System.Collections.Generic;
using System.Linq;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Func = System.Func<Vintagestory.API.MathTools.BlockPos, bool>;

namespace IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;

/// <summary>Which cells a course iron reads: a furnace's own, or those of the bricks beside the click.</summary>
internal static class FurnaceCourse {
  /// <summary>The course a held iron reads from <paramref name="pos"/>: where a cold blast hearth's layout holds
  /// the cell, the cells of that course <paramref name="member"/> accepts; elsewhere what <paramref name="find"/>
  /// returns, no furnace's cell taken into it.</summary>
  /// <param name="member">Whether the cell at a position is one the iron's course holds.</param>
  /// <param name="find">The search from <paramref name="pos"/> by neighbours, given which cells are a cold blast
  /// furnace's or in an owner's <see cref="CourseRing"/> and so belong to another course.</param>
  /// <returns>The cells; what <paramref name="find"/> returns where no hearth holds the cell.</returns>
  public static List<BlockPos>? ForIron(
    IBlockAccessor blocks,
    BlockPos pos,
    Func member,
    System.Func<Func, List<BlockPos>?> find
  ) =>
    ColdBlastCourse.At(blocks, pos) is { } drawn
      ? [.. drawn.Where(member)]
      : find(p =>
        ColdBlastCourse.At(blocks, p) != null
        || CourseRing.Owned(blocks, p) != null
      );
}
