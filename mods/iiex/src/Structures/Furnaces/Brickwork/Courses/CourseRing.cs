using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Structures;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;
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

  /// <summary>The ring holding <paramref name="cell"/>: that of the nearest <see cref="ICourseRingOwner"/> under a cell beside it that holds air, charge or a flue, else that of a puddling hearth whose chimney it is in, else a course of exactly eight bricks round an open cell, air or an upright flue.</summary>
  /// <returns>The ring at the height of <paramref name="cell"/>; null when the cell is in none. A ring with no owner is never <see cref="Narrow"/>.</returns>
  public static CourseRing? At(IBlockAccessor blocks, BlockPos cell) =>
    Owned(blocks, cell) ?? Free(blocks, cell);

  /// <summary>As <see cref="At"/>, for the rings of an owner only.</summary>
  internal static CourseRing? Owned(IBlockAccessor blocks, BlockPos cell) =>
    Nearest(blocks, cell)?.Ring;

  /// <summary>The <see cref="ICourseRingOwner.Refusal"/> of the owner whose ring <see cref="Owned"/> gives.</summary>
  /// <returns>Null when that owner takes the iron, or the cell is in no owner's ring.</returns>
  internal static string? Refusal(
    IBlockAccessor blocks,
    BlockPos cell,
    CourseIron iron
  ) =>
    Nearest(blocks, cell) is { } found
      ? found.Owner.Refusal(blocks, found.Principal, cell, iron)
      : null;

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
        BlockPos principal = blocks.GetBlockEntity(at)
          is BlockEntityStructureFiller { Principal: { } of }
          ? of
          : at;
        if (blocks.GetBlock(principal) is not ICourseRingOwner owner)
          continue;
        if (owner.RingAt(blocks, principal, cell) is { } ring) {
          nearest = (ring, owner, principal);
          height = down;
        }
        break;
      }
    }
    return nearest ?? PuddlingCourse.At(blocks, cell);
  }

  /// <summary>Whether a ring is closed round <paramref name="block"/> as round an open cell: air, or a flue standing upright.</summary>
  internal static bool IsOpenBore(Block block) =>
    block.BlockId == 0 || BlockBrickFlue.IsUpright(block);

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
      while (IsCourse(blocks, bore.AddCopy(0, foot - 1, 0)))
        foot--;
      while (IsCourse(blocks, bore.AddCopy(0, last + 1, 0)))
        last++;
      return new CourseRing(bore, bore.Y + foot, bore.Y + last, false);
    }
    return null;
  }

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

  private static bool IsBrick(IBlockAccessor blocks, BlockPos pos) {
    Block block = blocks.GetBlock(pos);
    return block is BlockBandedBrick or BlockHoopedBrick
      || BandedBrick.BrickOf(block.Code.Path) != null
      || BlockHoopedBrick.IsFittingCell(blocks, pos);
  }
}
