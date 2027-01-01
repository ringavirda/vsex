using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Structures.Furnaces.Brickwork;

/// <summary>
/// Code-first blocktypes of the banded brick: a brick of the furnace masonry with wrought bands
/// round the faces that show outside, one block a brick that takes its kind and side from its
/// neighbours, and the thin and lined kinds, which stay as placed.
/// </summary>
public class BandedBrickDefinitions : IExBlockDefProvider {
  private const string VanillaRunning = "game:block/clay/brick/four/running/";

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [Sided(domain), Plain(domain), Lined(domain)];

  /// <summary>The unlined kinds that carry a side, each turned four ways, over every brick of the group.</summary>
  private static ExBlockDef Sided(string domain) {
    ExBlockDef def = Common(
        ExBlockDef.Create(domain, "bandedbrick", "furnace/bandedbrick"),
        sided: true
      )
      .VariantGroup("kind", BandedBrick.SidedKinds)
      .VariantGroup("brick", BandedBrick.Bricks)
      .SideVariant()
      .Handbook("bandedbrick-*")
      .CreativeCommon("*-cornerleft-*-n", "*-cornerright-*-n");
    foreach (string kind in BandedBrick.SidedKinds)
      foreach (string side in BandedBrick.Sides)
        def = def.ShapeByType(
          $"*-{kind}-*-{side}",
          $"{domain}:furnace/{ShapeOf(kind)}",
          rotateY: ExOrientation.AngleFromSide(side)
        );
    foreach (string kind in BandedBrick.SidedKinds.Where(BandedBrick.IsThin))
      foreach (string side in BandedBrick.Sides) {
        object[] boxes = TurnedBoxes(side, BoxesOf(kind));
        def = def.RootKeyByType(
            "collisionboxesByType",
            $"*-{kind}-*-{side}",
            boxes
          )
          .RootKeyByType("selectionboxesByType", $"*-{kind}-*-{side}", boxes);
      }
    return def;
  }

  /// <summary>The lined kinds, each turned four ways, over the common bricks.</summary>
  private static ExBlockDef Lined(string domain) {
    ExBlockDef def = Common(
        ExBlockDef.Create(domain, "bandedbrick", "furnace/bandedbricklined"),
        sided: true
      )
      .VariantGroup("kind", BandedBrick.LinedKinds)
      .VariantGroup("brick", BandedBrick.CommonBricks)
      .SideVariant()
      .SkipVariants([
        .. BandedBrick
          .CommonBricks.Except(StackFoot.CommonBricks)
          .Select(brick => $"*-{BandedBrick.LinedTop}-{brick}-*"),
      ])
      .Handbook("bandedbrick-*")
      .Texture("lining", "iiex:block/furnace/refractorybuff1");
    foreach (string kind in BandedBrick.LinedKinds)
      foreach (string side in BandedBrick.Sides)
        def = def.ShapeByType(
          $"*-{kind}-*-{side}",
          $"{domain}:furnace/{ShapeOf(kind)}",
          rotateY: ExOrientation.AngleFromSide(side)
        );
    return def;
  }

  /// <summary>A brick with no face showing, one block a brick and no side.</summary>
  private static ExBlockDef Plain(string domain) =>
    Common(
        ExBlockDef.Create(domain, "bandedbrick", "furnace/bandedbrickplain"),
        sided: false
      )
      .VariantGroup("kind", BandedBrick.Plain)
      .VariantGroup("brick", BandedBrick.Bricks)
      .Shape($"{domain}:furnace/bandedbrickplain")
      .Views(ItemViewKind.Cube)
      .Handbook("bandedbrick-*");

  private static ExBlockDef Common(ExBlockDef def, bool sided) {
    def = def.Class<BlockBandedBrick>()
      .Material(EnumBlockMaterial.Ceramic)
      .Sound("walk", "game:walk/stone")
      .Sound("place", "game:block/ceramicplace")
      .MaxStackSize(64)
      .Resistance(2.5f)
      .SideSolid(true)
      .SideOpaque(!sided)
      .LightAbsorption(99)
      .Texture("iron5", "game:block/metal/sheet-plain/iron5");
    // The turn is by type alone: the game appends an array set both by type and in attributes. First match wins.
    if (sided) {
      def = def.Views(ItemViewKind.Multicell);
      foreach (
        string corner in new[]
        {
          BandedBrick.ThinCorner,
          BandedBrick.StepCorner,
          BandedBrick.HeadCorner,
        }
      )
        def = def.RootKeyByType(
          "attributesByType",
          $"*-{corner}-*",
          SlotTurn(-40)
        );
      def = def.RootKeyByType("attributesByType", "*", SlotTurn(-20));
    }
    foreach (string brick in BandedBrick.Bricks) {
      string wildcard = sided ? $"*-{brick}-*" : $"*-{brick}";
      (string baseTexture, string[] overlays) = FaceTexture(brick);
      def = def.TextureByType(wildcard, "front1", baseTexture, overlays);
    }
    return def;
  }

  // The slot view's turn: a pitch in degrees.
  private static object SlotTurn(double pitch) =>
    new { itemViews = new { guiRotation = new[] { pitch, 45, 0 } } };

  /// <summary>The textures a brick's face is drawn from: a base and the overlays tinting it.</summary>
  /// <param name="brick">An element of <see cref="BandedBrick.Bricks"/>.</param>
  internal static (string Base, string[] Overlays) FaceTexture(string brick) =>
    brick switch {
      "tier1" => ("iiex:block/furnace/refractorybuff1", []),
      "tier2" or "tier3" => ($"game:block/clay/refractory/{brick}/front1", []),
      "clinkerrough" => (
        "game:block/clay/brick/irregular/clinker/clinker1",
        []
      ),
      "fire" or "cream" or "clinker" => ($"{VanillaRunning}{brick}1", []),
      _ => ($"{VanillaRunning}cream1", [$"{VanillaRunning}{brick}1"]),
    };

  private static string ShapeOf(string kind) =>
    kind switch {
      BandedBrick.Face => "bandedbrick",
      BandedBrick.ThinCorner => "bandedbrickcornerthin",
      BandedBrick.StepCorner => "bandedbrickcornerstep",
      BandedBrick.HeadCorner => "bandedbrickcornerhead",
      _ => $"bandedbrick{kind}",
    };

  private static readonly (
    float X1,
    float Y1,
    float Z1,
    float X2,
    float Y2,
    float Z2
  )[] ThinBoxes = [(0f, 0f, 0.625f, 1f, 1f, 1f)];

  private static readonly (
    float X1,
    float Y1,
    float Z1,
    float X2,
    float Y2,
    float Z2
  )[] ThinCornerBoxes = [(0f, 0f, 0.625f, 0.375f, 1f, 1f)];

  // One box a brick of 4 voxels, by how far each is in from the north face; a corner is as far in from the east.
  internal static (
    float X1,
    float Y1,
    float Z1,
    float X2,
    float Y2,
    float Z2
  )[] Layers(bool corner, params (int Top, float In)[] layers) =>
    [
      .. layers.Select(
        (l, i) =>
          (
            0f,
            (i == 0 ? 0 : layers[i - 1].Top) / 16f,
            l.In / 16f,
            corner ? 1f - l.In / 16f : 1f,
            l.Top / 16f,
            1f
          )
      ),
    ];

  internal static readonly (int Top, float In)[] Steps =
  [
    (4, 2),
    (8, 4),
    (12, 6),
    (16, 8),
  ];

  private static readonly (int Top, float In)[] Corbels =
  [
    (8, 10),
    (12, 9),
    (16, 8),
  ];

  private static (
    float X1,
    float Y1,
    float Z1,
    float X2,
    float Y2,
    float Z2
  )[] BoxesOf(string kind) =>
    kind switch {
      BandedBrick.Step or BandedBrick.StepCorner => Layers(
        kind == BandedBrick.StepCorner,
        Steps
      ),
      BandedBrick.Head or BandedBrick.HeadCorner => Layers(
        kind == BandedBrick.HeadCorner,
        Corbels
      ),
      BandedBrick.ThinCorner => ThinCornerBoxes,
      _ => ThinBoxes,
    };

  /// <summary>Boxes drawn facing north, turned to <paramref name="side"/>.</summary>
  internal static object[] TurnedBoxes(
    string side,
    (float X1, float Y1, float Z1, float X2, float Y2, float Z2)[] boxes
  ) =>
    [
      .. boxes.Select(b =>
        (object)
          new
          {
            x1 = b.X1,
            y1 = b.Y1,
            z1 = b.Z1,
            x2 = b.X2,
            y2 = b.Y2,
            z2 = b.Z2,
            rotateY = ExOrientation.AngleFromSide(side),
          }
      ),
    ];
}
