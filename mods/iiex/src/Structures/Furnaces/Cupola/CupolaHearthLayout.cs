using System.Collections.Generic;
using System.Linq;

namespace IronIndustryExpanded.Structures.Furnaces.Cupola;

/// <summary>Which shape groups draw the cupola hearth part at each construction stage, and what each trowel
/// stage lays. The page's sixth stage is three stages in code: the brick, the north tuyere and the south
/// tuyere.</summary>
public static class CupolaHearthLayout {
  /// <summary>The shape groups each construction stage draws on a part with no iron, in stage order: the square
  /// plate, the floor and first course, the second course, the iron tap's course with its plate's bolts built in, its
  /// plate and trough, the third course, the tuyere bricks, the two tuyere stages (their nozzles are drawn by what was
  /// paid) and the sand. A laid course draws its square corners with it. The brick round the bore is named by its bare
  /// groups.</summary>
  public static readonly string[][] StageElements =
  [
    [SquarePlate],
    ["Stage1/*", "SquareY0/*"],
    ["Stage2/*", "Stage4/*", "SquareY1/*", "BareCourse1/*"],
    [
      "Stage3/IronTapBrick/*",
      "BareIronTap/*",
      "Stage3/IronTapCanal/*",
      "Stage3/IronBreast/*",
      "Stage3/IronTapPlate/BoltE/*",
      "Stage3/IronTapPlate/BoltW/*",
    ],
    [
      "Stage3/IronTapPlate/PlateE/*",
      "Stage3/IronTapPlate/PlateW/*",
      "Stage3/IronTapPlate/PlateTop/*",
      "Stage3/IronTapPlate/PlateUnder/*",
      "Stage3/IronTrough/*",
    ],
    ["Stage5/*", "SquareY2/*", "BareCourse2/*"],
    ["Stage6/TuyereBrickW/*", "Stage6/TuyereBrickE/*", "BareTuyeres/*"],
    [],
    [],
    ["Stage7/*"],
  ];

  /// <summary>Brick courses of the part that take an iron, counted up from the principal: a mask's bit c is the
  /// course c cells above it.</summary>
  public const int IronCourses = 3;

  /// <summary>Both lining courses of the part as a mask, bit <c>y</c> for the course at the level <c>y</c> cells
  /// above the principal.</summary>
  public const int LinedCourses = 0b110;

  // The groups of each lining course, each drawn Bare or Lined.
  private static readonly (int Course, string[] Groups)[] LiningGroups =
  [
    (1, ["Course1", "IronTap"]),
    (2, ["Course2", "Tuyeres"]),
  ];

  private const string SquarePlate = "PlateSquare/*";

  // Indices into StageElements.
  private static readonly int[] CourseAt = [1, 2, 5];
  private const int IronTapAt = 3;
  private const int NorthTuyereAt = 7;
  private const int SouthTuyereAt = 8;

  /// <summary>Every group stages 0..<paramref name="stage"/> draw, with the nozzle of each tuyere paid by then and
  /// the irons on the laid courses. A hooped course draws round corners for its square ones, and the hooped course 0
  /// the round plate for the square one.</summary>
  /// <param name="stage">The last stage built, an index into <see cref="StageElements"/>.</param>
  /// <param name="north">What the north tuyere was paid with, <see cref="HearthPartStages.Riveted"/> or
  /// <see cref="HearthPartStages.Cast"/>; null or anything else for none.</param>
  /// <param name="south">What the south tuyere was paid with, as <paramref name="north"/>.</param>
  /// <param name="ironPlugged">Whether the iron tap's hole stands stopped with its clay plug.</param>
  /// <param name="hoops">The hooped courses, a mask of <see cref="IronCourses"/> bits.</param>
  /// <param name="bands">The banded courses, a mask as <paramref name="hoops"/>.</param>
  /// <param name="lined">The lined courses, a mask as <see cref="LinedCourses"/>; each draws its lined groups in place
  /// of its bare ones.</param>
  public static string[] DrawnElements(
    int stage,
    string? north,
    string? south,
    bool ironPlugged,
    int hoops,
    int bands,
    int lined = 0
  ) {
    Dictionary<string, string> linings = LiningGroups
      .Where(c => Has(lined, c.Course))
      .SelectMany(c => c.Groups)
      .ToDictionary(g => $"Bare{g}/*", g => $"Lined{g}/*");
    List<string> drawn =
    [
      .. StageElements
        .Take(stage + 1)
        .SelectMany(e => e)
        .Select(g => linings.GetValueOrDefault(g, g)),
    ];
    if (Has(hoops, 0))
      Swap(drawn, SquarePlate, "PlateRound/*");
    if (stage >= IronTapAt && ironPlugged)
      drawn.Add("IronClayPlug/*");
    if (stage >= NorthTuyereAt && Nozzle("W", north) is { } w)
      drawn.Add(w);
    if (stage >= SouthTuyereAt && Nozzle("E", south) is { } e)
      drawn.Add(e);
    for (int course = 0; course < IronCourses; course++) {
      if (stage < CourseAt[course])
        continue;
      if (Has(hoops, course)) {
        Swap(drawn, $"SquareY{course}/*", $"RoundY{course}/*");
        drawn.Add($"Stage8/HoopsY{course}/*");
      }
      if (Has(bands, course))
        drawn.Add($"BandY{course}/*");
    }
    return [.. drawn];
  }

  private static bool Has(int mask, int course) => (mask >> course & 1) == 1;

  private static void Swap(List<string> drawn, string from, string to) =>
    drawn[drawn.IndexOf(from)] = to;

  private static string? Nozzle(string side, string? kind) =>
    HearthPartStages.Nozzle("Stage6/Tuyere", side, kind);

  /// <summary>Common bricks and mortar each course's trowel stage lays, by stage index.</summary>
  public static readonly IReadOnlyDictionary<
    int,
    (int Common, int Mortar)
  > Courses = new Dictionary<int, (int, int)> {
    [1] = (18, 3),
    [2] = (14, 2),
    [5] = (12, 2),
  };

  /// <summary>Common bricks the tap stage lays.</summary>
  public const int TapBricks = 2;

  /// <summary>Fire clay the tap stage packs.</summary>
  public const int TapClay = 12;

  /// <summary>Wrought bolts a tap course builds in for its plate.</summary>
  public const int TapBolts = 2;

  /// <summary>Common bricks the tuyere stage lays round the two nozzles.</summary>
  public const int TuyereBricks = 4;

  /// <summary>Mortar the tuyere stage lays its bricks in.</summary>
  public const int TuyereMortar = 1;
}
