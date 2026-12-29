using System;
using System.Collections.Generic;
using System.Linq;
using IronIndustryExpanded.Items.Materials;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Puddling;

/// <summary>What a melted bath is doing, which level and surface the bed draws.</summary>
public enum BathPhase {
  /// <summary>The bath at its own level: rising to the boil or dropping out of it.</summary>
  Bath,

  /// <summary>The bath risen in its boil.</summary>
  Boil,

  /// <summary>The iron has come to nature: grains in the cinder, balls to gather.</summary>
  Nature,

  /// <summary>Nothing left to gather: the cinder alone.</summary>
  Drawn,
}

/// <summary>Which shape elements draw a puddling hearth's contents, and what a row can hold. The bed
/// has two rows along its length, 0 at the fire end and 1 at the flue end, each with two places a
/// pig or up to three pig chunks can lie in.</summary>
public static class PuddlingHearthLayout {
  /// <summary>The shape groups each construction stage draws, in stage order: the kit, the sole plates, three
  /// courses of back wall and flue bridge, the tap front, the front casing, the door jambs, the rails, the door
  /// irons, the door and the heat board. The brick the trowel lines is named by its bare groups.</summary>
  public static readonly string[][] StageElements =
  [
    ["Stage0/*"],
    ["Stage1/*"],
    ["Stage2/*", "BareFlueBridge/*"],
    ["Stage3/*", "BareBackMid/*"],
    ["Stage4/*", "BareBackHigh/*"],
    ["Stage5/*", "BareTapFront/*"],
    ["Stage6/*"],
    ["Stage7/*", "BareJambs/*", "BareDoorHead/*"],
    ["Stage8/*"],
    ["Stage9/*"],
    ["Stage10/*"],
    ["Stage11/*"],
  ];

  /// <summary>Both lining courses of the hearth part as a mask, bit <c>y</c> for the course at the level <c>y</c>
  /// cells above the principal.</summary>
  public const int LinedCourses = 0b110;

  // The places of each lining course, each drawn Bare or Lined.
  private static readonly (int Course, string[] Places)[] LiningPlaces =
  [
    (1, ["FlueBridge", "BackMid", "TapFront", "Jambs"]),
    (2, ["BackHigh", "DoorHead"]),
  ];

  /// <summary>Planks the heat board's stage pays.</summary>
  public const int BoardPlanks = 2;

  /// <summary>Bolts the heat board's stage pays: its four drawn heads.</summary>
  public const int BoardBolts = 4;

  /// <summary>Every stage's groups: what a finished hearth draws under its contents before it is lined.</summary>
  public static readonly string[] BareElements =
  [
    .. StageElements.SelectMany(e => e),
  ];

  /// <summary>The groups a construction stage draws, named without the subtree selector the construction adds.</summary>
  /// <param name="stage">Index into <see cref="StageElements"/>.</param>
  public static string[] StageGroups(int stage) =>
    [.. StageElements[stage].Select(e => e[..^"/*".Length])];

  /// <summary>The tap canal's group, run from the bed through the front wall under the door.</summary>
  public const string TapCanalElement = "TapCanal";

  /// <summary>The fire clay stopping the tap-hole, drawn while the tap is plugged.</summary>
  public const string ClayPlugElement = "ClayPlug";

  // Indices into StageElements: the tap front, then the front casing.
  private const int TapCanalAt = 5;
  private const int ClayPlugAt = 6;

  /// <summary>The texture key of the fettling.</summary>
  public const string FettleTexture = "fettle";

  /// <summary>The texture key of the sole plates a bare bed shows, which the tap canal's faces name in the shape.</summary>
  public const string SoleTexture = "cast-iron1";

  /// <summary>The texture key the tap canal is faced in, matching the bed's surface it runs flush with.</summary>
  /// <param name="fettled">Whether the bed is fettled.</param>
  public static string CanalTexture(bool fettled) =>
    fettled ? FettleTexture : SoleTexture;

  /// <summary>Bricks of the hearth's common kind and mortar each trowel stage lays, by stage index.</summary>
  public static readonly IReadOnlyDictionary<
    int,
    (int Common, int Mortar)
  > Courses = new Dictionary<int, (int, int)> {
    [2] = (3, 1),
    [3] = (4, 1),
    [4] = (4, 1),
    [5] = (6, 1),
    [7] = (5, 1),
  };

  /// <summary>Casing plates the second stage lays beside the sole plates.</summary>
  public const int StopPlates = 1;

  /// <summary>Casing plates the front casing stage lays.</summary>
  public const int FrontCasingPlates = 5;

  /// <summary>Casing plates the rails stage lays.</summary>
  public const int RailCasingPlates = 8;

  /// <summary>Sole plates the second stage lays.</summary>
  public const int SolePlates = 2;

  /// <summary>Rows across the bed's length, fire end first.</summary>
  public const int Rows = 2;

  /// <summary>Places a row holds, each taking one pig or up to <see cref="ChunksPerPlace"/> chunks.</summary>
  public const int PigsPerRow = 2;

  /// <summary>The whole charge: every place a pig.</summary>
  public const int PigCapacity = Rows * PigsPerRow;

  /// <summary>Pig chunks a place takes in place of a pig: the chunk is a third of a pig.</summary>
  public const int ChunksPerPlace = ItemPig.PigUnits / ItemPig.ChunkUnits;

  /// <summary>Units of cinder a heat leaves: the spent fettling of the whole bed, and what one tap cinder is set from.</summary>
  public const int HeatCinderUnits = 75;

  /// <summary>The local offsets of the cells that glow while a door stands open: the door's opening and the bed's
  /// cells.</summary>
  public static IEnumerable<Vec3i> GlowCells() {
    yield return BlockEntityPuddlingFurnace.DoorOffset;
    for (int x = 0; x < Rows; x++)
      for (int y = 0; y <= 1; y++)
        yield return new Vec3i(x, y, -1);
  }

  /// <summary>The plan (m, structure-local) of the grate between the end wall and the bridge's coping.</summary>
  internal static readonly (
    double X0,
    double Z0,
    double X1,
    double Z1
  ) GratePlan = (-2.0, -1.0, -2.0 + 19.5 / 16.0, 0.0);

  /// <summary>Local height (m) of the roof's springing over the grate, its lowest brick there.</summary>
  internal const double GrateRoof = 2.5;

  /// <summary>The flame off the grate: level over the bridge, whose coping tops at 2 and whose roof comes down from 2.69
  /// to 2.5 along its middle, then down off the bridge onto the fire end of the bed.</summary>
  internal static readonly FlameLick[] BridgeLicks =
  [
    new(
      new Vec3d(-1.0, 2.08, -0.7),
      new Vec3d(-0.8, 2.2, -0.3),
      new Vec3f(0.8f, 0f, 0f),
      new Vec3f(1.6f, 0.05f, 0f),
      0.6f,
      1f,
      2f
    ),
    new(
      new Vec3d(0.0, 2.05, -0.7),
      new Vec3d(0.2, 2.25, -0.3),
      new Vec3f(0.4f, -1.2f, 0f),
      new Vec3f(1.6f, -0.5f, 0f),
      0.6f,
      1f,
      2f
    ),
  ];

  /// <summary>The 0-based place the pig or chunk drawn at <paramref name="path"/> lies in, or -1 for any other element.</summary>
  internal static int PlaceAt(string path) {
    for (int row = 0; row < Rows; row++)
      for (int i = 0; i < PigsPerRow; i++) {
        if (path == PigElement(row, i))
          return PlaceOf(row, i);
        for (int c = 0; c < ChunksPerPlace; c++)
          if (path == ChunkElement(row, i, c))
            return PlaceOf(row, i);
      }
    return -1;
  }

  /// <summary>The element that draws <paramref name="row"/>'s fettling: the oxide bed rammed over
  /// the bottom plate.</summary>
  /// <exception cref="ArgumentOutOfRangeException"><paramref name="row"/> is outside 0..<see cref="Rows"/>-1.</exception>
  public static string FettleElement(int row) {
    CheckRow(row);
    return "Fettle/Cube" + (11 + row);
  }

  /// <summary>The element drawing the <paramref name="index"/>-th pig (0-based) of
  /// <paramref name="row"/>.</summary>
  /// <exception cref="ArgumentOutOfRangeException">
  /// <paramref name="row"/> is outside 0..<see cref="Rows"/>-1 or <paramref name="index"/> outside
  /// 0..<see cref="PigsPerRow"/>-1.
  /// </exception>
  public static string PigElement(int row, int index) =>
    "Pigs/Pig" + (PlaceOf(row, index) + 1);

  /// <summary>The element drawing the <paramref name="chunk"/>-th chunk (0-based) lying in the
  /// <paramref name="index"/>-th place of <paramref name="row"/>.</summary>
  /// <exception cref="ArgumentOutOfRangeException">
  /// <paramref name="row"/>, <paramref name="index"/> or <paramref name="chunk"/> (0..<see
  /// cref="ChunksPerPlace"/>-1) is out of range.
  /// </exception>
  public static string ChunkElement(int row, int index, int chunk) {
    if (chunk < 0 || chunk >= ChunksPerPlace)
      throw new ArgumentOutOfRangeException(nameof(chunk));
    return "Chunks/Chunk" + (PlaceOf(row, index) * ChunksPerPlace + chunk + 1);
  }

  /// <summary>The element drawing the <paramref name="index"/>-th gathered ball (0-based) standing on the bed.</summary>
  /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or beyond the bed's balls.</exception>
  public static string BallElement(int index) {
    if (
      index < 0
      || index
        >= PigCapacity * ItemPig.PigUnits / WroughtBallItemDefinitions.BallUnits
    )
      throw new ArgumentOutOfRangeException(nameof(index));
    return "Balls/Ball" + (index + 1);
  }

  /// <summary>The group drawing the melted charge, in place of the pigs.</summary>
  public const string BathElement = "Bath/*";

  /// <summary>The group drawing the bath risen in its boil.</summary>
  public const string BoilElement = "Boil/*";

  /// <summary>The elements drawing the cinder skin of a settling bath over the boil's top.</summary>
  public static readonly string[] SkinElements =
  [
    "Skin/SkinFire",
    "Skin/SkinFlue",
  ];

  /// <summary>The elements drawing the cinder skin of a settling bath over the bath's own level.</summary>
  public static readonly string[] SkinLowElements =
  [
    "Skin/SkinLow",
    "Skin/SkinLowFlue",
  ];

  /// <summary>The element drawing the subsided cinder of a bath that has come to nature.</summary>
  public const string CinderElement = "Nature/Cinder";

  /// <summary>Carbon above which the bath is still rising to the boil and drawn at its own level.</summary>
  public const float BoilRisingCarbon = 0.7f;

  /// <summary>Carbon from which the bath stands risen in its boil; below it the boil drops back to the bath's level.</summary>
  public const float BoilDroppingCarbon = 0.3f;

  /// <summary>The element drawing the grain cluster under the <paramref name="index"/>-th ball (0-based) still in the bath.</summary>
  /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or beyond the bed's balls.</exception>
  public static string GrainElement(int index) {
    if (
      index < 0
      || index
        >= PigCapacity * ItemPig.PigUnits / WroughtBallItemDefinitions.BallUnits
    )
      throw new ArgumentOutOfRangeException(nameof(index));
    return "Nature/Grains" + (index + 1);
  }

  /// <summary>The 0-based place index of the <paramref name="index"/>-th place of <paramref name="row"/>.</summary>
  public static int PlaceOf(int row, int index) {
    CheckRow(row);
    if (index < 0 || index >= PigsPerRow)
      throw new ArgumentOutOfRangeException(nameof(index));
    return row * PigsPerRow + index;
  }

  private static void CheckRow(int row) {
    if (row < 0 || row >= Rows)
      throw new ArgumentOutOfRangeException(nameof(row));
  }

  /// <summary>Every element that should be drawn for the given contents. Fettling stays drawn even
  /// after the charge melts.</summary>
  /// <param name="pigs">Per place, row by row: whether a pig lies there. <paramref name="chunks"/>
  /// holds the chunks of a place with no pig.</param>
  /// <param name="bed">The bed's built stage groups, or null for the finished bed.</param>
  /// <param name="phase">What the melted bath is doing; ignored while <paramref name="melted"/> is false.</param>
  /// <param name="skin">Whether the settling bath shows its cinder skin; the lower skin over a bath, the upper over a boil.</param>
  /// <param name="ballsInBath">Balls still to gather from a bath at nature, one grain cluster each; 0 to the bed's ball count.</param>
  /// <param name="stage">The last construction stage built, an index into <see cref="StageElements"/>, or null for
  /// the finished hearth: the tap canal is drawn from the tap front, the clay plug from the front casing.</param>
  /// <param name="plugged">Whether the tap-hole is stopped with fire clay.</param>
  /// <param name="lined">The lined courses, a mask as <see cref="LinedCourses"/>.</param>
  public static string[] ElementsFor(
    IReadOnlyList<bool> pigs,
    IReadOnlyList<int> chunks,
    bool fettled,
    int ballsOnBed = 0,
    bool melted = false,
    IEnumerable<string>? bed = null,
    BathPhase phase = BathPhase.Bath,
    bool skin = false,
    int ballsInBath = 0,
    int? stage = null,
    bool plugged = true,
    int lined = 0
  ) {
    var els = new List<string>(
      LiningCourse.Drawn(bed ?? BareElements, LiningPlaces, lined)
    );
    if (stage is null || stage >= TapCanalAt)
      els.Add(TapCanalElement + "/*");
    if (plugged && (stage is null || stage >= ClayPlugAt))
      els.Add(ClayPlugElement + "/*");
    for (int row = 0; row < Rows; row++) {
      if (fettled)
        els.Add(FettleElement(row));
      if (melted)
        continue;
      for (int i = 0; i < PigsPerRow; i++) {
        int place = PlaceOf(row, i);
        if (pigs[place])
          els.Add(PigElement(row, i));
        else
          for (int c = 0; c < chunks[place]; c++)
            els.Add(ChunkElement(row, i, c));
      }
    }
    if (melted) {
      switch (phase) {
        case BathPhase.Bath:
          els.Add(BathElement);
          break;
        case BathPhase.Boil:
          els.Add(BoilElement);
          break;
        default:
          els.Add(CinderElement);
          for (int g = 0; g < ballsInBath; g++)
            els.Add(GrainElement(g));
          break;
      }
      if (skin && phase is BathPhase.Bath)
        els.AddRange(SkinLowElements);
      else if (skin && phase is BathPhase.Boil)
        els.AddRange(SkinElements);
    }
    for (int b = 0; b < ballsOnBed; b++)
      els.Add(BallElement(b));
    return [.. els];
  }
}
