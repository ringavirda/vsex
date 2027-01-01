using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;

/// <summary>
/// The connected course of bricks a hoop or a band works on: the 4-connected bricks of one horizontal
/// plane that a test accepts, found from the brick that was clicked.
/// </summary>
public static class BrickCourse {
  /// <summary>The widest a course may run along either axis, in cells; a wider course is not searched.</summary>
  public const int Reach = 16;

  /// <summary>The cells of the course holding <paramref name="start"/>, in the order found.</summary>
  /// <param name="start">The clicked cell; the search runs in its horizontal plane.</param>
  /// <param name="member">Whether the cell at a position is a brick of the course.</param>
  /// <returns>The cells, empty when <paramref name="start"/> is no member; null when the course spans more than <see cref="Reach"/> cells along either axis.</returns>
  public static List<BlockPos>? Find(
    BlockPos start,
    Func<BlockPos, bool> member
  ) {
    List<BlockPos> found = [];
    if (!member(start))
      return found;
    HashSet<(int, int)> seen = [(start.X, start.Z)];
    Queue<BlockPos> open = new([start]);
    while (open.Count > 0) {
      BlockPos at = open.Dequeue();
      found.Add(at);
      foreach (BlockFacing face in BlockFacing.HORIZONTALS) {
        BlockPos next = at.AddCopy(face);
        if (!seen.Add((next.X, next.Z)) || !member(next))
          continue;
        if (
          Math.Abs(next.X - start.X) >= Reach
          || Math.Abs(next.Z - start.Z) >= Reach
        )
          return null;
        open.Enqueue(next);
      }
    }
    return Span(found, p => p.X) > Reach || Span(found, p => p.Z) > Reach
      ? null
      : found;
  }

  /// <summary>The cells on the outline of the course's bounding rectangle.</summary>
  /// <param name="course">A course from <see cref="Find"/>.</param>
  /// <param name="fitting">Whether a cell missing from the course is a fitting that stands in the outline; such a cell is left out of the result instead of failing it.</param>
  /// <returns>The outline cells of the course, or null when the rectangle is under 2 x 2 or any cell of its outline is missing from the course and no fitting; the inside may hold or lack bricks.</returns>
  public static List<BlockPos>? Outline(
    IReadOnlyCollection<BlockPos> course,
    Func<BlockPos, bool>? fitting = null
  ) {
    if (course.Count == 0)
      return null;
    int x0 = course.Min(p => p.X),
      x1 = course.Max(p => p.X),
      z0 = course.Min(p => p.Z),
      z1 = course.Max(p => p.Z);
    if (x1 == x0 || z1 == z0)
      return null;
    HashSet<(int, int)> cells = [.. course.Select(p => (p.X, p.Z))];
    int y = course.First().Y;
    List<BlockPos> outline = [];
    for (int x = x0; x <= x1; x++)
      for (int z = z0; z <= z1; z++) {
        if (x != x0 && x != x1 && z != z0 && z != z1)
          continue;
        if (!cells.Contains((x, z))) {
          if (fitting?.Invoke(new BlockPos(x, y, z)) == true)
            continue;
          return null;
        }
        outline.Add(new BlockPos(x, y, z));
      }
    return outline;
  }

  /// <summary>The bricks that stop a course short of a rectangle outline.</summary>
  /// <param name="course">A course from <see cref="Find"/>.</param>
  /// <returns>The course bricks on its bounding rectangle's outline that have an outline neighbour missing from the course; every brick of the course when the rectangle is under 2 x 2; empty for a course <see cref="Outline"/> accepts or an empty one.</returns>
  public static List<BlockPos> Breaks(IReadOnlyCollection<BlockPos> course) {
    if (course.Count == 0 || Outline(course) != null)
      return [];
    int x0 = course.Min(p => p.X),
      x1 = course.Max(p => p.X),
      z0 = course.Min(p => p.Z),
      z1 = course.Max(p => p.Z);
    if (x1 == x0 || z1 == z0)
      return [.. course];
    HashSet<(int, int)> cells = [.. course.Select(p => (p.X, p.Z))];
    bool OnOutline(int x, int z) =>
      x >= x0
      && x <= x1
      && z >= z0
      && z <= z1
      && (x == x0 || x == x1 || z == z0 || z == z1);
    return
    [
      .. course.Where(p =>
        OnOutline(p.X, p.Z)
        && (
          (OnOutline(p.X + 1, p.Z) && !cells.Contains((p.X + 1, p.Z)))
          || (OnOutline(p.X - 1, p.Z) && !cells.Contains((p.X - 1, p.Z)))
          || (OnOutline(p.X, p.Z + 1) && !cells.Contains((p.X, p.Z + 1)))
          || (OnOutline(p.X, p.Z - 1) && !cells.Contains((p.X, p.Z - 1)))
        )
      ),
    ];
  }

  /// <summary>The bounding rectangle of the rectangular course holding <paramref name="start"/>, or null when <see cref="RectOf(IReadOnlyCollection{BlockPos})"/> gives none or the course is wider than <see cref="Reach"/>.</summary>
  /// <param name="start">A member cell; the search runs in its horizontal plane.</param>
  /// <param name="member">Whether the cell at a position is a brick of the course.</param>
  public static CourseRect? RectOf(BlockPos start, Func<BlockPos, bool> member) {
    List<BlockPos>? course = Find(start, member);
    return course == null ? null : RectOf(course);
  }

  /// <summary>The bounding rectangle of a course whose outline is whole but for openings one cell wide; a corner is no opening.</summary>
  /// <param name="course">A course from <see cref="Find"/>.</param>
  /// <returns>Null when the rectangle is under 2 x 2, or lacks a corner or two outline cells side by side.</returns>
  public static CourseRect? RectOf(IReadOnlyCollection<BlockPos> course) {
    if (course.Count == 0)
      return null;
    CourseRect box = new(
      course.Min(p => p.X),
      course.Min(p => p.Z),
      course.Max(p => p.X),
      course.Max(p => p.Z)
    );
    HashSet<(int, int)> cells = [.. course.Select(p => (p.X, p.Z))];
    bool IsOpening(BlockPos p) =>
      p.X > box.X0 && p.X < box.X1
        ? cells.Contains((p.X - 1, p.Z)) && cells.Contains((p.X + 1, p.Z))
        : p.Z > box.Z0
          && p.Z < box.Z1
          && cells.Contains((p.X, p.Z - 1))
          && cells.Contains((p.X, p.Z + 1));
    return Outline(course, IsOpening) == null ? null : box;
  }

  /// <summary>The bounding rectangle of the course holding <paramref name="start"/>, whether or not its outline is complete.</summary>
  /// <param name="start">A member cell; the search runs in its horizontal plane.</param>
  /// <param name="member">Whether the cell at a position is a brick of the course.</param>
  /// <returns>The rectangle, or null when <paramref name="start"/> is no member or the course is wider than <see cref="Reach"/>.</returns>
  public static CourseRect? BoundsOf(
    BlockPos start,
    Func<BlockPos, bool> member
  ) {
    List<BlockPos>? course = Find(start, member);
    if (course == null || course.Count == 0)
      return null;
    return new CourseRect(
      course.Min(p => p.X),
      course.Min(p => p.Z),
      course.Max(p => p.X),
      course.Max(p => p.Z)
    );
  }

  private static int Span(List<BlockPos> cells, Func<BlockPos, int> axis) =>
    cells.Max(axis) - cells.Min(axis) + 1;
}

/// <summary>The bounding rectangle of a course in one horizontal plane; its faces toward its own cells are inward, never hooped or banded.</summary>
public readonly record struct CourseRect(int X0, int Z0, int X1, int Z1) {
  /// <summary>Whether the column of <paramref name="pos"/> lies inside the rectangle, outline included.</summary>
  public bool Contains(BlockPos pos) =>
    pos.X >= X0 && pos.X <= X1 && pos.Z >= Z0 && pos.Z <= Z1;
}
