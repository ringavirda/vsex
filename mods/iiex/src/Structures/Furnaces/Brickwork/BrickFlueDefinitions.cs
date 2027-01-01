using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using IronIndustryExpanded.Networks.Molten.Canals;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Structures.Furnaces.Brickwork;

/// <summary>Code-first blocktype of the brick flue, <c>iiex:flue-{type}-{brick}-{orientation}</c>, one def a type.</summary>
public class BrickFlueDefinitions : IExBlockDefProvider {
  /// <summary>The <c>type</c> state of a flue with two opposite openings.</summary>
  public const string Straight = "straight";

  /// <summary>The <c>type</c> state of the flue whose six sides are closed and opened one by one.</summary>
  public const string Junction = "junction";

  /// <summary>The <c>orientation</c> state of a flue open below and above.</summary>
  public const string Upright = "ud";

  /// <summary>The <c>orientation</c> state of a level straight flue open north and south.</summary>
  public const string NorthSouth = "ns";

  /// <summary>The <c>orientation</c> state of a level straight flue open west and east.</summary>
  public const string WestEast = "we";

  /// <summary>The <c>orientation</c> state of a <see cref="Junction"/> open on all six sides: the item, and the
  /// letters of the sides in the order every other state has them.</summary>
  public const string AllOpen = "neswud";

  /// <summary>The <c>orientation</c> states of <see cref="Straight"/>.</summary>
  public static readonly string[] Straights = [NorthSouth, WestEast, Upright];

  /// <summary>The <c>orientation</c> states of <see cref="Junction"/>, the letters of the open sides, <c>u</c> and
  /// <c>d</c> for above and below; <see cref="AllOpen"/> last, no state with every side closed.</summary>
  public static readonly string[] Junctions =
  [
    .. Enumerable
      .Range(1, (1 << AllOpen.Length) - 1)
      .Select(open =>
        string.Concat(AllOpen.Where((_, i) => (open >> i & 1) != 0))
      ),
  ];

  /// <summary>The <c>orientation</c> state of the straight flue that is the item: made in the grid, dropped, picked and listed.
  /// <see cref="Upright"/> while the release leaves the level forms out, else <see cref="NorthSouth"/>.</summary>
  public static string ItemOrientation { get; } =
    ItemOf(IiexReleases.LaterCodes);

  /// <summary>The common bricks a flue is made of, the types of <c>game:burnedbrick</c>.</summary>
  public static readonly string[] CommonBricks =
  [
    "fire",
    "black",
    "brown",
    "cream",
    "gray",
    "orange",
    "red",
    "tan",
    "clinker",
  ];

  /// <summary>Every state of the <c>brick</c> group: <see cref="CommonBricks"/> and the refractory
  /// tiers.</summary>
  public static readonly string[] Bricks =
  [
    .. CommonBricks,
    .. BandedBrick.RefractoryBricks,
  ];

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    Definitions(domain, ItemOrientation);

  /// <summary>The definitions with <paramref name="item"/> as the item's orientation.</summary>
  internal static IEnumerable<ExBlockDef> Definitions(
    string domain,
    string item
  ) => [StraightFlue(domain, item), JunctionFlue(domain)];

  /// <summary>The item's orientation in a release that leaves <paramref name="laterCodes"/> out.</summary>
  internal static string ItemOf(IEnumerable<string> laterCodes) =>
    laterCodes.Contains($"flue-{Straight}-*-{NorthSouth}")
      ? Upright
      : NorthSouth;

  /// <summary>The <c>orientation</c> state in which a flue of <paramref name="type"/> is the item.</summary>
  internal static string ItemOfType(string? type) =>
    type == Junction ? AllOpen : ItemOrientation;

  private static ExBlockDef StraightFlue(string domain, string item) {
    ExBlockDef def = Flue(domain, Straight, Straights, item)
      .Shape($"{domain}:furnace/flue-{Straight}-{Upright}");
    foreach (string level in Straights.Where(o => o != Upright))
      def = def.ShapeByType(
          $"*-{level}",
          $"{domain}:furnace/flue-{Straight}-{level}"
        )
        .RootKeyByType(
          "sidesolidByType",
          $"*-{level}",
          new { up = true, down = true }
        );
    return def;
  }

  /// <summary>The top level element of the junction's shape that closes a side.</summary>
  /// <param name="side">A letter of <see cref="AllOpen"/>.</param>
  internal static string PanelOf(char side) =>
    $"Closed{char.ToUpperInvariant(side)}";

  private static ExBlockDef JunctionFlue(string domain) {
    string shape = $"{domain}:furnace/flue-{Junction}";
    ExBlockDef def = Flue(domain, Junction, Junctions, AllOpen).Shape(shape);
    foreach (string open in Junctions)
      def = def.RootKeyByType(
          "shapebytype",
          $"*-{open}",
          new {
            @base = shape,
            // Top level elements only: the game leaves out the whole parent of an ignored path.
            ignoreElements = open.Select(PanelOf).ToArray(),
          }
        )
        .RootKeyByType(
          "sidesolidByType",
          $"*-{open}",
          new {
            north = !open.Contains('n'),
            east = !open.Contains('e'),
            south = !open.Contains('s'),
            west = !open.Contains('w'),
            up = !open.Contains('u'),
            down = !open.Contains('d'),
          }
        );
    return def;
  }

  private static ExBlockDef Flue(
    string domain,
    string type,
    string[] orientations,
    string item
  ) {
    ExBlockDef def = ExBlockDef
      .Create(domain, "flue", $"flue/{type}")
      .Class<BlockBrickFlue>()
      .Material(EnumBlockMaterial.Ceramic)
      .Sound("walk", "game:walk/stone")
      .Sound("place", "game:block/ceramicplace")
      .MaxStackSize(64)
      .Resistance(2.5f)
      .SideSolid(
        new {
          north = true,
          east = true,
          south = true,
          west = true,
          up = false,
          down = false,
        }
      )
      .SideOpaque(false)
      .LightAbsorption(99)
      .VariantGroup("type", type)
      .VariantGroup("brick", Bricks)
      .VariantGroup("orientation", orientations)
      .Behavior("HandAssembly")
      .Attribute(
        HandAssemblySpec.AttributeKey,
        new { tool = BlockMoltenCanal.LayingTool, laid = true }
      )
      .Views(ItemViewKind.Cube)
      .Handbook("flue-*")
      .CreativeCommon($"*-{item}");
    foreach (string brick in Bricks) {
      def = def.RootKeyByType(
        "dropsByType",
        $"*-{brick}-*",
        new[]
        {
          new { type = "block", code = $"{domain}:flue-{type}-{brick}-{item}" },
        }
      );
      (string baseTexture, string[] overlays) =
        BandedBrickDefinitions.FaceTexture(brick);
      def = def.TextureByType($"*-{brick}-*", "brick", baseTexture, overlays);
    }
    return def;
  }
}
