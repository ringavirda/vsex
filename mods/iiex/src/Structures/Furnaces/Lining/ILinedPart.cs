using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Lining;

/// <summary>A block entity of a megablock part that lines courses of its own: <see cref="LiningAct"/> asks and pays
/// them as it does a laid course, and the part keeps which are lined.</summary>
internal interface ILinedPart {
  /// <summary>The part's courses, turned as it stands, each <see cref="LiningCell.Pos"/> an offset from its
  /// principal cell.</summary>
  LiningFurnace Lining { get; }

  /// <summary>The course a click on <paramref name="cell"/> asks.</summary>
  /// <param name="cell">A world cell of the part.</param>
  /// <returns>A level of <see cref="Lining"/>; null for a cell of no course and while the part is unfinished.</returns>
  int? CourseAt(BlockPos cell);

  /// <summary>Whether <paramref name="course"/> is lined; false for a level of no course.</summary>
  bool IsLined(int course);

  /// <summary>Lines <paramref name="course"/>; nothing is paid. Does nothing for a level of no course.</summary>
  void Line(int course);
}
