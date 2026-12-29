namespace IronIndustryExpanded.Structures.Furnaces.Cupola;

/// <summary>Which shape groups draw the cupola top part at each construction stage, and the counts its stages
/// pay: the ring's brick courses and the chimney, then the door's frame, shutter, tally board and lever
/// chain.</summary>
public static class CupolaTopLayout {
  /// <summary>The shape groups each construction stage draws, in stage order. The brick round the bore of the first
  /// course is named by its bare group.</summary>
  public static readonly string[][] StageGroups =
  [
    ["Stage0"],
    ["Stage1", "SquareY5", "BareY5"],
    ["Stage2", "SquareY6"],
    ["SquareY7", "StepsY7"],
    ["SquareY8", "HeadY9", "SquareHead"],
    ["Stage7"],
  ];

  /// <summary>The lining courses of the part as a mask, bit <c>y</c> for the course at the level <c>y</c> cells above
  /// the principal: the first course alone.</summary>
  public const int LinedCourses = 0b1;

  /// <summary>Common bricks of the part's kind the first course lays.</summary>
  public const int FirstCourseBricks = 15;

  /// <summary>Mortar the first course lays.</summary>
  public const int FirstCourseMortar = 2;

  /// <summary>Common bricks of the part's kind the second course lays.</summary>
  public const int SecondCourseBricks = 17;

  /// <summary>Mortar the second course lays.</summary>
  public const int SecondCourseMortar = 3;

  /// <summary>Common bricks of the part's kind the third course lays.</summary>
  public const int ThirdCourseBricks = 9;

  /// <summary>Mortar the third course lays.</summary>
  public const int ThirdCourseMortar = 2;

  /// <summary>Common bricks of the part's kind the fourth course and its head lay.</summary>
  public const int FourthCourseBricks = 7;

  /// <summary>Mortar the fourth course and its head lay.</summary>
  public const int FourthCourseMortar = 1;

  /// <summary>The common bricks and the mortar, in items, the taper of the chimney's lower course takes over the
  /// bare brick. A band takes none.</summary>
  public static readonly (int Bricks, int Mortar) HoopedY7 = (2, 1);

  /// <summary>The common bricks and the mortar, in items, the taper and the round head of the chimney's upper
  /// course take over the bare brick. A band takes none.</summary>
  public static readonly (int Bricks, int Mortar) HoopedY8 = (7, 1);

  /// <summary>The common bricks and the mortar, in items, a further hooped course costs.</summary>
  public static readonly (int Bricks, int Mortar) HoopedCourse = (4, 1);

  /// <summary>The common bricks and the mortar, in items, a further banded course costs.</summary>
  public static readonly (int Bricks, int Mortar) BandedCourse = (3, 1);

  /// <summary>The most further courses a chimney carries, one block high each.</summary>
  public const int MostCourses = 6;

  /// <summary>Bolt heads the door frame draws; the grid recipe pays their bundles.</summary>
  public const int FrameBolts = 4;

  /// <summary>Bolt heads the two body hoops draw; the first course pays their bundles.</summary>
  public const int HoopBolts = 20;

  /// <summary>Bolt heads the last stage draws: 4 on the lever bracket, 8 on the tally board.</summary>
  public const int DoorBolts = 12;
}
