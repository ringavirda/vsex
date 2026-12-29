using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items.Fasteners;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Items.Castings;

/// <summary>
/// The castings of the long flask's cope: the side halves, ends, bars, hinge leaves and anchor plates one cope is
/// bolted together from. Each holds the iron its one pour makes, no bolts, brasses or holes.
/// </summary>
public class CopeCastItemDefinitions : IExItemDefProvider {
  /// <summary>Units of cast iron in an east side half, its hinge knuckle cast on (2 to a cope).</summary>
  public const int SideEastUnits = 607;

  /// <summary>Units of cast iron in the west side half with the north cramp lug and the half with the south cramp lug
  /// and the staple, poured together (1 to a cope).</summary>
  public const int WestUnits = 1222;

  /// <summary>Units of cast iron in a plain middle side section, 1 x 8 x 16 with its bar pockets (2 to a cope).</summary>
  public const int SideMiddleUnits = 320;

  /// <summary>Units of cast iron in the north end (1 to a cope).</summary>
  public const int EndNorthUnits = 490;

  /// <summary>Units of cast iron in the south end, seat notch and posts included (1 to a cope).</summary>
  public const int EndSouthUnits = 340;

  /// <summary>Units of cast iron in a cross bar (4 to a cope).</summary>
  public const int BarUnits = 123;

  /// <summary>Units of cast iron in a hinge leaf with its knuckles and stop (2 to a cope).</summary>
  public const int HingeUnits = 12;

  /// <summary>Units of cast iron in an anchor plate (2 to a cope).</summary>
  public const int AnchorUnits = 4;

  /// <summary>Bolts one cope draws: two on each hinge leaf and two on each anchor plate; the stage pays them as
  /// <see cref="IronIndustryExpanded.Items.Fasteners.BoltBundles.Of"/> bolt items.</summary>
  public const int BoltsDrawn = 8;

  /// <summary>Iron rods one cope takes: a pin for each hinge leaf and a wedge for each cramp.</summary>
  public const int RodCount = 4;

  private const string IronRodPath = "rod-iron";

  /// <summary>The part names of the cope's castings with the count one cope takes of each.</summary>
  public static readonly IReadOnlyList<(string Part, int Count)> Bill =
  [
    ("copesideeast", 2),
    ("copewest", 1),
    ("copesidemiddle", 2),
    ("copeendnorth", 1),
    ("copeendsouth", 1),
    ("copebar", 4),
    ("copehinge", 2),
    ("copeanchor", 2),
  ];

  /// <summary>Whether <paramref name="code"/> is one of the items the cope's stages are paid in: a casting or
  /// bolt of <paramref name="domain"/>, or an iron rod.</summary>
  public static bool IsCopePart(string domain, AssetLocation code) =>
    code.Equals(new AssetLocation("game", IronRodPath))
    || (
      code.Domain == domain
      && (
        code.Path == FastenerItemDefinitions.BoltCode
        || Bill.Any(b => code.Path == CastPath(b.Part))
      )
    );

  /// <summary>The item path of the casting of <paramref name="part"/>.</summary>
  public static string CastPath(string part) => $"cast-longflask-{part}";

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      Cast(domain, "copesideeast", SideEastUnits),
      Cast(domain, "copewest", WestUnits).HiddenInHand(),
      Cast(domain, "copesidemiddle", SideMiddleUnits),
      Cast(domain, "copeendnorth", EndNorthUnits),
      Cast(domain, "copeendsouth", EndSouthUnits),
      Cast(domain, "copebar", BarUnits),
      Cast(domain, "copehinge", HingeUnits),
      Cast(domain, "copeanchor", AnchorUnits),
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
