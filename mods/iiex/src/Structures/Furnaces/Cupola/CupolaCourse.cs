using System.Collections.Generic;
using System.Linq;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Cupola;

/// <summary>The irons of a cupola's nine courses, y0 to y8 over the hearth's principal. One kind, hooped or banded,
/// goes on the whole furnace; it is read off the courses and never saved.</summary>
internal static class CupolaCourse {
  private const int Courses = 9;

  // The one chimney course that is a single cell, over the shaft.
  private const int Top = 8;

  /// <summary>Whether any course over the hearth at <paramref name="hearth"/> wears a hoop, and whether any wears a
  /// band.</summary>
  internal static (bool Hooped, bool Banded) Kind(
    IBlockAccessor blocks,
    BlockPos hearth
  ) {
    bool hooped = false,
      banded = false;
    for (int y = 0; y < Courses; y++) {
      foreach (BlockPos at in Cells(hearth, y))
        switch (BrickUnhoop.Worn(blocks, at)) {
          case CourseIron.Hoop or CourseIron.ThinHoop:
            hooped = true;
            break;
          case CourseIron.Band or CourseIron.SmallBand:
            banded = true;
            break;
        }
    }
    return (hooped, banded);
  }

  /// <summary>What the furnace over the hearth at <paramref name="hearth"/> lacks in irons, as the line naming it:
  /// hoops and bands both worn, or courses with a cell that wears none.</summary>
  /// <param name="from">The lowest course asked for a bare cell, from 0.</param>
  /// <param name="below">The course above the highest asked.</param>
  /// <returns>The line, localised, its count over all nine courses; null when the two are not mixed and every course
  /// asked wears an iron.</returns>
  internal static string? IronLine(
    IBlockAccessor blocks,
    BlockPos hearth,
    int from = 0,
    int below = Courses
  ) {
    (bool hooped, bool banded) = Kind(blocks, hearth);
    if (hooped && banded)
      return Lang.Get(IiexLang.CupolaInfoIronmixed);
    bool Bare(int y) =>
      Cells(hearth, y)
        .Any(at => BrickUnhoop.Worn(blocks, at) == CourseIron.None);
    if (!Enumerable.Range(from, below - from).Any(Bare))
      return null;
    if (!hooped && !banded)
      return Lang.Get(IiexLang.CupolaInfoNoiron, Courses);
    return Lang.Get(
      hooped
        ? IiexLang.CupolaInfoHoopsmissing
        : IiexLang.CupolaInfoBandsmissing,
      Enumerable.Range(0, Courses).Count(Bare),
      Courses
    );
  }

  private static IReadOnlyList<BlockPos> Cells(BlockPos hearth, int y) {
    CourseRing ring = Ring(hearth.UpCopy(y));
    return y == Top ? [ring.Bore] : [.. ring.Cells(ring.Bore.Y)];
  }

  /// <summary>The ring round the column at <paramref name="bore"/>.</summary>
  internal static CourseRing Ring(BlockPos bore) =>
    new(bore, bore.Y, bore.Y, false);

  /// <summary>Why the laid course round <paramref name="bore"/> does not take <paramref name="iron"/>.</summary>
  /// <returns>The refusal code, resolved through <c>placefailure-</c>; null when it takes the iron.</returns>
  internal static string? LaidRefusal(
    IBlockAccessor blocks,
    BlockPos hearth,
    BlockPos bore,
    CourseIron iron
  ) {
    if (BodyRefusal(blocks, hearth, iron) is { } refused)
      return refused;
    var cells = Ring(bore).Cells(bore.Y);
    if (!cells.All(p => IsBrick(blocks.GetBlock(p))))
      return "iiex-cupola-incomplete";
    if (cells.All(p => BrickUnhoop.Worn(blocks, p) == iron))
      return iron == CourseIron.Hoop
        ? Structures.Furnaces.Brickwork.Courses.ItemHoop.AlreadyHoopedCode
        : Structures.Furnaces.BlastFurnace.BlockColdBlastTop.BandedCode;
    return null;
  }

  /// <summary>Why a course of the hearth part or of the top part's body does not take
  /// <paramref name="iron"/>.</summary>
  /// <param name="built">Whether the part is finished.</param>
  /// <param name="worn">The iron the course wears.</param>
  /// <returns>The refusal code; null when it takes the iron.</returns>
  internal static string? PartRefusal(
    IBlockAccessor blocks,
    BlockPos hearth,
    bool built,
    CourseIron worn,
    CourseIron iron
  ) {
    if (!built)
      return "iiex-cupola-unbuilt";
    if (BodyRefusal(blocks, hearth, iron) is { } refused)
      return refused;
    if (worn != iron)
      return null;
    return iron == CourseIron.Hoop
      ? Structures.Furnaces.Brickwork.Courses.ItemHoop.AlreadyHoopedCode
      : Structures.Furnaces.BlastFurnace.BlockColdBlastTop.BandedCode;
  }

  /// <summary>Why a course of the chimney does not take <paramref name="iron"/>.</summary>
  /// <param name="built">Whether the top part is finished.</param>
  /// <param name="worn">The iron the course wears.</param>
  /// <param name="belowBare">Whether the course is the upper one and the lower one wears no iron.</param>
  /// <returns>The refusal code; null when it takes the iron.</returns>
  internal static string? ChimneyRefusal(
    IBlockAccessor blocks,
    BlockPos hearth,
    bool built,
    CourseIron worn,
    CourseIron iron,
    bool belowBare
  ) {
    if (!built)
      return "iiex-cupola-unbuilt";
    if (iron == CourseIron.Hoop)
      return "iiex-cupola-chimneyhoop";
    if (iron == CourseIron.Band)
      return "iiex-cupola-chimneyband";
    (bool hooped, bool banded) = Kind(blocks, hearth);
    if (iron == CourseIron.SmallBand && hooped)
      return "iiex-cupola-hooped";
    if (iron == CourseIron.ThinHoop && banded)
      return "iiex-cupola-banded";
    if (worn == iron)
      return iron == CourseIron.ThinHoop
        ? Structures.Furnaces.Brickwork.Courses.ItemHoop.AlreadyHoopedCode
        : Structures.Furnaces.BlastFurnace.BlockColdBlastTop.BandedCode;
    return belowBare ? "iiex-cupola-below" : null;
  }

  // The irons the body never takes, and the other kind than the furnace wears.
  private static string? BodyRefusal(
    IBlockAccessor blocks,
    BlockPos hearth,
    CourseIron iron
  ) {
    if (iron == CourseIron.ThinHoop)
      return "iiex-cupola-bodythinhoop";
    if (iron == CourseIron.SmallBand)
      return "iiex-cupola-bodysmallband";
    (bool hooped, bool banded) = Kind(blocks, hearth);
    if (iron == CourseIron.Band && hooped)
      return "iiex-cupola-hooped";
    if (iron == CourseIron.Hoop && banded)
      return "iiex-cupola-banded";
    return null;
  }

  /// <summary>Whether a block is brick a course can be laid of, bare, lined or ironed.</summary>
  internal static bool IsBrick(Block block) =>
    block is BlockBandedBrick or BlockHoopedBrick
    || BandedBrick.BrickOf(block.Code.Path) != null;
}
