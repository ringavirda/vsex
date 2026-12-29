using System.Collections.Generic;
using ExpandedLib.Definitions;

namespace IronIndustryExpanded.Items;

/// <summary>
/// The castings of the long flask's drag: the side sections, corners, ends and cross bars its sunk iron frame is
/// bolted together from. Each holds the iron its one pour makes, no bolts, wedges or holes.
/// </summary>
public class DragCastItemDefinitions : IExItemDefProvider {
  /// <summary>Units of cast iron in a middle side section, 143.33 voxel^3 (3 to a side).</summary>
  public const int SideUnits = 358;

  /// <summary>Units of cast iron in a corner piece, 163.51 voxel^3, the left and the right alike (1 of each to a side).</summary>
  public const int CornerUnits = 409;

  /// <summary>Units of cast iron in the north end, 146.72 voxel^3, seat notch included, the south end's mirror (1 to a flask).</summary>
  public const int EndNorthUnits = 367;

  /// <summary>Units of cast iron in the south end, 146.72 voxel^3, seat notch included (1 to a flask).</summary>
  public const int EndSouthUnits = 367;

  /// <summary>Units of cast iron in a cross bar, 25 voxel^3 (4 to a flask).</summary>
  public const int BarUnits = 63;

  /// <summary>Bolts one side stage draws: two on each of its four inner joints; the stage pays them as
  /// <see cref="IronIndustryExpanded.BlockStructures.Construction.BoltBundles.Of"/> bolt items.</summary>
  public const int SideBoltsDrawn = 8;

  /// <summary>Bolts an end's stage draws; the stage pays them as
  /// <see cref="IronIndustryExpanded.BlockStructures.Construction.BoltBundles.Of"/> bolt items.</summary>
  public const int EndBoltsDrawn = 4;

  /// <summary>The castings the bars' stage takes: all four cross bars of a flask.</summary>
  public static readonly IReadOnlyList<(string Part, int Count)> BarStage =
  [
    ("dragbar", 4),
  ];

  /// <summary>The castings one side's stage takes, the west and the east alike: three middle sections and a corner of each hand.</summary>
  public static readonly IReadOnlyList<(string Part, int Count)> SideStage =
  [
    ("dragside", 3),
    ("dragcornerl", 1),
    ("dragcornerr", 1),
  ];

  /// <summary>The casting the north end's stage takes.</summary>
  public static readonly IReadOnlyList<(
    string Part,
    int Count
  )> EndNorthStage = [("dragendnorth", 1)];

  /// <summary>The casting the south end's stage takes.</summary>
  public static readonly IReadOnlyList<(
    string Part,
    int Count
  )> EndSouthStage = [("dragendsouth", 1)];

  /// <summary>The item path of the casting of <paramref name="part"/>.</summary>
  public static string CastPath(string part) => $"cast-longflask-{part}";

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      Cast(domain, "dragside", SideUnits),
      Cast(domain, "dragcornerl", CornerUnits),
      Cast(domain, "dragcornerr", CornerUnits),
      Cast(domain, "dragendnorth", EndNorthUnits),
      Cast(domain, "dragendsouth", EndSouthUnits),
      Cast(domain, "dragbar", BarUnits),
    ];

  private static ExItemDef Cast(string domain, string part, int units) =>
    ExItemDef
      .Create(domain, CastPath(part), $"stock/{CastPath(part)}")
      .Shape($"iiex:castiron/item/{CastPath(part)}")
      .MaxStackSize(StackRule.Metal(units))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", units)
      .CreativeCommon("*");
}
