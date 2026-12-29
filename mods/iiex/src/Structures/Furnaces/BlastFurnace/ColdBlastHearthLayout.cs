using System.Collections.Generic;
using System.Linq;

namespace IronIndustryExpanded.Structures.Furnaces.BlastFurnace;

/// <summary>Which shape groups draw the cold blast furnace's hearth part at each construction stage, and what each
/// stage lays. A tap's course and its iron are two stages, and a stone laid beside a tap is a stage of its own.</summary>
public static class ColdBlastHearthLayout {
  // Every child of Stage3 but the tuyeres, which are drawn by what was paid.
  private static readonly string[] StoneGroups =
  [
    "C2_-2_-3",
    "C2_-2_-2",
    "C2_-2_-1",
    "C2_-2_1",
    "C2_-2_2",
    "C2_-2_3",
    "C2_2_-3",
    "C2_2_-2",
    "C2_2_-1",
    "C2_2_1",
    "C2_2_2",
    "C2_2_3",
    "RecessW",
    "RecessE",
    "IronArchHead",
    "SlagArchHead",
    "IronSpringerW",
    "IronSpringerE",
    "SlagSpringerW",
    "SlagSpringerE",
  ];

  /// <summary>The shape groups each construction stage draws, in stage order: the stones, the two tuyere and two
  /// nozzle stages (drawn by what was paid), then each tap's course with its clay breast and plate bolts, its plate and
  /// its trough. The brick round the bore is named by its bare groups.</summary>
  public static readonly string[][] StageElements =
  [
    ["Stage1/*", "BareFloor/*"],
    ["Stage2/*", "BareCourse1/*"],
    [.. StoneGroups.Select(g => $"Stage3/{g}/*"), "BareCourse2/*"],
    [],
    [],
    [],
    [],
    ["BareBackStone/*"],
    [
      "BareSlagTap/*",
      "Stage5/SlagTapCanal/*",
      "Stage5/SlagBreast/*",
      "Stage5/SlagDamPlate/BoltE/*",
      "Stage5/SlagDamPlate/BoltW/*",
    ],
    [
      "Stage5/SlagDamPlate/PlateE/*",
      "Stage5/SlagDamPlate/PlateW/*",
      "Stage5/SlagDamPlate/PlateUnder/*",
      "Stage5/SlagDamPlate/Lip/*",
      "Stage5/SlagTrough/*",
    ],
    ["BareTimpstone/*"],
    [
      "Stage6/TimpClay/*",
      "Stage6/TimpPlateFront/*",
      "Stage6/TimpUprightW/*",
      "Stage6/TimpUprightE/*",
    ],
    [
      "BareIronTap/*",
      "Stage7/IronTapCanal/*",
      "Stage7/IronBreast/*",
      "Stage7/IronDamPlate/BoltW/*",
      "Stage7/IronDamPlate/BoltE/*",
    ],
    [
      "Stage7/IronDamPlate/PlateW/*",
      "Stage7/IronDamPlate/PlateE/*",
      "Stage7/IronDamPlate/PlateTop/*",
      "Stage7/IronDamPlate/PlateUnder/*",
      "Stage7/IronTrough/*",
    ],
  ];

  /// <summary>The number of <c>Band{i}</c> groups the part's shape carries, one for each course of its height.</summary>
  public const int BandGroups = 3;

  /// <summary>Both lining courses of the part as a mask, bit <c>y</c> for the course at the level <c>y</c> cells
  /// above the principal.</summary>
  public const int LinedCourses = 0b110;

  // The groups of each lining course, each drawn Bare or Lined.
  private static readonly (int Course, string[] Groups)[] LiningGroups =
  [
    (1, ["Floor", "Course1", "SlagTap", "IronTap"]),
    (2, ["Course2", "BackStone", "Timpstone"]),
  ];

  // Indices into StageElements.
  private const int NorthTuyereAt = 3;
  private const int SouthTuyereAt = 4;
  private const int NorthNozzleAt = 5;
  private const int SouthNozzleAt = 6;
  private const int SlagNotchAt = 8;
  private const int IronTapAt = 12;

  /// <summary>Every group stages 0..<paramref name="stage"/> draw, with the tuyere and the nozzle of each side built by then and the band of each course in <paramref name="bands"/>.</summary>
  /// <param name="stage">The last stage built, an index into <see cref="StageElements"/>.</param>
  /// <param name="north">What the north tuyere was paid with, <see cref="HearthPartStages.Riveted"/> or
  /// <see cref="HearthPartStages.Cast"/>; null or anything else for none.</param>
  /// <param name="south">What the south tuyere was paid with, as <paramref name="north"/>.</param>
  /// <param name="bands">The banded courses, bit <c>i</c> for the course <c>i</c> cells above the principal; each draws its <c>Band{i}</c> group.</param>
  /// <param name="ironPlugged">Whether the iron tap stands stopped; once its stage is built it draws its clay plug.</param>
  /// <param name="slagPlugged">Whether the slag notch stands stopped; once its stage is built it draws its clay plug.</param>
  /// <param name="lined">The lined courses, a mask as <see cref="LinedCourses"/>; each draws its lined groups in place
  /// of its bare ones.</param>
  public static string[] DrawnElements(
    int stage,
    string? north,
    string? south,
    int bands = 0,
    bool ironPlugged = false,
    bool slagPlugged = false,
    int lined = 0
  ) {
    Dictionary<string, string> linings = LiningGroups
      .Where(c => (lined >> c.Course & 1) == 1)
      .SelectMany(c => c.Groups)
      .ToDictionary(g => $"Bare{g}/*", g => $"Lined{g}/*");
    List<string> drawn =
    [
      .. StageElements
        .Take(stage + 1)
        .SelectMany(e => e)
        .Select(g => linings.GetValueOrDefault(g, g)),
    ];
    if (stage >= IronTapAt && ironPlugged)
      drawn.Add("IronClayPlug/*");
    if (stage >= SlagNotchAt && slagPlugged)
      drawn.Add("SlagClayPlug/*");
    if (stage >= NorthTuyereAt)
      drawn.AddRange(Tuyere("Stage3/Tuyere", "W", north));
    if (stage >= SouthTuyereAt)
      drawn.AddRange(Tuyere("Stage3/Tuyere", "E", south));
    if (stage >= NorthNozzleAt)
      drawn.AddRange(Tuyere("Stage4/Nozzle", "W", north));
    if (stage >= SouthNozzleAt)
      drawn.AddRange(Tuyere("Stage4/Nozzle", "E", south));
    for (int course = 0; course < BandGroups; course++)
      if ((bands >> course & 1) == 1)
        drawn.Add($"Band{course}/*");
    return [.. drawn];
  }

  private static IEnumerable<string> Tuyere(
    string prefix,
    string side,
    string? kind
  ) => HearthPartStages.Nozzle(prefix, side, kind) is { } group ? [group] : [];

  /// <summary>Common bricks and mortar the grid recipe takes for the bottom stone, which the part lays when
  /// placed.</summary>
  public static readonly (int Common, int Mortar) PlacedCourse = (58, 8);

  /// <summary>Common bricks and mortar each stone stage lays, by stage index.</summary>
  public static readonly IReadOnlyDictionary<
    int,
    (int Common, int Mortar)
  > Courses = new Dictionary<int, (int, int)> {
    [1] = (48, 6),
    [2] = (57, 8),
    [7] = (2, 1),
    [10] = (2, 1),
  };

  /// <summary>Common bricks each tap's course lays.</summary>
  public const int TapBricks = 2;

  /// <summary>Fire clay a tap stage packs.</summary>
  public const int TapClay = 12;

  /// <summary>Fire clay the timp plate's bed takes.</summary>
  public const int TimpClay = 1;

  /// <summary>Wrought bolts a tap course builds in for its plate.</summary>
  public const int TapBolts = 2;
}
