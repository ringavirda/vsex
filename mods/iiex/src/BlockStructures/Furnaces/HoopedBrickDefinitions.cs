using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Furnaces;

/// <summary>
/// Code-first blocktypes of the hooped brick: a brick of the round furnace towers with
/// wrought hoops round the faces that show outside, one block a brick that takes its kind and side
/// from its neighbours, and the lined kind, which stays as placed.
/// </summary>
public class HoopedBrickDefinitions : IExBlockDefProvider {
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [Hooped(domain), Lined(domain)];

  private static ExBlockDef Common(ExBlockDef def, string[] bricks) {
    def = def.Class<BlockHoopedBrick>()
      .Material(EnumBlockMaterial.Ceramic)
      .Sound("walk", "game:walk/stone")
      .Sound("place", "game:block/ceramicplace")
      .MaxStackSize(64)
      .Resistance(2.5f)
      .SolidNonOpaque()
      .LightAbsorption(99)
      .Texture("iron5", "game:block/metal/sheet-plain/iron5")
      .Views(ItemViewKind.Multicell, new Vec3d(-20, 45, 0))
      .Handbook("hoopedbrick-*");
    foreach (string brick in bricks) {
      (string baseTexture, string[] overlays) =
        BandedBrickDefinitions.FaceTexture(brick);
      def = def.TextureByType($"*-{brick}-*", "front1", baseTexture, overlays);
    }
    return def;
  }

  /// <summary>The lined kind, turned four ways, over the common bricks.</summary>
  private static ExBlockDef Lined(string domain) {
    ExBlockDef def = Common(
        ExBlockDef.Create(domain, "hoopedbrick", "furnace/hoopedbricklined"),
        HoopedBrick.CommonBricks
      )
      .VariantGroup("kind", HoopedBrick.LinedKinds)
      .VariantGroup("brick", HoopedBrick.CommonBricks)
      .SideVariant()
      .Texture("lining", "iiex:block/furnace/refractorybuff1");
    foreach (string side in BandedBrick.Sides)
      def = def.ShapeByType(
        $"*-{HoopedBrick.LinedFace}-*-{side}",
        $"{domain}:furnace/hoopedbricklinedface",
        rotateY: ExOrientation.AngleFromSide(side)
      );
    return def;
  }

  private static ExBlockDef Hooped(string domain) {
    ExBlockDef def = Common(
        ExBlockDef.Create(domain, "hoopedbrick", "furnace/hoopedbrick"),
        HoopedBrick.Bricks
      )
      .VariantGroup("kind", HoopedBrick.Kinds)
      .VariantGroup("brick", HoopedBrick.Bricks)
      .SideVariant();
    foreach (string kind in HoopedBrick.Kinds)
      foreach (string side in BandedBrick.Sides)
        def = def.ShapeByType(
          $"*-{kind}-*-{side}",
          $"{domain}:furnace/{ShapeOf(kind)}",
          rotateY: ExOrientation.AngleFromSide(side)
        );
    foreach (
      string kind in new[]
      {
        HoopedBrick.Thin,
        HoopedBrick.ThinCorner,
        HoopedBrick.ThinPlain,
      }
    )
      foreach (string side in BandedBrick.Sides) {
        object[] boxes = BandedBrickDefinitions.TurnedBoxes(
          side,
          kind == HoopedBrick.ThinCorner ? ThinCornerBoxes : ThinBoxes
        );
        def = def.RootKeyByType(
            "collisionboxesByType",
            $"*-{kind}-*-{side}",
            boxes
          )
          .RootKeyByType("selectionboxesByType", $"*-{kind}-*-{side}", boxes);
      }
    return def;
  }

  private static string ShapeOf(string kind) =>
    kind switch {
      HoopedBrick.Face => "hoopedbrick",
      HoopedBrick.Corner => "hoopedbrickcorner",
      HoopedBrick.Thin => "hoopedbrickthin",
      HoopedBrick.Plain => "hoopedbrickplain",
      HoopedBrick.ThinPlain => "hoopedbrickthinplain",
      _ => "hoopedbrickcornerthin",
    };

  private static readonly (
    float X1,
    float Y1,
    float Z1,
    float X2,
    float Y2,
    float Z2
  )[] ThinBoxes = [(0f, 0f, 0.4375f, 1f, 1f, 1f)];

  private static readonly (
    float X1,
    float Y1,
    float Z1,
    float X2,
    float Y2,
    float Z2
  )[] ThinCornerBoxes =
  [
    (0f, 0f, 0.5625f, 0.375f, 1f, 1f),
    (0f, 0f, 0.625f, 0.4375f, 1f, 1f),
  ];
}
