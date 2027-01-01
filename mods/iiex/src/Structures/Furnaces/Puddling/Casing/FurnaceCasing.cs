using System.Collections.Generic;
using System.Linq;
using IronIndustryExpanded.Items.Fasteners;

namespace IronIndustryExpanded.Structures.Furnaces.Puddling.Casing;

/// <summary>
/// The kinds of casing cell of the puddling furnace, the iron each pays and what each fit state of it shows.
/// A cell is laid as plain brick and given its plates, then its buckstay length where its kind draws one,
/// then its tie-rod where its kind draws one.
/// </summary>
public static class FurnaceCasing {
  /// <summary>The state of a cell holding its plates.</summary>
  public const string PlatesFit = "plates";

  /// <summary>The state of a cell holding its plates and its buckstay length.</summary>
  public const string StayFit = "stay";

  /// <summary>The state of a cell holding every iron its kind draws and a tie-rod among them.</summary>
  public const string RodFit = "rod";

  /// <summary>Every fit state, in the order the irons are given. Saves hold a fit by its place here.</summary>
  public static readonly string[] Fits = [PlatesFit, StayFit, RodFit];

  /// <summary>The group a drawing keeps its buckstay length in.</summary>
  public const string BuckstayElement = "Buckstay";

  /// <summary>The group a drawing keeps its tie-rod in.</summary>
  public const string TieRodElement = "TieRod";

  /// <summary>One kind of cell: its drawn iron and the top-level groups of its shape.</summary>
  /// <param name="Code">The kind's code, the name of its shape file.</param>
  /// <param name="Plates">Plates a cell of the kind pays, one for each plate group the drawing carries; 0 for a cell that is only a tie-rod.</param>
  /// <param name="Stay">Whether the drawing carries a buckstay length.</param>
  /// <param name="Rod">Whether the drawing carries a tie-rod.</param>
  /// <param name="Elements">The top-level groups of the kind's shape.</param>
  /// <param name="PlateBolts">Bolt items the plates of a cell of the kind take.</param>
  /// <param name="StayBolts">Bolt items the buckstay length takes.</param>
  /// <param name="RodBolts">Bolt items the tie-rod takes.</param>
  public sealed record Kind(
    string Code,
    int Plates,
    bool Stay,
    bool Rod,
    string[] Elements,
    int PlateBolts,
    int StayBolts,
    int RodBolts
  ) {
    /// <summary>The fit states a cell of this kind can be left in, in the order they are reached. A kind that draws no iron has the plates state alone, as the state its cell is turned to.</summary>
    public string[] ReachableFits =>
      [
        .. Fits.Where(f =>
          f switch
          {
            PlatesFit => Plates > 0 || (!Stay && !Rod),
            StayFit => Stay,
            RodFit => Rod,
            _ => true,
          }
        ),
      ];

    /// <summary>The groups a cell of this kind shows in a fit state.</summary>
    /// <param name="fit">An element of <see cref="ReachableFits"/>.</param>
    /// <returns>The groups the cell has been given so far, or null for the kind's last state, which shows the whole drawing.</returns>
    public string[]? ShownAt(string fit) {
      string[] reach = ReachableFits;
      if (fit == reach[^1])
        return null;
      return
      [
        .. Elements.Where(e =>
          (e != BuckstayElement || fit != PlatesFit) && e != TieRodElement
        ),
      ];
    }

    /// <summary>Whether a cell in <paramref name="fit"/> has been given the buckstay length.</summary>
    public bool HasStay(string fit) => Stay && fit is StayFit or RodFit;

    /// <summary>Whether a cell in <paramref name="fit"/> has been given the tie-rod.</summary>
    public bool HasRod(string fit) => Rod && fit == RodFit;

    /// <summary>The bolts the iron that brings a cell to <paramref name="fit"/> takes.</summary>
    /// <param name="fit">An element of <see cref="Fits"/>.</param>
    public int BoltsOf(string fit) =>
      fit switch {
        PlatesFit => PlateBolts,
        StayFit => StayBolts,
        RodFit => RodBolts,
        _ => 0,
      };

    /// <summary>The last fit state of the kind, the one that shows the whole drawing.</summary>
    public string LastFit => ReachableFits[^1];
  }

  private static readonly string[] Base = ["Brick", "PlateLower", "PlateUpper"];
  private static readonly string[] Side =
  [
    "SidePlateLower",
    "SidePlateUpper",
    "SideBolts",
    "CornerAngle",
  ];
  private static readonly string[] Head = ["HeadAngle", "HeadAngleLeg"];
  private static readonly string[] SideHead =
  [
    "SideHeadAngle",
    "SideHeadAngleLeg",
  ];

  private static Kind Of(
    string code,
    int plateBolts,
    int stayBolts,
    int rodBolts = 0,
    bool stay = true,
    bool rod = false,
    bool side = false,
    bool head = false,
    bool sideHead = false
  ) =>
    new(
      code,
      side ? 4 : 2,
      stay,
      rod,
      [
        .. Base,
        .. stay ? new[] { BuckstayElement } : [],
        .. side ? Side : [],
        .. head ? Head : [],
        .. sideHead ? SideHead : [],
        .. rod ? new[] { TieRodElement } : [],
      ],
      BoltBundles.Of(plateBolts),
      BoltBundles.Of(stayBolts),
      BoltBundles.Of(rodBolts)
    );

  /// <summary>The kinds a cell of the furnace's casing takes, in code order.</summary>
  public static readonly Kind[] Kinds =
  [
    Of("casing", 0, 0),
    Of("casingend", 0, 0),
    Of("casingoff", 0, 0),
    Of("casingvent", 0, 0),
    Of("casingventoff", 0, 0),
    Of("casingtop", 0, 0, 1, rod: true, head: true),
    Of("casingtopoff", 0, 0, 1, rod: true, head: true),
    Of("casingtopnorod", 0, 0, head: true),
    Of("casingendtop", 0, 0, rod: true, head: true),
    Of("casingcornere", 4, 0, side: true),
    Of("casingcornerw", 4, 0, side: true),
    Of(
      "casingcornertope",
      4,
      0,
      1,
      rod: true,
      side: true,
      head: true,
      sideHead: true
    ),
    Of(
      "casingcornertopw",
      4,
      0,
      1,
      rod: true,
      side: true,
      head: true,
      sideHead: true
    ),
    new("casingrodonly", 0, false, true, [TieRodElement], 0, 0, 1),
  ];

  /// <summary>The kind with a code.</summary>
  /// <param name="code">An element of <see cref="Kinds"/>' codes.</param>
  /// <exception cref="KeyNotFoundException">No kind has the code.</exception>
  public static Kind KindOf(string code) =>
    Kinds.FirstOrDefault(k => k.Code == code)
    ?? throw new KeyNotFoundException(code);
}
