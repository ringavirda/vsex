using System.Collections.Generic;
using ExpandedLib.Bills;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;

namespace IronIndustryExpanded.Structures.Furnaces.BlastFurnace;

/// <summary>Which shape groups draw the cold blast furnace's top part at each construction stage, and the counts
/// its stages pay: the brick courses y10 and y11 with the lever and tally board on the second, the chimney
/// y12 to y14, then the shutter and its chain.</summary>
public static class ColdBlastTopLayout {
  /// <summary>The shape group each construction stage draws, in stage order.</summary>
  public static readonly string[] StageGroups =
  [
    "Stage0",
    "Stage1",
    "Stage2",
    "Stage3",
    "Stage4",
  ];

  /// <summary>Courses of cells the part stands, each taking one band.</summary>
  public const int Courses = 5;

  /// <summary>The courses from the lowest that take the wide band; those above take the small one.</summary>
  public const int WideCourses = 2;

  /// <summary>The shape group that draws each course's band, lowest first.</summary>
  public static readonly string[] BandGroups =
  [
    "Band0",
    "Band1",
    "Band2",
    "Band3",
    "Band4",
  ];

  /// <summary>What a banded top takes on its courses, which no stage pays: a band for each door course and a small
  /// band for each chimney course.</summary>
  internal static IReadOnlyList<BillInput> Irons() =>
    [
      new($"iiex:{BandItemDefinitions.BandCode}", WideCourses),
      new($"iiex:{BandItemDefinitions.SmallCode}", Courses - WideCourses),
    ];

  /// <summary>Common bricks the first course lays.</summary>
  public const int FirstCourseBrick = 15;

  /// <summary>Common bricks the second course lays.</summary>
  public const int SecondCourseBrick = 16;

  /// <summary>Common bricks the chimney lays: the steps, the stack and the head.</summary>
  public const int ThirdCourseBrick = 15;

  /// <summary>Mortar each of the three brick stages lays.</summary>
  public const int CourseMortar = 2;
}
