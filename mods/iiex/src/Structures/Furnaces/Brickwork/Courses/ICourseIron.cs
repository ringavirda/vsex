using System.Collections.Generic;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;

/// <summary>The answer of a part to an iron offered to one of its courses.</summary>
/// <param name="Refusal">The refusal code, resolved through <c>placefailure-</c>; null when the course takes the iron.</param>
/// <param name="BrickCode">The item code of the bricks the course also costs; null when it costs none.</param>
/// <param name="Bricks">How many of <paramref name="BrickCode"/> the course costs.</param>
/// <param name="Mortar">How much mortar the course costs, in items.</param>
public readonly record struct CourseAnswer(
  string? Refusal,
  string? BrickCode = null,
  int Bricks = 0,
  int Mortar = 0
);

/// <summary>The block entity of a part whose own cells carry course iron. Every <c>cell</c> is a world position of a cell of the part, see <see cref="CourseIrons.At"/>.</summary>
public interface ICourseIron {
  /// <summary>Whether the entity answers for the cell at <paramref name="cell"/> as a part with course iron; <see cref="CourseIrons.At"/> finds none where it does not. True unless the entity overrides it.</summary>
  bool Carries(BlockPos cell) => true;

  /// <summary>The part's own cells of the course holding <paramref name="cell"/>.</summary>
  /// <returns>The world positions; empty where the part has no course.</returns>
  IReadOnlyList<BlockPos> Course(BlockPos cell);

  /// <summary>The iron on the course holding <paramref name="cell"/>.</summary>
  CourseIron IronAt(BlockPos cell);

  /// <summary>Whether the course holding <paramref name="cell"/> takes <paramref name="iron"/>, and what it costs; changes nothing.</summary>
  CourseAnswer Asks(BlockPos cell, CourseIron iron);

  /// <summary>Puts <paramref name="iron"/> on the course holding <paramref name="cell"/>, <see cref="CourseIron.None"/> taking its iron off; server only. Nothing is checked or paid: the caller asks <see cref="Asks"/> first.</summary>
  void Set(BlockPos cell, CourseIron iron);

  /// <summary>Why the crowbar may not take the iron off the course holding <paramref name="cell"/>.</summary>
  /// <returns>The refusal code, resolved through <c>placefailure-</c>; null when it may.</returns>
  string? KeepsIron(BlockPos cell);

  /// <summary>What the crowbar gives back for the course holding <paramref name="cell"/> besides its iron, asked while the iron is on.</summary>
  /// <returns>Item codes with their domain and how many of each; empty, as here, where the course cost nothing but its iron.</returns>
  IReadOnlyList<(string Code, int Count)> Returns(BlockPos cell) => [];
}
