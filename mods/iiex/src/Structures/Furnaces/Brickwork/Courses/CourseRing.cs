using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Structures;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;
using IronIndustryExpanded.Structures.Furnaces.SmokeStack;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;

/// <summary>A hearth that owns the rings of bricks round the open column above it; implemented by the hearth's block.</summary>
public interface ICourseRingOwner {
  /// <summary>The ring of this hearth that holds <paramref name="cell"/>.</summary>
  /// <param name="principal">The hearth's principal cell.</param>
  /// <param name="cell">A cell beside an open cell above the hearth.</param>
  /// <returns>The ring at the height of <paramref name="cell"/>; null when the cell is in no ring of this hearth.</returns>
  CourseRing? RingAt(IBlockAccessor blocks, BlockPos principal, BlockPos cell);

  /// <summary>Why the course of this hearth's ring holding <paramref name="cell"/> does not take <paramref name="iron"/>; changes nothing.</summary>
  /// <param name="principal">The hearth's principal cell.</param>
  /// <returns>The refusal code, resolved through <c>placefailure-</c>; null when it takes the iron.</returns>
  string? Refusal(
    IBlockAccessor blocks,
    BlockPos principal,
    BlockPos cell,
    CourseIron iron
  );

  /// <summary>A course of this hearth's ring was laid, broken, ironed or stripped: checks the structure at once. Server only.</summary>
  /// <param name="principal">The hearth's principal cell.</param>
  void CourseChanged(IWorldAccessor world, BlockPos principal) =>
    (
      world.BlockAccessor.GetBlockEntity(principal)
      as BlockEntityMultiblockStructure
    )?.CheckStructure();
}

/// <summary>A course of eight cells round an open cell, and the column of courses it stands in.</summary>
/// <param name="Bore">The open cell in the middle: x and z of the column, y of this course.</param>
/// <param name="FootY">The y of the column's lowest course.</param>
/// <param name="LastY">The y of the column's highest course.</param>
/// <param name="Narrow">Whether the column takes the small irons only.</param>
public sealed record CourseRing(
  BlockPos Bore,
  int FootY,
  int LastY,
  bool Narrow
) {
  private const int Depth = 18;

  internal static readonly (int X, int Z)[] Round =
  [
    (-1, -1),
    (0, -1),
    (1, -1),
    (-1, 0),
    (1, 0),
    (-1, 1),
    (0, 1),
    (1, 1),
  ];

  /// <summary>The eight cells round the column at height <paramref name="y"/>.</summary>
  public IReadOnlyList<BlockPos> Cells(int y) =>
    [.. Round.Select(o => Bore.AddCopy(o.X, y - Bore.Y, o.Z))];

  /// <summary>The shape <paramref name="cell"/> has in the ring, from its x and z alone.</summary>
  /// <param name="cell">A cell of the ring, at any height.</param>
  /// <returns>Whether it is a corner, and its side letter of <see cref="BandedBrick.Sides"/>: a face cell's outer side, or the side a corner block turned to it carries (<c>n</c> north east, <c>w</c> north west, <c>s</c> south west, <c>e</c> south east).</returns>
  /// <exception cref="ArgumentException"><paramref name="cell"/> is not one of the eight round the column.</exception>
  public (bool Corner, string Side) Place(BlockPos cell) =>
    (cell.X - Bore.X, cell.Z - Bore.Z) switch {
      (0, -1) => (false, "n"),
      (-1, 0) => (false, "w"),
      (0, 1) => (false, "s"),
      (1, 0) => (false, "e"),
      (1, -1) => (true, "n"),
      (-1, -1) => (true, "w"),
      (-1, 1) => (true, "s"),
      (1, 1) => (true, "e"),
      _ => throw new ArgumentException($"{cell} is not in the ring of {Bore}."),
    };

  /// <summary>The ring holding <paramref name="cell"/>: that of the nearest <see cref="ICourseRingOwner"/> under a cell beside it that holds air, charge or a flue, else that of a puddling hearth or a smoke stack whose chimney it is in, else a course of exactly eight bricks round an open cell, air or an upright flue.</summary>
  /// <returns>The ring at the height of <paramref name="cell"/>; null when the cell is in none. A ring with no owner is never <see cref="Narrow"/>.</returns>
  public static CourseRing? At(IBlockAccessor blocks, BlockPos cell) =>
    Owned(blocks, cell) ?? Free(blocks, cell);

  /// <summary>As <see cref="At"/>, for the rings of an owner only.</summary>
  internal static CourseRing? Owned(IBlockAccessor blocks, BlockPos cell) =>
    Nearest(blocks, cell)?.Ring;

  /// <summary>As <see cref="At"/>, for the rings whose courses join by <see cref="CourseJoins"/>: a smoke stack's, and those with no owner.</summary>
  internal static CourseRing? Joining(IBlockAccessor blocks, BlockPos cell) =>
    Nearest(blocks, cell) is { } found
      ? found.Owner is BlockSmokeStackIntake
        ? found.Ring
        : null
      : Free(blocks, cell);

  /// <summary>The <see cref="ICourseRingOwner.Refusal"/> of the owner whose ring <see cref="Owned"/> gives, else that of <see cref="FreeRefusal"/>.</summary>
  /// <returns>Null when the ring takes the iron, or the cell is in none.</returns>
  internal static string? Refusal(
    IWorldAccessor world,
    BlockPos cell,
    CourseIron iron
  ) =>
    Nearest(world.BlockAccessor, cell) is { } found
      ? found.Owner.Refusal(world.BlockAccessor, found.Principal, cell, iron)
      : FreeRefusal(world, cell, iron)?.Code;

  /// <summary>Tells the owner of the ring holding <paramref name="cell"/> that the course changed, see <see cref="ICourseRingOwner.CourseChanged"/>; nothing on the client or for a cell in no owner's ring.</summary>
  internal static void Changed(IWorldAccessor world, BlockPos cell) {
    if (
      world.Side == EnumAppSide.Server
      && Nearest(world.BlockAccessor, cell) is { } found
    )
      found.Owner.CourseChanged(world, found.Principal);
  }

  /// <summary>Why the ring with no owner that holds <paramref name="cell"/> does not take <paramref name="iron"/> by <see cref="SmokeStackCourse.Joins"/>, and the eight cells of the course.</summary>
  /// <returns>Null when it takes the iron, the cell is in no such ring, or the release withholds the kinds its courses join by.</returns>
  internal static (List<BlockPos> Course, string Code)? FreeRefusal(
    IWorldAccessor world,
    BlockPos cell,
    CourseIron iron
  ) {
    IBlockAccessor blocks = world.BlockAccessor;
    return
      CourseJoins.Ships(world)
      && Owned(blocks, cell) == null
      && Free(blocks, cell) is { } ring
      && SmokeStackCourse.Beside(blocks, ring, cell.Y, iron) is { } code
      ? ([.. ring.Cells(cell.Y)], code)
      : null;
  }

  // An owner's bore may hold charge or a flue; a free ring's is air.
  private static (
    CourseRing Ring,
    ICourseRingOwner Owner,
    BlockPos Principal
  )? Nearest(IBlockAccessor blocks, BlockPos cell) {
    (CourseRing, ICourseRingOwner, BlockPos)? nearest = null;
    int height = Depth + 1;
    foreach ((int x, int z) in Round) {
      BlockPos bore = cell.AddCopy(x, 0, z);
      if (
        !IsOpen(blocks, bore)
        && blocks.GetBlock(bore) is not (BlockChargePile or BlockBrickFlue)
      )
        continue;
      for (int down = 1; down < height; down++) {
        BlockPos at = bore.DownCopy(down);
        Block block = blocks.GetBlock(at);
        BlockPos principal =
          block is BlockStructureFiller
          && blocks.GetBlockEntity(at)
            is BlockEntityStructureFiller { Principal: { } of }
            ? of
            : at;
        if (principal != at)
          block = blocks.GetBlock(principal);
        if (block is not ICourseRingOwner owner)
          continue;
        if (owner.RingAt(blocks, principal, cell) is { } ring) {
          nearest = (ring, owner, principal);
          height = down;
        }
        break;
      }
    }
    return nearest
      ?? PuddlingCourse.At(blocks, cell)
      ?? SmokeStackCourse.At(blocks, cell);
  }

  /// <summary>Whether a ring is closed round <paramref name="block"/> as round an open cell: air, or a flue standing upright.</summary>
  internal static bool IsOpenBore(Block block) =>
    block.BlockId == 0 || BlockBrickFlue.IsUpright(block);

  /// <summary>Whether all eight cells round <paramref name="bore"/> at its level hold brick, laid, hooped or banded.</summary>
  internal static bool IsWalledIn(IBlockAccessor blocks, BlockPos bore) =>
    Round.All(o => IsBrick(blocks, bore.AddCopy(o.X, 0, o.Z)));

  /// <summary>The kind and side a brick of <paramref name="cell"/> takes in this ring, the same names in the banded and the hooped family.</summary>
  internal (string Kind, string Side) Wears(BlockPos cell, bool thin) {
    (bool corner, string side) = Place(cell);
    return corner
      ? (thin ? BandedBrick.ThinCorner : BandedBrick.Corner, side)
      : (thin ? BandedBrick.Thin : BandedBrick.Face, side);
  }

  private static CourseRing? Free(IBlockAccessor blocks, BlockPos cell) {
    foreach ((int x, int z) in Round) {
      BlockPos bore = cell.AddCopy(x, 0, z);
      if (!IsCourse(blocks, bore))
        continue;
      int foot = 0,
        last = 0;
      while (IsFreeCourse(blocks, bore.AddCopy(0, foot - 1, 0)))
        foot--;
      while (IsFreeCourse(blocks, bore.AddCopy(0, last + 1, 0)))
        last++;
      return new CourseRing(bore, bore.Y + foot, bore.Y + last, false);
    }
    return null;
  }

  // A furnace's square that overlaps the course holds one of its corners.
  private static bool IsFreeCourse(IBlockAccessor blocks, BlockPos bore) =>
    IsCourse(blocks, bore)
    && Round
      .Where(o => o.X != 0 && o.Z != 0)
      .Select(o => bore.AddCopy(o.X, 0, o.Z))
      .All(p =>
        Owned(blocks, p) == null && ColdBlastCourse.At(blocks, p) == null
      );

  private static bool IsOpen(IBlockAccessor blocks, BlockPos pos) =>
    blocks.GetBlock(pos).BlockId == 0;

  private static bool IsCourse(IBlockAccessor blocks, BlockPos bore) {
    if (!IsOpenBore(blocks.GetBlock(bore)))
      return false;
    IReadOnlyList<BlockPos> cells = new CourseRing(
      bore,
      bore.Y,
      bore.Y,
      false
    ).Cells(bore.Y);
    return BrickCourse.Find(cells[0], p => IsBrick(blocks, p))
        is { Count: 8 } course
      && course.All(cells.Contains);
  }

  /// <summary>Whether a course has a brick at <paramref name="pos"/>: laid, hooped or banded, or a fitting between them.</summary>
  internal static bool IsBrick(IBlockAccessor blocks, BlockPos pos) {
    return IsBrick(blocks.GetBlock(pos))
      || BlockHoopedBrick.IsFittingCell(blocks, pos);
  }

  /// <summary>Whether <paramref name="block"/> is a brick: laid, hooped or banded.</summary>
  internal static bool IsBrick(Block block) =>
    block is BlockBandedBrick or BlockHoopedBrick
    || BandedBrick.BrickOf(block.Code.Path) != null;
}
