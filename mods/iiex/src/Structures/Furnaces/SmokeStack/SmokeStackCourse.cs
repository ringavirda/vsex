using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.SmokeStack;

/// <summary>The courses of a smoke stack's shaft, known from the intake below them: which eight cells are a course,
/// what iron one takes and which count towards the height.</summary>
internal static class SmokeStackCourse {
  /// <summary>The refusal code for an iron over the highest course, resolved through <c>placefailure-</c>.</summary>
  internal const string TooHighCode = "iiex-stack-toohigh";

  /// <summary>The refusal code for a course that lacks a brick.</summary>
  internal const string GapCode = "iiex-stack-gap";

  /// <summary>The refusal code for a small band beside thin hoops.</summary>
  internal const string RoundCode = "iiex-stack-round";

  /// <summary>The refusal code for a thin hoop beside small bands.</summary>
  internal const string SquareCode = "iiex-stack-square";

  /// <summary>The refusal code for a wide iron over a small band.</summary>
  internal const string WideOnBandCode = "iiex-stack-wideonband";

  /// <summary>The refusal code for a wide iron over a thin hoop.</summary>
  internal const string WideOnHoopCode = "iiex-stack-wideonhoop";

  /// <summary>The refusal code for a narrow iron under a wide course.</summary>
  internal const string WideAboveCode = "iiex-stack-wideabove";

  /// <summary>The refusal code for a band beside wide hoops.</summary>
  internal const string WideHoopedCode = "iiex-stack-widehooped";

  /// <summary>The refusal code for a wide hoop beside bands.</summary>
  internal const string WideBandedCode = "iiex-stack-widebanded";

  /// <summary>The refusal code for an iron on a course that wears another.</summary>
  internal const string MixedCode = "iiex-stack-mixed";

  /// <summary>Courses of the least whole chimney.</summary>
  internal const int LeastCourses = 8;

  /// <summary>Courses of the highest chimney.</summary>
  internal const int MostCourses = 16;

  /// <summary>Thin hoop courses that have to stand over a wide hoop before any of them counts.</summary>
  internal const int TaperCourses = 3;

  /// <summary>Height of the lowest course over the intake.</summary>
  internal const int FootCourse = 3;

  private const int LastCourse = FootCourse + MostCourses - 1;

  // The highest an intake is sought under a ring, over the highest course for the refusal there.
  private const int SoughtUnder = 32;

  /// <summary>The open column behind the intake at <paramref name="principal"/>, at the intake's height.</summary>
  /// <param name="intake">The intake's block, for its side.</param>
  internal static BlockPos Column(BlockPos principal, Block intake) {
    Vec3i off = ExOrientation.RotateOffset(
      0,
      0,
      1,
      ExOrientation.AngleFromSide(intake.Variant["side"])
    );
    return principal.AddCopy(off.X, 0, off.Z);
  }

  /// <summary>The shaft of the intake at <paramref name="principal"/>, its bore at the lowest course.</summary>
  /// <param name="intake">The intake's block, for its side.</param>
  internal static CourseRing Shaft(BlockPos principal, Block intake) {
    BlockPos foot = Column(principal, intake).Up(FootCourse);
    return new(foot, foot.Y, principal.Y + LastCourse, false);
  }

  /// <summary>The ring of the smoke stack that holds <paramref name="cell"/>, sought at the floor of each open column beside it.</summary>
  /// <returns>Null when no intake has the cell in its shaft, or the column is blocked or has no floor.</returns>
  internal static (
    CourseRing Ring,
    ICourseRingOwner Owner,
    BlockPos Principal
  )? At(IBlockAccessor blocks, BlockPos cell) {
    BlockPos at = cell.Copy();
    foreach ((int x, int z) in CourseRing.Round) {
      int y = cell.Y;
      while (
        y >= cell.Y - SoughtUnder
        && CourseRing.IsOpenBore(
          blocks.GetBlock(at.Set(cell.X + x, y, cell.Z + z))
        )
      )
        y--;
      // The intake stands beside the lowest open cell.
      y++;
      if (cell.Y - y < FootCourse)
        continue;
      foreach (BlockFacing side in BlockFacing.HORIZONTALS) {
        at.Set(cell.X + x + side.Normali.X, y, cell.Z + z + side.Normali.Z);
        if (
          blocks.GetBlock(at) is BlockSmokeStackIntake intake
          && RingAt(blocks, at, cell) is { } ring
        )
          return (ring, intake, at.Copy());
      }
    }
    return null;
  }

  /// <summary>The <see cref="ICourseRingOwner.RingAt"/> of the intake at <paramref name="principal"/>. Cells over the
  /// highest course are in the ring too, and <see cref="Refusal"/> takes no iron there.</summary>
  internal static CourseRing? RingAt(
    IBlockAccessor blocks,
    BlockPos principal,
    BlockPos cell
  ) {
    BlockPos column = Column(principal, blocks.GetBlock(principal));
    int across = Math.Max(
      Math.Abs(cell.X - column.X),
      Math.Abs(cell.Z - column.Z)
    );
    int up = cell.Y - principal.Y;
    return across == 1 && up is >= FootCourse and <= SoughtUnder
      ? new CourseRing(
        column.UpCopy(up),
        principal.Y + FootCourse,
        principal.Y + LastCourse,
        false
      )
      : null;
  }

  /// <summary>The base course holding <paramref name="cell"/>: the eight cells round the open column at the intake's
  /// height or one of the two above it. One of the lowest course is the intake.</summary>
  /// <returns>The ring of the nearest height under the cell, its bore at the cell's height; null when no intake stands by it.</returns>
  internal static CourseRing? BaseAt(IBlockAccessor blocks, BlockPos cell) {
    BlockPos at = cell.Copy();
    for (int up = 0; up < FootCourse; up++)
      for (int x = -2; x <= 2; x++)
        for (int z = -2; z <= 2; z++) {
          at.Set(cell.X + x, cell.Y - up, cell.Z + z);
          if (blocks.GetBlock(at) is not BlockSmokeStackIntake intake)
            continue;
          BlockPos column = Column(at, intake);
          if (
            Math.Max(Math.Abs(cell.X - column.X), Math.Abs(cell.Z - column.Z)) == 1
          )
            return Base(at, intake, up);
        }
    return null;
  }

  /// <summary>The rectangle of the <see cref="BaseAt"/> course; null where that is null.</summary>
  internal static CourseRect? BaseRect(IBlockAccessor blocks, BlockPos cell) =>
    BaseAt(blocks, cell) is { Bore: var bore }
      ? new CourseRect(bore.X - 1, bore.Z - 1, bore.X + 1, bore.Z + 1)
      : null;

  private static CourseRing Base(BlockPos principal, Block intake, int up) =>
    new(
      Column(principal, intake).Up(up),
      principal.Y,
      principal.Y + FootCourse - 1,
      false
    );

  /// <summary>Gives the banded bricks of the base of an intake just set at <paramref name="principal"/> the kinds
  /// their courses round it have.</summary>
  internal static void SettleBase(
    IWorldAccessor world,
    BlockPos principal,
    Block intake
  ) {
    for (int up = 0; up < FootCourse; up++)
      foreach (
        BlockPos at in Base(principal, intake, up).Cells(principal.Y + up)
      )
        if (world.BlockAccessor.GetBlock(at) is BlockBandedBrick banded)
          banded.Settle(world, at);
  }

  /// <summary>The banded cells of the base of the intake at <paramref name="principal"/>.</summary>
  internal static List<BlockPos> BandedBase(
    IBlockAccessor blocks,
    BlockPos principal,
    Block intake
  ) =>
    [
      .. Enumerable
        .Range(0, FootCourse)
        .SelectMany(up => Base(principal, intake, up).Cells(principal.Y + up))
        .Where(p => BlockBandedBrick.IsInBand(blocks, p)),
    ];

  /// <summary>Every cell of the shaft of the intake at <paramref name="principal"/>, bricks or not.</summary>
  internal static IEnumerable<BlockPos> ShaftCells(
    BlockPos principal,
    Block intake
  ) {
    CourseRing shaft = Shaft(principal, intake);
    return Enumerable
      .Range(shaft.FootY, shaft.LastY - shaft.FootY + 1)
      .SelectMany(shaft.Cells);
  }

  /// <summary>The <see cref="ICourseRingOwner.Refusal"/> of the intake at <paramref name="principal"/>: the iron is
  /// held against the nearest one below it and the nearest above, bare courses passed over.</summary>
  internal static string? Refusal(
    IBlockAccessor blocks,
    BlockPos principal,
    BlockPos cell,
    CourseIron iron
  ) {
    if (RingAt(blocks, principal, cell) is not { } ring)
      return null;
    if (cell.Y > ring.LastY)
      return TooHighCode;
    if (!CourseRing.IsWalledIn(blocks, ring.Bore))
      return GapCode;
    return Beside(blocks, ring, cell.Y, iron);
  }

  /// <summary>The <see cref="Joins"/> of <paramref name="iron"/> on the course at height <paramref name="y"/> with the nearest irons of <paramref name="ring"/> below and above it; <see cref="MixedCode"/> first when a brick of the course wears another iron.</summary>
  internal static string? Beside(
    IBlockAccessor blocks,
    CourseRing ring,
    int y,
    CourseIron iron
  ) {
    if (ring.Cells(y).Any(p => WearsOther(blocks, p, iron)))
      return MixedCode;
    CourseIron below = Enumerable
      .Range(ring.FootY, y - ring.FootY)
      .Reverse()
      .Select(at => IronAt(blocks, ring, at))
      .FirstOrDefault(i => i != CourseIron.None);
    CourseIron above = Enumerable
      .Range(y + 1, ring.LastY - y)
      .Select(at => IronAt(blocks, ring, at))
      .FirstOrDefault(i => i != CourseIron.None);
    return Joins(iron, below, above);
  }

  private static bool WearsOther(
    IBlockAccessor blocks,
    BlockPos cell,
    CourseIron iron
  ) {
    CourseIron worn = BrickUnhoop.Worn(blocks, cell);
    // A lined face is drawn alike under the wide and the narrow iron.
    if (
      blocks.GetBlock(cell)
      is BlockBandedBrick { Kind: BandedBrick.LinedFace }
        or BlockHoopedBrick { Kind: HoopedBrick.LinedFace }
    )
      iron = iron switch {
        CourseIron.SmallBand => CourseIron.Band,
        CourseIron.ThinHoop => CourseIron.Hoop,
        _ => iron,
      };
    return worn != CourseIron.None && worn != iron;
  }

  /// <summary>Why <paramref name="iron"/> does not go between the irons <paramref name="below"/> and
  /// <paramref name="above"/>, <see cref="CourseIron.None"/> for no iron there.</summary>
  /// <returns>The refusal code; null when it fits both.</returns>
  internal static string? Joins(
    CourseIron iron,
    CourseIron below,
    CourseIron above
  ) {
    bool Beside(CourseIron other) => below == other || above == other;
    return iron switch {
      CourseIron.SmallBand when Beside(CourseIron.ThinHoop) => RoundCode,
      CourseIron.ThinHoop when Beside(CourseIron.SmallBand) => SquareCode,
      CourseIron.SmallBand or CourseIron.ThinHoop => above
        is CourseIron.Band
          or CourseIron.Hoop
        ? WideAboveCode
        : null,
      _ when below == CourseIron.SmallBand => WideOnBandCode,
      _ when below == CourseIron.ThinHoop => WideOnHoopCode,
      CourseIron.Band when Beside(CourseIron.Hoop) => WideHoopedCode,
      CourseIron.Hoop when Beside(CourseIron.Band) => WideBandedCode,
      _ => null,
    };
  }

  /// <summary>Courses that count from the foot up: eight bricks under one iron round an open cell, every course under
  /// it the same, and over wide hoops no thin hoop course before the third.</summary>
  /// <param name="shaft">The <see cref="Shaft"/> of the intake; the base under it is not read.</param>
  /// <param name="at">A position to work with, left anywhere.</param>
  /// <returns>0 to <see cref="MostCourses"/>.</returns>
  internal static int Counted(
    IBlockAccessor blocks,
    CourseRing shaft,
    BlockPos at
  ) {
    at.dimension = shaft.Bore.dimension;
    int courses = 0,
      thin = 0;
    bool overHoop = false;
    for (int y = shaft.FootY; y <= shaft.LastY; y++) {
      CourseIron iron = IronAt(blocks, shaft, y, at);
      if (
        iron == CourseIron.None
        || blocks.GetBlock(at.Set(shaft.Bore.X, y, shaft.Bore.Z)).BlockId != 0
      )
        break;
      courses++;
      if (iron == CourseIron.Hoop)
        overHoop = true;
      else if (overHoop && iron == CourseIron.ThinHoop)
        thin++;
    }
    return thin is > 0 and < TaperCourses ? courses - thin : courses;
  }

  /// <summary>Whether the course at height <paramref name="y"/> is eight laid bricks, ironed or not.</summary>
  internal static bool IsLaid(IBlockAccessor blocks, CourseRing ring, int y) =>
    CourseRing.IsWalledIn(blocks, ring.Bore.AddCopy(0, y - ring.Bore.Y, 0));

  /// <summary>The iron all eight bricks of the course at height <paramref name="y"/> wear; none when they differ or
  /// one is bare.</summary>
  internal static CourseIron IronAt(
    IBlockAccessor blocks,
    CourseRing ring,
    int y
  ) => IronAt(blocks, ring, y, ring.Bore.Copy());

  private static CourseIron IronAt(
    IBlockAccessor blocks,
    CourseRing ring,
    int y,
    BlockPos at
  ) {
    CourseIron? all = null;
    foreach ((int x, int z) in CourseRing.Round) {
      at.Set(ring.Bore.X + x, y, ring.Bore.Z + z);
      CourseIron iron = IronOf(blocks.GetBlock(at));
      if (iron == CourseIron.None || all is { } other && other != iron)
        return CourseIron.None;
      all = iron;
    }
    return all ?? CourseIron.None;
  }

  private static CourseIron IronOf(Block block) =>
    block switch {
      BlockHoopedBrick { Kind: HoopedBrick.LinedFace } => CourseIron.None,
      BlockHoopedBrick hooped => HoopedBrick.IsThin(hooped.Kind)
        ? CourseIron.ThinHoop
        : CourseIron.Hoop,
      BlockBandedBrick banded when BandedBrick.IsThin(banded.Kind) =>
        CourseIron.SmallBand,
      BlockBandedBrick banded when !BandedBrick.IsLined(banded.Kind) =>
        CourseIron.Band,
      _ => CourseIron.None,
    };
}
