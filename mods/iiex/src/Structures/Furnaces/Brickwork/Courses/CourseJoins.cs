using System.Collections.Generic;
using System.Linq;
using IronIndustryExpanded.Structures.Furnaces.SmokeStack;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;

/// <summary>The form a course is drawn in, read off the irons of its ring.</summary>
internal enum CourseForm {
  /// <summary>The iron's own kinds.</summary>
  Straight,

  /// <summary>Four square steps from the wide shaft to the narrow one.</summary>
  Steps,

  /// <summary>The lower half of the round taper.</summary>
  TaperFoot,

  /// <summary>The upper half of the round taper.</summary>
  TaperHead,

  /// <summary>The corbelled end of a square shaft.</summary>
  Head,
}

/// <summary>How the courses of a smoke stack's shaft, or of a ring with no owner, join those they stand on.</summary>
internal static class CourseJoins {
  /// <summary>The form of each course, from the foot up.</summary>
  /// <param name="irons">The irons from the foot up, bare courses left out.</param>
  /// <param name="open">Whether the course at an index of <paramref name="irons"/> ends the shaft, see <see cref="CourseForm.Head"/>.</param>
  internal static CourseForm[] Forms(
    IReadOnlyList<CourseIron> irons,
    System.Func<int, bool> open
  ) {
    CourseIron Under(int i) => i < 0 ? CourseIron.None : irons[i];
    return
    [
      .. irons.Select(
        (iron, i) =>
          (iron, Under(i - 1)) switch
          {
            (CourseIron.SmallBand, CourseIron.None or CourseIron.Band) =>
              CourseForm.Steps,
            (CourseIron.SmallBand, _) when open(i) => CourseForm.Head,
            (CourseIron.ThinHoop, CourseIron.Band) => CourseForm.Steps,
            (CourseIron.ThinHoop, CourseIron.Hoop) => CourseForm.TaperFoot,
            (CourseIron.ThinHoop, CourseIron.ThinHoop)
              when Under(i - 2) == CourseIron.Hoop => CourseForm.TaperHead,
            _ => CourseForm.Straight,
          }
      ),
    ];
  }

  /// <summary>Whether the release has the kinds the forms are drawn in.</summary>
  internal static bool Ships(IWorldAccessor world) =>
    world.GetBlock(
      new AssetLocation(
        BandedBrick.Code(BandedBrick.Step, BandedBrick.Bricks[0], "n")
      )
    ) != null;

  /// <summary>Exchanges every narrow brick of the ring holding <paramref name="cell"/> for the kind its course's form
  /// gives; server only. A kind the release withholds leaves the straight one; a course that is not whole is left as it is.</summary>
  /// <returns>Whether the cell is in a ring whose courses join.</returns>
  internal static bool Draw(IWorldAccessor world, BlockPos cell) {
    IBlockAccessor blocks = world.BlockAccessor;
    if (
      world.Side != EnumAppSide.Server
      || CourseRing.Joining(blocks, cell) is not { } ring
    )
      return false;
    List<(int Y, CourseIron Iron)> courses =
    [
      .. Enumerable
        .Range(ring.FootY, ring.LastY - ring.FootY + 1)
        .Select(y => (y, SmokeStackCourse.IronAt(blocks, ring, y)))
        .Where(c => c.Item2 != CourseIron.None),
    ];
    CourseForm[] forms = Forms(
      [.. courses.Select(c => c.Iron)],
      i => IsOpenAbove(blocks, ring, courses[i].Y)
    );
    for (int i = 0; i < courses.Count; i++)
      if (courses[i].Iron is CourseIron.SmallBand or CourseIron.ThinHoop)
        foreach (BlockPos at in ring.Cells(courses[i].Y))
          Exchange(world, ring, at, forms[i]);
    return true;
  }

  // Nothing stands on the course and no upright flue ends in it.
  private static bool IsOpenAbove(
    IBlockAccessor blocks,
    CourseRing ring,
    int y
  ) =>
    blocks.GetBlock(ring.Bore.AddCopy(0, y - ring.Bore.Y, 0)).BlockId == 0
    && !ring.Cells(y + 1).Any(p => CourseRing.IsBrick(blocks, p));

  private static void Exchange(
    IWorldAccessor world,
    CourseRing ring,
    BlockPos at,
    CourseForm form
  ) {
    Block block = world.BlockAccessor.GetBlock(at);
    System.Func<string, string, string>? code = block switch {
      BlockHoopedBrick hooped => (kind, side) =>
        HoopedBrick.Code(kind, hooped.Brick, side),
      BlockBandedBrick banded => (kind, side) =>
        BandedBrick.Code(kind, banded.Brick, side),
      _ => null,
    };
    if (code == null)
      return;
    (bool corner, string side) = ring.Place(at);
    Block? next =
      world.GetBlock(new AssetLocation(code(KindOf(form, corner), side)))
      ?? world.GetBlock(
        new AssetLocation(code(KindOf(CourseForm.Straight, corner), side))
      );
    if (next == null || next.BlockId == block.BlockId)
      return;
    world.BlockAccessor.ExchangeBlock(next.BlockId, at);
    world.BlockAccessor.MarkBlockDirty(at);
  }

  private static string KindOf(CourseForm form, bool corner) =>
    form switch {
      CourseForm.Steps => corner ? BandedBrick.StepCorner : BandedBrick.Step,
      CourseForm.Head => corner ? BandedBrick.HeadCorner : BandedBrick.Head,
      CourseForm.TaperFoot => corner
        ? HoopedBrick.Taper1Corner
        : HoopedBrick.Taper1,
      CourseForm.TaperHead => corner
        ? HoopedBrick.Taper2Corner
        : HoopedBrick.Taper2,
      _ => corner ? BandedBrick.ThinCorner : BandedBrick.Thin,
    };
}
